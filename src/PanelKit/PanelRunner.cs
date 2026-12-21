using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using SkiaSharp;
using PanelKit.Backends;
using PanelKit.Config;
using PanelKit.Rendering;
using PanelKit.Sensors;

namespace PanelKit;

public class BackendState : IDisposable
{
    public IPanelBackend Backend { get; }
    public PanelSettings Settings { get; private set; }
    /// <summary>The settings the run started with; restored when the editor closes without saving.</summary>
    public PanelSettings Original { get; private set; }
    public bool IsTx { get; }
    public SKBitmap? Background { get; private set; }
    public GifPlayer? GifPlayer { get; private set; }

    private string[] _slides;
    private int _slideIdx = -1;
    private DateTime _nextSlide = DateTime.MinValue;
    public DateTime NextFrame = DateTime.MinValue;
    // Last pushed frame: unchanged content is re-sent as-is instead of re-rendered.
    public string? LastKey;
    public byte[]? LastJpeg;
    public DateTime LastPush = DateTime.MinValue;
    // The device is slower than the configured fps and we already said so in the log.
    public bool CapLogged;
    // Display sleep: the panel is kept dark and alive instead of being closed.
    public bool Blanked;
    public byte[]? BlackJpeg;

    // Decoded image elements, keyed by file path: stills, or animated players.
    private readonly Dictionary<string, SKBitmap> _elementImages = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, GifPlayer> _elementGifs = new(StringComparer.OrdinalIgnoreCase);
    private SKTypeface? _typeface;

    /// <summary>Configured text font, or null for the built-in one.</summary>
    public SKTypeface? Typeface => _typeface;

    private void LoadTypeface()
    {
        _typeface?.Dispose();
        _typeface = null;
        var path = Settings.FontPath;
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path)) return;
        try { _typeface = SKTypeface.FromFile(path); } catch { }
    }

    /// <summary>Image elements ready to draw: decoded once per file, animated ones at their current frame.</summary>
    public List<(SKBitmap bmp, int x, int y, int w, int h)> BuildImageOverlay()
    {
        var list = new List<(SKBitmap bmp, int x, int y, int w, int h)>();
        foreach (var e in Settings.Elements)
        {
            if (string.IsNullOrEmpty(e.ImagePath)) continue;
            SKBitmap? bmp;
            if (_elementGifs.TryGetValue(e.ImagePath, out var player)) bmp = player.GetCurrentFrame();
            else if (_elementImages.TryGetValue(e.ImagePath, out var still)) bmp = still;
            else
            {
                bmp = null;
                if (Media.IsGif(e.ImagePath) || Media.IsWebp(e.ImagePath))
                {
                    var (stillFrame, gif) = Media.Load(e.ImagePath, Backend.Width, Backend.Height);
                    if (gif != null) { _elementGifs[e.ImagePath] = gif; bmp = gif.GetCurrentFrame(); }
                    else if (stillFrame != null) { _elementImages[e.ImagePath] = stillFrame; bmp = stillFrame; }
                }
                else
                {
                    bmp = Media.LoadStill(e.ImagePath, Backend.Width, Backend.Height);
                    if (bmp != null) _elementImages[e.ImagePath] = bmp;
                }
            }
            if (bmp == null) continue;
            list.Add((bmp, e.X, e.Y, e.W, e.H));
        }
        return list;
    }

    public BackendState(IPanelBackend backend, PanelSettings settings, bool isTx, Action<string> log)
    {
        Backend = backend;
        Settings = Original = settings;
        IsTx = isTx;
        _slides = Media.ListImages(settings.ImageFolder);
        LoadMedia(log);
        LoadTypeface();
    }

    private void LoadMedia(Action<string> log)
    {
        Background?.Dispose(); Background = null;
        GifPlayer?.Dispose(); GifPlayer = null;
        if (Settings.Image == null) return;
        try { (Background, GifPlayer) = Media.Load(Settings.Image, Backend.Width, Backend.Height); }
        catch (Exception ex) { log($"[{Backend.Name}] media load failed: {ex.Message}"); }
    }

    /// <summary>Adopts a saved config: it becomes both the shown and the restored settings.</summary>
    public void Adopt(PanelSettings s, Action<string> log)
    {
        Apply(s, log);
        Original = s;
    }

    /// <summary>Swaps in edited settings; media is reloaded only when its path changed.</summary>
    public void Apply(PanelSettings s, Action<string> log)
    {
        var prev = Settings;
        Settings = s;
        if (s.ImageFolder != prev.ImageFolder) { _slides = Media.ListImages(s.ImageFolder); _slideIdx = -1; _nextSlide = DateTime.MinValue; }
        if (s.Image != prev.Image) { LoadMedia(log); _nextSlide = DateTime.MinValue; }
        if (s.FontPath != prev.FontPath) LoadTypeface();
        if (s.Brightness != prev.Brightness) try { Backend.SetBrightness(s.Brightness); } catch { }
        // Image elements may have changed path: decode them again.
        foreach (var bmp in _elementImages.Values) bmp.Dispose();
        _elementImages.Clear();
        foreach (var gif in _elementGifs.Values) gif.Dispose();
        _elementGifs.Clear();
        LastKey = null;
        NextFrame = DateTime.MinValue;
        CapLogged = false;
    }

    public SKBitmap? GetCurrentBackground()
    {
        if (GifPlayer != null) return GifPlayer.GetCurrentFrame();
        if (_slides.Length > 0 && Settings.SlideshowSeconds > 0 && DateTime.Now >= _nextSlide)
        {
            _slideIdx = (_slideIdx + 1) % _slides.Length;
            _nextSlide = DateTime.Now.AddSeconds(Settings.SlideshowSeconds);
            var next = Media.LoadStill(_slides[_slideIdx], Backend.Width, Backend.Height);
            if (next != null) { Background?.Dispose(); Background = next; }
        }
        return Background;
    }

    public void Dispose()
    {
        Background?.Dispose();
        GifPlayer?.Dispose();
        _typeface?.Dispose();
        _typeface = null;
        foreach (var bmp in _elementImages.Values) bmp.Dispose();
        _elementImages.Clear();
        foreach (var gif in _elementGifs.Values) gif.Dispose();
        _elementGifs.Clear();
    }
}

/// <summary>Loads backgrounds once, scaled to the panel, for both the runner and the config preview.</summary>
public static class Media
{
    private static readonly string[] VideoExts = { ".mp4", ".avi", ".mkv", ".mov", ".webm" };
    private static readonly string[] ImageExts = { ".png", ".jpg", ".jpeg", ".bmp", ".gif", ".webp" };

    public static bool IsVideo(string path) => VideoExts.Contains(Path.GetExtension(path).ToLowerInvariant());

    /// <summary>
    /// True only for real GIF content: files renamed to .gif (WebP and friends) would
    /// otherwise reach GDI+, which cannot decode them and throws OutOfMemory.
    /// </summary>
    public static bool IsGif(string path) =>
        Path.GetExtension(path).Equals(".gif", StringComparison.OrdinalIgnoreCase) && HasMagic(path, "GIF8");

    /// <summary>WebP content (RIFF....WEBP), whatever the extension claims.</summary>
    public static bool IsWebp(string path) => HasMagic(path, "RIFF") && HasMagic(path, "WEBP", 8);

    private static bool HasMagic(string path, string magic, int offset = 0)
    {
        try
        {
            using var fs = File.OpenRead(path);
            for (int i = 0; i < offset; i++) if (fs.ReadByte() < 0) return false;
            foreach (var ch in magic)
                if (fs.ReadByte() != ch) return false;
            return true;
        }
        catch { return false; }
    }

    public static string[] ListImages(string? folder)
    {
        if (folder == null || !Directory.Exists(folder)) return Array.Empty<string>();
        return Directory.EnumerateFiles(folder)
            .Where(f => ImageExts.Contains(Path.GetExtension(f).ToLowerInvariant()) && !IsGif(f))
            .OrderBy(f => f, StringComparer.OrdinalIgnoreCase).ToArray();
    }

    public static (SKBitmap? still, GifPlayer? gif) Load(string path, int w, int h)
    {
        if (!File.Exists(path)) return (null, null);
        if (IsGif(path) || IsWebp(path))
        {
            try { return (null, new GifPlayer(path, w, h)); }
            catch { /* broken animation: fall back to its first frame */ }
        }
        // WebP (often renamed to .gif) and videos become an animated GIF through ffmpeg.
        if (IsVideo(path) || IsWebp(path))
        {
            var gif = ConvertVideo(path, w, h);
            if (gif != null)
            {
                try { return (null, new GifPlayer(gif, w, h)); } catch { }
            }
        }
        return (LoadStill(path, w, h), null);
    }

    /// <summary>Decodes a still image downscaled to the panel; null if unreadable.</summary>
    public static SKBitmap? LoadStill(string path, int w, int h)
    {
        var full = SKBitmap.Decode(path);
        if (full == null) return null;
        var small = FrameRenderer.Downscale(full, w, h);
        if (!ReferenceEquals(small, full)) full.Dispose();
        return small;
    }

    /// <summary>Converts a video to a panel-sized GIF once; reused while the source is unchanged.</summary>
    public static string? ConvertVideo(string path, int w, int h)
    {
        var src = new FileInfo(path);
        var key = $"{src.FullName}|{src.Length}|{src.LastWriteTimeUtc.Ticks}|{w}x{h}".GetHashCode().ToString("x8");
        var gifPath = Path.Combine(Path.GetTempPath(), $"panelkit_{key}.gif");
        if (File.Exists(gifPath)) return gifPath;
        int side = Math.Max(w, h);
        RunFfmpeg($"-y -i \"{path}\" -vf \"fps=10,scale={side}:{side}:force_original_aspect_ratio=decrease:flags=lanczos,split[a][b];[a]palettegen[p];[b][p]paletteuse\" -loop 0 \"{gifPath}\"", 120000);
        return File.Exists(gifPath) ? gifPath : null;
    }

    /// <summary>First frame of a video as a still (for the preview); null when ffmpeg is missing.</summary>
    public static SKBitmap? VideoThumbnail(string path, int w, int h)
    {
        var src = new FileInfo(path);
        var key = $"{src.FullName}|{src.Length}|{src.LastWriteTimeUtc.Ticks}".GetHashCode().ToString("x8");
        var png = Path.Combine(Path.GetTempPath(), $"panelkit_{key}_thumb.png");
        if (!File.Exists(png)) RunFfmpeg($"-y -i \"{path}\" -frames:v 1 \"{png}\"", 15000);
        return File.Exists(png) ? LoadStill(png, w, h) : null;
    }

    private static void RunFfmpeg(string args, int timeoutMs)
    {
        try
        {
            var psi = new ProcessStartInfo("ffmpeg", args) { UseShellExecute = false, CreateNoWindow = true };
            using var proc = Process.Start(psi);
            if (proc != null && !proc.WaitForExit(timeoutMs)) proc.Kill();
        }
        catch { /* ffmpeg not installed: video simply shows no background */ }
    }
}

/// <summary>
/// Raises the Windows timer resolution to 1 ms while the panel loop runs, so sleep
/// and wait timeouts are accurate; at the default ~15.6 ms every 33 ms frame wait
/// jitters and shows as hiccups on the panels.
/// </summary>
public sealed class TimerResolution : IDisposable
{
    [System.Runtime.InteropServices.DllImport("winmm.dll")] private static extern uint timeBeginPeriod(uint period);
    [System.Runtime.InteropServices.DllImport("winmm.dll")] private static extern uint timeEndPeriod(uint period);

    public TimerResolution() => timeBeginPeriod(1);
    public void Dispose() => timeEndPeriod(1);
}

public static class PanelRunner
{
    /// <summary>Hardware sensors change slowly; polling them per frame only burns CPU.</summary>
    private static readonly TimeSpan SensorInterval = TimeSpan.FromSeconds(1);

    /// <summary>Panels drop to standby without traffic; an unchanged frame is re-sent this often.</summary>
    private static readonly TimeSpan KeepAlive = TimeSpan.FromSeconds(1);

    // Editor's unsaved settings, shown live on the panels; null = use the loaded config.
    // The editor publishes a private copy, so the render thread never sees a half-edited object.
    private static PanelSettings? _liveTx, _liveFx;
    private static readonly AutoResetEvent LiveChanged = new(false);

    // Latest snapshot read by the running loop, so the editor previews real values.
    // Null while the loop never ran; SnapshotVersion lets the editor repaint only on change.
    private static SensorSnapshot? _latestSnap;
    private static int _snapVersion;
    public static SensorSnapshot? LatestSnapshot => Volatile.Read(ref _latestSnap);
    public static int SnapshotVersion => Volatile.Read(ref _snapVersion);

    // Saved config waiting for the running loop to adopt it (set from the UI thread).
    private static AppConfig? _savedConfig;

    /// <summary>
    /// Hands a just-saved config to the running loop: it applies in place on the
    /// render thread instead of stopping and reopening both devices.
    /// </summary>
    public static void AdoptSaved(AppConfig cfg) => Volatile.Write(ref _savedConfig, cfg);

    public static void SetLive(PanelSettings? tx, PanelSettings? fx)
    {
        Volatile.Write(ref _liveTx, tx);
        Volatile.Write(ref _liveFx, fx);
        LiveChanged.Set();
    }

    // Display sleep: blank the panels but keep their sessions open, so the firmware
    // does not fall back to its splash animation.
    private static volatile bool _displayOff;

    public static void SetDisplayOff(bool off)
    {
        _displayOff = off;
        LiveChanged.Set();
    }

    /// <summary>Which LHM hardware groups the configured panels actually read.</summary>
    public static SensorNeeds Needs(params PanelSettings[] panels)
    {
        var n = new SensorNeeds();
        foreach (var s in panels)
        {
            if (!s.Enabled) continue;
            if (s.Mode == "sensors" || s.Mode == "combined")
            {
                n.Cpu |= s.ShowCpu; n.Gpu |= s.ShowGpu; n.Memory |= s.ShowRam;
                n.Motherboard |= s.ShowFans && s.ShowCpu; n.Network |= s.ShowNetwork;
            }
            foreach (var e in s.Elements)
            {
                if (e.Id == "spectrum") n.Audio = true;
                if (e.Id == "cpuFan") n.Motherboard = true;
                else if (e.Id.StartsWith("cpu")) n.Cpu = true;
                else if (e.Id.StartsWith("gpu")) n.Gpu = true;
                else if (e.Id == "ramUsage") n.Memory = true;
                else if (e.Id == "netSpeed") n.Network = true;
            }
        }
        return n;
    }

    public static void Run(AppConfig cfg, CancellationToken ct, Action<string>? log = null)
    {
        log ??= _ => { };

        bool UsesSensors(PanelSettings s) => s.Enabled && (s.Mode == "sensors" || s.Mode == "combined" || s.Elements.Any(e => e.Id != "time" && e.Id != "date" && e.Id != "weather"));
        bool UsesWeather(PanelSettings s) => s.Enabled && s.Elements.Any(e => e.Id == "weather");

        SensorReader? sensors = null;
        if (UsesSensors(cfg.Tx) || UsesSensors(cfg.Fx))
        {
            var needs = Needs(cfg.Tx, cfg.Fx);
            sensors = new SensorReader(needs);
            sensors.Open();
            log($"[runner] sensors: {needs}");
        }

        var states = new List<BackendState>();

        // Panels can be unplugged or replugged at any time: opening is retried below.
        BackendState? OpenTx(bool warn)
        {
            var b = new DlsBackend(@"C:\Users\erosd\AppData\Local\Vmax\bin\Release", cfg.Tx.Port);
            if (b.Open())
            {
                b.SetBrightness(cfg.Tx.Brightness);
                log($"TX916 opened ({b.Width}x{b.Height}) @ {cfg.Tx.Fps} fps");
                return new BackendState(b, cfg.Tx, true, log);
            }
            if (warn) log("TX916 FAILED to open (Vmax running? COM8 blocked?)");
            return null;
        }
        BackendState? OpenFx(bool warn)
        {
            var b = new Fx360Backend();
            if (b.Open())
            {
                b.SetBrightness(cfg.Fx.Brightness);
                log($"FX360 opened (240x240) @ {cfg.Fx.Fps} fps");
                return new BackendState(b, cfg.Fx, false, log);
            }
            if (warn) log("FX360 FAILED to open");
            return null;
        }

        if (cfg.Tx.Enabled) { var s = OpenTx(true); if (s != null) states.Add(s); }
        if (cfg.Fx.Enabled) { var s = OpenFx(true); if (s != null) states.Add(s); }
        if (states.Count == 0) log("[runner] no backends opened; retrying every 5 s");

        // Weather lives outside the per-tick snapshot so a fetch survives until the next one.
        var weatherHolder = new SensorSnapshot();
        bool needWeather = UsesWeather(cfg.Tx) || UsesWeather(cfg.Fx);
        DateTime nextWeather = DateTime.MinValue;

        SensorSnapshot snap = new();
        DateTime nextSensor = DateTime.MinValue;
        var key = new System.Text.StringBuilder(256);
        DateTime nextRetry = DateTime.MinValue;
        // LHM reads can take hundreds of ms: run them off the loop and only take the result.
        int sensorBusy = 0;
        SensorSnapshot? pendingSnap = null;
        bool txClosedForDisplay = false;

        // 1 ms timer resolution: at the default ~15.6 ms every 33 ms wait is jittered,
        // which shows as hiccups on both panels.
        using var preciseTimers = new TimerResolution();

        while (!ct.IsCancellationRequested)
        {
            var now = DateTime.Now;

            // Hot-plug: a panel connected later is picked up without restarting the app.
            // While the display is off nothing is reopened (the TX is deliberately closed).
            if (!_displayOff && now >= nextRetry)
            {
                nextRetry = now.AddSeconds(5);
                if (cfg.Tx.Enabled && !states.Any(s => s.IsTx)) { var s = OpenTx(false); if (s != null) states.Add(s); }
                if (cfg.Fx.Enabled && !states.Any(s => !s.IsTx)) { var s = OpenFx(false); if (s != null) states.Add(s); }
            }

            // A dead device (suspend, replug) is dropped so the retry reopens it.
            foreach (var state in states.ToList())
            {
                if (state.Backend is not IDetectsFaults { Faulted: true }) continue;
                try { state.Backend.Close(); } catch { }
                try { state.Backend.Dispose(); } catch { }
                states.Remove(state);
                state.Dispose();
                nextRetry = DateTime.MinValue;
            }

            // A config saved in the editor is adopted in place, without reopening devices.
            var saved = Interlocked.Exchange(ref _savedConfig, null);
            if (saved != null)
            {
                foreach (var state in states)
                {
                    var s = state.IsTx ? saved.Tx : saved.Fx;
                    if (s.Enabled) state.Adopt(s, log);
                }
            }

            bool freshSensors = false;
            if (sensors != null && now >= nextSensor && Interlocked.CompareExchange(ref sensorBusy, 1, 0) == 0)
            {
                nextSensor = now + SensorInterval;
                var reader = sensors;
                Task.Run(() =>
                {
                    try
                    {
                        var read = reader.Read();
                        read.Time = DateTime.Now;
                        Volatile.Write(ref pendingSnap, read);
                    }
                    catch { }
                    finally { Interlocked.Exchange(ref sensorBusy, 0); }
                });
            }
            var ready = Volatile.Read(ref pendingSnap);
            if (ready != null && Interlocked.Exchange(ref pendingSnap, null) is { } taken)
            {
                snap = taken; // this snapshot is now owned by the loop thread
                freshSensors = true;
            }
            snap.Time = now;

            if (needWeather && now >= nextWeather)
            {
                nextWeather = now.AddMinutes(10);
                _ = Task.Run(() => Measurements.FetchWeatherAsync(weatherHolder, cfg.Tx.WeatherCity ?? "Buenos Aires", cfg.Tx.WeatherApiKey));
            }
            var weather = weatherHolder.Weather;
            bool freshWeather = !ReferenceEquals(snap.Weather, weather);
            snap.Weather = weather;
            if (freshSensors || freshWeather)
            {
                // Publish only once the snapshot is complete; readers take the reference.
                Volatile.Write(ref _latestSnap, snap);
                Interlocked.Increment(ref _snapVersion);
            }

            // Display off: the TX916 is closed like before (the panel drops to standby);
            // the FX360 keeps its session open and dark, because the firmware lights its
            // splash as soon as the HID session closes.
            if (_displayOff)
            {
                foreach (var state in states.ToList())
                {
                    if (!state.IsTx) continue;
                    try { state.Backend.Close(); } catch { }
                    try { state.Backend.Dispose(); } catch { }
                    states.Remove(state);
                    state.Dispose();
                    txClosedForDisplay = true;
                }
                foreach (var state in states)
                {
                    if (!state.Blanked)
                    {
                        state.Blanked = true;
                        try { state.Backend.SetBrightness(0); } catch { }
                        state.BlackJpeg ??= FrameRenderer.Black(state.Backend.Width, state.Backend.Height);
                        state.Backend.PushFrame(state.BlackJpeg);
                        state.NextFrame = now.AddSeconds(1);
                    }
                    else if (now >= state.NextFrame)
                    {
                        state.NextFrame = now.AddSeconds(1);
                        state.Backend.PushFrame(state.BlackJpeg!); // the FX360 reverts to standby on a stalled stream
                    }
                }
                WaitHandle.WaitAny(new[] { ct.WaitHandle, LiveChanged }, 200);
                continue;
            }
            if (txClosedForDisplay)
            {
                txClosedForDisplay = false;
                nextRetry = DateTime.MinValue; // reopen the case panel right away
            }
            foreach (var state in states.ToList())
            {
                if (!state.Blanked) continue;
                // A session that slept through a suspend may be dead: reopen it
                // (Open re-initializes the panel with DIS + brightness).
                try { state.Backend.Close(); } catch { }
                try { state.Backend.Dispose(); } catch { }
                states.Remove(state);
                state.Dispose();
                nextRetry = DateTime.MinValue;
            }

            // Render every due frame first, then hand them to the backends in one
            // burst: both panels start transmitting together instead of one
            // waiting for the other's render. PushFrame only enqueues.
            var pending = new List<(IPanelBackend backend, byte[] jpeg)>();
            foreach (var state in states)
            {
                var want = (state.IsTx ? Volatile.Read(ref _liveTx) : Volatile.Read(ref _liveFx)) ?? state.Original;
                if (!ReferenceEquals(want, state.Settings)) state.Apply(want, log);
                if (now < state.NextFrame) continue;
                var settings = state.Settings;
                var b = state.Backend;
                int fps = Math.Max(1, Math.Min(30, settings.Fps));
                // Some devices (TX916 over DLS) are far slower than the setting: render at their pace.
                if (b is IRateLimited rl && rl.SustainedFps > 0) fps = Math.Min(fps, rl.SustainedFps);
                if (fps < settings.Fps && !state.CapLogged)
                {
                    state.CapLogged = true;
                    log($"{b.Name}: ~{fps} fps reales (configurado {settings.Fps})");
                }
                state.NextFrame = now.AddMilliseconds(1000.0 / fps);
                try
                {
                    string? sensorText = (settings.Mode == "sensors" || settings.Mode == "combined")
                        ? snap.ToDisplayString(settings.ShowCpu, settings.ShowGpu, settings.ShowRam, settings.ShowClocks, settings.ShowFans, settings.ShowNames, settings.ShowDisk, settings.ShowNetwork)
                        : null;
                    int rot = settings.Rotation != 0 ? settings.Rotation : b.RotationDegrees;

                    // Vendor-style placed elements take precedence over the legacy text block
                    var overlay = Measurements.BuildOverlay(settings.Elements, snap, settings.Layout, b.Width, b.Height);
                    if (overlay.Count > 0) sensorText = null;

                    bool round = settings.Layout == "round";
                    var bg = state.GetCurrentBackground();
                    var images = state.BuildImageOverlay();

                    // Everything that can change the picture; the clock chrome only exists outside round mode.
                    key.Clear().Append(bg == null ? 0 : System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(bg))
                        .Append('|').Append(sensorText).Append('|').Append(round || !settings.ShowClock ? "" : now.ToString("HH:mm:ss")).Append(settings.ShowTitle);
                    SKRect? bgRect = null;
                    if (settings.HasCustomBackgroundRect)
                    {
                        var (bx, by, bw, bh) = settings.BackgroundRect(b.Width, b.Height);
                        bgRect = new SKRect(bx, by, bx + bw, by + bh);
                        key.Append("|bg:").Append(bx).Append(',').Append(by).Append(',').Append(bw).Append(',').Append(bh);
                    }
                    if (round) key.Append("|ring:").Append(settings.RoundRadius).Append(settings.RoundRing).Append(settings.RingColor);
                    foreach (var o in overlay) key.Append('|').Append(o.text).Append(o.norm.ToString("F2"));
                    // The bitmap identity changes with every animation frame, so animated elements repaint.
                    foreach (var im in images) key.Append("|im:").Append(System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(im.bmp))
                        .Append(',').Append(im.x).Append(',').Append(im.y).Append(',').Append(im.w).Append(',').Append(im.h);
                    var k = key.ToString();

                    if (k == state.LastKey && state.LastJpeg != null)
                    {
                        if (now - state.LastPush < KeepAlive) continue;
                        pending.Add((b, state.LastJpeg));
                    }
                    else
                    {
                        var jpeg = FrameRenderer.Render(b.Width, b.Height, settings.ShowTitle ? "ShiniPanDriver" : "", rot, bg, sensorText,
                            settings.TitleX, settings.TitleY, settings.SensorX, settings.SensorY, settings.ClockX, settings.ClockY,
                            overlay.Count > 0 ? overlay : null, round, settings.Fit, settings.ShowClock,
                            images.Count > 0 ? images : null, bgRect, settings.RoundRadius, settings.RoundRing, settings.RingColor,
                            settings.ResolveJpegQuality(b.PreferredJpegQuality), state.Typeface, snap.Spectrum);
                        pending.Add((b, jpeg));
                        state.LastKey = k;
                        state.LastJpeg = jpeg;
                    }
                    state.LastPush = now;
                }
                catch (Exception ex) { log($"err ({state.Backend.Name}): {ex.Message}"); }
            }
            foreach (var (backend, jpeg) in pending) backend.PushFrame(jpeg);

            if (states.Count == 0)
            {
                // Nothing connected yet: wait for the next retry without busy-looping.
                WaitHandle.WaitAny(new[] { ct.WaitHandle }, 500);
                continue;
            }

            // Sleep until the next panel is due (never busy-wait).
            var due = states.Min(s => s.NextFrame);
            int wait = (int)(due - DateTime.Now).TotalMilliseconds;
            if (wait > 0) WaitHandle.WaitAny(new[] { ct.WaitHandle, LiveChanged }, wait);
        }

        foreach (var state in states) { try { state.Backend.Close(); } catch { } state.Backend.Dispose(); state.Dispose(); }
        sensors?.Dispose();
    }
}

