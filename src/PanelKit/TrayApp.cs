using System;
using System.Drawing;
using System.IO;
using System.Threading;
using System.Windows.Forms;
using SkiaSharp;
using PanelKit.Backends;
using PanelKit.Config;
using PanelKit.Rendering;
using PanelKit.Sensors;

namespace PanelKit;

public class TrayApp : Form
{
    private readonly NotifyIcon _tray;
    private readonly Button _startBtn;
    private readonly Button _stopBtn;
    private readonly Label _status;
    private readonly TextBox _log;
    private Thread? _worker;
    private CancellationTokenSource? _cts;
    private bool _running;
    private readonly string _configPath;

    public TrayApp(string configPath)
    {
        _configPath = configPath;

        Text = "PanelKit - LCD Controller";
        Size = new Size(420, 320);
        FormBorderStyle = FormBorderStyle.FixedSingle;
        MaximizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;

        try { Icon = Icon.ExtractAssociatedIcon(System.Diagnostics.Process.GetCurrentProcess().MainModule!.FileName!); }
        catch { }

        _status = new Label { Text = "Estado: Detenido", Location = new Point(20, 15), Size = new Size(380, 22), Font = new Font("Segoe UI", 10, FontStyle.Bold) };
        _log = new TextBox { Location = new Point(20, 42), Size = new Size(380, 120), Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, Font = new Font("Consolas", 8) };

        _startBtn = new Button { Text = "Iniciar", Location = new Point(20, 170), Size = new Size(90, 30) };
        _stopBtn = new Button { Text = "Detener", Location = new Point(120, 170), Size = new Size(90, 30), Enabled = false };
        var configBtn = new Button { Text = "Config", Location = new Point(220, 170), Size = new Size(80, 30) };
        var exitBtn = new Button { Text = "Salir", Location = new Point(310, 170), Size = new Size(90, 30) };

        _startBtn.Click += (_, _) => Start();
        _stopBtn.Click += (_, _) => Stop();
        configBtn.Click += (_, _) => OpenConfig();
        exitBtn.Click += (_, _) => { Stop(); Application.Exit(); };

        Controls.AddRange(new Control[] { _status, _log, _startBtn, _stopBtn, configBtn, exitBtn });

        // Tray
        var menu = new ContextMenuStrip();
        menu.Items.Add("Mostrar", null, (_, _) => { Show(); WindowState = FormWindowState.Normal; Activate(); });
        menu.Items.Add("Iniciar", null, (_, _) => Start());
        menu.Items.Add("Detener", null, (_, _) => Stop());
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Configuración", null, (_, _) => OpenConfig());
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Salir", null, (_, _) => { Stop(); Application.Exit(); });

        Icon appIcon = SystemIcons.Application;
        try { appIcon = Icon.ExtractAssociatedIcon(System.Diagnostics.Process.GetCurrentProcess().MainModule!.FileName!) ?? appIcon; } catch { }

        _tray = new NotifyIcon { Icon = appIcon, Text = "PanelKit", ContextMenuStrip = menu, Visible = true };
        _tray.DoubleClick += (_, _) => { Show(); WindowState = FormWindowState.Normal; Activate(); };

        FormClosing += (_, e) => { if (e.CloseReason == CloseReason.UserClosing) { e.Cancel = true; Hide(); } };
    }

    private void Log(string msg)
    {
        if (InvokeRequired) Invoke(new Action(() => { _log.AppendText(msg + "\r\n"); _log.ScrollToCaret(); }));
        else { _log.AppendText(msg + "\r\n"); _log.ScrollToCaret(); }
    }

    private void UpdateStatus(string text)
    {
        if (InvokeRequired) Invoke(new Action(() => _status.Text = text));
        else _status.Text = text;
        _startBtn.Enabled = !_running;
        _stopBtn.Enabled = _running;
    }

    public void Start()
    {
        if (_running) return;
        _running = true;
        UpdateStatus("Estado: Ejecutando...");
        _log.Clear();
        _cts = new CancellationTokenSource();
        _worker = new Thread(() => RunLoop(_cts.Token)) { IsBackground = true };
        _worker.Start();
    }

    public void Stop()
    {
        if (!_running) return;
        _running = false;
        try { _cts?.Cancel(); } catch { }
        try { _worker?.Join(5000); } catch { }
        _worker = null;
        _cts = null;
        UpdateStatus("Estado: Detenido");
    }

    private void OpenConfig()
    {
        var cfg = AppConfig.Load(_configPath);
        if (!File.Exists(_configPath)) cfg.Save(_configPath);
        using var form = new ConfigForm(_configPath);
        form.ConfigSaved += () =>
        {
            // Restart panel loop with new config
            if (_running)
            {
                Stop();
                Start();
            }
        };
        form.ShowDialog(this);
    }

    private void RunLoop(CancellationToken ct)
    {
        try
        {
            var cfg = AppConfig.Load(_configPath);
            Log($"Config loaded. TX enabled={cfg.Tx.Enabled}, FX enabled={cfg.Fx.Enabled}");

            SensorReader? sensors = null;
            if (cfg.Tx.Mode == "sensors" || cfg.Tx.Mode == "combined" || cfg.Fx.Mode == "sensors" || cfg.Fx.Mode == "combined")
            {
                sensors = new SensorReader();
                sensors.Open();
                Log("Sensor reader opened");
            }

            var backends = new System.Collections.Generic.List<IPanelBackend>();
            if (cfg.Tx.Enabled)
            {
                var b = new DlsBackend(@"C:\Users\erosd\AppData\Local\Vmax\bin\Release", cfg.Tx.Port ?? "COM8");
                if (b.Open()) { b.SetBrightness(cfg.Tx.Brightness); backends.Add(b); Log($"TX916 opened ({b.Width}x{b.Height})"); }
                else Log("TX916 FAILED to open (Vmax running? COM8 blocked?)");
            }
            if (cfg.Fx.Enabled)
            {
                var b = new Fx360Backend();
                if (b.Open()) { b.SetBrightness(cfg.Fx.Brightness); backends.Add(b); Log("FX360 opened (240x240)"); }
                else Log("FX360 FAILED to open");
            }

            if (backends.Count == 0)
            {
                Log("No backends opened. Check Vmax/COM8.");
                _running = false;
                UpdateStatus("Estado: Error");
                sensors?.Dispose();
                return;
            }

            Log($"Running {backends.Count} backend(s) at {Math.Max(cfg.Tx.Fps, cfg.Fx.Fps)} fps");

            SKBitmap? background = null;
            GifPlayer? gifPlayer = null;
            var imgPath = cfg.Tx.Image ?? cfg.Fx.Image;
            if (imgPath != null && File.Exists(imgPath))
            {
                var ext = Path.GetExtension(imgPath).ToLowerInvariant();
                if (ext == ".gif") { gifPlayer = new GifPlayer(imgPath); Log($"GIF loaded ({gifPlayer.FrameCount} frames)"); }
                else if (ext == ".mp4" || ext == ".avi" || ext == ".mkv" || ext == ".mov" || ext == ".webm")
                {
                    var gifPath = Path.Combine(Path.GetTempPath(), "panelkit_video.gif");
                    var psi = new System.Diagnostics.ProcessStartInfo("ffmpeg", $"-y -i \"{imgPath}\" -vf \"fps=10,scale=240:240:flags=lanczos\" -loop 0 \"{gifPath}\"")
                    { UseShellExecute = false, CreateNoWindow = true, RedirectStandardError = true };
                    using (var proc = System.Diagnostics.Process.Start(psi)) { proc?.WaitForExit(60000); }
                    if (File.Exists(gifPath)) { gifPlayer = new GifPlayer(gifPath); Log($"Video loaded ({gifPlayer.FrameCount} frames)"); }
                }
                else { background = SKBitmap.Decode(imgPath); Log("Image loaded"); }
            }

            int effectiveFps = Math.Max(cfg.Tx.Fps, cfg.Fx.Fps);
            int frameMs = Math.Max(50, 1000 / Math.Max(1, effectiveFps));
            int frameNo = 0;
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
                        if (settings.Mode == "image" && settings.Image != null && File.Exists(settings.Image))
                        {
                            var ext = Path.GetExtension(settings.Image).ToLowerInvariant();
                            if (ext != ".gif" && ext != ".mp4" && ext != ".avi" && ext != ".mkv" && ext != ".mov" && ext != ".webm")
                                bg = SKBitmap.Decode(settings.Image);
                        }
                        var jpeg = FrameRenderer.Render(b.Width, b.Height, title, rot, bg, sensorText);
                        b.PushFrame(jpeg);
                    }
                    catch (Exception ex) { Log($"err ({b.Name}): {ex.Message}"); }
                }
                int wait = frameMs - (int)sw.ElapsedMilliseconds;
                if (wait > 0) Thread.Sleep(wait);
            }

            Log("Shutting down...");
            foreach (var b in backends) { try { b.Close(); } catch { } b.Dispose(); }
            sensors?.Dispose();
            background?.Dispose();
            gifPlayer?.Dispose();
        }
        catch (Exception ex)
        {
            Log($"ERROR: {ex.Message}");
            _tray.ShowBalloonTip(3000, "PanelKit", "Error: " + ex.Message, ToolTipIcon.Error);
        }
        _running = false;
        UpdateStatus("Estado: Detenido");
    }

    private void ExitApp()
    {
        Stop();
        _tray.Visible = false;
        _tray.Dispose();
        Application.Exit();
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (e.CloseReason == CloseReason.UserClosing)
        {
            e.Cancel = true;
            Hide();
        }
        else base.OnFormClosing(e);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            Stop();
            _tray?.Dispose();
        }
        base.Dispose(disposing);
    }
}