using System;
using System.Drawing;
using System.Threading;
using System.Windows.Forms;
using SkiaSharp;
using PanelKit.Backends;
using PanelKit.Config;
using PanelKit.Rendering;
using PanelKit.Sensors;

namespace PanelKit;

/// <summary>
/// System-tray application. Runs the panel loop on a background thread,
/// exposes Start/Stop/Config/Exit via the tray context menu.
/// </summary>
public class TrayApp : ApplicationContext
{
    private readonly NotifyIcon _tray;
    private readonly ContextMenuStrip _menu;
    private Thread? _worker;
    private CancellationTokenSource? _cts;
    private bool _running;
    private AppConfig _config;
    private string _configPath;

    public TrayApp(string configPath)
    {
        _configPath = configPath;
        _config = AppConfig.Load(configPath);

        _menu = new ContextMenuStrip();
        var startItem = new ToolStripMenuItem("Iniciar", null, (_, _) => Start());
        var stopItem = new ToolStripMenuItem("Detener", null, (_, _) => Stop());
        var configItem = new ToolStripMenuItem("Configuración (panelkit.json)", null, (_, _) => OpenConfig());
        var exitItem = new ToolStripMenuItem("Salir", null, (_, _) => Exit());

        _menu.Items.AddRange(new ToolStripItem[] { startItem, stopItem, new ToolStripSeparator(), configItem, new ToolStripSeparator(), exitItem });

        // Load icon from embedded resource or exe
        Icon? appIcon = null;
        try
        {
            var exe = System.Diagnostics.Process.GetCurrentProcess().MainModule?.FileName;
            if (exe != null) appIcon = Icon.ExtractAssociatedIcon(exe);
        }
        catch { }
        if (appIcon == null) appIcon = SystemIcons.Application;

        _tray = new NotifyIcon
        {
            Icon = appIcon,
            Text = "PanelKit - LCD Controller",
            ContextMenuStrip = _menu,
            Visible = true,
        };
        _tray.DoubleClick += (_, _) => { if (_running) Stop(); else Start(); };

        UpdateMenu();
    }

    private void UpdateMenu()
    {
        _menu.Items[0].Enabled = !_running;
        _menu.Items[1].Enabled = _running;
        _tray.Text = _running ? "PanelKit - Running" : "PanelKit - Stopped";
    }

    public void Start()
    {
        if (_running) return;
        _running = true;
        _cts = new CancellationTokenSource();
        _worker = new Thread(() => RunLoop(_cts.Token)) { IsBackground = true, Name = "PanelLoop" };
        _worker.Start();
        UpdateMenu();
        _tray.ShowBalloonTip(2000, "PanelKit", "Iniciado", ToolTipIcon.Info);
    }

    public void Stop()
    {
        if (!_running) return;
        _running = false;
        try { _cts?.Cancel(); } catch { }
        try { _worker?.Join(5000); } catch { }
        _worker = null;
        _cts = null;
        UpdateMenu();
        _tray.ShowBalloonTip(2000, "PanelKit", "Detenido", ToolTipIcon.Info);
    }

    private void OpenConfig()
    {
        if (!File.Exists(_configPath))
        {
            _config.Save(_configPath);
        }
        System.Diagnostics.Process.Start("notepad.exe", _configPath);
    }

    private void RunLoop(CancellationToken ct)
    {
        try
        {
            var cfg = AppConfig.Load(_configPath);
            PanelRunner.Run(cfg, ct, msg => { /* tray mode: silent */ });
            return;
        }
        catch (Exception ex)
        {
            _tray.ShowBalloonTip(3000, "PanelKit", "Error: " + ex.Message, ToolTipIcon.Error);
            return;
        }
    }

    private void RunLoop_OLD(CancellationToken ct)
    {
        try
        {
            var cfg = AppConfig.Load(_configPath);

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
            if (backends.Count == 0)
            {
                _tray.ShowBalloonTip(3000, "PanelKit", "No se pudo abrir ningún panel", ToolTipIcon.Error);
                _running = false;
                UpdateMenu();
                sensors?.Dispose();
                return;
            }

            int effectiveFps = Math.Max(cfg.Tx.Fps, cfg.Fx.Fps);
            int frameMs = Math.Max(50, 1000 / Math.Max(1, effectiveFps));
            int frameNo = 0;

            SKBitmap? background = null;
            GifPlayer? gifPlayer = null;
            var imgPath = cfg.Tx.Image ?? cfg.Fx.Image;
            if (imgPath != null && File.Exists(imgPath))
            {
                var ext = Path.GetExtension(imgPath).ToLowerInvariant();
                if (ext == ".gif") { gifPlayer = new GifPlayer(imgPath); }
                else if (ext == ".mp4" || ext == ".avi" || ext == ".mkv" || ext == ".mov" || ext == ".webm")
                {
                    var gifPath = Path.Combine(Path.GetTempPath(), "panelkit_video.gif");
                    var psi = new System.Diagnostics.ProcessStartInfo("ffmpeg", $"-y -i \"{imgPath}\" -vf \"fps=10,scale=240:240:flags=lanczos\" -loop 0 \"{gifPath}\"")
                    { UseShellExecute = false, CreateNoWindow = true, RedirectStandardError = true };
                    using (var proc = System.Diagnostics.Process.Start(psi)) { proc?.WaitForExit(60000); }
                    if (File.Exists(gifPath)) gifPlayer = new GifPlayer(gifPath);
                }
                else { background = SKBitmap.Decode(imgPath); }
            }

            string[]? slideshowFiles = null;
            if (cfg.Tx.ImageFolder != null && Directory.Exists(cfg.Tx.ImageFolder))
                slideshowFiles = Directory.GetFiles(cfg.Tx.ImageFolder, "*.png").Concat(Directory.GetFiles(cfg.Tx.ImageFolder, "*.jpg")).ToArray();

            while (!ct.IsCancellationRequested)
            {
                var sw = System.Diagnostics.Stopwatch.StartNew();
                SKBitmap? frameBg = background;
                if (gifPlayer != null) { frameBg?.Dispose(); frameBg = gifPlayer.GetCurrentFrame(); }
                else if (slideshowFiles != null && slideshowFiles.Length > 0 && cfg.Tx.SlideshowSeconds > 0)
                {
                    int idx = (frameNo / (effectiveFps * cfg.Tx.SlideshowSeconds)) % slideshowFiles.Length;
                    frameBg = SKBitmap.Decode(slideshowFiles[idx]);
                }

                string title = $"PANELKIT  frame {frameNo++}";
                SensorSnapshot? snap = sensors?.Read();

                foreach (var b in backends)
                {
                    try
                    {
                        var settings = b.Name.StartsWith("TX") ? cfg.Tx : cfg.Fx;
                        string? sensorText = (settings.Mode == "sensors" || settings.Mode == "combined") ? snap?.ToString() : null;
                        int rot = settings.Rotation != 0 ? settings.Rotation : b.RotationDegrees;
                        SKBitmap? bg = frameBg;
                        if (settings.Mode == "image" && settings.Image != null && File.Exists(settings.Image) && !settings.Image.EndsWith(".gif") && !settings.Image.EndsWith(".mp4"))
                            bg = SKBitmap.Decode(settings.Image);

                        var jpeg = FrameRenderer.Render(b.Width, b.Height, title, rot, bg, sensorText);
                        b.PushFrame(jpeg);
                    }
                    catch (Exception ex) { /* silent in tray mode */ }
                }
                int wait = Math.Max(50, 1000 / Math.Max(1, effectiveFps)) - (int)sw.ElapsedMilliseconds;
                if (wait > 0) Thread.Sleep(wait);
            }

            foreach (var b in backends) { try { b.Close(); } catch { } b.Dispose(); }
            sensors?.Dispose();
            background?.Dispose();
            gifPlayer?.Dispose();
        }
        catch (Exception ex)
        {
            _tray.ShowBalloonTip(3000, "PanelKit", "Error: " + ex.Message, ToolTipIcon.Error);
        }
    }

    private void Exit()
    {
        Stop();
        _tray.Visible = false;
        _tray.Dispose();
        Application.Exit();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            Stop();
            _tray?.Dispose();
            _menu?.Dispose();
        }
        base.Dispose(disposing);
    }
}