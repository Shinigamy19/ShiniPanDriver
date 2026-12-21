using System;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using SkiaSharp;

namespace PanelKit.Backends;

/// <summary>
/// TX916 / VMAX panel backend. Reuses the proven DLS write path
/// (Vmax.Helper.DLSDevice) via reflection so we don't reimplement its
/// (obfuscated) wire protocol. Requires Vmax.exe + its dependencies in
/// <paramref name="vmaxBinDir"/>.
/// </summary>
public sealed class DlsBackend : IPanelBackend, IRateLimited
{
    private readonly string _vmaxBinDir;
    private readonly string? _port;
    private Assembly? _asm;
    private Type? _type;
    private object? _dev;
    private Thread? _worker;
    private readonly System.Collections.Concurrent.ConcurrentQueue<byte[]> _queue = new();
    private volatile bool _running;
    // Wakes the sender only when a frame arrives (was a 5 ms polling loop).
    private readonly AutoResetEvent _signal = new(false);
    private bool _switched;
    private int _width = 462;
    private int _height = 1920;

    public string Name => "TX916/DLS";
    public int Width => _width;
    public int Height => _height;
    public int RotationDegrees => 0;
    public int PreferredJpegQuality => 80;

    // Exponentially averaged SaveLogoAsync duration: the TX916 over DLS takes
    // ~0.5 s per logo, so asking for 30 fps only burns CPU rendering dropped frames.
    private double _sendMs;

    public int SustainedFps
    {
        get
        {
            double ms = Volatile.Read(ref _sendMs);
            return ms <= 0 ? 0 : Math.Max(1, Math.Min(30, (int)Math.Round(1000 / ms)));
        }
    }

    // DLSDevice.Project streams a bitmap in ~20 ms; SaveLogoAsync takes ~300 ms.
    // Project is tried first and disabled for good if it ever fails.
    private bool _canProject = true;

    /// <summary>Frames actually written to the panel; lets a bench measure the real rate.</summary>
    public long FramesSent;

    public DlsBackend(string vmaxBinDir, string? port = null)
    {
        _vmaxBinDir = vmaxBinDir;
        _port = port;
    }

    /// <summary>
    /// The configured port, or whatever COM number Windows assigned to the TX916
    /// (it renumbers after replugging); COM8 as the last resort.
    /// </summary>
    public static string ResolvePort(string? configured)
    {
        if (!string.IsNullOrWhiteSpace(configured)) return configured.Trim();
        try
        {
            using var usb = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Enum\USB");
            if (usb != null)
                foreach (var vid in usb.GetSubKeyNames())
                {
                    if (!vid.StartsWith("VID_33C3&PID_F101", StringComparison.OrdinalIgnoreCase)) continue;
                    using var instances = usb.OpenSubKey(vid);
                    if (instances == null) continue;
                    foreach (var id in instances.GetSubKeyNames())
                    {
                        using var pars = instances.OpenSubKey(id + @"\Device Parameters");
                        if (pars?.GetValue("PortName") is string port && port.Length > 0) return port;
                    }
                }
        }
        catch { }
        return "COM8";
    }

    public bool Open()
    {
        try
        {
            Environment.CurrentDirectory = _vmaxBinDir;
            AppDomain.CurrentDomain.AssemblyResolve += Resolve;
            _asm = Assembly.LoadFrom(Path.Combine(_vmaxBinDir, "Vmax.exe"));
            _type = _asm.GetType("Vmax.Helper.DLSDevice", throwOnError: true)!;
            _dev = Activator.CreateInstance(_type)!;

            if (!InvokeBool("InitializeSerialPort", ResolvePort(_port)))
            {
                Console.WriteLine("[DLS] InitializeSerialPort failed");
                return false;
            }
            Invoke("SNID");
            var w = GetField("width");
            var h = GetField("height");
            if (w is int wi && h is int hi && wi > 0 && hi > 0)
            {
                _width = wi;
                _height = hi;
            }
            Console.WriteLine($"[DLS] SN={GetField("SN")} geom={_width}x{_height}");

            Invoke("InitializeBuffers", _width, _height);

            _running = true;
            _worker = new Thread(WorkerLoop) { IsBackground = true, Name = "DlsSend" };
            _worker.Start();
            return true;
        }
        catch (Exception ex)
        {
            Console.WriteLine("[DLS] Open failed: " + ex.Message);
            return false;
        }
    }

    private Assembly? Resolve(object? s, ResolveEventArgs e)
    {
        try
        {
            var n = new AssemblyName(e.Name).Name;
            foreach (var ext in new[] { ".dll", ".exe" })
            {
                var p = Path.Combine(_vmaxBinDir, n + ext);
                if (File.Exists(p)) return Assembly.LoadFrom(p);
            }
        }
        catch { }
        return null;
    }

    private object? Invoke(string name, params object[] args)
    {
        var flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
        MethodInfo? m = null;
        foreach (var cand in _type!.GetMethods(flags))
        {
            if (cand.Name != name) continue;
            if (cand.GetParameters().Length != args.Length) continue;
            m = cand; break;
        }
        if (m == null) { Console.WriteLine($"[DLS] no method {name}"); return null; }
        try
        {
            var r = m.Invoke(_dev, args);
            if (r is Task t)
            {
                if (!t.Wait(60000)) { Console.WriteLine($"[DLS] timeout {name}"); return null; }
                var tr = t.GetType();
                if (tr.IsGenericType)
                {
                    var res = tr.GetProperty("Result");
                    if (res != null) return res.GetValue(t);
                }
                return "done";
            }
            return r;
        }
        catch (Exception ex)
        {
            var e = ex is TargetInvocationException && ex.InnerException != null ? ex.InnerException : ex;
            Console.WriteLine($"[DLS] {name} -> {e.GetType().Name}: {e.Message}");
            return null;
        }
    }

    private bool InvokeBool(string name, params object[] args)
    {
        var r = Invoke(name, args);
        return r is bool b && b;
    }

    private object? GetField(string name)
    {
        var f = _type!.GetField(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
        return f == null ? null : f.GetValue(_dev);
    }

    public void PushFrame(byte[] jpeg)
    {
        // keep only latest
        while (_queue.Count > 0) _queue.TryDequeue(out _);
        _queue.Enqueue(jpeg);
        _signal.Set();
    }

    private void WorkerLoop()
    {
        while (_running)
        {
            if (_queue.TryDequeue(out var jpeg))
            {
                try
                {
                    var sw = System.Diagnostics.Stopwatch.StartNew();
                    bool sent = false;

                    // Fast path first: Project takes the bitmap directly (~20 ms vs ~300 ms).
                    if (_canProject)
                    {
                        using var bmp = SKBitmap.Decode(jpeg);
                        if (bmp != null) sent = Invoke("Project", bmp, 80) != null;
                        if (!sent)
                        {
                            _canProject = false;
                            Console.WriteLine("[DLS] live projection unavailable, using SaveLogoAsync");
                        }
                    }
                    if (!sent)
                    {
                        var ok = Invoke("SaveLogoAsync", (object)jpeg);
                        sent = ok is bool b && b;
                    }
                    if (sent && !_switched)
                    {
                        Invoke("SwitchLogoAsync", true);
                        _switched = true;
                    }

                    sw.Stop();
                    Interlocked.Increment(ref FramesSent);
                    double prev = Volatile.Read(ref _sendMs);
                    Volatile.Write(ref _sendMs, prev <= 0
                        ? sw.Elapsed.TotalMilliseconds
                        : prev * 0.8 + sw.Elapsed.TotalMilliseconds * 0.2);
                }
                catch (Exception ex) { Console.WriteLine("[DLS] send err: " + ex.Message); }
            }
            else _signal.WaitOne(1000);
        }
    }

    public void SetBrightness(int level)
    {
        // DLS has no brightness cmd in the reflected surface; best-effort no-op
    }

    public void Close()
    {
        // The panel keeps the last frame after exit: leave it black, not the last picture.
        if (_worker != null)
        {
            try
            {
                var black = Rendering.FrameRenderer.Black(_width, _height);
                long before = Interlocked.Read(ref FramesSent);
                PushFrame(black);
                var sw = System.Diagnostics.Stopwatch.StartNew();
                while (Interlocked.Read(ref FramesSent) == before && sw.ElapsedMilliseconds < 1500) Thread.Sleep(20);
            }
            catch { }
        }
        _running = false;
        _signal.Set();
        try { _worker?.Join(2000); } catch { }
        _worker = null;
        try { Invoke("CloseSerialPort"); } catch { }
    }

    public void Dispose() => Close();
}