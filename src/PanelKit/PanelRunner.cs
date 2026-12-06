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
    public PanelSettings Settings { get; }
    public SKBitmap? Background { get; private set; }
    public GifPlayer? GifPlayer { get; private set; }

    private readonly string[] _slides;
    private int _slideIdx = -1;
    private DateTime _nextSlide = DateTime.MinValue;
    public DateTime NextFrame = DateTime.MinValue;

    public BackendState(IPanelBackend backend, PanelSettings settings, Action<string> log)
    {
        Backend = backend;
        Settings = settings;
        _slides = Media.ListImages(settings.ImageFolder);
        if (settings.Image != null)
        {
            try { (Background, GifPlayer) = Media.Load(settings.Image, backend.Width, backend.Height); }
            catch (Exception ex) { log($"[{backend.Name}] media load failed: {ex.Message}"); }
        }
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
    }
}

/// <summary>Loads backgrounds once, scaled to the panel, for both the runner and the config preview.</summary>
public static class Media
{
    private static readonly string[] VideoExts = { ".mp4", ".avi", ".mkv", ".mov", ".webm" };
    private static readonly string[] ImageExts = { ".png", ".jpg", ".jpeg", ".bmp", ".gif", ".webp" };

    public static bool IsVideo(string path) => VideoExts.Contains(Path.GetExtension(path).ToLowerInvariant());
    public static bool IsGif(string path) => Path.GetExtension(path).Equals(".gif", StringComparison.OrdinalIgnoreCase);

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
        if (IsGif(path)) return (null, new GifPlayer(path, w, h));
        if (IsVideo(path))
        {
            var gif = ConvertVideo(path, w, h);
            return (null, gif != null ? new GifPlayer(gif, w, h) : null);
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

public static class PanelRunner
{
    /// <summary>Hardware sensors change slowly; polling them per frame only burns CPU.</summary>
    private static readonly TimeSpan SensorInterval = TimeSpan.FromSeconds(1);

    public static void Run(AppConfig cfg, CancellationToken ct, Action<string>? log = null)
    {
        log ??= _ => { };

        bool UsesSensors(PanelSettings s) => s.Enabled && (s.Mode == "sensors" || s.Mode == "combined" || s.Elements.Count > 0);
        bool UsesWeather(PanelSettings s) => s.Enabled && s.Elements.Any(e => e.Id == "weather");

        SensorReader? sensors = null;
        if (UsesSensors(cfg.Tx) || UsesSensors(cfg.Fx))
        {
            sensors = new SensorReader();
            sensors.Open();
            log("[runner] sensor reader opened");
        }

        var states = new List<BackendState>();
        if (cfg.Tx.Enabled)
        {
            var b = new DlsBackend(@"C:\Users\erosd\AppData\Local\Vmax\bin\Release", cfg.Tx.Port ?? "COM8");
            if (b.Open()) { b.SetBrightness(cfg.Tx.Brightness); states.Add(new BackendState(b, cfg.Tx, log)); log($"TX916 opened ({b.Width}x{b.Height}) @ {cfg.Tx.Fps} fps"); }
            else log("TX916 FAILED to open (Vmax running? COM8 blocked?)");
        }
        if (cfg.Fx.Enabled)
        {
            var b = new Fx360Backend();
            if (b.Open()) { b.SetBrightness(cfg.Fx.Brightness); states.Add(new BackendState(b, cfg.Fx, log)); log($"FX360 opened (240x240) @ {cfg.Fx.Fps} fps"); }
            else log("FX360 FAILED to open");
        }

        if (states.Count == 0)
        {
            log("[runner] no backends opened");
            sensors?.Dispose();
            return;
        }

        // Weather lives outside the per-tick snapshot so a fetch survives until the next one.
        var weatherHolder = new SensorSnapshot();
        bool needWeather = UsesWeather(cfg.Tx) || UsesWeather(cfg.Fx);
        DateTime nextWeather = DateTime.MinValue;

        SensorSnapshot snap = new();
        DateTime nextSensor = DateTime.MinValue;
        int frameNo = 0;

        while (!ct.IsCancellationRequested)
        {
            var now = DateTime.Now;
            if (sensors != null && now >= nextSensor)
            {
                snap = sensors.Read();
                nextSensor = now + SensorInterval;
            }
            snap.Time = now;

            if (needWeather && now >= nextWeather)
            {
                nextWeather = now.AddMinutes(10);
                _ = Task.Run(() => Measurements.FetchWeatherAsync(weatherHolder, cfg.Tx.WeatherCity ?? "Buenos Aires", cfg.Tx.WeatherApiKey));
            }
            snap.Weather = weatherHolder.Weather;

            string title = $"PANELKIT  frame {frameNo++}";
            foreach (var state in states)
            {
                if (now < state.NextFrame) continue;
                var settings = state.Settings;
                state.NextFrame = now.AddMilliseconds(1000.0 / Math.Max(1, Math.Min(30, settings.Fps)));
                try
                {
                    var b = state.Backend;
                    string? sensorText = (settings.Mode == "sensors" || settings.Mode == "combined")
                        ? snap.ToDisplayString(settings.ShowCpu, settings.ShowGpu, settings.ShowRam, settings.ShowClocks, settings.ShowFans, settings.ShowNames, settings.ShowDisk, settings.ShowNetwork)
                        : null;
                    int rot = settings.Rotation != 0 ? settings.Rotation : b.RotationDegrees;

                    // Vendor-style placed elements take precedence over the legacy text block
                    var overlay = Measurements.BuildOverlay(settings.Elements, snap, settings.Layout, b.Width, b.Height);
                    if (overlay.Count > 0) sensorText = null;

                    var jpeg = FrameRenderer.Render(b.Width, b.Height, title, rot, state.GetCurrentBackground(), sensorText,
                        settings.TitleX, settings.TitleY, settings.SensorX, settings.SensorY, settings.ClockX, settings.ClockY,
                        overlay.Count > 0 ? overlay : null, settings.Layout == "round", settings.Fit);
                    b.PushFrame(jpeg);
                }
                catch (Exception ex) { log($"err ({state.Backend.Name}): {ex.Message}"); }
            }

            // Sleep until the next panel is due (never busy-wait).
            var due = states.Min(s => s.NextFrame);
            int wait = (int)(due - DateTime.Now).TotalMilliseconds;
            if (wait > 0) ct.WaitHandle.WaitOne(wait);
        }

        foreach (var state in states) { try { state.Backend.Close(); } catch { } state.Backend.Dispose(); state.Dispose(); }
        sensors?.Dispose();
    }
}
