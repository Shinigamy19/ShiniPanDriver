using System;
using PanelKit;
using Xunit;

namespace PanelKit.Tests;

public class DisplayPowerTests
{
    [Fact]
    public void SuspendAndResume_ToggleDisplayState()
    {
        DisplayPower.Process((IntPtr)0x0004, IntPtr.Zero); // PBT_APMSUSPEND
        Assert.False(DisplayPower.IsOn);

        DisplayPower.Process((IntPtr)0x0012, IntPtr.Zero); // PBT_APMRESUMEAUTOMATIC
        Assert.True(DisplayPower.IsOn);
    }

    [Fact]
    public void RepeatNotification_ReportsNoChange()
    {
        DisplayPower.Process((IntPtr)0x0004, IntPtr.Zero); // PBT_APMSUSPEND
        Assert.False(DisplayPower.Process((IntPtr)0x0004, IntPtr.Zero)); // already off
        Assert.True(DisplayPower.Process((IntPtr)0x0012, IntPtr.Zero));  // resume changes it
    }
}
