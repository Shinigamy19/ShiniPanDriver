using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using SkiaSharp;
using PanelKit.Backends;
using PanelKit.Config;
using PanelKit.Rendering;
using PanelKit.Sensors;

namespace PanelKit;

internal static class Program
{
    public static void Main(string[] args)
    {
        string txPort = "COM8";
        bool useTx = true;
        bool useFx = true;
        int fps = 2;
        int brightness = 80;
        int durationSec = 0;
        string? imagePath = null;
        string? configPath = null;

        for (int i = 0; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--tx-port": txPort = args[++i]; break;
                case "--no-tx": useTx = false; break;
                case "--no-fx": useFx = false; break;
                case "--fps": fps = int.Parse(args[++i]); break;
                case "--brightness": brightness = int.Parse(args[++i]); break;
                case "--duration": durationSec = int.Parse(args[++i]); break;
                case "--image": imagePath = args[++i]; break;
                case "--config": configPath = args[++i]; break;
                case "--install-service":
                    {
                        var exePath = System.Diagnostics.Process.GetCurrentProcess().MainModule?.FileName ?? "PanelKit.exe";
                        RunSc("create", "PanelKit", $"binPath= \"{exePath}\" --service", "start=", "auto", "DisplayName=", "PanelKit LCD Controller");
                        return;
                    }
                case "--uninstall-service":
                    RunSc("delete", "PanelKit");
                    return;
                case "--service":
                    RunAsService(txPort, useTx, useFx, fps, brightness, durationSec, imagePath, configPath);
                    return;
                case "--help":
                    Console.WriteLine("panelkit [--tx-port COM8] [--no-tx] [--no-fx] [--fps 2] [--brightness 80] [--duration 0] [--image path] [--config path] [--service]");
                    Console.WriteLine("  --duration 0 (default) runs until Ctrl+C (daemon-style).");
                    Console.WriteLine("  --install-service / --uninstall-service (admin) register as Windows service.");
                    return;
            }
        }

        // Load config (CLI overrides config file)
        var cfg = configPath != null ? AppConfig.Load(configPath) : AppConfig.Load(AppConfig.DefaultPath);
        if (txPort != "COM8") cfg.Tx.Port = txPort;
        if (useTx == false) cfg.Tx.Enabled = false;
        if (useFx == false) cfg.Fx.Enabled = false;
        if (fps != 2) { cfg.Tx.Fps = fps; cfg.Fx.Fps = fps; }
        if (brightness != 80) { cfg.Tx.Brightness = brightness; cfg.Fx.Brightness = brightness; }
        if (durationSec != 0) cfg.Duration = durationSec;
        if (imagePath != null) { cfg.Tx.Image = imagePath; cfg.Fx.Image = imagePath; }

        // Sensor reader if any panel needs sensors
        SensorReader? sensors = null;
        if (cfg.Tx.Mode == "sensors" || cfg.Tx.Mode == "combined" || cfg.Fx.Mode == "sensors" || cfg.Fx.Mode == "combined")
        {
            sensors = new SensorReader();
            sensors.Open();
            Console.WriteLine("[main] sensor reader opened");
        }

        SKBitmap? background = null;
        GifPlayer? gifPlayer = null;
        var imgPath = cfg.Tx.Image ?? cfg.Fx.Image;
        if (imgPath != null && File.Exists(imgPath))
        {
            var ext = Path.GetExtension(imgPath).ToLowerInvariant();
            if (ext == ".gif")
            {
                gifPlayer = new GifPlayer(imgPath);
                Console.WriteLine($"[main] loaded GIF {imgPath} ({gifPlayer.Width}x{gifPlayer.Height}, {gifPlayer.FrameCount} frames)");
            }
            else if (ext == ".mp4" || ext == ".avi" || ext == ".mkv" || ext == ".mov" || ext == ".webm")
            {
                // Convert video to GIF via FFmpeg, then load as GifPlayer
                var gifPath = Path.Combine(Path.GetTempPath(), "panelkit_video.gif");
                Console.WriteLine($"[main] converting video to GIF via FFmpeg...");
                var psi = new System.Diagnostics.ProcessStartInfo("ffmpeg", $"-y -i \"{imgPath}\" -vf \"fps=10,scale=240:240:flags=lanczos\" -loop 0 \"{gifPath}\"")
                {
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardError = true,
                };
                using (var proc = System.Diagnostics.Process.Start(psi))
                {
                    proc?.WaitForExit(60000);
                }
                if (File.Exists(gifPath))
                {
                    gifPlayer = new GifPlayer(gifPath);
                    Console.WriteLine($"[main] loaded video as GIF ({gifPlayer.Width}x{gifPlayer.Height}, {gifPlayer.FrameCount} frames)");
                }
                else
                {
                    Console.WriteLine("[main] FFmpeg conversion failed");
                    background = SKBitmap.Decode(imgPath); // fallback
                }
            }
            else
            {
                background = SKBitmap.Decode(imgPath);
                Console.WriteLine($"[main] loaded image {imgPath} ({background?.Width}x{background?.Height})");
            }
        }

        var backends = new System.Collections.Generic.List<IPanelBackend>();

        if (cfg.Tx.Enabled)
        {
            var b = new DlsBackend(@"C:\Users\erosd\AppData\Local\Vmax\bin\Release", cfg.Tx.Port ?? "COM8");
            if (b.Open()) { b.SetBrightness(cfg.Tx.Brightness); backends.Add(b); }
            else Console.WriteLine("[main] TX backend failed to open");
        }
        if (cfg.Fx.Enabled)
        {
            var b = new Fx360Backend();
            if (b.Open()) { b.SetBrightness(cfg.Fx.Brightness); backends.Add(b); }
            else Console.WriteLine("[main] FX backend failed to open");
        }

        if (backends.Count == 0)
        {
            Console.WriteLine("[main] no backends opened; exiting");
            sensors?.Dispose(); background?.Dispose();
            return;
        }

        int effectiveFps = Math.Max(cfg.Tx.Fps, cfg.Fx.Fps);
        Console.WriteLine($"[main] running {backends.Count} backend(s) at {effectiveFps} fps. Ctrl+C to stop.");

        using var cts = new CancellationTokenSource();
        Console.CancelKeyPress += (_, e) => { e.Cancel = true; cts.Cancel(); };
        if (cfg.Duration > 0) _ = Task.Run(async () => { await Task.Delay(cfg.Duration * 1000, cts.Token); cts.Cancel(); });

        int frameMs = Math.Max(50, 1000 / Math.Max(1, effectiveFps));
        int frameNo = 0;
        int slideshowIdx = 0;
        string[]? slideshowFiles = null;
        if (cfg.Tx.ImageFolder != null && Directory.Exists(cfg.Tx.ImageFolder))
            slideshowFiles = Directory.GetFiles(cfg.Tx.ImageFolder, "*.png").Concat(Directory.GetFiles(cfg.Tx.ImageFolder, "*.jpg")).ToArray();

        while (!cts.Token.IsCancellationRequested)
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();

            // slideshow
            SKBitmap? frameBg = background;
            if (gifPlayer != null)
            {
                frameBg?.Dispose();
                frameBg = gifPlayer.GetCurrentFrame();
            }
            else if (slideshowFiles != null && slideshowFiles.Length > 0 && cfg.Tx.SlideshowSeconds > 0)
            {
                int idx = (frameNo / (effectiveFps * cfg.Tx.SlideshowSeconds)) % slideshowFiles.Length;
                if (idx != slideshowIdx) { slideshowIdx = idx; frameBg?.Dispose(); frameBg = SKBitmap.Decode(slideshowFiles[idx]); }
            }

            string title = $"PANELKIT  frame {frameNo++}";

            // sensor snapshot
            SensorSnapshot? snap = null;
            if (sensors != null) snap = sensors.Read();
            // sensor data rendered on panel via sensorText below

            foreach (var b in backends)
            {
                try
                {
                    var settings = b.Name.StartsWith("TX") ? cfg.Tx : cfg.Fx;
                    string? sensorText = null;
                    if (settings.Mode == "sensors" || settings.Mode == "combined")
                        sensorText = snap?.ToString();
                    int rot = settings.Rotation != 0 ? settings.Rotation : b.RotationDegrees;

                    SKBitmap? bg = frameBg;
                    if (settings.Mode == "image" && settings.Image != null && File.Exists(settings.Image))
                        bg = SKBitmap.Decode(settings.Image);

                    var jpeg = FrameRenderer.Render(b.Width, b.Height, title, rot, bg, sensorText);
                    b.PushFrame(jpeg);
                }
                catch (Exception ex) { Console.WriteLine($"[main] render/push err ({b.Name}): {ex.Message}"); }
            }
            int wait = frameMs - (int)sw.ElapsedMilliseconds;
            if (wait > 0) Thread.Sleep(wait);
        }

        Console.WriteLine("[main] shutting down...");
        foreach (var b in backends) { try { b.Close(); } catch { } b.Dispose(); }
        sensors?.Dispose();
        background?.Dispose();
        gifPlayer?.Dispose();
        Console.WriteLine("[main] done.");
    }

    private static void RunAsService(string txPort, bool useTx, bool useFx, int fps, int brightness, int durationSec, string? imagePath, string? configPath)
    {
        // Re-parse config inside service (same logic as Main but no console)
        var cfg = configPath != null ? AppConfig.Load(configPath) : AppConfig.Load(AppConfig.DefaultPath);
        if (txPort != "COM8") cfg.Tx.Port = txPort;
        if (!useTx) cfg.Tx.Enabled = false;
        if (!useFx) cfg.Fx.Enabled = false;
        if (fps != 2) { cfg.Tx.Fps = fps; cfg.Fx.Fps = fps; }
        if (brightness != 80) { cfg.Tx.Brightness = brightness; cfg.Fx.Brightness = brightness; }
        if (durationSec != 0) cfg.Duration = durationSec;
        if (imagePath != null) { cfg.Tx.Image = imagePath; cfg.Fx.Image = imagePath; }

        var host = Host.CreateDefaultBuilder(Array.Empty<string>())
            .UseWindowsService(options => options.ServiceName = "PanelKit")
            .ConfigureServices(services => services.AddHostedService(sp => new PanelWorker(cfg)))
            .Build();
        host.Run();
    }

    private static void RunSc(params string[] args)
    {
        var psi = new System.Diagnostics.ProcessStartInfo("sc.exe", string.Join(" ", args))
        {
            UseShellExecute = true,
            Verb = "runas",
        };
        try
        {
            using var p = System.Diagnostics.Process.Start(psi);
            p?.WaitForExit();
            Console.WriteLine($"sc exit: {p?.ExitCode}");
        }
        catch (Exception ex) { Console.WriteLine("sc failed: " + ex.Message); }
    }
}

public class PanelWorker : BackgroundService
{
    private readonly AppConfig _config;
    public PanelWorker(AppConfig config) => _config = config;
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // Replicate Main loop for service context (simplified)
        await Task.Run(() => RunServiceLoop(_config, stoppingToken));
    }

    private void RunServiceLoop(AppConfig cfg, CancellationToken ct)
    {
        SensorReader? sensors = null;
        if (cfg.Tx.Mode == "sensors" || cfg.Tx.Mode == "combined" || cfg.Fx.Mode == "sensors" || cfg.Fx.Mode == "combined")
        {
            sensors = new SensorReader();
            sensors.Open();
        }

        var backends = new System.Collections.Generic.List<IPanelBackend>();
        if (cfg.Tx.Enabled)
        {
            var b = new DlsBackend(@"C:\Users\erosd\AppData\Local\Vmax\bin\Release", cfg.Tx.Port ?? "COM8");
            if (b.Open()) { b.SetBrightness(cfg.Tx.Brightness); backends.Add(b); }
        }
        if (cfg.Fx.Enabled)
        {
            var b = new Fx360Backend();
            if (b.Open()) { b.SetBrightness(cfg.Fx.Brightness); backends.Add(b); }
        }
        if (backends.Count == 0) { sensors?.Dispose(); return; }

        int effectiveFps = Math.Max(cfg.Tx.Fps, cfg.Fx.Fps);
        int frameMs = Math.Max(50, 1000 / Math.Max(1, effectiveFps));
        int frameNo = 0;
        SKBitmap? background = null;
        if (cfg.Tx.Image != null && File.Exists(cfg.Tx.Image)) background = SKBitmap.Decode(cfg.Tx.Image);

        while (!ct.IsCancellationRequested)
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            string title = $"PANELKIT  frame {frameNo++}";
            SensorSnapshot? snap = sensors?.Read();
            foreach (var b in backends)
            {
                try
                {
                    var settings = b.Name.StartsWith("TX") ? cfg.Tx : cfg.Fx;
                    string? sensorText = (settings.Mode == "sensors" || settings.Mode == "combined") ? snap?.ToString() : null;
                    int rot = settings.Rotation != 0 ? settings.Rotation : b.RotationDegrees;
                    SKBitmap? bg = background;
                    if (settings.Mode == "image" && settings.Image != null && File.Exists(settings.Image)) bg = SKBitmap.Decode(settings.Image);
                    var jpeg = FrameRenderer.Render(b.Width, b.Height, title, rot, bg, sensorText);
                    b.PushFrame(jpeg);
                }
                catch (Exception ex) { Console.WriteLine($"[svc] err ({b.Name}): {ex.Message}"); }
            }
            int wait = frameMs - (int)sw.ElapsedMilliseconds;
            if (wait > 0) Thread.Sleep(wait);
        }

        foreach (var b in backends) { try { b.Close(); } catch { } b.Dispose(); }
        sensors?.Dispose();
        background?.Dispose();
    }
}