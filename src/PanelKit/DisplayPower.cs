using System;
using System.Runtime.InteropServices;
using System.Threading;

namespace PanelKit;

/// <summary>
/// Tracks the display state Windows applies to the monitors (idle timeout, sleep,
/// lock dimming) through WM_POWERBROADCAST, so the panels can go dark with them.
/// The owning window registers once its handle exists and forwards the message.
/// </summary>
public static class DisplayPower
{
    public const int WmPowerBroadcast = 0x0218;

    private const int PbtPowerSettingChange = 0x8013;
    private const int PbtSuspend = 0x0004;
    private const int PbtResumeSuspend = 0x0007;
    private const int PbtResumeAutomatic = 0x0012;
    private const int DeviceNotifyWindowHandle = 0;

    // GUID_CONSOLE_DISPLAY_STATE; the payload is a DWORD: 0 = off, 1 = on, 2 = dimmed.
    private static readonly Guid ConsoleDisplayState = new("6FE69556-704A-47A0-8F24-C28D936FDA47");

    [StructLayout(LayoutKind.Sequential)]
    private struct PowerBroadcastSetting
    {
        public Guid PowerSetting;
        public uint DataLength;
        public uint Data;
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr RegisterPowerSettingNotification(IntPtr recipient, ref Guid guid, int flags);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool UnregisterPowerSettingNotification(IntPtr handle);

    private static int _on = 1;
    private static readonly AutoResetEvent ChangedEvent = new(false);

    /// <summary>True while the display is on (dimmed still counts as on).</summary>
    public static bool IsOn => Volatile.Read(ref _on) != 0;

    /// <summary>Signalled whenever the display state changes.</summary>
    public static WaitHandle Changed => ChangedEvent;

    public static IntPtr Register(IntPtr window)
    {
        var guid = ConsoleDisplayState;
        return RegisterPowerSettingNotification(window, ref guid, DeviceNotifyWindowHandle);
    }

    public static void Unregister(IntPtr registration)
    {
        if (registration != IntPtr.Zero) UnregisterPowerSettingNotification(registration);
    }

    /// <summary>Call from the window's WndProc for <see cref="WmPowerBroadcast"/>.</summary>
    public static void Process(IntPtr wParam, IntPtr lParam)
    {
        switch (wParam.ToInt64())
        {
            case PbtPowerSettingChange:
                if (lParam == IntPtr.Zero) return;
                var setting = Marshal.PtrToStructure<PowerBroadcastSetting>(lParam);
                if (setting.PowerSetting == ConsoleDisplayState)
                    SetOn(setting.Data != 0); // dimmed keeps showing content
                break;
            case PbtSuspend:
                SetOn(false);
                break;
            case PbtResumeAutomatic:
            case PbtResumeSuspend:
                SetOn(true);
                break;
        }
    }

    private static void SetOn(bool on)
    {
        int value = on ? 1 : 0;
        if (Interlocked.Exchange(ref _on, value) == value) return;
        ChangedEvent.Set();
    }
}
