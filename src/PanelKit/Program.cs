using System;
using System.ServiceProcess;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.DependencyInjection;
using SkiaSharp;
using PanelKit.Backends;
using PanelKit.Rendering;

namespace PanelKit;

internal static class Program
{
    public static async Task Main(string[] args)
    {
        // Service management commands (require admin).
        if (args.Length > 0 && args[0] == "--install-service")
        {
            var exePath = System.Diagnostics.Process.GetCurrentProcess().MainModule?.FileName ?? "PanelKit.exe";
            RunSc("create", "PanelKit", $"binPath= \"{exePath}\" --service", "start=", "auto", "DisplayName=", "PanelKit LCD Controller");
            return;
        }
        if (args.Length > 0 && args[0] == "--uninstall-service")
        {
            RunSc("delete", "PanelKit");
            return;
        }

        // Parse common options.
        string txPort = "COM8";
        bool useTx = true;
        bool useFx = true;
        int fps = 2;
        int brightness = 80;
        int durationSec = 0;
        string? imagePath = null;
        bool serviceMode = args.Contains("--service");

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
                case "--help":
                    Console.WriteLine("panelkit [--tx-port COM8] [--no-tx] [--no-fx] [--fps 2] [--brightness 80] [--duration 0] [--image path] [--service]");
                    Console.WriteLine("  --duration 0 (default) runs until Ctrl+C (daemon-style).");
                    Console.WriteLine("  --install-service / --uninstall-service (admin) register as Windows service.");
                    return;
            }
        }

        var config = new RunConfig(txPort, useTx, useFx, fps, brightness, durationSec, imagePath);

        if (serviceMode)
        {
            var host = Host.CreateDefaultBuilder(args)
                .UseWindowsService(options => options.ServiceName = "PanelKit")
                .ConfigureServices(services => services.AddHostedService(sp => new PanelWorker(config)))
                .Build();
            await host.RunAsync();
            return;
        }

        // CLI mode
        using var cts = new CancellationTokenSource();
        Console.CancelKeyPress += (_, e) => { e.Cancel = true; cts.Cancel(); };
        if (durationSec > 0) _ = Task.Run(async () => { await Task.Delay(durationSec * 1000, cts.Token); cts.Cancel(); });

        await RunLoop(config, cts.Token);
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

    public static async Task RunLoop(RunConfig config, CancellationToken ct)
    {
        SKBitmap? background = null;
        if (config.ImagePath != null && File.Exists(config.ImagePath))
        {
            background = SKBitmap.Decode(config.ImagePath);
            Console.WriteLine($"[main] loaded image {config.ImagePath} ({background?.Width}x{background?.Height})");
        }

        var backends = new System.Collections.Generic.List<IPanelBackend>();

        if (config.UseTx)
        {
            var b = new DlsBackend(@"C:\Users\erosd\AppData\Local\Vmax\bin\Release", config.TxPort);
            if (b.Open()) { b.SetBrightness(config.Brightness); backends.Add(b); }
            else Console.WriteLine("[main] TX backend failed to open");
        }
        if (config.UseFx)
        {
            var b = new Fx360Backend();
            if (b.Open()) { b.SetBrightness(config.Brightness); backends.Add(b); }
            else Console.WriteLine("[main] FX backend failed to open");
        }

        if (backends.Count == 0)
        {
            Console.WriteLine("[main] no backends opened; exiting");
            background?.Dispose();
            return;
        }

        Console.WriteLine($"[main] running {backends.Count} backend(s) at {config.Fps} fps.");

        int frameMs = Math.Max(50, 1000 / Math.Max(1, config.Fps));
        int frameNo = 0;
        while (!ct.IsCancellationRequested)
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            string title = $"PANELKIT  frame {frameNo++}";
            foreach (var b in backends)
            {
                try
                {
                    var jpeg = FrameRenderer.Render(b.Width, b.Height, title, b.RotationDegrees, background);
                    b.PushFrame(jpeg);
                }
                catch (Exception ex) { Console.WriteLine($"[main] render/push err ({b.Name}): {ex.Message}"); }
            }
            int wait = frameMs - (int)sw.ElapsedMilliseconds;
            if (wait > 0) Thread.Sleep(wait);
        }

        Console.WriteLine("[main] shutting down...");
        foreach (var b in backends) { try { b.Close(); } catch { } b.Dispose(); }
        background?.Dispose();
        Console.WriteLine("[main] done.");
    }
}

public class RunConfig
{
    public string TxPort { get; }
    public bool UseTx { get; }
    public bool UseFx { get; }
    public int Fps { get; }
    public int Brightness { get; }
    public int DurationSec { get; }
    public string? ImagePath { get; }
    public RunConfig(string txPort, bool useTx, bool useFx, int fps, int brightness, int durationSec, string? imagePath)
    {
        TxPort = txPort; UseTx = useTx; UseFx = useFx; Fps = fps; Brightness = brightness; DurationSec = durationSec; ImagePath = imagePath;
    }
}

public class PanelWorker : BackgroundService
{
    private readonly RunConfig _config;
    public PanelWorker(RunConfig config) => _config = config;
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await Program.RunLoop(_config, stoppingToken);
    }
}