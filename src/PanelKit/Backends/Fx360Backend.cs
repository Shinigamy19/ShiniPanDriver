using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using HidSharp;

namespace PanelKit.Backends;

/// <summary>
/// ID-COOLING FX360 LCD backend (VID 0x2000 / PID 0x3000).
/// Speaks the verified HID protocol: 32-byte CRT/DRA header + baseline JPEG,
/// sent in 1024-byte chunks prefixed with report id 0x00.
/// </summary>
public sealed class Fx360Backend : IPanelBackend, IDetectsFaults
{
    private const int Vid = 0x2000;
    private const int Pid = 0x3000;
    private HidDevice? _device;
    private HidStream? _stream;

    // The firmware lights its splash animation as soon as the HID session closes,
    // so a stop keeps the blanked session alive here (brightness 0) and the next
    // Open reuses it. The vendor driver never closes its session either.
    private static HidStream? _retainedStream;
    private static HidDevice? _retainedDevice;
    private Thread? _worker;
    // One worker owns every HID write. Items are either a JPEG frame or a ready report
    // (brightness): writing a report from another thread corrupted the image transfer.
    private readonly System.Collections.Concurrent.ConcurrentQueue<(byte[]? jpeg, byte[]? report)> _queue = new();
    private volatile bool _running;
    // Wakes the sender only when a frame arrives (was a 5 ms polling loop).
    private readonly AutoResetEvent _signal = new(false);

    public string Name => "FX360/HID";
    public int Width => 240;
    public int Height => 240;
    public int RotationDegrees => 180;

    // Set when a HID write fails (suspend, replug): the runner reopens the device.
    private volatile bool _faulted;
    public bool Faulted => _faulted;

    // The panel keeps up with 25 fps only while a frame is ~5 HID reports:
    // at 5 KB (quality 45) the animation is fluid, at 6 KB it falls behind.
    public int PreferredJpegQuality => 45;

    public bool Open()
    {
        try
        {
            bool reused = false;
            if (_retainedStream != null)
            {
                // A retained session is only good if it still answers (the device
                // may have been replugged or suspended while we were stopped).
                try
                {
                    _retainedStream.Write(Fx360Frame.LigReport(100), 0, Fx360Frame.ReportSize);
                    _stream = _retainedStream;
                    _device = _retainedDevice;
                    reused = true;
                    Console.WriteLine("[FX360] reusing the blanked session");
                }
                catch { try { _retainedStream.Dispose(); } catch { } }
                _retainedStream = null;
                _retainedDevice = null;
            }
            if (!reused)
            {
                var devs = DeviceList.Local.GetHidDevices(Vid, Pid).ToList();
                if (devs.Count == 0)
                {
                    Console.WriteLine("[FX360] device not found (VID 0x2000/PID 0x3000)");
                    return false;
                }
                _device = devs[0];
                _stream = _device.Open();
                Console.WriteLine($"[FX360] opened {_device.DevicePath}");
            }
            // (Re)initialize the panel: after a suspend even a live handle needs it.
            _stream?.Write(Fx360Frame.DisReport(), 0, Fx360Frame.ReportSize);
            Thread.Sleep(50);
            // brightness 100%
            SendBrightness(100);

            _running = true;
            _worker = new Thread(WorkerLoop) { IsBackground = true, Name = "Fx360Send" };
            _worker.Start();
            return true;
        }
        catch (Exception ex)
        {
            Console.WriteLine("[FX360] Open failed: " + ex.Message);
            return false;
        }
    }

    private void SendBrightness(int level)
    {
        try { _stream?.Write(Fx360Frame.LigReport(level), 0, Fx360Frame.ReportSize); }
        catch (Exception ex) { Console.WriteLine("[FX360] bright err: " + ex.Message); }
    }

    public void PushFrame(byte[] jpeg)
    {
        // Latest frame wins, but queued commands (brightness) must still run.
        var commands = new System.Collections.Generic.List<(byte[]?, byte[]?)>();
        while (_queue.TryDequeue(out var item)) if (item.jpeg == null) commands.Add(item);
        foreach (var c in commands) _queue.Enqueue(c);
        _queue.Enqueue((jpeg, null));
        _signal.Set();
    }

    private void WorkerLoop()
    {
        while (_running)
        {
            if (_queue.TryDequeue(out var item))
            {
                try
                {
                    if (item.report != null) _stream?.Write(item.report, 0, Fx360Frame.ReportSize);
                    else SendImage(item.jpeg!);
                }
                catch (Exception ex)
                {
                    _faulted = true; // the runner will close and reopen the device
                    Console.WriteLine("[FX360] send err: " + ex.Message);
                }
            }
            else _signal.WaitOne(1000);
        }
    }

    private void SendImage(byte[] jpeg)
    {
        var blob = Fx360Frame.BuildBlob(jpeg);
        var sw = System.Diagnostics.Stopwatch.StartNew();
        foreach (var chunk in Fx360Frame.Chunk(blob))
        {
            _stream?.Write(Fx360Frame.ToReport(chunk), 0, Fx360Frame.ReportSize);
            PaceChunk(sw);
            sw.Restart();
        }
    }

    /// <summary>USB pacing the panel expects between 1024-byte reports.</summary>
    private const double ChunkPaceMs = 3;

    /// <summary>
    /// Keeps the intended ~3 ms between reports. Thread.Sleep(3) alone sleeps
    /// ~15.6 ms (Windows timer granularity), which cut the panel to ~8 fps; a
    /// 1 ms sleep plus a short spin gets the real 3 ms without raising the
    /// system timer resolution.
    /// </summary>
    private static void PaceChunk(System.Diagnostics.Stopwatch sw)
    {
        while (true)
        {
            double left = ChunkPaceMs - sw.Elapsed.TotalMilliseconds;
            if (left <= 0) return;
            if (left > 1.5) Thread.Sleep(1);
            else Thread.SpinWait(200);
        }
    }

    public void SetBrightness(int level)
    {
        // Through the worker: keeps report boundaries intact and the order with frames.
        _queue.Enqueue((null, Fx360Frame.LigReport(level)));
        _signal.Set();
    }

    public void Close()
    {
        _running = false;
        _signal.Set();
        try { _worker?.Join(2000); } catch { }
        _worker = null;
        if (_stream == null) return;

        // Blank the panel and KEEP the session: closing it makes the firmware
        // light its splash animation. The next Open reuses it.
        try
        {
            foreach (var chunk in Fx360Frame.Chunk(Fx360Frame.BuildBlob(Rendering.FrameRenderer.Black(Width, Height))))
                _stream.Write(Fx360Frame.ToReport(chunk), 0, Fx360Frame.ReportSize);
            _stream.Write(Fx360Frame.LigReport(0), 0, Fx360Frame.ReportSize);
            Thread.Sleep(100);
            _retainedStream = _stream;
            _retainedDevice = _device;
        }
        catch
        {
            try { _stream.Close(); _stream.Dispose(); } catch { }
        }
        _stream = null;
        _device = null;
    }

    public void Dispose() => Close();
}