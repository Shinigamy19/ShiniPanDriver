using System;
using System.Threading;
using SkiaSharp;
using PanelKit.Backends;
using PanelKit.Rendering;

namespace PanelKit;

internal static class Program
{
    private static void Main(string[] args)
    {
        string txPort = "COM8";
        bool useTx = true;
        bool useFx = true;
        int fps = 2;
        int brightness = 80;
        int durationSec = 0; // 0 = run until Ctrl+C
        string? imagePath = null;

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
                    Console.WriteLine("panelkit [--tx-port COM8] [--no-tx] [--no-fx] [--fps 2] [--brightness 80] [--duration 0] [--image path]");
                    Console.WriteLine("  --duration 0 (default) runs until Ctrl+C (daemon-style).");
                    return;
            }
        }

        SKBitmap? background = null;
        if (imagePath != null && File.Exists(imagePath))
        {
            background = SKBitmap.Decode(imagePath);
            Console.WriteLine($"[main] loaded image {imagePath} ({background?.Width}x{background?.Height})");
        }

        var backends = new System.Collections.Generic.List<IPanelBackend>();

        if (useTx)
        {
            var b = new DlsBackend(@"C:\Users\erosd\AppData\Local\Vmax\bin\Release", txPort);
            if (b.Open()) { b.SetBrightness(brightness); backends.Add(b); }
            else Console.WriteLine("[main] TX backend failed to open");
        }
        if (useFx)
        {
            var b = new Fx360Backend();
            if (b.Open()) { b.SetBrightness(brightness); backends.Add(b); }
            else Console.WriteLine("[main] FX backend failed to open");
        }

        if (backends.Count == 0)
        {
            Console.WriteLine("[main] no backends opened; exiting");
            background?.Dispose();
            return;
        }

        Console.WriteLine($"[main] running {backends.Count} backend(s) at {fps} fps. Ctrl+C to stop.");

        using var cts = new CancellationTokenSource();
        Console.CancelKeyPress += (_, e) => { e.Cancel = true; cts.Cancel(); };

        if (durationSec > 0) _ = Task.Run(async () => { await Task.Delay(durationSec * 1000, cts.Token); cts.Cancel(); });

        int frameMs = Math.Max(50, 1000 / Math.Max(1, fps));
        int frameNo = 0;
        while (!cts.Token.IsCancellationRequested)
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