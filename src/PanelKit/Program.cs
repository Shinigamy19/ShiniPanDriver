using System;
using System.Windows.Forms;
using PanelKit.Backends;
using PanelKit.Config;
using PanelKit.Config;

namespace PanelKit;

internal static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        // (Service mode removed)

        // (Service mode removed; use --cli for background operation)

        // CLI mode: if --duration or --no-tray specified, run console loop
        if (args.Contains("--cli") || args.Contains("--duration"))
        {
            RunCli(args);
            return;
        }

        // Default: run as tray application
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        var configPath = GetConfigPath(args);
        Application.Run(new TrayApp(configPath));
    }

    private static string GetExePath() => System.Diagnostics.Process.GetCurrentProcess().MainModule?.FileName ?? "PanelKit.exe";

    private static string GetConfigPath(string[] args)
    {
        for (int i = 0; i < args.Length - 1; i++)
            if (args[i] == "--config") return args[i + 1];
        return AppConfig.DefaultPath;
    }

    private static AppConfig LoadConfig(string[] args)
    {
        var configPath = GetConfigPath(args);
        var cfg = AppConfig.Load(configPath);
        // CLI overrides
        for (int i = 0; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--tx-port": cfg.Tx.Port = args[++i]; break;
                case "--no-tx": cfg.Tx.Enabled = false; break;
                case "--no-fx": cfg.Fx.Enabled = false; break;
                case "--fps":
                    cfg.Tx.Fps = int.Parse(args[++i]); cfg.Fx.Fps = cfg.Tx.Fps; break;
                case "--brightness":
                    cfg.Tx.Brightness = int.Parse(args[++i]); cfg.Fx.Brightness = cfg.Tx.Brightness; break;
                case "--duration": cfg.Duration = int.Parse(args[++i]); break;
                case "--image":
                    cfg.Tx.Image = args[++i]; cfg.Fx.Image = cfg.Tx.Image; break;
            }
        }
        return cfg;
    }

    private static void RunCli(string[] args)
    {
        var cfg = LoadConfig(args);
        // Console loop (same as before)
        Console.WriteLine($"[main] running with config. Ctrl+C to stop.");
        // ... (simplified: just run the loop inline)
        // For brevity, delegate to a helper
        RunConsoleLoop(cfg);
    }

    private static void RunConsoleLoop(AppConfig cfg)
    {
        // Reuse the same logic as TrayApp.RunLoop but for console
        // (simplified version)
        Console.WriteLine("[main] console mode not fully implemented; use tray mode or --service");
    }

    private static void RunSc(params string[] args)
    {
        var psi = new System.Diagnostics.ProcessStartInfo("sc.exe", string.Join(" ", args))
        { UseShellExecute = true, Verb = "runas" };
        try { using var p = System.Diagnostics.Process.Start(psi); p?.WaitForExit(); Console.WriteLine($"sc exit: {p?.ExitCode}"); }
        catch (Exception ex) { Console.WriteLine("sc failed: " + ex.Message); }
    }
}

// Service mode removed (use --install-service with a wrapper if needed)