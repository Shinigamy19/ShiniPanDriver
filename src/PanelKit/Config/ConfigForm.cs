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
    private NumericUpDown _txBrightness = new();
    private NumericUpDown _txFps = new();
    private NumericUpDown _txRotation = new();
    private NumericUpDown _txSlideshow = new();
    private NumericUpDown _txTitleX = new(), _txTitleY = new();
    private NumericUpDown _txSensorX = new(), _txSensorY = new();
    private NumericUpDown _txClockX = new(), _txClockY = new();
    private CheckBox _txShowCpu = new(), _txShowGpu = new(), _txShowRam = new();
    private CheckBox _txShowClocks = new(), _txShowFans = new(), _txShowNames = new();

    // FX controls
    private ComboBox _fxMode = new();
    private TextBox _fxImage = new();
    private TextBox _fxFolder = new();
    private NumericUpDown _fxBrightness = new();
    private NumericUpDown _fxFps = new();
    private NumericUpDown _fxRotation = new();
    private NumericUpDown _fxSlideshow = new();
    private NumericUpDown _fxTitleX = new(), _fxTitleY = new();
    private NumericUpDown _fxSensorX = new(), _fxSensorY = new();
    private NumericUpDown _fxClockX = new(), _fxClockY = new();
    private CheckBox _fxShowCpu = new(), _fxShowGpu = new(), _fxShowRam = new();
    private CheckBox _fxShowClocks = new(), _fxShowFans = new(), _fxShowNames = new();

    private TabControl _tabs = new();

    // Drag state
    private string? _dragElement;
    private int _dragOffsetX, _dragOffsetY;

    public event Action? ConfigSaved;

    public ConfigForm(string configPath)
    {
        _configPath = configPath;
        _config = AppConfig.Load(configPath);

        Text = "PanelKit - Configuración Visual";
        Size = new Size(820, 620);
        FormBorderStyle = FormBorderStyle.FixedSingle;
        MaximizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = Color.FromArgb(245, 245, 250);

        var toolTip = new ToolTip { AutoPopDelay = 5000, InitialDelay = 500, ReshowDelay = 200 };

        // --- Left: tabs with settings ---
        _tabs = new TabControl { Location = new Point(10, 10), Size = new Size(480, 520) };
        _tabs.TabPages.Add(BuildTab("TX916 (Gabinete)", _config.Tx, true, toolTip));
        _tabs.TabPages.Add(BuildTab("FX360 (Water)", _config.Fx, false, toolTip));
        _tabs.SelectedIndexChanged += (_, _) => { _isTx = _tabs.SelectedIndex == 0; UpdatePreview(); };

        // --- Right: preview ---
        var previewLabel = new Label { Text = "Vista previa", Location = new Point(500, 10), Size = new Size(300, 22), Font = new Font("Segoe UI", 10, FontStyle.Bold), ForeColor = Color.FromArgb(50, 50, 80) };
        _preview = new PictureBox { Location = new Point(500, 35), Size = new Size(300, 340), BorderStyle = BorderStyle.FixedSingle, SizeMode = PictureBoxSizeMode.Zoom, BackColor = Color.Black, Cursor = Cursors.Cross };
        _preview.MouseDown += Preview_MouseDown;
        _preview.MouseMove += Preview_MouseMove;
        _preview.MouseUp += Preview_MouseUp;

        var btnRefresh = new Button { Text = "Actualizar preview", Location = new Point(500, 385), Size = new Size(140, 28) };
        btnRefresh.Click += (_, _) => UpdatePreview();
        var hint = new Label { Text = "Arrastrá los elementos en el preview para moverlos. Posiciones: -1 = auto.", Location = new Point(500, 420), Size = new Size(300, 30), Font = new Font("Segoe UI", 8), ForeColor = Color.Gray };

        _statusLabel = new Label { Text = "", Location = new Point(500, 455), Size = new Size(300, 40), Font = new Font("Consolas", 8), ForeColor = Color.DarkRed };

        // --- Bottom buttons ---
        var btnSave = new Button { Text = "Guardar y aplicar", Location = new Point(520, 540), Size = new Size(130, 32), BackColor = Color.FromArgb(30, 140, 255), ForeColor = Color.White, FlatStyle = FlatStyle.Flat };
        var btnCancel = new Button { Text = "Cancelar", Location = new Point(660, 540), Size = new Size(90, 32) };
        btnSave.Click += (_, _) => Save();
        btnCancel.Click += (_, _) => Close();

        Controls.AddRange(new Control[] { _tabs, previewLabel, _preview, btnRefresh, hint, _statusLabel, btnSave, btnCancel });

        UpdatePreview();
    }

    private TabPage BuildTab(string title, PanelSettings s, bool isTx, ToolTip tip)
    {
        var page = new TabPage(title);
        int x = 10, y = 10;

        // --- Media group ---
        var gMedia = new GroupBox { Text = "Media", Location = new Point(x, y), Size = new Size(450, 130) };
        y = 20;

        AddLabel(gMedia, "Modo:", 10, y);
        var mode = new ComboBox { Location = new Point(130, y), Size = new Size(120, 24), DropDownStyle = ComboBoxStyle.DropDownList };
        mode.Items.AddRange(new object[] { "image", "sensors", "combined", "clock" });
        mode.SelectedItem = s.Mode ?? "image";
        tip.SetToolTip(mode, "image=imagen de fondo, sensors=datos de sensores, combined=ambos, clock=solo reloj");
        gMedia.Controls.Add(mode);
        if (isTx) _txMode = mode; else _fxMode = mode;
        y += 28;

        AddLabel(gMedia, "Imagen:", 10, y);
        var img = new TextBox { Location = new Point(130, y), Size = new Size(230, 24), Text = s.Image ?? "" };
        var browse = new Button { Text = "...", Location = new Point(365, y - 2), Size = new Size(30, 28) };
        browse.Click += (_, _) => BrowseImage(img);
        img.TextChanged += (_, _) => UpdatePreview();
        gMedia.Controls.Add(img); gMedia.Controls.Add(browse);
        if (isTx) _txImage = img; else _fxImage = img;
        y += 28;

        AddLabel(gMedia, "Carpeta slides:", 10, y);
        var folder = new TextBox { Location = new Point(130, y), Size = new Size(230, 24), Text = s.ImageFolder ?? "" };
        var browseF = new Button { Text = "...", Location = new Point(365, y - 2), Size = new Size(30, 28) };
        browseF.Click += (_, _) => BrowseFolder(folder);
        folder.TextChanged += (_, _) => UpdatePreview();
        gMedia.Controls.Add(folder); gMedia.Controls.Add(browseF);
        if (isTx) _txFolder = folder; else _fxFolder = folder;
        y += 28;

        AddLabel(gMedia, "Intervalo (s):", 10, y);
        var ss = new NumericUpDown { Location = new Point(130, y), Size = new Size(70, 24), Minimum = 0, Maximum = 60, Value = s.SlideshowSeconds };
        ss.ValueChanged += (_, _) => UpdatePreview();
        gMedia.Controls.Add(ss);
        if (isTx) _txSlideshow = ss; else _fxSlideshow = ss;

        page.Controls.Add(gMedia);
        y = 150;

        // --- Display group ---
        var gDisp = new GroupBox { Text = "Display", Location = new Point(x, y), Size = new Size(450, 110) };
        y = 20;

        AddLabel(gDisp, "Brillo:", 10, y);
        var bright = new NumericUpDown { Location = new Point(130, y), Size = new Size(70, 24), Minimum = 0, Maximum = 100, Value = s.Brightness };
        bright.ValueChanged += (_, _) => UpdatePreview();
        gDisp.Controls.Add(bright);
        if (isTx) _txBrightness = bright; else _fxBrightness = bright;
        y += 28;

        AddLabel(gDisp, "FPS:", 10, y);
        var fps = new NumericUpDown { Location = new Point(130, y), Size = new Size(70, 24), Minimum = 1, Maximum = 30, Value = s.Fps > 0 ? s.Fps : 2 };
        fps.ValueChanged += (_, _) => UpdatePreview();
        gDisp.Controls.Add(fps);
        if (isTx) _txFps = fps; else _fxFps = fps;
        y += 28;

        AddLabel(gDisp, "Rotación (°):", 10, y);
        var rot = new NumericUpDown { Location = new Point(130, y), Size = new Size(70, 24), Minimum = 0, Maximum = 360, Value = s.Rotation };
        rot.ValueChanged += (_, _) => UpdatePreview();
        gDisp.Controls.Add(rot);
        if (isTx) _txRotation = rot; else _fxRotation = rot;

        page.Controls.Add(gDisp);
        y = 270;

        // --- Sensors group ---
        var gSens = new GroupBox { Text = "Sensores a mostrar", Location = new Point(x, y), Size = new Size(450, 70) };
        y = 20;
        var chkCpu = new CheckBox { Text = "CPU", Location = new Point(10, y), Size = new Size(60, 20), Checked = s.ShowCpu };
        var chkGpu = new CheckBox { Text = "GPU", Location = new Point(80, y), Size = new Size(60, 20), Checked = s.ShowGpu };
        var chkRam = new CheckBox { Text = "RAM", Location = new Point(150, y), Size = new Size(60, 20), Checked = s.ShowRam };
        chkCpu.CheckedChanged += (_, _) => UpdatePreview();
        chkGpu.CheckedChanged += (_, _) => UpdatePreview();
        chkRam.CheckedChanged += (_, _) => UpdatePreview();
        gSens.Controls.Add(chkCpu); gSens.Controls.Add(chkGpu); gSens.Controls.Add(chkRam);
        y += 22;
        var chkClocks = new CheckBox { Text = "Clocks", Location = new Point(10, y), Size = new Size(70, 20), Checked = s.ShowClocks };
        var chkFans = new CheckBox { Text = "Fans", Location = new Point(90, y), Size = new Size(60, 20), Checked = s.ShowFans };
        var chkNames = new CheckBox { Text = "Nombres", Location = new Point(160, y), Size = new Size(80, 20), Checked = s.ShowNames };
        chkClocks.CheckedChanged += (_, _) => UpdatePreview();
        chkFans.CheckedChanged += (_, _) => UpdatePreview();
        chkNames.CheckedChanged += (_, _) => UpdatePreview();
        gSens.Controls.Add(chkClocks); gSens.Controls.Add(chkFans); gSens.Controls.Add(chkNames);
        if (isTx) { _txShowCpu = chkCpu; _txShowGpu = chkGpu; _txShowRam = chkRam; _txShowClocks = chkClocks; _txShowFans = chkFans; _txShowNames = chkNames; }
        else { _fxShowCpu = chkCpu; _fxShowGpu = chkGpu; _fxShowRam = chkRam; _fxShowClocks = chkClocks; _fxShowFans = chkFans; _fxShowNames = chkNames; }

        page.Controls.Add(gSens);
        y = 350;

        // --- Positions group ---
        var gPos = new GroupBox { Text = "Posiciones (X,Y) — arrastrá en el preview", Location = new Point(x, y), Size = new Size(450, 95) };
        y = 20;
        AddLabel(gPos, "Título:", 10, y);
        var txX = new NumericUpDown { Location = new Point(130, y), Size = new Size(60, 24), Minimum = -1, Maximum = 9999, Value = s.TitleX };
        var txY = new NumericUpDown { Location = new Point(200, y), Size = new Size(60, 24), Minimum = -1, Maximum = 9999, Value = s.TitleY };
        txX.ValueChanged += (_, _) => UpdatePreview();
        txY.ValueChanged += (_, _) => UpdatePreview();
        gPos.Controls.Add(txX); gPos.Controls.Add(txY);
        if (isTx) { _txTitleX = txX; _txTitleY = txY; } else { _fxTitleX = txX; _fxTitleY = txY; }
        y += 25;
        AddLabel(gPos, "Sensores:", 10, y);
        var sxX = new NumericUpDown { Location = new Point(130, y), Size = new Size(60, 24), Minimum = -1, Maximum = 9999, Value = s.SensorX };
        var sxY = new NumericUpDown { Location = new Point(200, y), Size = new Size(60, 24), Minimum = -1, Maximum = 9999, Value = s.SensorY };
        sxX.ValueChanged += (_, _) => UpdatePreview();
        sxY.ValueChanged += (_, _) => UpdatePreview();
        gPos.Controls.Add(sxX); gPos.Controls.Add(sxY);
        if (isTx) { _txSensorX = sxX; _txSensorY = sxY; } else { _fxSensorX = sxX; _fxSensorY = sxY; }
        y += 25;
        AddLabel(gPos, "Reloj:", 10, y);
        var cxX = new NumericUpDown { Location = new Point(130, y), Size = new Size(60, 24), Minimum = -1, Maximum = 9999, Value = s.ClockX };
        var cxY = new NumericUpDown { Location = new Point(200, y), Size = new Size(60, 24), Minimum = -1, Maximum = 9999, Value = s.ClockY };
        cxX.ValueChanged += (_, _) => UpdatePreview();
        cxY.ValueChanged += (_, _) => UpdatePreview();
        gPos.Controls.Add(cxX); gPos.Controls.Add(cxY);
        if (isTx) { _txClockX = cxX; _txClockY = cxY; } else { _fxClockX = cxX; _fxClockY = cxY; }

        page.Controls.Add(gPos);

        // Wire remaining change events
        mode.SelectedIndexChanged += (_, _) => UpdatePreview();
        img.TextChanged += (_, _) => UpdatePreview();
        bright.ValueChanged += (_, _) => UpdatePreview();
        fps.ValueChanged += (_, _) => UpdatePreview();
        rot.ValueChanged += (_, _) => UpdatePreview();
        ss.ValueChanged += (_, _) => UpdatePreview();
        folder.TextChanged += (_, _) => UpdatePreview();

        return page;
    }

    private void AddLabel(Control parent, string text, int x, int y, bool bold = false)
    {
        var lbl = new Label { Text = text, Location = new Point(x, y + 3), Size = new Size(120, 20) };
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

    private PanelSettings GetCurrentSettings() => _isTx ? GetCurrentTxSettings() : GetCurrentFxSettings();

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
    };

    private void UpdatePreview()
    {
        try
        {
            var settings = _isTx ? GetCurrentTxSettings() : GetCurrentFxSettings();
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