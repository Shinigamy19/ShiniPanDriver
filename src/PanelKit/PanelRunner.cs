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

public static class PanelRunner
{
    public static void Run(AppConfig cfg, CancellationToken ct, Action<string>? log = null)
    {
        log ??= Console.WriteLine;

        SensorReader? sensors = null;
        if (cfg.Tx.Mode == "sensors" || cfg.Tx.Mode == "combined" || cfg.Fx.Mode == "sensors" || cfg.Fx.Mode == "combined")
        {
            sensors = new SensorReader();
            sensors.Open();
            log("[runner] sensor reader opened");
        }

        var backends = new System.Collections.Generic.List<IPanelBackend>();
        if (cfg.Tx.Enabled)
        {
            var b = new DlsBackend(@"C:\Users\erosd\AppData\Local\Vmax\bin\Release", cfg.Tx.Port ?? "COM8");
            if (b.Open()) { b.SetBrightness(cfg.Tx.Brightness); backends.Add(b); }
            else log("[runner] TX backend failed to open");
        }
        if (cfg.Fx.Enabled)
        {
            var b = new Fx360Backend();
            if (b.Open()) { b.SetBrightness(cfg.Fx.Brightness); backends.Add(b); }
            else log("[runner] FX backend failed to open");
        }
        if (backends.Count == 0)
        {
            log("[runner] no backends opened");
            sensors?.Dispose();
            return;
        }

        int effectiveFps = Math.Max(cfg.Tx.Fps, cfg.Fx.Fps);
        int frameMs = Math.Max(50, 1000 / Math.Max(1, effectiveFps));

        SKBitmap? background = null;
        GifPlayer? gifPlayer = null;
        var imgPath = cfg.Tx.Image ?? cfg.Fx.Image;
        if (imgPath != null && File.Exists(imgPath))
        {
            var ext = Path.GetExtension(imgPath).ToLowerInvariant();
            if (ext == ".gif") { gifPlayer = new GifPlayer(imgPath); log($"[runner] loaded GIF ({gifPlayer.FrameCount} frames)"); }
            else if (ext == ".mp4" || ext == ".avi" || ext == ".mkv" || ext == ".mov" || ext == ".webm")
            {
                var gifPath = Path.Combine(Path.GetTempPath(), "panelkit_video.gif");
                var psi = new System.Diagnostics.ProcessStartInfo("ffmpeg", $"-y -i \"{imgPath}\" -vf \"fps=10,scale=240:240:flags=lanczos\" -loop 0 \"{gifPath}\"")
                { UseShellExecute = false, CreateNoWindow = true, RedirectStandardError = true };
                using (var proc = System.Diagnostics.Process.Start(psi)) { proc?.WaitForExit(60000); }
                if (File.Exists(gifPath)) { gifPlayer = new GifPlayer(gifPath); log($"[runner] loaded video as GIF ({gifPlayer.FrameCount} frames)"); }
            }
            else { background = SKBitmap.Decode(imgPath); }
        }

        string[]? slideshowFiles = null;
        if (cfg.Tx.ImageFolder != null && Directory.Exists(cfg.Tx.ImageFolder))
            slideshowFiles = Directory.GetFiles(cfg.Tx.ImageFolder, "*.png").Concat(Directory.GetFiles(cfg.Tx.ImageFolder, "*.jpg")).ToArray();

        int frameNo = 0;
        int slideshowIdx = 0;

        while (!ct.IsCancellationRequested)
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            SKBitmap? frameBg = background;
            if (gifPlayer != null) { frameBg?.Dispose(); frameBg = gifPlayer.GetCurrentFrame(); }
            else if (slideshowFiles != null && slideshowFiles.Length > 0 && cfg.Tx.SlideshowSeconds > 0)
            {
                int idx = (frameNo / (effectiveFps * cfg.Tx.SlideshowSeconds)) % slideshowFiles.Length;
                if (idx != slideshowIdx) { slideshowIdx = idx; frameBg?.Dispose(); frameBg = SKBitmap.Decode(slideshowFiles[idx]); }
            }

            string title = $"PANELKIT  frame {frameNo++}";
            SensorSnapshot? snap = sensors?.Read();

            foreach (var b in backends)
            {
                try
                {
                    var settings = b.Name.StartsWith("TX") ? cfg.Tx : cfg.Fx;
                    string? sensorText = (settings.Mode == "sensors" || settings.Mode == "combined")
                        ? snap?.ToDisplayString(settings.ShowCpu, settings.ShowGpu, settings.ShowRam, settings.ShowClocks, settings.ShowFans, settings.ShowNames)
                        : null;
                    int rot = settings.Rotation != 0 ? settings.Rotation : b.RotationDegrees;
                    SKBitmap? bg = frameBg;
                    if (settings.Mode == "image" && settings.Image != null && File.Exists(settings.Image))
                    {
                        var ext = Path.GetExtension(settings.Image).ToLowerInvariant();
                        if (ext != ".gif" && ext != ".mp4" && ext != ".avi" && ext != ".mkv" && ext != ".mov" && ext != ".webm")
                            bg = SKBitmap.Decode(settings.Image);
                    }
                    var jpeg = FrameRenderer.Render(b.Width, b.Height, title, rot, bg, sensorText,
                        settings.TitleX, settings.TitleY, settings.SensorX, settings.SensorY, settings.ClockX, settings.ClockY);
                    b.PushFrame(jpeg);
                }
                catch (Exception ex) { /* silent */ }
            }
            int wait = frameMs - (int)sw.ElapsedMilliseconds;
            if (wait > 0) Thread.Sleep(wait);
        }

        foreach (var b in backends) { try { b.Close(); } catch { } b.Dispose(); }
        sensors?.Dispose();
        background?.Dispose();
        gifPlayer?.Dispose();
    }
}