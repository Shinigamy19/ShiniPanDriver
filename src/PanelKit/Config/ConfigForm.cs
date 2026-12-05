using System;
using System.Drawing;
using System.IO;
using System.Windows.Forms;
using SkiaSharp;
using PanelKit.Config;
using PanelKit.Rendering;

namespace PanelKit.Config;

public class ConfigForm : Form
{
    private readonly string _configPath;
    private AppConfig _config;

    // Preview
    private readonly PictureBox _preview = new();
    private readonly Label _statusLabel = new();
    private bool _isTx = true;

    // TX controls
    private ComboBox _txMode = new();
    private TextBox _txImage = new();
    private TextBox _txFolder = new();
    private TrackBar _txBrightness = new();
    private NumericUpDown _txFps = new();
    private NumericUpDown _txRotation = new();
    private NumericUpDown _txSlideshow = new();
    private NumericUpDown _txTitleX = new(), _txTitleY = new();
    private NumericUpDown _txSensorX = new(), _txSensorY = new();
    private NumericUpDown _txClockX = new(), _txClockY = new();
    private CheckBox _txShowCpu = new(), _txShowGpu = new(), _txShowRam = new();
    private CheckBox _txShowClocks = new(), _txShowFans = new(), _txShowNames = new();
    private CheckBox _txShowDisk = new(), _txShowNet = new();

    // FX controls
    private ComboBox _fxMode = new();
    private TextBox _fxImage = new();
    private TextBox _fxFolder = new();
    private TrackBar _fxBrightness = new();
    private NumericUpDown _fxFps = new();
    private NumericUpDown _fxRotation = new();
    private NumericUpDown _fxSlideshow = new();
    private NumericUpDown _fxTitleX = new(), _fxTitleY = new();
    private NumericUpDown _fxSensorX = new(), _fxSensorY = new();
    private NumericUpDown _fxClockX = new(), _fxClockY = new();
    private CheckBox _fxShowCpu = new(), _fxShowGpu = new(), _fxShowRam = new();
    private CheckBox _fxShowClocks = new(), _fxShowFans = new(), _fxShowNames = new();
    private CheckBox _fxShowDisk = new(), _fxShowNet = new();

    private TabControl _tabs = new();

    // Drag state
    private string? _dragElement;
    private int _dragOffsetX, _dragOffsetY;

    public event Action? ConfigSaved;

    public ConfigForm(string configPath)
    {
        _configPath = configPath;
        _config = AppConfig.Load(configPath);

        Text = "PanelKit - Editor de Pantallas";
        Size = new Size(920, 680);
        FormBorderStyle = FormBorderStyle.FixedSingle;
        MaximizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = Color.FromArgb(30, 30, 40);
        ForeColor = Color.White;

        // --- Left panel: settings ---
        var leftPanel = new Panel { Location = new Point(10, 10), Size = new Size(480, 620), BackColor = Color.FromArgb(40, 40, 55) };

        _tabs = new TabControl { Location = new Point(5, 5), Size = new Size(470, 560), BackColor = Color.FromArgb(40, 40, 55) };
        _tabs.TabPages.Add(BuildTab("TX916 Gabinete", _config.Tx, true));
        _tabs.TabPages.Add(BuildTab("FX360 Water", _config.Fx, false));
        _tabs.SelectedIndexChanged += (_, _) => { _isTx = _tabs.SelectedIndex == 0; UpdatePreview(); };
        leftPanel.Controls.Add(_tabs);

        // --- Right panel: preview ---
        var rightPanel = new Panel { Location = new Point(500, 10), Size = new Size(400, 620), BackColor = Color.FromArgb(40, 40, 55) };
        var previewTitle = new Label { Text = "Vista Previa", Location = new Point(10, 5), Size = new Size(380, 24), Font = new Font("Segoe UI", 12, FontStyle.Bold), ForeColor = Color.White };
        _preview = new PictureBox { Location = new Point(10, 35), Size = new Size(380, 440), BorderStyle = BorderStyle.None, SizeMode = PictureBoxSizeMode.Zoom, BackColor = Color.Black };
        _preview.MouseDown += Preview_MouseDown;
        _preview.MouseMove += Preview_MouseMove;
        _preview.MouseUp += Preview_MouseUp;

        var btnRefresh = new Button { Text = "Actualizar", Location = new Point(10, 485), Size = new Size(120, 30), BackColor = Color.FromArgb(60, 60, 80), ForeColor = Color.White, FlatStyle = FlatStyle.Flat };
        btnRefresh.Click += (_, _) => UpdatePreview();
        var hint = new Label { Text = "Arrastrá los elementos en el preview para moverlos", Location = new Point(10, 520), Size = new Size(380, 20), Font = new Font("Segoe UI", 8), ForeColor = Color.Gray };
        _statusLabel = new Label { Text = "", Location = new Point(10, 545), Size = new Size(380, 40), Font = new Font("Consolas", 8), ForeColor = Color.FromArgb(255, 100, 100) };

        rightPanel.Controls.AddRange(new Control[] { previewTitle, _preview, btnRefresh, hint, _statusLabel });

        // --- Bottom buttons ---
        var btnPanel = new Panel { Location = new Point(10, 635), Size = new Size(900, 40), BackColor = Color.FromArgb(30, 30, 40) };
        var btnSave = new Button { Text = "Guardar y aplicar", Location = new Point(600, 5), Size = new Size(140, 30), BackColor = Color.FromArgb(0, 120, 215), ForeColor = Color.White, FlatStyle = FlatStyle.Flat, Font = new Font("Segoe UI", 9, FontStyle.Bold) };
        var btnCancel = new Button { Text = "Cancelar", Location = new Point(750, 5), Size = new Size(90, 30), BackColor = Color.FromArgb(80, 80, 90), ForeColor = Color.White, FlatStyle = FlatStyle.Flat };
        btnSave.Click += (_, _) => Save();
        btnCancel.Click += (_, _) => Close();
        btnPanel.Controls.AddRange(new Control[] { btnSave, btnCancel });

        Controls.AddRange(new Control[] { leftPanel, rightPanel, btnPanel });

        UpdatePreview();
    }

    private TabPage BuildTab(string title, PanelSettings s, bool isTx)
    {
        var page = new TabPage(title) { BackColor = Color.FromArgb(40, 40, 55) };
        int x = 10, y = 10;

        // --- Media group ---
        var gMedia = new GroupBox { Text = "Media", Location = new Point(x, y), Size = new Size(450, 140), ForeColor = Color.White };
        y = 22;
        AddLabel(gMedia, "Modo:", 10, y);
        var mode = new ComboBox { Location = new Point(140, y), Size = new Size(130, 24), DropDownStyle = ComboBoxStyle.DropDownList, BackColor = Color.FromArgb(60, 60, 75), ForeColor = Color.White };
        mode.Items.AddRange(new object[] { "image", "sensors", "combined", "clock" });
        mode.SelectedItem = s.Mode ?? "image";
        mode.SelectedIndexChanged += (_, _) => UpdatePreview();
        gMedia.Controls.Add(mode);
        if (isTx) _txMode = mode; else _fxMode = mode;
        y += 28;

        AddLabel(gMedia, "Imagen:", 10, y);
        var img = new TextBox { Location = new Point(140, y), Size = new Size(240, 24), Text = s.Image ?? "", BackColor = Color.FromArgb(60, 60, 75), ForeColor = Color.White };
        var browse = new Button { Text = "📁", Location = new Point(375, y - 2), Size = new Size(35, 28), FlatStyle = FlatStyle.Flat, BackColor = Color.FromArgb(60, 60, 80), ForeColor = Color.White };
        browse.Click += (_, _) => BrowseImage(img);
        img.TextChanged += (_, _) => UpdatePreview();
        gMedia.Controls.Add(img); gMedia.Controls.Add(browse);
        if (isTx) _txImage = img; else _fxImage = img;
        y += 28;

        AddLabel(gMedia, "Carpeta slides:", 10, y);
        var folder = new TextBox { Location = new Point(140, y), Size = new Size(240, 24), Text = s.ImageFolder ?? "", BackColor = Color.FromArgb(60, 60, 75), ForeColor = Color.White };
        var browseF = new Button { Text = "📁", Location = new Point(375, y - 2), Size = new Size(35, 28), FlatStyle = FlatStyle.Flat, BackColor = Color.FromArgb(60, 60, 80), ForeColor = Color.White };
        browseF.Click += (_, _) => BrowseFolder(folder);
        folder.TextChanged += (_, _) => UpdatePreview();
        gMedia.Controls.Add(folder); gMedia.Controls.Add(browseF);
        if (isTx) _txFolder = folder; else _fxFolder = folder;
        y += 28;

        AddLabel(gMedia, "Intervalo (s):", 10, y);
        var ss = new NumericUpDown { Location = new Point(140, y), Size = new Size(70, 24), Minimum = 0, Maximum = 60, Value = s.SlideshowSeconds, BackColor = Color.FromArgb(60, 60, 75), ForeColor = Color.White };
        ss.ValueChanged += (_, _) => UpdatePreview();
        gMedia.Controls.Add(ss);
        if (isTx) _txSlideshow = ss; else _fxSlideshow = ss;

        page.Controls.Add(gMedia);
        y = 155;

        // --- Display group ---
        var gDisp = new GroupBox { Text = "Display", Location = new Point(x, y), Size = new Size(450, 100), ForeColor = Color.White };
        y = 20;

        AddLabel(gDisp, "Brillo:", 10, y);
        var bright = new TrackBar { Location = new Point(140, y - 5), Size = new Size(200, 30), Minimum = 0, Maximum = 100, Value = s.Brightness, TickStyle = TickStyle.None };
        bright.ValueChanged += (_, _) => UpdatePreview();
        var brightLbl = new Label { Text = s.Brightness.ToString(), Location = new Point(345, y + 3), Size = new Size(40, 20), ForeColor = Color.White };
        bright.ValueChanged += (_, _) => brightLbl.Text = bright.Value.ToString();
        gDisp.Controls.Add(bright); gDisp.Controls.Add(brightLbl);
        if (isTx) _txBrightness = bright; else _fxBrightness = bright;
        y += 32;

        AddLabel(gDisp, "FPS:", 10, y);
        var fps = new NumericUpDown { Location = new Point(140, y), Size = new Size(70, 24), Minimum = 1, Maximum = 30, Value = s.Fps > 0 ? s.Fps : 2, BackColor = Color.FromArgb(60, 60, 75), ForeColor = Color.White };
        fps.ValueChanged += (_, _) => UpdatePreview();
        gDisp.Controls.Add(fps);
        if (isTx) _txFps = fps; else _fxFps = fps;
        y += 28;

        AddLabel(gDisp, "Rotación (°):", 10, y);
        var rot = new NumericUpDown { Location = new Point(140, y), Size = new Size(70, 24), Minimum = 0, Maximum = 360, Value = s.Rotation, BackColor = Color.FromArgb(60, 60, 75), ForeColor = Color.White };
        rot.ValueChanged += (_, _) => UpdatePreview();
        gDisp.Controls.Add(rot);
        if (isTx) _txRotation = rot; else _fxRotation = rot;

        page.Controls.Add(gDisp);
        y = 265;

        // --- Sensors group ---
        var gSens = new GroupBox { Text = "Sensores a mostrar", Location = new Point(x, y), Size = new Size(450, 60), ForeColor = Color.White };
        y = 22;
        var chkCpu = new CheckBox { Text = "CPU", Location = new Point(10, y), Size = new Size(55, 20), Checked = s.ShowCpu, ForeColor = Color.White };
        var chkGpu = new CheckBox { Text = "GPU", Location = new Point(75, y), Size = new Size(55, 20), Checked = s.ShowGpu, ForeColor = Color.White };
        var chkRam = new CheckBox { Text = "RAM", Location = new Point(140, y), Size = new Size(55, 20), Checked = s.ShowRam, ForeColor = Color.White };
        var chkClocks = new CheckBox { Text = "Clocks", Location = new Point(210, y), Size = new Size(70, 20), Checked = s.ShowClocks, ForeColor = Color.White };
        var chkFans = new CheckBox { Text = "Fans", Location = new Point(290, y), Size = new Size(60, 20), Checked = s.ShowFans, ForeColor = Color.White };
        var chkNames = new CheckBox { Text = "Nombres", Location = new Point(360, y), Size = new Size(80, 20), Checked = s.ShowNames, ForeColor = Color.White };
        var chkDisk = new CheckBox { Text = "Disk", Location = new Point(10, y + 22), Size = new Size(60, 20), Checked = s.ShowDisk, ForeColor = Color.White };
        var chkNet = new CheckBox { Text = "Net", Location = new Point(80, y + 22), Size = new Size(60, 20), Checked = s.ShowNetwork, ForeColor = Color.White };
        foreach (var c in new[] { chkCpu, chkGpu, chkRam, chkClocks, chkFans, chkNames, chkDisk, chkNet }) c.CheckedChanged += (_, _) => UpdatePreview();
        gSens.Controls.AddRange(new Control[] { chkCpu, chkGpu, chkRam, chkClocks, chkFans, chkNames, chkDisk, chkNet });
        if (isTx) { _txShowCpu = chkCpu; _txShowGpu = chkGpu; _txShowRam = chkRam; _txShowClocks = chkClocks; _txShowFans = chkFans; _txShowNames = chkNames; _txShowDisk = chkDisk; _txShowNet = chkNet; }
        else { _fxShowCpu = chkCpu; _fxShowGpu = chkGpu; _fxShowRam = chkRam; _fxShowClocks = chkClocks; _fxShowFans = chkFans; _fxShowNames = chkNames; _fxShowDisk = chkDisk; _fxShowNet = chkNet; }

        page.Controls.Add(gSens);
        y = 335;

        // --- Positions group ---
        var gPos = new GroupBox { Text = "Posiciones (arrastrá en el preview)", Location = new Point(x, y), Size = new Size(450, 100), ForeColor = Color.White };
        y = 20;
        AddLabel(gPos, "Título:", 10, y);
        var txX = new NumericUpDown { Location = new Point(130, y), Size = new Size(60, 24), Minimum = -1, Maximum = 9999, Value = s.TitleX, BackColor = Color.FromArgb(60, 60, 75), ForeColor = Color.White };
        var txY = new NumericUpDown { Location = new Point(200, y), Size = new Size(60, 24), Minimum = -1, Maximum = 9999, Value = s.TitleY, BackColor = Color.FromArgb(60, 60, 75), ForeColor = Color.White };
        txX.ValueChanged += (_, _) => UpdatePreview();
        txY.ValueChanged += (_, _) => UpdatePreview();
        gPos.Controls.Add(txX); gPos.Controls.Add(txY);
        if (isTx) { _txTitleX = txX; _txTitleY = txY; } else { _fxTitleX = txX; _fxTitleY = txY; }
        y += 26;
        AddLabel(gPos, "Sensores:", 10, y);
        var sxX = new NumericUpDown { Location = new Point(130, y), Size = new Size(60, 24), Minimum = -1, Maximum = 9999, Value = s.SensorX, BackColor = Color.FromArgb(60, 60, 75), ForeColor = Color.White };
        var sxY = new NumericUpDown { Location = new Point(200, y), Size = new Size(60, 24), Minimum = -1, Maximum = 9999, Value = s.SensorY, BackColor = Color.FromArgb(60, 60, 75), ForeColor = Color.White };
        sxX.ValueChanged += (_, _) => UpdatePreview();
        sxY.ValueChanged += (_, _) => UpdatePreview();
        gPos.Controls.Add(sxX); gPos.Controls.Add(sxY);
        if (isTx) { _txSensorX = sxX; _txSensorY = sxY; } else { _fxSensorX = sxX; _fxSensorY = sxY; }
        y += 26;
        AddLabel(gPos, "Reloj:", 10, y);
        var cxX = new NumericUpDown { Location = new Point(130, y), Size = new Size(60, 24), Minimum = -1, Maximum = 9999, Value = s.ClockX, BackColor = Color.FromArgb(60, 60, 75), ForeColor = Color.White };
        var cxY = new NumericUpDown { Location = new Point(200, y), Size = new Size(60, 24), Minimum = -1, Maximum = 9999, Value = s.ClockY, BackColor = Color.FromArgb(60, 60, 75), ForeColor = Color.White };
        cxX.ValueChanged += (_, _) => UpdatePreview();
        cxY.ValueChanged += (_, _) => UpdatePreview();
        gPos.Controls.Add(cxX); gPos.Controls.Add(cxY);
        if (isTx) { _txClockX = cxX; _txClockY = cxY; } else { _fxClockX = cxX; _fxClockY = cxY; }

        page.Controls.Add(gPos);

        return page;
    }

    private void AddLabel(Control parent, string text, int x, int y, bool bold = false)
    {
        var lbl = new Label { Text = text, Location = new Point(x, y + 3), Size = new Size(125, 20), ForeColor = Color.White };
        if (bold) lbl.Font = new Font("Segoe UI", 9, FontStyle.Bold);
        parent.Controls.Add(lbl);
    }

    private void BrowseImage(TextBox target)
    {
        using var dlg = new OpenFileDialog { Filter = "Images/Video|*.png;*.jpg;*.jpeg;*.bmp;*.gif;*.mp4;*.avi;*.mkv;*.mov;*.webm|All|*.*" };
        if (dlg.ShowDialog() == DialogResult.OK) { target.Text = dlg.FileName; UpdatePreview(); }
    }

    private void BrowseFolder(TextBox target)
    {
        using var dlg = new FolderBrowserDialog();
        if (dlg.ShowDialog() == DialogResult.OK) { target.Text = dlg.SelectedPath; UpdatePreview(); }
    }

    // --- Drag and drop on preview ---
    private (int w, int h) GetPanelSize() => _isTx ? (462, 1920) : (240, 240);

    private (int x, int y) GetElemPos(string elem, PanelSettings s, int w, int h)
    {
        int tx = s.TitleX >= 0 ? s.TitleX : 24;
        int ty = s.TitleY >= 0 ? s.TitleY : Math.Max(40, h / 8);
        int sx = s.SensorX >= 0 ? s.SensorX : 24;
        int sy = s.SensorY >= 0 ? s.SensorY : Math.Max(120, h / 2);
        int cx = s.ClockX >= 0 ? s.ClockX : 24;
        int cy = s.ClockY >= 0 ? s.ClockY : Math.Max(80, h / 4);
        return elem switch { "title" => (tx, ty), "sensors" => (sx, sy), "clock" => (cx, cy), _ => (0, 0) };
    }

    private (int imgX, int imgY) PictureBoxToImage(int mx, int my)
    {
        var (w, h) = GetPanelSize();
        if (_preview.Image == null) return (mx, my);
        double scale = Math.Min((double)_preview.Width / w, (double)_preview.Height / h);
        int offX = (int)((_preview.Width - w * scale) / 2);
        int offY = (int)((_preview.Height - h * scale) / 2);
        return (Math.Max(0, Math.Min(w, (int)((mx - offX) / scale))), Math.Max(0, Math.Min(h, (int)((my - offY) / scale))));
    }

    private string? FindNearestElement(int mx, int my)
    {
        var (w, h) = GetPanelSize();
        var s = GetCurrentSettings();
        string[] elems = { "title", "clock", "sensors" };
        string? best = null;
        double bestDist = 50;
        foreach (var elem in elems)
        {
            var (ex, ey) = GetElemPos(elem, s, w, h);
            double scale = Math.Min((double)_preview.Width / w, (double)_preview.Height / h);
            int offX = (int)((_preview.Width - w * scale) / 2);
            int offY = (int)((_preview.Height - h * scale) / 2);
            int px = (int)(ex * scale + offX);
            int py = (int)(ey * scale + offY);
            double dist = Math.Sqrt((mx - px) * (mx - px) + (my - py) * (my - py));
            if (dist < bestDist) { bestDist = dist; best = elem; }
        }
        return best;
    }

    private void Preview_MouseDown(object? sender, MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Left) return;
        var elem = FindNearestElement(e.X, e.Y);
        if (elem == null) return;
        _dragElement = elem;
        var (w, h) = GetPanelSize();
        var s = GetCurrentSettings();
        var (ex, ey) = GetElemPos(elem, s, w, h);
        double scale = Math.Min((double)_preview.Width / w, (double)_preview.Height / h);
        int offX = (int)((_preview.Width - w * scale) / 2);
        int offY = (int)((_preview.Height - h * scale) / 2);
        _dragOffsetX = (int)(e.X - (ex * scale + offX));
        _dragOffsetY = (int)(e.Y - (ey * scale + offY));
    }

    private void Preview_MouseMove(object? sender, MouseEventArgs e)
    {
        if (_dragElement == null) return;
        var (ix, iy) = PictureBoxToImage(e.X - _dragOffsetX, e.Y - _dragOffsetY);

        var (txX, txY, sxX, sxY, cxX, cxY) = _isTx
            ? (_txTitleX, _txTitleY, _txSensorX, _txSensorY, _txClockX, _txClockY)
            : (_fxTitleX, _fxTitleY, _fxSensorX, _fxSensorY, _fxClockX, _fxClockY);

        if (_dragElement == "title") { txX.Value = ix; txY.Value = iy; }
        else if (_dragElement == "sensors") { sxX.Value = ix; sxY.Value = iy; }
        else if (_dragElement == "clock") { cxX.Value = ix; cxY.Value = iy; }

        UpdatePreview();
    }

    private void Preview_MouseUp(object? sender, MouseEventArgs e) => _dragElement = null;

    private PanelSettings GetCurrentTxSettings() => new PanelSettings
    {
        Mode = _txMode.SelectedItem?.ToString() ?? "image",
        Image = string.IsNullOrWhiteSpace(_txImage.Text) ? null : _txImage.Text,
        ImageFolder = string.IsNullOrWhiteSpace(_txFolder.Text) ? null : _txFolder.Text,
        Brightness = (int)_txBrightness.Value,
        Fps = (int)_txFps.Value,
        Rotation = (int)_txRotation.Value,
        SlideshowSeconds = (int)_txSlideshow.Value,
        TitleX = (int)_txTitleX.Value,
        TitleY = (int)_txTitleY.Value,
        SensorX = (int)_txSensorX.Value,
        SensorY = (int)_txSensorY.Value,
        ClockX = (int)_txClockX.Value,
        ClockY = (int)_txClockY.Value,
        ShowCpu = _txShowCpu.Checked,
        ShowGpu = _txShowGpu.Checked,
        ShowRam = _txShowRam.Checked,
        ShowClocks = _txShowClocks.Checked,
        ShowFans = _txShowFans.Checked,
        ShowNames = _txShowNames.Checked,
        ShowDisk = _txShowDisk.Checked,
        ShowNetwork = _txShowNet.Checked,
    };

    private PanelSettings GetCurrentFxSettings() => new PanelSettings
    {
        Mode = _fxMode.SelectedItem?.ToString() ?? "image",
        Image = string.IsNullOrWhiteSpace(_fxImage.Text) ? null : _fxImage.Text,
        ImageFolder = string.IsNullOrWhiteSpace(_fxFolder.Text) ? null : _fxFolder.Text,
        Brightness = (int)_fxBrightness.Value,
        Fps = (int)_fxFps.Value,
        Rotation = (int)_fxRotation.Value,
        SlideshowSeconds = (int)_fxSlideshow.Value,
        TitleX = (int)_fxTitleX.Value,
        TitleY = (int)_fxTitleY.Value,
        SensorX = (int)_fxSensorX.Value,
        SensorY = (int)_fxSensorY.Value,
        ClockX = (int)_fxClockX.Value,
        ClockY = (int)_fxClockY.Value,
        ShowCpu = _fxShowCpu.Checked,
        ShowGpu = _fxShowGpu.Checked,
        ShowRam = _fxShowRam.Checked,
        ShowClocks = _fxShowClocks.Checked,
        ShowFans = _fxShowFans.Checked,
        ShowNames = _fxShowNames.Checked,
        ShowDisk = _fxShowDisk.Checked,
        ShowNetwork = _fxShowNet.Checked,
    };

    private PanelSettings GetCurrentSettings() => _isTx ? GetCurrentTxSettings() : GetCurrentFxSettings();

    private void UpdatePreview()
    {
        try
        {
            var settings = GetCurrentSettings();
            int w = _isTx ? 462 : 240;
            int h = _isTx ? 1920 : 240;
            int rot = settings.Rotation;

            _statusLabel.Text = $"img={settings.Image ?? "(none)"}\nrot={rot} (nud={(_isTx ? _txRotation.Value : _fxRotation.Value)}) mode={settings.Mode}";

            SKBitmap? bg = null;
            if (settings.Image != null && File.Exists(settings.Image))
            {
                var ext = Path.GetExtension(settings.Image).ToLowerInvariant();
                if (ext == ".gif")
                {
                    try
                    {
                        using var gif = System.Drawing.Image.FromFile(settings.Image);
                        using var memStream = new System.IO.MemoryStream();
                        gif.Save(memStream, System.Drawing.Imaging.ImageFormat.Png);
                        memStream.Position = 0;
                        using var skData = SkiaSharp.SKData.Create(memStream);
                        using var skImg = SkiaSharp.SKImage.FromEncodedData(skData);
                        bg = new SkiaSharp.SKBitmap(skImg.Width, skImg.Height);
                        using var canvas = new SkiaSharp.SKCanvas(bg);
                        canvas.DrawImage(skImg, 0, 0);
                    }
                    catch { bg = null; }
                }
                else if (ext == ".mp4" || ext == ".avi" || ext == ".mkv" || ext == ".mov" || ext == ".webm")
                    bg = null;
                else
                    bg = SKBitmap.Decode(settings.Image);
            }

            string? sensorText = settings.Mode == "sensors" || settings.Mode == "combined" ? "CPU 45°C 30%\nGPU 50°C 0%\nRAM 13/15 GB" : null;
            var jpeg = FrameRenderer.Render(w, h, $"PREVIEW rot={rot}", rot, bg, sensorText,
                settings.TitleX, settings.TitleY, settings.SensorX, settings.SensorY, settings.ClockX, settings.ClockY);

            using var ms = new MemoryStream(jpeg);
            using var tmpImg = Image.FromStream(ms);
            var newImg = new Bitmap(tmpImg);
            var old = _preview.Image;
            _preview.Image = newImg;
            old?.Dispose();
            bg?.Dispose();
            _preview.Refresh();
        }
        catch (Exception ex)
        {
            _preview.Image = null;
            _statusLabel.Text = $"ERROR: {ex.Message}";
            _statusLabel.ForeColor = Color.Red;
        }
    }

    private void Save()
    {
        _config.Tx = GetCurrentTxSettings();
        _config.Fx = GetCurrentFxSettings();
        _config.Save(_configPath);
        ConfigSaved?.Invoke();
        MessageBox.Show("Configuración guardada y aplicada.", "Guardado", MessageBoxButtons.OK, MessageBoxIcon.Information);
        Close();
    }
}