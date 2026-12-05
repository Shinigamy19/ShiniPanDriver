using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using SkiaSharp;
using PanelKit.Config;
using PanelKit.Rendering;

namespace PanelKit.Config;

public class ConfigForm : Form
{
    private readonly string _configPath;
    private AppConfig _config;
    private PanelSettings _tx;
    private PanelSettings _fx;
    private bool _isTx = true;
    private string _section = "media";

    // Layout panels
    private readonly Panel _leftPanel = new();
    private readonly Panel _rightPanel = new();
    private readonly PictureBox _preview = new();
    private readonly Label _statusLabel = new();

    // Top bar
    private readonly Button _btnTx = new();
    private readonly Button _btnFx = new();
    private readonly Button _btnMedia = new();
    private readonly Button _btnSensor = new();
    private readonly Button _btnSlide = new();
    private readonly Button _btnDevice = new();

    // Active controls (rebuilt per section/device)
    private ComboBox? _mode;
    private TextBox? _imageBox;
    private TextBox? _folderBox;
    private ListBox? _fileList;
    private TrackBar? _brightness;
    private Label? _brightnessValue;
    private NumericUpDown? _fps;
    private NumericUpDown? _rotation;
    private NumericUpDown? _interval;
    private CheckBox? _chkCpu, _chkGpu, _chkRam, _chkClocks, _chkFans, _chkNames, _chkDisk, _chkNet;
    private NumericUpDown? _titleX, _titleY, _sensorX, _sensorY, _clockX, _clockY;
    private TextBox? _deviceInfo;

    // Drag state
    private string? _dragElement;
    private int _dragOffsetX, _dragOffsetY;

    public event Action? ConfigSaved;

    private PanelSettings Cur => _isTx ? _tx : _fx;

    public ConfigForm(string configPath)
    {
        _configPath = configPath;
        _config = AppConfig.Load(configPath);
        _tx = _config.Tx ?? new PanelSettings();
        _fx = _config.Fx ?? new PanelSettings();

        Text = "PanelKit - Editor de Pantallas";
        Size = new Size(1160, 770);
        FormBorderStyle = FormBorderStyle.FixedSingle;
        MaximizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = Color.FromArgb(24, 24, 32);
        ForeColor = Color.White;
        Font = new Font("Segoe UI", 9);

        BuildTopBar();

        // Left panel: file/list browser
        _leftPanel.Location = new Point(10, 54);
        _leftPanel.Size = new Size(250, 640);
        _leftPanel.BackColor = Color.FromArgb(32, 32, 44);

        // Center: preview
        _preview.Location = new Point(270, 54);
        _preview.Size = new Size(440, 640);
        _preview.SizeMode = PictureBoxSizeMode.Zoom;
        _preview.BackColor = Color.Black;
        _preview.MouseDown += Preview_MouseDown;
        _preview.MouseMove += Preview_MouseMove;
        _preview.MouseUp += Preview_MouseUp;

        // Right panel: settings
        _rightPanel.Location = new Point(720, 54);
        _rightPanel.Size = new Size(430, 640);
        _rightPanel.BackColor = Color.FromArgb(32, 32, 44);

        // Bottom status bar
        var statusBar = new Panel { Location = new Point(0, 700), Size = new Size(1160, 60), BackColor = Color.FromArgb(16, 16, 22) };
        _statusLabel = new Label { Text = "", Location = new Point(10, 8), Size = new Size(1140, 44), Font = new Font("Consolas", 9), ForeColor = Color.FromArgb(120, 200, 120) };
        statusBar.Controls.Add(_statusLabel);

        Controls.AddRange(new Control[] { _leftPanel, _preview, _rightPanel, statusBar });

        SetSection("media");
        UpdatePreview();
    }

    // ---------- Top bar ----------

    private void BuildTopBar()
    {
        var topBar = new Panel { Location = new Point(0, 0), Size = new Size(1160, 46), BackColor = Color.FromArgb(16, 16, 22) };

        var title = new Label { Text = "PanelKit Editor", Location = new Point(10, 13), Size = new Size(130, 22), Font = new Font("Segoe UI", 10, FontStyle.Bold), ForeColor = Color.White };
        topBar.Controls.Add(title);

        // Device selector
        StyleSectionButton(_btnTx, "TX916 Gabinete", 150, 9, 140);
        StyleSectionButton(_btnFx, "FX360 Water", 295, 9, 130);
        _btnTx.Click += (_, _) => SetDevice(true);
        _btnFx.Click += (_, _) => SetDevice(false);
        topBar.Controls.AddRange(new Control[] { _btnTx, _btnFx });

        // Section selector
        StyleSectionButton(_btnMedia, "Media", 450, 9, 85);
        StyleSectionButton(_btnSensor, "Sensor", 540, 9, 85);
        StyleSectionButton(_btnSlide, "SlideShow", 630, 9, 95);
        StyleSectionButton(_btnDevice, "Device", 730, 9, 85);
        _btnMedia.Click += (_, _) => SetSection("media");
        _btnSensor.Click += (_, _) => SetSection("sensor");
        _btnSlide.Click += (_, _) => SetSection("slideshow");
        _btnDevice.Click += (_, _) => SetSection("device");
        topBar.Controls.AddRange(new Control[] { _btnMedia, _btnSensor, _btnSlide, _btnDevice });

        // Save button (top right, like vendor tools)
        var btnSave = new Button
        {
            Text = "Save",
            Location = new Point(1050, 9),
            Size = new Size(95, 28),
            FlatStyle = FlatStyle.Flat,
            BackColor = Color.FromArgb(0, 120, 215),
            ForeColor = Color.White,
            Font = new Font("Segoe UI", 9, FontStyle.Bold),
        };
        btnSave.FlatAppearance.BorderSize = 0;
        btnSave.Click += (_, _) => Save();
        topBar.Controls.Add(btnSave);

        Controls.Add(topBar);
    }

    private void StyleSectionButton(Button b, string text, int x, int y, int w)
    {
        b.Text = text;
        b.Location = new Point(x, y);
        b.Size = new Size(w, 28);
        b.FlatStyle = FlatStyle.Flat;
        b.FlatAppearance.BorderSize = 0;
        b.ForeColor = Color.FromArgb(200, 200, 210);
        b.BackColor = Color.FromArgb(32, 32, 44);
        b.Cursor = Cursors.Hand;
    }

    private void HighlightButtons()
    {
        _btnTx.BackColor = _isTx ? Color.FromArgb(0, 120, 215) : Color.FromArgb(32, 32, 44);
        _btnFx.BackColor = !_isTx ? Color.FromArgb(0, 120, 215) : Color.FromArgb(32, 32, 44);
        _btnTx.ForeColor = _isTx ? Color.White : Color.FromArgb(200, 200, 210);
        _btnFx.ForeColor = !_isTx ? Color.White : Color.FromArgb(200, 200, 210);

        _btnMedia.BackColor = _section == "media" ? Color.FromArgb(0, 120, 215) : Color.FromArgb(32, 32, 44);
        _btnSensor.BackColor = _section == "sensor" ? Color.FromArgb(0, 120, 215) : Color.FromArgb(32, 32, 44);
        _btnSlide.BackColor = _section == "slideshow" ? Color.FromArgb(0, 120, 215) : Color.FromArgb(32, 32, 44);
        _btnDevice.BackColor = _section == "device" ? Color.FromArgb(0, 120, 215) : Color.FromArgb(32, 32, 44);
        _btnMedia.ForeColor = _section == "media" ? Color.White : Color.FromArgb(200, 200, 210);
        _btnSensor.ForeColor = _section == "sensor" ? Color.White : Color.FromArgb(200, 200, 210);
        _btnSlide.ForeColor = _section == "slideshow" ? Color.White : Color.FromArgb(200, 200, 210);
        _btnDevice.ForeColor = _section == "device" ? Color.White : Color.FromArgb(200, 200, 210);
    }

    private void SetDevice(bool isTx)
    {
        _isTx = isTx;
        HighlightButtons();
        RebuildSections();
    }

    private void SetSection(string section)
    {
        _section = section;
        HighlightButtons();
        RebuildSections();
    }

    // ---------- Section builders ----------

    private void RebuildSections()
    {
        _leftPanel.Controls.Clear();
        _rightPanel.Controls.Clear();
        _mode = null; _imageBox = null; _folderBox = null; _fileList = null;
        _brightness = null; _brightnessValue = null; _fps = null; _rotation = null; _interval = null;
        _chkCpu = _chkGpu = _chkRam = _chkClocks = _chkFans = _chkNames = _chkDisk = _chkNet = null;
        _titleX = _titleY = _sensorX = _sensorY = _clockX = _clockY = null;
        _deviceInfo = null;

        switch (_section)
        {
            case "media": BuildMediaSection(); break;
            case "sensor": BuildSensorSection(); break;
            case "slideshow": BuildSlideshowSection(); break;
            case "device": BuildDeviceSection(); break;
        }
        UpdatePreview();
    }

    private Label AddSectionLabel(Panel parent, string text, int x = 8, int y = 8)
    {
        var lbl = new Label { Text = text, Location = new Point(x, y), Size = new Size(parent.Width - 16, 22), Font = new Font("Segoe UI", 9, FontStyle.Bold), ForeColor = Color.FromArgb(140, 180, 255) };
        parent.Controls.Add(lbl);
        return lbl;
    }

    private void BuildMediaSection()
    {
        var s = Cur;

        // --- Left: file list ---
        AddSectionLabel(_leftPanel, "Archivos");
        _fileList = new ListBox
        {
            Location = new Point(8, 34),
            Size = new Size(234, 520),
            BackColor = Color.FromArgb(24, 24, 34),
            ForeColor = Color.White,
            BorderStyle = BorderStyle.FixedSingle,
        };
        _fileList.DoubleClick += (_, _) =>
        {
            if (_fileList.SelectedItem is string p && File.Exists(p)) { s.Image = p; UpdatePreview(); RefreshFileList(); }
        };
        _leftPanel.Controls.Add(_fileList);

        var btnAdd = MakeButton("Agregar archivo", 8, 562, 114, 28);
        btnAdd.Click += (_, _) => BrowseImage();
        var btnRem = MakeButton("Quitar", 128, 562, 114, 28);
        btnRem.Click += (_, _) => { s.Image = null; RefreshFileList(); UpdatePreview(); };
        _leftPanel.Controls.AddRange(new Control[] { btnAdd, btnRem });

        RefreshFileList();

        // --- Right: image settings ---
        AddSectionLabel(_rightPanel, "Ajustes de imagen");
        int y = 38;

        AddRightLabel("Modo:", 12, y);
        _mode = new ComboBox { Location = new Point(130, y), Size = new Size(160, 24), DropDownStyle = ComboBoxStyle.DropDownList, BackColor = Color.FromArgb(24, 24, 34), ForeColor = Color.White };
        _mode.Items.AddRange(new object[] { "image", "sensors", "combined", "clock" });
        _mode.SelectedItem = s.Mode ?? "image";
        _mode.SelectedIndexChanged += (_, _) => { s.Mode = _mode.SelectedItem?.ToString() ?? "image"; UpdatePreview(); };
        _rightPanel.Controls.Add(_mode);
        y += 34;

        AddRightLabel("Archivo:", 12, y);
        _imageBox = new TextBox { Location = new Point(130, y), Size = new Size(230, 24), Text = s.Image ?? "", BackColor = Color.FromArgb(24, 24, 34), ForeColor = Color.White, ReadOnly = true };
        var browseImg = MakeButton("...", 366, y - 2, 32, 28);
        browseImg.Click += (_, _) => BrowseImage();
        _imageBox.TextChanged += (_, _) => { s.Image = string.IsNullOrWhiteSpace(_imageBox.Text) ? null : _imageBox.Text; UpdatePreview(); };
        _rightPanel.Controls.AddRange(new Control[] { _imageBox, browseImg });
        y += 40;

        AddRightLabel("Brillo:", 12, y);
        _brightness = new TrackBar { Location = new Point(130, y - 6), Size = new Size(200, 30), Minimum = 0, Maximum = 100, Value = Math.Max(0, Math.Min(100, s.Brightness)), TickStyle = TickStyle.None };
        _brightnessValue = new Label { Text = s.Brightness.ToString(), Location = new Point(340, y + 2), Size = new Size(50, 20), ForeColor = Color.White };
        _brightness.ValueChanged += (_, _) => { s.Brightness = _brightness.Value; if (_brightnessValue != null) _brightnessValue.Text = _brightness.Value.ToString(); };
        _rightPanel.Controls.AddRange(new Control[] { _brightness, _brightnessValue });
        y += 44;

        AddRightLabel("FPS:", 12, y);
        _fps = MakeNum(130, y, 1, 30, s.Fps > 0 ? s.Fps : 2);
        _fps.ValueChanged += (_, _) => s.Fps = (int)_fps.Value;
        _rightPanel.Controls.Add(_fps);
        y += 34;

        AddRightLabel("Rotación (°):", 12, y);
        _rotation = MakeNum(130, y, 0, 360, s.Rotation);
        _rotation.ValueChanged += (_, _) => { s.Rotation = (int)_rotation.Value; UpdatePreview(); };
        _rightPanel.Controls.Add(_rotation);
        y += 44;

        var hint = new Label { Text = "Doble clic en un archivo para usarlo.\nArrastrá los elementos en el preview para moverlos.", Location = new Point(130, y), Size = new Size(280, 44), Font = new Font("Segoe UI", 8), ForeColor = Color.Gray };
        _rightPanel.Controls.Add(hint);
    }

    private void BuildSensorSection()
    {
        var s = Cur;

        // --- Left: sensor toggles ---
        AddSectionLabel(_leftPanel, "Sensores a mostrar");
        int y = 38;
        _chkCpu = MakeCheck("CPU", 12, y, s.ShowCpu); y += 26;
        _chkGpu = MakeCheck("GPU", 12, y, s.ShowGpu); y += 26;
        _chkRam = MakeCheck("RAM", 12, y, s.ShowRam); y += 26;
        _chkClocks = MakeCheck("Clocks", 12, y, s.ShowClocks); y += 26;
        _chkFans = MakeCheck("Fans", 12, y, s.ShowFans); y += 26;
        _chkNames = MakeCheck("Nombres de componente", 12, y, s.ShowNames); y += 26;
        _chkDisk = MakeCheck("Disco", 12, y, s.ShowDisk); y += 26;
        _chkNet = MakeCheck("Red", 12, y, s.ShowNetwork);
        _chkCpu.CheckedChanged += (_, _) => { s.ShowCpu = _chkCpu.Checked; UpdatePreview(); };
        _chkGpu.CheckedChanged += (_, _) => { s.ShowGpu = _chkGpu.Checked; UpdatePreview(); };
        _chkRam.CheckedChanged += (_, _) => { s.ShowRam = _chkRam.Checked; UpdatePreview(); };
        _chkClocks.CheckedChanged += (_, _) => { s.ShowClocks = _chkClocks.Checked; UpdatePreview(); };
        _chkFans.CheckedChanged += (_, _) => { s.ShowFans = _chkFans.Checked; UpdatePreview(); };
        _chkNames.CheckedChanged += (_, _) => { s.ShowNames = _chkNames.Checked; UpdatePreview(); };
        _chkDisk.CheckedChanged += (_, _) => { s.ShowDisk = _chkDisk.Checked; UpdatePreview(); };
        _chkNet.CheckedChanged += (_, _) => { s.ShowNetwork = _chkNet.Checked; UpdatePreview(); };
        _leftPanel.Controls.AddRange(new Control[] { _chkCpu, _chkGpu, _chkRam, _chkClocks, _chkFans, _chkNames, _chkDisk, _chkNet });

        // --- Right: positions ---
        AddSectionLabel(_rightPanel, "Posiciones (arrastrá en el preview)");
        y = 38;

        AddRightLabel("Título X:", 12, y);
        _titleX = MakeNum(130, y, -1, 9999, s.TitleX);
        AddRightLabel("Y:", 240, y);
        _titleY = MakeNum(275, y, -1, 9999, s.TitleY);
        _titleX.ValueChanged += (_, _) => s.TitleX = (int)_titleX.Value;
        _titleY.ValueChanged += (_, _) => s.TitleY = (int)_titleY.Value;
        _rightPanel.Controls.AddRange(new Control[] { _titleX, _titleY });
        y += 36;

        AddRightLabel("Sensores X:", 12, y);
        _sensorX = MakeNum(130, y, -1, 9999, s.SensorX);
        AddRightLabel("Y:", 240, y);
        _sensorY = MakeNum(275, y, -1, 9999, s.SensorY);
        _sensorX.ValueChanged += (_, _) => s.SensorX = (int)_sensorX.Value;
        _sensorY.ValueChanged += (_, _) => s.SensorY = (int)_sensorY.Value;
        _rightPanel.Controls.AddRange(new Control[] { _sensorX, _sensorY });
        y += 36;

        AddRightLabel("Reloj X:", 12, y);
        _clockX = MakeNum(130, y, -1, 9999, s.ClockX);
        AddRightLabel("Y:", 240, y);
        _clockY = MakeNum(275, y, -1, 9999, s.ClockY);
        _clockX.ValueChanged += (_, _) => s.ClockX = (int)_clockX.Value;
        _clockY.ValueChanged += (_, _) => s.ClockY = (int)_clockY.Value;
        _rightPanel.Controls.AddRange(new Control[] { _clockX, _clockY });
        y += 46;

        var hint = new Label { Text = "-1 = posición automática.\nLos valores son píxeles en la resolución real del panel.", Location = new Point(130, y), Size = new Size(280, 44), Font = new Font("Segoe UI", 8), ForeColor = Color.Gray };
        _rightPanel.Controls.Add(hint);
    }

    private void BuildSlideshowSection()
    {
        var s = Cur;

        // --- Left: folder ---
        AddSectionLabel(_leftPanel, "Carpeta de imágenes");
        int y = 38;
        _folderBox = new TextBox { Location = new Point(8, y), Size = new Size(196, 24), Text = s.ImageFolder ?? "", BackColor = Color.FromArgb(24, 24, 34), ForeColor = Color.White };
        var browseF = MakeButton("...", 208, y - 2, 36, 28);
        browseF.Click += (_, _) => BrowseFolder();
        _folderBox.TextChanged += (_, _) => { s.ImageFolder = string.IsNullOrWhiteSpace(_folderBox.Text) ? null : _folderBox.Text; RefreshFileList(); UpdatePreview(); };
        _leftPanel.Controls.AddRange(new Control[] { _folderBox, browseF });
        y += 34;

        _fileList = new ListBox
        {
            Location = new Point(8, y),
            Size = new Size(234, 480),
            BackColor = Color.FromArgb(24, 24, 34),
            ForeColor = Color.White,
            BorderStyle = BorderStyle.FixedSingle,
        };
        _leftPanel.Controls.Add(_fileList);
        RefreshFileList();

        // --- Right: interval ---
        AddSectionLabel(_rightPanel, "Ajustes de slideshow");
        y = 38;
        AddRightLabel("Intervalo (s):");
        _interval = MakeNum(130, y, 0, 60, s.SlideshowSeconds);
        _interval.ValueChanged += (_, _) => s.SlideshowSeconds = (int)_interval.Value;
        _rightPanel.Controls.Add(_interval);
        y += 44;

        var hint = new Label { Text = "El slideshow rota las imágenes de la carpeta\ncada N segundos. Requiere modo image o combined.\n\nDoble clic en un archivo de la lista para usarlo\ncomo imagen fija.", Location = new Point(130, y), Size = new Size(290, 90), Font = new Font("Segoe UI", 8), ForeColor = Color.Gray };
        _rightPanel.Controls.Add(hint);
    }

    private void BuildDeviceSection()
    {
        var s = Cur;

        // --- Left: device info ---
        AddSectionLabel(_leftPanel, "Información del dispositivo");
        int y = 38;
        string[][] info = _isTx
            ? new[]
            {
                new[] { "Modelo", "VMAX TX916" },
                new[] { "Resolución", "462 × 1920 px" },
                new[] { "Conexión", "COM8 (DLS / Serial)" },
                new[] { "Software", "Reflejo Vmax.Helper" },
            }
            : new[]
            {
                new[] { "Modelo", "ID-COOLING FX360" },
                new[] { "Resolución", "240 × 240 px" },
                new[] { "Conexión", "HID USB" },
                new[] { "Software", "Protocolo propio (32-byte header)" },
            };
        foreach (var row in info)
        {
            var k = new Label { Text = row[0], Location = new Point(12, y), Size = new Size(90, 20), ForeColor = Color.Gray };
            var v = new Label { Text = row[1], Location = new Point(106, y), Size = new Size(136, 40), ForeColor = Color.White };
            _leftPanel.Controls.AddRange(new Control[] { k, v });
            y += 34;
        }

        // --- Right: status ---
        AddSectionLabel(_rightPanel, "Estado");
        _deviceInfo = new TextBox
        {
            Location = new Point(8, 38),
            Size = new Size(414, 180),
            Multiline = true,
            ReadOnly = true,
            BackColor = Color.FromArgb(24, 24, 34),
            ForeColor = Color.FromArgb(120, 200, 120),
            Font = new Font("Consolas", 9),
            ScrollBars = ScrollBars.Vertical,
            Text = BuildDiagnostics(),
        };
        _rightPanel.Controls.Add(_deviceInfo);
    }

    private string BuildDiagnostics()
    {
        var s = Cur;
        return $"Dispositivo: {(_isTx ? "TX916 (Gabinete)" : "FX360 (Water)")}\r\n" +
               $"Modo: {s.Mode}\r\n" +
               $"Imagen: {s.Image ?? "(ninguna)"}\r\n" +
               $"Carpeta: {s.ImageFolder ?? "(ninguna)"}\r\n" +
               $"Brillo: {s.Brightness}  FPS: {s.Fps}  Rotación: {s.Rotation}°\r\n" +
               $"Slideshow: {s.SlideshowSeconds}s\r\n" +
               $"Posiciones: título=({s.TitleX},{s.TitleY}) sensores=({s.SensorX},{s.SensorY}) reloj=({s.ClockX},{s.ClockY})";
    }

    // ---------- Small control helpers ----------

    private Button MakeButton(string text, int x, int y, int w, int h)
    {
        return new Button
        {
            Text = text,
            Location = new Point(x, y),
            Size = new Size(w, h),
            FlatStyle = FlatStyle.Flat,
            BackColor = Color.FromArgb(50, 50, 66),
            ForeColor = Color.White,
            Cursor = Cursors.Hand,
        };
    }

    private NumericUpDown MakeNum(int x, int y, int min, int max, int val)
    {
        return new NumericUpDown
        {
            Location = new Point(x, y),
            Size = new Size(70, 24),
            Minimum = min,
            Maximum = max,
            Value = Math.Max(min, Math.Min(max, val)),
            BackColor = Color.FromArgb(24, 24, 34),
            ForeColor = Color.White,
        };
    }

    private CheckBox MakeCheck(string text, int x, int y, bool isChecked)
    {
        return new CheckBox { Text = text, Location = new Point(x, y), Size = new Size(220, 20), Checked = isChecked, ForeColor = Color.White };
    }

    private void AddRightLabel(string text, int x = 12, int y = 0)
    {
        var lbl = new Label { Text = text, Location = new Point(x, y + 3), Size = new Size(115, 20), ForeColor = Color.FromArgb(200, 200, 210) };
        _rightPanel.Controls.Add(lbl);
    }

    private void RefreshFileList()
    {
        if (_fileList == null) return;
        _fileList.Items.Clear();
        var s = Cur;
        if (s.Image != null && File.Exists(s.Image)) _fileList.Items.Add(s.Image);
        if (s.ImageFolder != null && Directory.Exists(s.ImageFolder))
        {
            try
            {
                var exts = new[] { "*.png", "*.jpg", "*.jpeg", "*.bmp", "*.gif" };
                var files = exts.SelectMany(e => Directory.EnumerateFiles(s.ImageFolder, e)).Take(200);
                foreach (var f in files) if (f != s.Image) _fileList.Items.Add(f);
            }
            catch { }
        }
    }

    private void BrowseImage()
    {
        using var dlg = new OpenFileDialog { Filter = "Images/Video|*.png;*.jpg;*.jpeg;*.bmp;*.gif;*.mp4;*.avi;*.mkv;*.mov;*.webm|All|*.*" };
        if (dlg.ShowDialog() == DialogResult.OK)
        {
            Cur.Image = dlg.FileName;
            if (_imageBox != null) _imageBox.Text = dlg.FileName;
            RefreshFileList();
            UpdatePreview();
        }
    }

    private void BrowseFolder()
    {
        using var dlg = new FolderBrowserDialog();
        if (dlg.ShowDialog() == DialogResult.OK)
        {
            Cur.ImageFolder = dlg.SelectedPath;
            if (_folderBox != null) _folderBox.Text = dlg.SelectedPath;
            RefreshFileList();
            UpdatePreview();
        }
    }

    // ---------- Drag and drop on preview ----------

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
        var s = Cur;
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
        var s = Cur;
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
        var s = Cur;

        if (_dragElement == "title")
        {
            s.TitleX = ix; s.TitleY = iy;
            if (_titleX != null) _titleX.Value = ix;
            if (_titleY != null) _titleY.Value = iy;
        }
        else if (_dragElement == "sensors")
        {
            s.SensorX = ix; s.SensorY = iy;
            if (_sensorX != null) _sensorX.Value = ix;
            if (_sensorY != null) _sensorY.Value = iy;
        }
        else if (_dragElement == "clock")
        {
            s.ClockX = ix; s.ClockY = iy;
            if (_clockX != null) _clockX.Value = ix;
            if (_clockY != null) _clockY.Value = iy;
        }

        UpdatePreview();
    }

    private void Preview_MouseUp(object? sender, MouseEventArgs e) => _dragElement = null;

    // ---------- Preview ----------

    private void UpdatePreview()
    {
        try
        {
            var settings = Cur;
            int w = _isTx ? 462 : 240;
            int h = _isTx ? 1920 : 240;
            int rot = settings.Rotation;

            _statusLabel.ForeColor = Color.FromArgb(120, 200, 120);
            _statusLabel.Text = $"tab={(_isTx ? "TX" : "FX")} section={_section} Img={settings.Image ?? "(none)"} rot={rot} (nud={_rotation?.Value ?? -1}) mode={settings.Mode}";

            SKBitmap? bg = null;
            if (settings.Image != null && File.Exists(settings.Image))
            {
                var ext = Path.GetExtension(settings.Image).ToLowerInvariant();
                if (ext == ".gif")
                {
                    try
                    {
                        using var gif = System.Drawing.Image.FromFile(settings.Image);
                        using var memStream = new MemoryStream();
                        gif.Save(memStream, System.Drawing.Imaging.ImageFormat.Png);
                        memStream.Position = 0;
                        using var skData = SKData.Create(memStream);
                        using var skImg = SKImage.FromEncodedData(skData);
                        bg = new SKBitmap(skImg.Width, skImg.Height);
                        using var canvas = new SKCanvas(bg);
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

            if (_deviceInfo != null) _deviceInfo.Text = BuildDiagnostics();
        }
        catch (Exception ex)
        {
            _preview.Image = null;
            _statusLabel.ForeColor = Color.FromArgb(255, 100, 100);
            _statusLabel.Text = $"ERROR: {ex.Message}";
        }
    }

    private void Save()
    {
        _config.Tx = _tx;
        _config.Fx = _fx;
        _config.Save(_configPath);
        ConfigSaved?.Invoke();
        MessageBox.Show("Configuración guardada y aplicada.", "Guardado", MessageBoxButtons.OK, MessageBoxIcon.Information);
        Close();
    }
}
