using System;
using System.IO;
using System.Linq;
using System.Threading;
using SkiaSharp;
using PanelKit.Backends;
using PanelKit.Config;
using PanelKit.Rendering;
using PanelKit.Sensors;

namespace PanelKit;

public class BackendState
{
    public IPanelBackend Backend { get; }
    public PanelSettings Settings { get; }
    public SKBitmap? Background { get; set; }
    public GifPlayer? GifPlayer { get; set; }

    public BackendState(IPanelBackend backend, PanelSettings settings)
    {
        Backend = backend;
        Settings = settings;
        LoadMedia();
    }

    public void LoadMedia()
    {
        Background?.Dispose();
        GifPlayer?.Dispose();
        Background = null;
        GifPlayer = null;

        var imgPath = Settings.Image;
        if (imgPath != null && File.Exists(imgPath))
        {
            var ext = Path.GetExtension(imgPath).ToLowerInvariant();
            if (ext == ".gif")
            {
                GifPlayer = new GifPlayer(imgPath);
            }
            else if (ext == ".mp4" || ext == ".avi" || ext == ".mkv" || ext == ".mov" || ext == ".webm")
            {
                var gifPath = Path.Combine(Path.GetTempPath(), "panelkit_video.gif");
                var psi = new System.Diagnostics.ProcessStartInfo("ffmpeg", $"-y -i \"{imgPath}\" -vf \"fps=10,scale=240:240:flags=lanczos\" -loop 0 \"{gifPath}\"")
                { UseShellExecute = false, CreateNoWindow = true, RedirectStandardError = true };
                using (var proc = System.Diagnostics.Process.Start(psi)) { proc?.WaitForExit(60000); }
                if (File.Exists(gifPath)) GifPlayer = new GifPlayer(gifPath);
            }
            else
            {
                Background = SKBitmap.Decode(imgPath);
            }
        }
    }

    public SKBitmap? GetCurrentBackground()
    {
        if (GifPlayer != null) return GifPlayer.GetCurrentFrame();
        return Background;
    }

    public void Dispose()
    {
        Background?.Dispose();
        GifPlayer?.Dispose();
    }
}

public static class PanelRunner
{
    public static void Run(AppConfig cfg, CancellationToken ct, Action<string>? log = null)
    {
        log ??= (msg) => { };

        SensorReader? sensors = null;
        bool needSensors = cfg.Tx.Mode == "sensors" || cfg.Tx.Mode == "combined" || cfg.Fx.Mode == "sensors" || cfg.Fx.Mode == "combined"
            || (cfg.Tx.Elements != null && cfg.Tx.Elements.Count > 0) || (cfg.Fx.Elements != null && cfg.Fx.Elements.Count > 0);
        if (needSensors)
        {
            sensors = new SensorReader();
            sensors.Open();
            log("[runner] sensor reader opened");
        }

        var states = new System.Collections.Generic.List<BackendState>();

        if (cfg.Tx.Enabled)
        {
            var b = new DlsBackend(@"C:\Users\erosd\AppData\Local\Vmax\bin\Release", cfg.Tx.Port ?? "COM8");
            if (b.Open()) { b.SetBrightness(cfg.Tx.Brightness); states.Add(new BackendState(b, cfg.Tx)); log($"TX916 opened ({b.Width}x{b.Height})"); }
            else log("TX916 FAILED to open (Vmax running? COM8 blocked?)");
        }
        if (cfg.Fx.Enabled)
        {
            var b = new Fx360Backend();
            if (b.Open()) { b.SetBrightness(cfg.Fx.Brightness); states.Add(new BackendState(b, cfg.Fx)); log("FX360 opened (240x240)"); }
            else log("FX360 FAILED to open");
        }

        if (states.Count == 0)
        {
            log("[runner] no backends opened");
            sensors?.Dispose();
            return;
        }

        int effectiveFps = Math.Max(cfg.Tx.Fps, cfg.Fx.Fps);
        int frameMs = Math.Max(50, 1000 / Math.Max(1, effectiveFps));

        string[]? slideshowFiles = null;
        if (cfg.Tx.ImageFolder != null && Directory.Exists(cfg.Tx.ImageFolder))
            slideshowFiles = Directory.GetFiles(cfg.Tx.ImageFolder, "*.png").Concat(Directory.GetFiles(cfg.Tx.ImageFolder, "*.jpg")).ToArray();

        // Weather: fetch once at startup, then every 10 min
        DateTime lastWeatherFetch = DateTime.MinValue;
        async void FetchWeather(SensorSnapshot? snap)
        {
            if (snap == null) return;
            var city = cfg.Tx.WeatherCity ?? "Buenos Aires";
            var key = cfg.Tx.WeatherApiKey;
            await Measurements.FetchWeatherAsync(snap, city, key);
        }

        int frameNo = 0;
        int slideshowIdx = 0;

        // Initial weather fetch (fire-and-forget)
        SensorSnapshot? initialSnap = sensors?.Read();
        if (initialSnap != null)
        {
            _ = Task.Run(() => FetchWeather(initialSnap));
            lastWeatherFetch = DateTime.Now;
        }

        while (!ct.IsCancellationRequested)
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            string title = $"PANELKIT  frame {frameNo++}";
            SensorSnapshot? snap = sensors?.Read();

            // Weather refresh every 10 minutes
            if (snap != null && DateTime.Now - lastWeatherFetch > TimeSpan.FromMinutes(10))
            {
                _ = Task.Run(() => FetchWeather(snap));
                lastWeatherFetch = DateTime.Now;
            }

            foreach (var state in states)
            {
                try
                {
                    var settings = state.Settings;
                    var b = state.Backend;

                    // slideshow per backend
                    SKBitmap? frameBg = state.GetCurrentBackground();
                    if (slideshowFiles != null && slideshowFiles.Length > 0 && settings.SlideshowSeconds > 0)
                    {
                        int idx = (frameNo / (effectiveFps * settings.SlideshowSeconds)) % slideshowFiles.Length;
                        if (idx != slideshowIdx) { slideshowIdx = idx; frameBg?.Dispose(); frameBg = SKBitmap.Decode(slideshowFiles[idx]); state.Background = frameBg; }
                    }

                    string? sensorText = (settings.Mode == "sensors" || settings.Mode == "combined") ? snap?.ToDisplayString(settings.ShowCpu, settings.ShowGpu, settings.ShowRam, settings.ShowClocks, settings.ShowFans, settings.ShowNames, settings.ShowDisk, settings.ShowNetwork) : null;
                    int rot = settings.Rotation != 0 ? settings.Rotation : b.RotationDegrees;

                    // Vendor-style placed elements take precedence over the legacy text block
                    bool round = settings.Layout == "round";
                    var overlay = Measurements.BuildOverlay(settings.Elements, snap ?? new SensorSnapshot(),
                        settings.Layout, b.Width, b.Height);
                    if (overlay.Count > 0) sensorText = null;

                    SKBitmap? bg = frameBg;
                    if (settings.Mode == "image" && settings.Image != null && File.Exists(settings.Image))
                    {
                        var ext = Path.GetExtension(settings.Image).ToLowerInvariant();
                        if (ext != ".gif" && ext != ".mp4" && ext != ".avi" && ext != ".mkv" && ext != ".mov" && ext != ".webm")
                            bg = SKBitmap.Decode(settings.Image);
                    }

                    var jpeg = FrameRenderer.Render(b.Width, b.Height, title, rot, bg, sensorText,
                        settings.TitleX, settings.TitleY, settings.SensorX, settings.SensorY, settings.ClockX, settings.ClockY,
                        overlay.Count > 0 ? overlay : null, round);
                    b.PushFrame(jpeg);
                }
                catch (Exception ex) { /* silent */ }
            }
            int wait = frameMs - (int)sw.ElapsedMilliseconds;
            if (wait > 0) Thread.Sleep(wait);
        }

        foreach (var state in states) { try { state.Backend.Close(); } catch { } state.Backend.Dispose(); state.Dispose(); }
        sensors?.Dispose();
    }
}