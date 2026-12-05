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
    private Thread? _worker;
    private CancellationTokenSource? _cts;
    private bool _running;
    private readonly string _configPath;
    private readonly Label _status;

    public TrayApp(string configPath)
    {
        _configPath = configPath;

        Text = "PanelKit - LCD Controller";
        Size = new Size(400, 200);
        FormBorderStyle = FormBorderStyle.FixedSingle;
        MaximizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;

        try { Icon = Icon.ExtractAssociatedIcon(System.Diagnostics.Process.GetCurrentProcess().MainModule!.FileName!); }
        catch { }

        _status = new Label { Text = "Detenido", Location = new Point(20, 20), Size = new Size(360, 24), Font = new Font("Segoe UI", 11, FontStyle.Bold) };

        var btnStart = new Button { Text = "Iniciar", Location = new Point(20, 60), Size = new Size(100, 32) };
        var btnStop = new Button { Text = "Detener", Location = new Point(130, 60), Size = new Size(100, 32), Enabled = false };
        var btnConfig = new Button { Text = "Config", Location = new Point(240, 60), Size = new Size(100, 32) };
        var btnExit = new Button { Text = "Salir", Location = new Point(20, 110), Size = new Size(100, 32) };

        btnStart.Click += (_, _) => Start();
        btnStop.Click += (_, _) => Stop();
        btnConfig.Click += (_, _) => OpenConfig();
        btnExit.Click += (_, _) => { Stop(); Application.Exit(); };

        Controls.AddRange(new Control[] { _status, btnStart, btnStop, btnConfig, btnExit });

        // Tray
        var menu = new ContextMenuStrip();
        menu.Items.Add("Mostrar", null, (_, _) => { Show(); WindowState = FormWindowState.Normal; Activate(); });
        menu.Items.Add("Iniciar", null, (_, _) => Start());
        menu.Items.Add("Detener", null, (_, _) => Stop());
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Salir", null, (_, _) => { Stop(); Application.Exit(); });

        Icon appIcon = SystemIcons.Application;
        try { appIcon = Icon.ExtractAssociatedIcon(System.Diagnostics.Process.GetCurrentProcess().MainModule!.FileName!) ?? appIcon; } catch { }

        _tray = new NotifyIcon { Icon = appIcon, Text = "PanelKit", ContextMenuStrip = menu, Visible = true };
        _tray.DoubleClick += (_, _) => { Show(); WindowState = FormWindowState.Normal; Activate(); };

        // Show the form
        Shown += (_, _) => { Activate(); BringToFront(); TopMost = true; TopMost = false; };
        Visible = true;
        System.IO.File.WriteAllText(@"C:\Users\erosd\AppData\Local\Temp\trayapp_debug.txt", "Constructor completed at " + DateTime.Now);
    }

    private void UpdateStatus(string text)
    {
        if (InvokeRequired) Invoke(new Action(() => _status.Text = text));
        else _status.Text = text;
    }

    public void Start()
    {
        if (_running) return;
        _running = true;
        UpdateStatus("Ejecutando...");
        _cts = new CancellationTokenSource();
        _worker = new Thread(() => RunLoop(_cts.Token)) { IsBackground = true };
        _worker.Start();
    }

    public void Stop()
    {
        if (!_running) return;
        _running = false;
        try { _cts?.Cancel(); } catch { }
        try { _worker?.Join(3000); } catch { }
        _worker = null;
        _cts = null;
        UpdateStatus("Detenido");
    }

    private void OpenConfig()
    {
        var cfg = AppConfig.Load(_configPath);
        if (!File.Exists(_configPath)) cfg.Save(_configPath);
        using var form = new ConfigForm(_configPath);
        form.ShowDialog(this);
    }

    private void RunLoop(CancellationToken ct)
    {
        try
        {
            var cfg = AppConfig.Load(_configPath);
            PanelRunner.Run(cfg, ct, msg => { });
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.ToString(), "Error");
        }
        _running = false;
        UpdateStatus("Detenido");
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        // Minimize to tray instead of closing
        if (e.CloseReason == CloseReason.UserClosing)
        {
            e.Cancel = true;
            Hide();
        }
        else base.OnFormClosing(e);
    }
}