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
    private IntPtr _powerNotify;
    private ToolStripMenuItem? _trayStart, _trayStop;
    private bool _autoStopped; // stopped because the display turned off
    // The secure desktop (UAC) can send "display off" without its "on": reconcile
    // with real user activity instead of trusting the last event forever.
    private readonly System.Windows.Forms.Timer _displayTimer = new() { Interval = 2000 };

    public TrayApp(string configPath)
    {
        _configPath = configPath;

        Text = "ShiniPanDriver - LCD Controller";
        Size = new Size(420, 320);
        MinimumSize = new Size(420, 320); // the controls stop making sense below this
        FormBorderStyle = FormBorderStyle.Sizable; // the log benefits from a bigger window
        StartPosition = FormStartPosition.CenterScreen;

        try { Icon = Icon.ExtractAssociatedIcon(System.Diagnostics.Process.GetCurrentProcess().MainModule!.FileName!); }
        catch { }

        _status = new Label { Text = "Estado: Detenido", Location = new Point(20, 15), Size = new Size(380, 22), Font = new Font("Segoe UI", 10, FontStyle.Bold), Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right };
        _log = new TextBox { Location = new Point(20, 42), Size = new Size(380, 190), Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, Font = new Font("Consolas", 8), Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right };

        // Bottom-left row: stays there when the window grows.
        _startBtn = new Button { Text = "Iniciar", Location = new Point(20, 241), Size = new Size(90, 30), Anchor = AnchorStyles.Bottom | AnchorStyles.Left };
        _stopBtn = new Button { Text = "Detener", Location = new Point(120, 241), Size = new Size(90, 30), Enabled = false, Anchor = AnchorStyles.Bottom | AnchorStyles.Left };
        var configBtn = new Button { Text = "Config", Location = new Point(220, 241), Size = new Size(80, 30), Anchor = AnchorStyles.Bottom | AnchorStyles.Left };
        var exitBtn = new Button { Text = "Salir", Location = new Point(310, 241), Size = new Size(90, 30), Anchor = AnchorStyles.Bottom | AnchorStyles.Left };

        _startBtn.Click += (_, _) => Start();
        _stopBtn.Click += (_, _) => Stop();
        configBtn.Click += (_, _) => OpenConfig();
        exitBtn.Click += (_, _) => { Stop(); Application.Exit(); };

        Controls.AddRange(new Control[] { _status, _log, _startBtn, _stopBtn, configBtn, exitBtn });

        // Tray
        var menu = new ContextMenuStrip();
        menu.Items.Add("Mostrar", null, (_, _) => { Show(); WindowState = FormWindowState.Normal; Activate(); });
        // CPU temperatures need elevation; offer the relaunch right where the user is.
        if (!WindowsUser.IsAdministrator())
            menu.Items.Add("Reiniciar como administrador", null, (_, _) => RestartElevated());
        _trayStart = new ToolStripMenuItem("Iniciar", null, (_, _) => Start());
        _trayStop = new ToolStripMenuItem("Detener", null, (_, _) => Stop()) { Enabled = false };
        menu.Items.Add(_trayStart);
        menu.Items.Add(_trayStop);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("ConfiguraciÃ³n", null, (_, _) => OpenConfig());
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Salir", null, (_, _) => { Stop(); Application.Exit(); });

        Icon appIcon = SystemIcons.Application;
        try { appIcon = Icon.ExtractAssociatedIcon(System.Diagnostics.Process.GetCurrentProcess().MainModule!.FileName!) ?? appIcon; } catch { }

        _tray = new NotifyIcon { Icon = appIcon, Text = "ShiniPanDriver", ContextMenuStrip = menu, Visible = true };
        _tray.DoubleClick += (_, _) => { Show(); WindowState = FormWindowState.Normal; Activate(); };

        FormClosing += (_, e) => { if (e.CloseReason == CloseReason.UserClosing) { e.Cancel = true; Hide(); } };

        _displayTimer.Tick += (_, _) => ReconcileDisplay();
        _displayTimer.Start();
    }

    /// <summary>Restarts the loop when it was stopped by a display-off that never reported on.</summary>
    private void ReconcileDisplay()
    {
        if (!_autoStopped || _running) return;
        // Recent input means the display is on, whatever the last notification said.
        if (!DisplayPower.IsOn && DisplayPower.IdleMilliseconds() > 5000) return;
        _autoStopped = false;
        Start();
    }

    private void Log(string msg)
    {
        // BeginInvoke: the worker must never block on the UI thread (Stop() joins it from there).
        if (InvokeRequired) { if (IsHandleCreated) BeginInvoke(new Action(() => Log(msg))); return; }
        if (_log.TextLength > 20000) _log.Clear();
        _log.AppendText(msg + "\r\n");
        _log.ScrollToCaret();
    }

    private void UpdateStatus(string text)
    {
        if (InvokeRequired) { if (IsHandleCreated) BeginInvoke(new Action(() => UpdateStatus(text))); return; }
        _status.Text = text;
        _startBtn.Enabled = !_running;
        _stopBtn.Enabled = _running;
        if (_trayStart != null) _trayStart.Enabled = !_running;
        if (_trayStop != null) _trayStop.Enabled = _running;
        if (_tray != null) _tray.Text = _running ? "ShiniPanDriver - Ejecutando" : "ShiniPanDriver - Detenido";
    }

    public void Start()
    {
        if (_running) return;
        _running = true;
        UpdateStatus("Estado: Ejecutando...");
        _log.Clear();
        _cts = new CancellationTokenSource();
        // Below normal: the panels must never compete with games or work for CPU.
        _worker = new Thread(() => RunLoop(_cts.Token)) { IsBackground = true, Priority = ThreadPriority.BelowNormal, Name = "PanelRender" };
        _worker.Start();
    }

    public void Stop(bool fromDisplay = false)
    {
        // A manual stop cancels the automatic restart on resume.
        if (!fromDisplay) _autoStopped = false;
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
            // Adopt in place: no Stop/Start means the panels never blink and
            // COM8/HID stay open.
            if (_running) PanelRunner.AdoptSaved(AppConfig.Load(_configPath));
        };
        form.ShowDialog(this);
    }

    private void RunLoop(CancellationToken ct)
    {
        try
        {
            var cfg = AppConfig.Load(_configPath);
            Log($"Config loaded. TX enabled={cfg.Tx.Enabled}, FX enabled={cfg.Fx.Enabled}");
            PanelRunner.Run(cfg, ct, Log);
            Log("Stopped.");
        }
        catch (Exception ex)
        {
            Log($"ERROR: {ex.Message}");
            _tray.ShowBalloonTip(3000, "ShiniPanDriver", "Error: " + ex.Message, ToolTipIcon.Error);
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

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        // The app exists to drive the panels: start with it (Detener still stops it).
        if (!_running) Start();
        // LHM needs elevation for CPU temperatures, clocks and fans; offer it instead of showing --.
        if (!WindowsUser.IsAdministrator())
        {
            Log("Aviso: sin permisos de administrador no se leen temperaturas del CPU ni ventiladores. UsÃ¡ 'Reiniciar como administrador' en la bandeja.");
            _tray.ShowBalloonTip(6000, "ShiniPanDriver",
                "Sin administrador no se leen temperaturas del CPU. UsÃ¡ 'Reiniciar como administrador' en el menÃº de la bandeja.",
                ToolTipIcon.Info);
        }
    }

    /// <summary>Relaunches the app elevated (UAC); the new instance waits for this one to exit.</summary>
    private void RestartElevated()
    {
        try
        {
            var exe = System.Diagnostics.Process.GetCurrentProcess().MainModule!.FileName!;
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(exe, $"--config \"{_configPath}\"")
            {
                UseShellExecute = true,
                Verb = "runas",
            });
            Stop();
            Application.Exit();
        }
        catch { /* the user declined UAC */ }
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        // Follow the monitors: the panels blank when Windows turns the display off.
        _powerNotify = DisplayPower.Register(Handle);
    }

    protected override void OnHandleDestroyed(EventArgs e)
    {
        DisplayPower.Unregister(_powerNotify);
        _powerNotify = IntPtr.Zero;
        base.OnHandleDestroyed(e);
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == DisplayPower.WmPowerBroadcast && DisplayPower.Process(m.WParam, m.LParam))
            OnDisplayPowerChanged();
        base.WndProc(ref m);
    }

    private void OnDisplayPowerChanged()
    {
        if (!DisplayPower.IsOn)
        {
            // Same as Detener: closing both devices is what fully turns them off
            // (a black frame leaves the backlight on).
            if (_running) { _autoStopped = true; Stop(fromDisplay: true); }
        }
        else if (_autoStopped)
        {
            _autoStopped = false;
            Start();
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _displayTimer.Dispose();
            Stop();
            _tray?.Dispose();
        }
        base.Dispose(disposing);
    }
}




