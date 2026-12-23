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
    private readonly Button _btnSlide = new();
    private readonly Button _btnDevice = new();
    private readonly Button _btnPresets = new();

    // Active controls (rebuilt per section/device)
    private ComboBox? _mode;
    private TextBox? _imageBox;
    private TextBox? _folderBox;
    private ListBox? _fileList;
    private TrackBar? _brightness;
    private Label? _brightnessValue;
    private NumericUpDown? _fps;
    private ComboBox? _quality;
    private Label? _fontLabel;
    private SKTypeface? _previewTypeface;
    private string? _previewTypefacePath;
    private TrackBar? _rotation;
    private Label? _rotationValue;
    private Label? _zoomValue;

    // Preview display: fit the whole panel, or an absolute zoom with panning.
    private bool _fitPreview = true;
    private double _previewScale = 1.0;
    private int _panX, _panY;
    private bool _panning;
    private Point _panStart;
    private ComboBox? _layout;
    private NumericUpDown? _interval;
    private CheckBox? _chkCpu, _chkGpu, _chkRam, _chkClocks, _chkFans, _chkNames, _chkDisk, _chkNet;
    private NumericUpDown? _titleX, _titleY, _sensorX, _sensorY, _clockX, _clockY;
    private CheckBox? _chkShowTitle, _chkShowClock;
    private TextBox? _deviceInfo;
    private ListBox? _placedList;
    private NumericUpDown? _placedX, _placedY, _placedW, _placedH;
    private TextBox? _placedTitle;
    private TextBox? _placedExtra;
    private RadioButton? _titleShowYes, _titleShowNo;
    private ComboBox? _placedWidget;
    private NumericUpDown? _placedSize;
    private Button? _placedColor;
    private ComboBox? _fit;

    // Preview caches: decoding the source on every drag/mouse move made the preview lag.
    private string? _bgKey;
    private SKBitmap? _bgCache;

    // Animated preview (GIF / video): one player plus a timer that repaints on frame change.
    private GifPlayer? _previewGif;
    private SKBitmap? _lastAnimFrame;
    private int _lastSnapVersion;
    // 60 Hz check, but it only repaints when a frame actually changed: slow media
    // costs nothing and fast media (25-30 fps) no longer skips frames.
    private readonly System.Windows.Forms.Timer _animTimer = new() { Interval = 16 };
    private readonly Dictionary<string, Image?> _thumbs = new(StringComparer.OrdinalIgnoreCase);

    // Thumbnail size (file list and gallery tiles), driven from the status bar.
    private int _thumbSize = 48;
    private const int ThumbMin = 32;
    private const int ThumbMax = 96;
    private Label? _thumbLabel;

    // Gallery pagination
    private FlowLayoutPanel? _gallery;
    private FlowLayoutPanel? _galleryPager;
    private int _galleryPage = 0;

    // Presets section
    private ListBox? _presetList;
    private Label? _presetInfo;
    private PanelSettings? _presetPreview; // shown in the preview without touching the config

    private static string WidgetToCombo(string widget) => widget switch
    {
        "bar" => "Barra de progreso",
        "gauge" => "Gauge circular",
        "spectrum" => "Espectro de audio",
        _ => "Texto",
    };

    private static string ComboToWidget(int index) => index switch
    {
        1 => "bar",
        2 => "gauge",
        3 => "spectrum",
        _ => "text",
    };

    // Drag state
    private string? _dragElement;
    private int _dragOffsetX, _dragOffsetY;
    private int _dragPlacedIndex = -1;
    private int _resizePlacedIndex = -1;
    private bool _dragBackground, _resizeBackground, _resizeRing;
    private NumericUpDown? _bgX, _bgY, _bgW, _bgH, _ringRadius;
    private CheckBox? _chkRing;
    private Button? _ringColorBtn;
    private bool _loadingBg, _loadingRing;

    // Decoded image elements for the preview (keyed by path + file stamp + panel size):
    // stills are cached, animated ones keep a player and the last painted frame.
    private readonly Dictionary<string, SKBitmap> _elemCache = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, GifPlayer> _elemGifs = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, SKBitmap> _lastElemFrames = new(StringComparer.OrdinalIgnoreCase);

    public event Action? ConfigSaved;

    private PanelSettings Cur => _isTx ? _tx : _fx;

    public ConfigForm(string configPath)
    {
        _configPath = configPath;
        _config = AppConfig.Load(configPath);
        _tx = _config.Tx ?? new PanelSettings();
        _fx = _config.Fx ?? new PanelSettings();

        Text = "ShiniPanDriver - Editor de Pantallas";
        // The layout is absolute and designed for a 1160x760 client area: the status
        // bar spans y=700..760. ClientSize (not Size) keeps it inside the window.
        ClientSize = new Size(1160, 760);
        FormBorderStyle = FormBorderStyle.Sizable;
        MinimumSize = Size; // never below the designed layout
        StartPosition = FormStartPosition.CenterScreen;
        KeyPreview = true; // Esc closes, Ctrl+S saves, wherever the focus is
        ResizeEnd += (_, _) => UpdatePreview(pushLive: false); // preview re-renders at the new size
        BackColor = Color.FromArgb(24, 24, 32);
        ForeColor = Color.White;
        Font = new Font("Segoe UI", 9);

        BuildTopBar();

        // Left panel: file/list browser
        _leftPanel.Location = new Point(10, 54);
        _leftPanel.Size = new Size(250, 640);
        _leftPanel.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left;
        _leftPanel.BackColor = Color.FromArgb(32, 32, 44);

        // Center: preview
        _preview.Location = new Point(270, 54);
        _preview.Size = new Size(440, 640);
        _preview.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
        _preview.SizeMode = PictureBoxSizeMode.Zoom;
        _preview.BackColor = Color.Black;
        _preview.MouseDown += Preview_MouseDown;
        _preview.MouseMove += Preview_MouseMove;
        _preview.MouseUp += Preview_MouseUp;
        // Vendor shortcut: Ctrl + wheel zooms the preview (works whether the
        // wheel lands on the form or on the picture box itself).
        _preview.MouseWheel += Preview_MouseWheel;
        MouseWheel += Preview_MouseWheel;
        _preview.AllowDrop = true;
        _preview.DragEnter += (_, e) =>
        {
            if (e.Data != null && e.Data.GetDataPresent(DataFormats.Text))
                e.Effect = DragDropEffects.Move;
        };
        _preview.DragDrop += (_, e) =>
        {
            if (e.Data == null || !e.Data.GetDataPresent(DataFormats.Text)) return;
            if (e.Data.GetData(DataFormats.Text) is not string id) return;
            if (Measurements.Find(id) == null) return;
            var (ix, iy) = PictureBoxToImage(e.X, e.Y);
            AddPlacedElement(id, ix, iy);
        };

        // Right panel: settings (scrollable: the merged section is taller than the panel)
        _rightPanel.Location = new Point(720, 54);
        _rightPanel.Size = new Size(430, 640);
        _rightPanel.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Right;
        _rightPanel.BackColor = Color.FromArgb(32, 32, 44);
        _rightPanel.AutoScroll = true;

        // Bottom status bar with always-visible preview controls
        var statusBar = new Panel { Location = new Point(0, 700), Size = new Size(1160, 60), BackColor = Color.FromArgb(16, 16, 22), Anchor = AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right };
        _statusLabel = new Label { Text = "", Location = new Point(10, 8), Size = new Size(470, 44), Font = new Font("Consolas", 9), ForeColor = Color.FromArgb(120, 200, 120) };

        var thumbCaption = new Label { Text = "Miniaturas:", Location = new Point(486, 20), AutoSize = true, ForeColor = Color.FromArgb(200, 200, 210) };
        var btnThumbOut = MakeButton("−", 560, 16, 26, 26);
        btnThumbOut.Click += (_, _) => SetThumbSize(_thumbSize - 8);
        var btnThumbIn = MakeButton("+", 590, 16, 26, 26);
        btnThumbIn.Click += (_, _) => SetThumbSize(_thumbSize + 8);
        _thumbLabel = new Label { Text = _thumbSize + " px", Location = new Point(620, 20), Size = new Size(46, 20), ForeColor = Color.White };

        var btnFit = MakeButton("Ajustar", 690, 16, 80, 26);
        btnFit.Click += (_, _) => FitPreview();
        var btnActual = MakeButton("1:1", 776, 16, 46, 26);
        btnActual.Click += (_, _) => SetZoom(1.0);
        var btnZoomOut = MakeButton("−", 828, 16, 32, 26);
        btnZoomOut.Click += (_, _) => SetZoom(PreviewScale() / 1.25);
        var btnZoomIn = MakeButton("+", 864, 16, 32, 26);
        btnZoomIn.Click += (_, _) => SetZoom(PreviewScale() * 1.25);
        _zoomValue = new Label { Text = "", Location = new Point(902, 20), Size = new Size(180, 20), ForeColor = Color.White };
        statusBar.Controls.AddRange(new Control[] { _statusLabel, thumbCaption, btnThumbOut, btnThumbIn, _thumbLabel, btnFit, btnActual, btnZoomOut, btnZoomIn, _zoomValue });

        Controls.AddRange(new Control[] { _leftPanel, _preview, _rightPanel, statusBar });

        // Push edits to the running panels at most ~15 times a second (drags fire far more often).
        _liveTimer.Tick += (_, _) =>
        {
            if (!_liveDirty) return;
            if (DateTime.Now - _lastLivePush < TimeSpan.FromMilliseconds(_liveTimer.Interval)) return;
            PushLiveNow();
        };
        _liveTimer.Start();

        // Animated preview: repaint on a new GIF/video frame or fresh sensor values.
        _animTimer.Tick += (_, _) =>
        {
            bool repaint = false;
            int snapVersion = PanelRunner.SnapshotVersion;
            if (snapVersion != _lastSnapVersion)
            {
                _lastSnapVersion = snapVersion;
                repaint = true;
            }
            if (_previewGif != null)
            {
                var frame = _previewGif.GetCurrentFrame();
                if (!ReferenceEquals(frame, _lastAnimFrame))
                {
                    _lastAnimFrame = frame;
                    repaint = true;
                }
            }
            foreach (var kv in _elemGifs)
            {
                var frame = kv.Value.GetCurrentFrame();
                if (_lastElemFrames.TryGetValue(kv.Key, out var last) && ReferenceEquals(last, frame)) continue;
                _lastElemFrames[kv.Key] = frame;
                repaint = true;
            }
            if (repaint) UpdatePreview(pushLive: false);
        };
        // Always ticking: the same timer refreshes real sensor values even with a static background.
        _animTimer.Start();

        SetSection("media");
        UpdatePreview();
        UpdateZoomLabel();
    }

    private readonly System.Windows.Forms.Timer _liveTimer = new() { Interval = 66 };
    private bool _liveDirty;
    private DateTime _lastLivePush = DateTime.MinValue;

    /// <summary>Sends the current settings to the running loop right away (leading edge);
    /// the timer coalesces the rest of a drag (trailing edge).</summary>
    private void PushLiveNow()
    {
        _lastLivePush = DateTime.Now;
        _liveDirty = false;
        PanelRunner.SetLive(Clone(_tx), Clone(_fx));
    }

    private static PanelSettings Clone(PanelSettings s) =>
        System.Text.Json.JsonSerializer.Deserialize<PanelSettings>(System.Text.Json.JsonSerializer.Serialize(s))!;

    // ---------- Top bar ----------
    private void BuildTopBar()
    {
        var topBar = new Panel { Location = new Point(0, 0), Size = new Size(1160, 46), BackColor = Color.FromArgb(16, 16, 22), Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right };

        var title = new Label { Text = "ShiniPanDriver Editor", Location = new Point(10, 13), Size = new Size(130, 22), Font = new Font("Segoe UI", 10, FontStyle.Bold), ForeColor = Color.White };
        topBar.Controls.Add(title);

        // Device selector
        StyleSectionButton(_btnTx, "TX916 Gabinete", 150, 9, 140);
        StyleSectionButton(_btnFx, "FX360 Water", 295, 9, 130);
        _btnTx.Click += (_, _) => SetDevice(true);
        _btnFx.Click += (_, _) => SetDevice(false);
        topBar.Controls.AddRange(new Control[] { _btnTx, _btnFx });

        // Section selector
        StyleSectionButton(_btnMedia, "Media", 450, 9, 85);
        StyleSectionButton(_btnSlide, "SlideShow", 540, 9, 95);
        StyleSectionButton(_btnDevice, "Pantalla", 640, 9, 95);
        StyleSectionButton(_btnPresets, "Presets", 740, 9, 95);
        _btnMedia.Click += (_, _) => SetSection("media");
        _btnSlide.Click += (_, _) => SetSection("slideshow");
        _btnDevice.Click += (_, _) => SetSection("device");
        _btnPresets.Click += (_, _) => SetSection("presets");
        topBar.Controls.AddRange(new Control[] { _btnMedia, _btnSlide, _btnDevice, _btnPresets });

        // Save the current setup as a preset from anywhere, not only in the Presets tab.
        var btnSavePreset = new Button();
        StyleSectionButton(btnSavePreset, "Guardar preset", 950, 9, 95);
        btnSavePreset.Click += (_, _) => SavePresetDialog();
        topBar.Controls.Add(btnSavePreset);

        // Save button (top right, like vendor tools)
        var btnSave = new Button
        {
            Text = "Save",
            Location = new Point(1050, 9),
            Size = new Size(95, 28),
            Anchor = AnchorStyles.Top | AnchorStyles.Right,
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
        _btnSlide.BackColor = _section == "slideshow" ? Color.FromArgb(0, 120, 215) : Color.FromArgb(32, 32, 44);
        _btnDevice.BackColor = _section == "device" ? Color.FromArgb(0, 120, 215) : Color.FromArgb(32, 32, 44);
        _btnPresets.BackColor = _section == "presets" ? Color.FromArgb(0, 120, 215) : Color.FromArgb(32, 32, 44);
        _btnMedia.ForeColor = _section == "media" ? Color.White : Color.FromArgb(200, 200, 210);
        _btnSlide.ForeColor = _section == "slideshow" ? Color.White : Color.FromArgb(200, 200, 210);
        _btnDevice.ForeColor = _section == "device" ? Color.White : Color.FromArgb(200, 200, 210);
        _btnPresets.ForeColor = _section == "presets" ? Color.White : Color.FromArgb(200, 200, 210);
    }

    private void SetDevice(bool isTx)
    {
        _isTx = isTx;
        HighlightButtons();
        RebuildSections();
    }

    private void SetSection(string section)
    {
        if (section != "presets") _presetPreview = null;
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
        _brightness = null; _brightnessValue = null; _fps = null; _quality = null; _fontLabel = null; _rotation = null; _rotationValue = null; _layout = null; _interval = null;
        _chkCpu = _chkGpu = _chkRam = _chkClocks = _chkFans = _chkNames = _chkDisk = _chkNet = null;
        _titleX = _titleY = _sensorX = _sensorY = _clockX = _clockY = null;
        _chkShowTitle = _chkShowClock = null;
        _deviceInfo = null;
        _placedList = null; _placedX = null; _placedY = null; _placedW = null; _placedH = null;
        _bgX = _bgY = _bgW = _bgH = null;
        _ringRadius = null; _chkRing = null; _ringColorBtn = null;
        _placedTitle = null; _titleShowYes = null; _titleShowNo = null; _placedWidget = null; _placedExtra = null;
        _placedSize = null; _placedColor = null; _fit = null;
        _gallery = null; _galleryPager = null; _galleryPage = 0;
        _presetList = null; _presetInfo = null;

        switch (_section)
        {
            case "media": BuildMediaSection(); break;
            case "slideshow": BuildSlideshowSection(); break;
            case "device": BuildDeviceSection(); break;
            case "presets": BuildPresetsSection(); break;
        }
        UpdatePreview();
    }

    private Label AddSectionLabel(Panel parent, string text, int x = 8, int y = 8)
    {
        var lbl = new Label { Text = text, Location = new Point(x, y), Size = new Size(parent.Width - 16, 22), Font = new Font("Segoe UI", 9, FontStyle.Bold), ForeColor = Color.FromArgb(140, 180, 255) };
        parent.Controls.Add(lbl);
        return lbl;
    }

    /// <summary>Group header in the settings panel: accent title plus a separator line.</summary>
    private void AddGroupHeader(Panel parent, string text, int y)
    {
        parent.Controls.Add(new Label
        {
            Text = text,
            Location = new Point(8, y),
            AutoSize = true,
            Font = new Font("Segoe UI", 9, FontStyle.Bold),
            ForeColor = Color.FromArgb(140, 180, 255),
        });
        parent.Controls.Add(new Panel
        {
            Location = new Point(8, y + 21),
            Size = new Size(392, 1),
            BackColor = Color.FromArgb(70, 70, 90),
        });
    }

    private void BuildMediaSection()
    {
        var s = Cur;

        // --- Left: file list ---
        AddSectionLabel(_leftPanel, "Archivos");
        _fileList = MakeFileList(new Point(8, 34), new Size(234, 520));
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
        y += 34;

        // Vendor-style background selector: Select Background + Reset
        var selectBg = MakeButton("Select Background", 130, y, 150, 28);
        selectBg.Click += (_, _) => SelectBackground();
        var resetBg = MakeButton("Reset", 286, y, 80, 28);
        resetBg.Click += (_, _) => ResetBackground();
        _rightPanel.Controls.AddRange(new Control[] { selectBg, resetBg });
        y += 40;

        AddRightLabel("Ajuste:", 12, y);
        _fit = new ComboBox { Location = new Point(130, y), Size = new Size(230, 24), DropDownStyle = ComboBoxStyle.DropDownList, BackColor = Color.FromArgb(24, 24, 34), ForeColor = Color.White };
        _fit.Items.AddRange(new object[] { "Rellenar (recorta)", "Ajustar (barras)", "Estirar" });
        _fit.SelectedIndex = s.Fit == "contain" ? 1 : s.Fit == "stretch" ? 2 : 0;
        _fit.SelectedIndexChanged += (_, _) => { s.Fit = _fit.SelectedIndex == 1 ? "contain" : _fit.SelectedIndex == 2 ? "stretch" : "cover"; UpdatePreview(); };
        _rightPanel.Controls.Add(_fit);
        y += 34;

        // Background rect: drag it in the preview, or type exact values (-1 = fills the panel).
        AddRightLabel("Fondo X:", 12, y);
        _bgX = MakeNum(80, y, -1, 9999, s.ImageX);
        AddRightLabel("Y:", 158, y);
        _bgY = MakeNum(198, y, -1, 9999, s.ImageY);
        AddRightLabel("An:", 276, y);
        _bgW = MakeNum(310, y, -1, 9999, s.ImageW);
        _bgX.ValueChanged += (_, _) => BackgroundFieldChanged();
        _bgY.ValueChanged += (_, _) => BackgroundFieldChanged();
        _bgW.ValueChanged += (_, _) => BackgroundFieldChanged();
        _rightPanel.Controls.AddRange(new Control[] { _bgX, _bgY, _bgW });
        y += 30;

        AddRightLabel("Al:", 12, y);
        _bgH = MakeNum(80, y, -1, 9999, s.ImageH);
        _bgH.ValueChanged += (_, _) => BackgroundFieldChanged();
        var btnBgReset = MakeButton("Ajustar al panel", 158, y - 2, 140, 26);
        btnBgReset.Click += (_, _) =>
        {
            s.ImageX = s.ImageY = s.ImageW = s.ImageH = -1;
            SyncBackgroundFields();
            UpdatePreview();
        };
        _rightPanel.Controls.AddRange(new Control[] { _bgH, btnBgReset });
        y += 36;

        AddRightLabel("Brillo:", 12, y);
        _brightness = new TrackBar { Location = new Point(130, y - 6), Size = new Size(200, 30), Minimum = 0, Maximum = 100, Value = Math.Max(0, Math.Min(100, s.Brightness)), TickStyle = TickStyle.None };
        _brightnessValue = new Label { Text = s.Brightness.ToString(), Location = new Point(340, y + 2), Size = new Size(50, 20), ForeColor = Color.White };
        _brightness.ValueChanged += (_, _) =>
        {
            s.Brightness = _brightness.Value;
            if (_brightnessValue != null) _brightnessValue.Text = _brightness.Value.ToString();
            UpdatePreview(); // pushes the change to the running panels
        };
        _rightPanel.Controls.AddRange(new Control[] { _brightness, _brightnessValue });
        y += 44;

        AddRightLabel("FPS:", 12, y);
        _fps = MakeNum(130, y, 1, 30, s.Fps > 0 ? s.Fps : 2);
        _fps.ValueChanged += (_, _) => s.Fps = (int)_fps.Value;
        _rightPanel.Controls.Add(_fps);
        y += 34;

        // Heavy frames make the panel fall behind: a fluid (smaller) JPEG keeps it at speed.
        AddRightLabel("Calidad:", 12, y);
        _quality = new ComboBox { Location = new Point(130, y), Size = new Size(160, 24), DropDownStyle = ComboBoxStyle.DropDownList, BackColor = Color.FromArgb(24, 24, 34), ForeColor = Color.White };
        _quality.Items.AddRange(new object[] { "Auto", "Fluida (45)", "Máxima (80)" });
        _quality.SelectedIndex = s.JpegQuality switch { 45 => 1, 80 => 2, _ => 0 };
        _quality.SelectedIndexChanged += (_, _) =>
        {
            s.JpegQuality = _quality.SelectedIndex switch { 1 => 45, 2 => 80, _ => 0 };
            UpdatePreview();
        };
        _rightPanel.Controls.Add(_quality);
        y += 34;

        AddRightLabel("Rotar pantalla:", 12, y);
        // Vendor-style: a slider with the four quarter-turn stops (0/90/180/270).
        _rotation = new TrackBar
        {
            Location = new Point(130, y - 4),
            Size = new Size(200, 30),
            Minimum = 0,
            Maximum = 3,
            TickStyle = TickStyle.TopLeft,
            TickFrequency = 1,
            Value = Math.Max(0, Math.Min(3, (int)Math.Round(s.Rotation / 90.0))),
        };
        _rotationValue = new Label
        {
            Text = s.Rotation + "°",
            Location = new Point(340, y + 2),
            Size = new Size(60, 20),
            ForeColor = Color.White,
        };
        _rotation.ValueChanged += (_, _) =>
        {
            s.Rotation = _rotation.Value * 90;
            if (_rotationValue != null) _rotationValue.Text = s.Rotation + "°";
            UpdatePreview();
        };
        _rightPanel.Controls.AddRange(new Control[] { _rotation, _rotationValue });
        y += 44;

        var hint = new Label { Text = "Doble clic en un archivo para usarlo.\nCtrl + rueda del mouse sobre el preview = zoom.", Location = new Point(130, y), Size = new Size(280, 44), Font = new Font("Segoe UI", 8), ForeColor = Color.Gray };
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

        _fileList = MakeFileList(new Point(8, y), new Size(234, 480));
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

        // --- Left: measurement gallery + sensor text toggles ---
        AddSectionLabel(_leftPanel, "Mediciones");
        _gallery = new FlowLayoutPanel
        {
            Location = new Point(4, 32),
            Size = new Size(242, 404),
            AutoScroll = true,
            BackColor = Color.FromArgb(24, 24, 34),
            Padding = new Padding(4),
        };
        foreach (var m in Measurements.All)
            _gallery.Controls.Add(MakeMeasurementTile(m));
        _leftPanel.Controls.Add(_gallery);

        // Pagination dots (vendor-style)
        _galleryPager = new FlowLayoutPanel
        {
            Location = new Point(4, 440),
            Size = new Size(242, 28),
            FlowDirection = FlowDirection.LeftToRight,
            BackColor = Color.FromArgb(24, 24, 34),
            WrapContents = false,
        };
        _leftPanel.Controls.Add(_galleryPager);
        ApplyGalleryPage();

        // Sensor text-block toggles: the legacy text overlay now lives in the same
        // section as the element gallery instead of a separate "Sensor" tab.
        AddSectionLabel(_leftPanel, "Sensores (bloque de texto)", 8, 474);
        int sy = 500;
        _chkCpu = MakeCheck("CPU", 12, sy, s.ShowCpu, 106);
        _chkGpu = MakeCheck("GPU", 130, sy, s.ShowGpu, 106); sy += 24;
        _chkRam = MakeCheck("RAM", 12, sy, s.ShowRam, 106);
        _chkClocks = MakeCheck("Clocks", 130, sy, s.ShowClocks, 106); sy += 24;
        _chkFans = MakeCheck("Fans", 12, sy, s.ShowFans, 106);
        _chkNames = MakeCheck("Nombres", 130, sy, s.ShowNames, 106); sy += 24;
        _chkDisk = MakeCheck("Disco", 12, sy, s.ShowDisk, 106);
        _chkNet = MakeCheck("Red", 130, sy, s.ShowNetwork, 106);
        _chkCpu.CheckedChanged += (_, _) => { s.ShowCpu = _chkCpu.Checked; UpdatePreview(); };
        _chkGpu.CheckedChanged += (_, _) => { s.ShowGpu = _chkGpu.Checked; UpdatePreview(); };
        _chkRam.CheckedChanged += (_, _) => { s.ShowRam = _chkRam.Checked; UpdatePreview(); };
        _chkClocks.CheckedChanged += (_, _) => { s.ShowClocks = _chkClocks.Checked; UpdatePreview(); };
        _chkFans.CheckedChanged += (_, _) => { s.ShowFans = _chkFans.Checked; UpdatePreview(); };
        _chkNames.CheckedChanged += (_, _) => { s.ShowNames = _chkNames.Checked; UpdatePreview(); };
        _chkDisk.CheckedChanged += (_, _) => { s.ShowDisk = _chkDisk.Checked; UpdatePreview(); };
        _chkNet.CheckedChanged += (_, _) => { s.ShowNetwork = _chkNet.Checked; UpdatePreview(); };
        _leftPanel.Controls.AddRange(new Control[] { _chkCpu, _chkGpu, _chkRam, _chkClocks, _chkFans, _chkNames, _chkDisk, _chkNet });

        // --- Right: elements, properties, design, diagnostics (scrollable) ---
        int y = 8;
        AddGroupHeader(_rightPanel, "Elementos en pantalla", y);
        y += 26;
        _placedList = new ListBox
        {
            Location = new Point(8, y),
            Size = new Size(396, 104),
            BackColor = Color.FromArgb(24, 24, 34),
            ForeColor = Color.White,
            BorderStyle = BorderStyle.FixedSingle,
        };
        _placedList.SelectedIndexChanged += (_, _) => LoadSelectedPlaced();
        _rightPanel.Controls.Add(_placedList);
        y += 112;

        AddRightLabel("X:", 12, y);
        _placedX = MakeNum(52, y, -1, 9999, 0);
        AddRightLabel("Y:", 130, y);
        _placedY = MakeNum(170, y, -1, 9999, 0);
        AddRightLabel("Tamaño:", 250, y);
        _placedSize = MakeNum(310, y, 0, 200, 0);
        _placedX.ValueChanged += (_, _) => UpdateSelectedPlaced();
        _placedY.ValueChanged += (_, _) => UpdateSelectedPlaced();
        _placedSize.ValueChanged += (_, _) => UpdateSelectedPlaced();
        _rightPanel.Controls.AddRange(new Control[] { _placedX, _placedY, _placedSize });
        y += 32;

        // Size of image elements (0 = the image's own size).
        AddRightLabel("Ancho:", 12, y);
        _placedW = MakeNum(72, y, 0, 9999, 0);
        AddRightLabel("Alto:", 160, y);
        _placedH = MakeNum(210, y, 0, 9999, 0);
        _placedW.ValueChanged += (_, _) => UpdateSelectedPlaced();
        _placedH.ValueChanged += (_, _) => UpdateSelectedPlaced();
        _rightPanel.Controls.AddRange(new Control[] { _placedW, _placedH });
        y += 32;

        AddRightLabel("Título:", 12, y);
        _placedTitle = new TextBox
        {
            Location = new Point(130, y),
            Size = new Size(274, 24),
            BackColor = Color.FromArgb(24, 24, 34),
            ForeColor = Color.White,
            BorderStyle = BorderStyle.FixedSingle,
        };
        _placedTitle.TextChanged += (_, _) => UpdateSelectedPlaced();
        _rightPanel.Controls.Add(_placedTitle);
        y += 32;

        // Extra per-element value: UTC offset for World Time, target date for Countdown.
        AddRightLabel("Extra:", 12, y);
        _placedExtra = new TextBox
        {
            Location = new Point(130, y),
            Size = new Size(274, 24),
            BackColor = Color.FromArgb(24, 24, 34),
            ForeColor = Color.White,
            BorderStyle = BorderStyle.FixedSingle,
        };
        _placedExtra.TextChanged += (_, _) => UpdateSelectedPlaced();
        _rightPanel.Controls.Add(_placedExtra);
        y += 32;

        AddRightLabel("Mostrar título:", 12, y);
        _titleShowYes = new RadioButton
        {
            Text = "Mostrar",
            Location = new Point(140, y - 3),
            Size = new Size(90, 22),
            ForeColor = Color.White,
            Checked = true,
        };
        _titleShowNo = new RadioButton
        {
            Text = "Ocultar",
            Location = new Point(240, y - 3),
            Size = new Size(90, 22),
            ForeColor = Color.White,
        };
        _titleShowYes.CheckedChanged += (_, _) => UpdateSelectedPlaced();
        _titleShowNo.CheckedChanged += (_, _) => UpdateSelectedPlaced();
        _rightPanel.Controls.AddRange(new Control[] { _titleShowYes, _titleShowNo });
        y += 30;

        AddRightLabel("Widget:", 12, y);
        _placedWidget = new ComboBox
        {
            Location = new Point(130, y - 3),
            Size = new Size(170, 24),
            DropDownStyle = ComboBoxStyle.DropDownList,
            BackColor = Color.FromArgb(24, 24, 34),
            ForeColor = Color.White,
        };
        _placedWidget.Items.AddRange(new object[] { "Texto", "Barra de progreso", "Gauge circular", "Espectro de audio" });
        _placedWidget.SelectedIndexChanged += (_, _) => UpdateSelectedPlaced();
        AddRightLabel("Color:", 310, y);
        _placedColor = MakeButton("", 360, y - 4, 44, 26);
        _placedColor.Click += (_, _) => PickPlacedColor();
        _rightPanel.Controls.AddRange(new Control[] { _placedWidget, _placedColor });
        y += 34;

        var btnRemove = MakeButton("Quitar elemento", 8, y, 150, 26);
        btnRemove.Click += (_, _) => RemoveSelectedPlaced();
        var btnAddImage = MakeButton("Agregar imagen...", 166, y, 150, 26);
        btnAddImage.Click += (_, _) => AddImageElement();
        _rightPanel.Controls.AddRange(new Control[] { btnRemove, btnAddImage });
        y += 38;

        AddGroupHeader(_rightPanel, "Posiciones del texto", y);
        y += 26;

        AddRightLabel("Título X:", 12, y);
        _titleX = MakeNum(130, y, -1, 9999, s.TitleX);
        AddRightLabel("Y:", 240, y);
        _titleY = MakeNum(275, y, -1, 9999, s.TitleY);
        _titleX.ValueChanged += (_, _) => s.TitleX = (int)_titleX.Value;
        _titleY.ValueChanged += (_, _) => s.TitleY = (int)_titleY.Value;
        _rightPanel.Controls.AddRange(new Control[] { _titleX, _titleY });
        y += 32;

        _chkShowTitle = MakeCheck("Mostrar título", 12, y, s.ShowTitle, 220);
        _chkShowTitle.CheckedChanged += (_, _) => { s.ShowTitle = _chkShowTitle.Checked; UpdatePreview(); };
        _rightPanel.Controls.Add(_chkShowTitle);
        y += 26;

        // Text font: any TTF/OTF file, or the built-in one.
        AddRightLabel("Fuente:", 12, y);
        _fontLabel = new Label { Text = s.FontPath == null ? "(por defecto)" : Path.GetFileName(s.FontPath), Location = new Point(130, y + 3), Size = new Size(150, 20), ForeColor = Color.White };
        var pickFont = MakeButton("TTF...", 286, y - 2, 60, 26);
        pickFont.Click += (_, _) => BrowseFont();
        var clearFont = MakeButton("X", 350, y - 2, 30, 26);
        clearFont.Click += (_, _) => ApplyFont(null);
        _rightPanel.Controls.AddRange(new Control[] { _fontLabel, pickFont, clearFont });
        y += 30;

        AddRightLabel("Sensores X:", 12, y);
        _sensorX = MakeNum(130, y, -1, 9999, s.SensorX);
        AddRightLabel("Y:", 240, y);
        _sensorY = MakeNum(275, y, -1, 9999, s.SensorY);
        _sensorX.ValueChanged += (_, _) => s.SensorX = (int)_sensorX.Value;
        _sensorY.ValueChanged += (_, _) => s.SensorY = (int)_sensorY.Value;
        _rightPanel.Controls.AddRange(new Control[] { _sensorX, _sensorY });
        y += 32;

        AddRightLabel("Reloj X:", 12, y);
        _clockX = MakeNum(130, y, -1, 9999, s.ClockX);
        AddRightLabel("Y:", 240, y);
        _clockY = MakeNum(275, y, -1, 9999, s.ClockY);
        _clockX.ValueChanged += (_, _) => s.ClockX = (int)_clockX.Value;
        _clockY.ValueChanged += (_, _) => s.ClockY = (int)_clockY.Value;
        _rightPanel.Controls.AddRange(new Control[] { _clockX, _clockY });
        y += 32;

        _chkShowClock = MakeCheck("Mostrar reloj", 12, y, s.ShowClock, 220);
        _chkShowClock.CheckedChanged += (_, _) => { s.ShowClock = _chkShowClock.Checked; UpdatePreview(); };
        _rightPanel.Controls.Add(_chkShowClock);
        y += 32;

        AddGroupHeader(_rightPanel, "Diseño", y);
        y += 26;

        AddRightLabel("Ventana:", 12, y);
        _layout = new ComboBox
        {
            Location = new Point(130, y - 3),
            Size = new Size(270, 24),
            DropDownStyle = ComboBoxStyle.DropDownList,
            BackColor = Color.FromArgb(24, 24, 34),
            ForeColor = Color.White,
        };
        _layout.Items.AddRange(new object[] { "Normal (libre)", "Redonda (ID-COOLING)" });
        _layout.SelectedIndex = s.Layout == "round" ? 1 : 0;
        _layout.SelectedIndexChanged += (_, _) => { s.Layout = _layout.SelectedIndex == 1 ? "round" : "free"; UpdatePreview(); };
        _rightPanel.Controls.Add(_layout);
        y += 34;

        // Radius of the round window outline (0 = automatic); also draggable on the ring.
        AddRightLabel("Aro:", 12, y);
        _ringRadius = MakeNum(130, y, 0, 999, s.RoundRadius);
        _ringRadius.ValueChanged += (_, _) =>
        {
            if (_loadingRing) return;
            s.RoundRadius = (int)_ringRadius.Value;
            UpdatePreview();
        };
        var ringHint = new Label { Text = "0 = automático", Location = new Point(210, y + 3), Size = new Size(120, 20), ForeColor = Color.Gray };
        _rightPanel.Controls.AddRange(new Control[] { _ringRadius, ringHint });
        y += 32;

        _chkRing = MakeCheck("Mostrar aro", 12, y, s.RoundRing, 110);
        _chkRing.CheckedChanged += (_, _) => { s.RoundRing = _chkRing.Checked; UpdatePreview(); };
        _ringColorBtn = MakeButton("", 130, y - 3, 90, 24);
        _ringColorBtn.Click += (_, _) => PickRingColor();
        _rightPanel.Controls.AddRange(new Control[] { _chkRing, _ringColorBtn });
        ShowRingColor();
        y += 34;

        AddGroupHeader(_rightPanel, "Dispositivo", y);
        y += 26;

        _deviceInfo = new TextBox
        {
            Location = new Point(8, y),
            Size = new Size(396, 120),
            Multiline = true,
            ReadOnly = true,
            BackColor = Color.FromArgb(24, 24, 34),
            ForeColor = Color.FromArgb(120, 200, 120),
            Font = new Font("Consolas", 9),
            ScrollBars = ScrollBars.Vertical,
            Text = BuildDiagnostics(),
        };
        _rightPanel.Controls.Add(_deviceInfo);

        RefreshPlacedList();
        BuildGalleryPager();
    }

    /// <summary>Tile size for the current thumbnail size (48 px is the design baseline).</summary>
    private (int w, int h) GalleryTileSize()
    {
        double sf = _thumbSize / 48.0;
        return ((int)(108 * sf), (int)(84 * sf));
    }

    /// <summary>Tiles that fit in the gallery at the current tile size.</summary>
    private int GalleryTilesPerPage()
    {
        if (_gallery == null) return 8;
        var (tw, th) = GalleryTileSize();
        // Use the designed size, not ClientSize: scrollbars appear/disappear while
        // re-paginating and would make the column count flip-flop.
        int availW = _gallery.Width - _gallery.Padding.Horizontal;
        int availH = _gallery.Height - _gallery.Padding.Vertical;
        int cols = Math.Max(1, availW / (tw + 8));
        int rows = Math.Max(1, availH / (th + 8));
        return Math.Max(1, cols * rows);
    }

    /// <summary>Re-creates the tiles after a thumbnail-size change and re-paginates.</summary>
    private void RebuildGallery()
    {
        if (_gallery == null) return;
        _gallery.SuspendLayout();
        _gallery.Controls.Clear();
        foreach (var m in Measurements.All)
            _gallery.Controls.Add(MakeMeasurementTile(m));
        _gallery.ResumeLayout();
        _galleryPage = 0;
        ApplyGalleryPage();
    }

    /// <summary>Scales the file-list and gallery thumbnails (32..96 px).</summary>
    private void SetThumbSize(int size)
    {
        _thumbSize = Math.Max(ThumbMin, Math.Min(ThumbMax, size));
        if (_thumbLabel != null) _thumbLabel.Text = _thumbSize + " px";

        // Cached thumbnails are size-specific: drop them.
        foreach (var t in _thumbs.Values) t?.Dispose();
        _thumbs.Clear();

        if (_fileList != null)
        {
            _fileList.ItemHeight = _thumbSize + 8;
            _fileList.Invalidate();
        }
        RebuildGallery();
    }

    /// <summary>Rebuilds the pagination dots for the measurement gallery.</summary>
    private void BuildGalleryPager()
    {
        if (_galleryPager == null || _gallery == null) return;
        _galleryPager.Controls.Clear();
        int total = Measurements.All.Length;
        int pages = (int)Math.Ceiling(total / (double)GalleryTilesPerPage());
        if (pages <= 1) return;

        for (int i = 0; i < pages; i++)
        {
            var dot = new Label
            {
                Text = "●",
                AutoSize = true,
                Font = new Font("Segoe UI", 10),
                ForeColor = i == _galleryPage ? Color.FromArgb(255, 190, 60) : Color.FromArgb(100, 100, 120),
                Cursor = Cursors.Hand,
                Margin = new Padding(4, 8, 4, 4),
                Tag = i,
            };
            int page = i;
            dot.Click += (_, _) => { _galleryPage = page; ApplyGalleryPage(); };
            _galleryPager.Controls.Add(dot);
        }
    }

    /// <summary>Shows only the tiles belonging to the current gallery page.</summary>
    private void ApplyGalleryPage()
    {
        if (_gallery == null) return;
        int perPage = GalleryTilesPerPage();
        int start = _galleryPage * perPage;
        int end = Math.Min(start + perPage, _gallery.Controls.Count);
        for (int i = 0; i < _gallery.Controls.Count; i++)
        {
            _gallery.Controls[i].Visible = i >= start && i < end;
        }
        BuildGalleryPager();
    }

    private Panel MakeMeasurementTile(Measurement m)
    {
        // Everything scales from the 48 px baseline set by the thumbnail controls.
        double sf = _thumbSize / 48.0;
        var (tw, th) = GalleryTileSize();
        int pad = Math.Max(4, (int)(8 * sf));
        int badgeH = (int)(30 * sf);

        var tile = new Panel
        {
            Size = new Size(tw, th),
            Margin = new Padding(4),
            BackColor = Color.FromArgb(45, 45, 60),
            BorderStyle = BorderStyle.FixedSingle,
            Cursor = Cursors.Hand,
            AllowDrop = true,
        };

        var badge = new Label
        {
            Text = m.Badge,
            Location = new Point(pad, pad),
            Size = new Size(tw - pad * 2, badgeH),
            Font = new Font("Segoe UI", Math.Max(7f, 12f * (float)sf), FontStyle.Bold),
            ForeColor = Color.FromArgb(255, 190, 60),
            TextAlign = ContentAlignment.MiddleCenter,
            BackColor = Color.FromArgb(60, 60, 80),
        };
        var name = new Label
        {
            Text = m.Label,
            Location = new Point(4, pad + badgeH + 4),
            Size = new Size(tw - 8, Math.Max(16, th - (pad + badgeH + 8))),
            Font = new Font("Segoe UI", 7.5f),
            ForeColor = Color.FromArgb(210, 210, 220),
            TextAlign = ContentAlignment.TopCenter,
        };
        tile.Controls.Add(badge);
        tile.Controls.Add(name);

        // Hover feedback so the tiles read as buttons.
        var normal = tile.BackColor;
        var hover = Color.FromArgb(62, 62, 84);

        // Labels are real controls: they swallow mouse events, so the same handlers
        // are wired to the tile AND its children, in tile coordinates.
        Point ToTile(object? sender, MouseEventArgs e)
        {
            if (sender is Control c && c != tile) return new Point(e.X + c.Left, e.Y + c.Top);
            return e.Location;
        }
        void OnEnter(object? _, EventArgs __) => tile.BackColor = hover;
        void OnLeave(object? _, EventArgs __)
        {
            // Moving from the tile onto a child must not flicker the hover off.
            if (!tile.ClientRectangle.Contains(tile.PointToClient(Cursor.Position)))
                tile.BackColor = normal;
        }

        // Click-vs-drag: a plain click adds the element, a drag past the system
        // drag threshold drops it at the release point.
        Point dragStart = Point.Empty;
        bool dragging = false;

        void OnDown(object? snd, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left) return;
            dragStart = ToTile(snd, e);
            dragging = false;
        }
        void OnMove(object? snd, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left || dragging) return;
            var pt = ToTile(snd, e);
            if (Math.Abs(pt.X - dragStart.X) < SystemInformation.DragSize.Width / 2 &&
                Math.Abs(pt.Y - dragStart.Y) < SystemInformation.DragSize.Height / 2) return;
            dragging = true;
            tile.DoDragDrop(m.Id, DragDropEffects.Move);
        }
        void OnUp(object? _, MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left && !dragging)
                ClickAddElement(m.Id);
            dragging = false;
        }
        void OnDoubleClick(object? _, EventArgs __) => ClickAddElement(m.Id);

        var targets = new List<Control> { tile };
        targets.AddRange(tile.Controls.Cast<Control>());
        foreach (var t in targets)
        {
            t.MouseEnter += OnEnter;
            t.MouseLeave += OnLeave;
            t.MouseDown += OnDown;
            t.MouseMove += OnMove;
            t.MouseUp += OnUp;
            t.DoubleClick += OnDoubleClick;
            t.Cursor = Cursors.Hand;
        }

        return tile;
    }

    /// <summary>Gallery tile click: select the element if already placed, otherwise add it.</summary>
    private void ClickAddElement(string id)
    {
        int existing = Cur.Elements.FindIndex(e => e.Id == id);
        if (existing >= 0)
        {
            RefreshPlacedList(existing);
            return;
        }

        var (x, y) = DefaultElementPosition();
        var m = Measurements.Find(id);
        Cur.Elements.Add(new PlacedElement { Id = id, X = x, Y = y, Title = m?.Badge ?? m?.Label ?? id });
        RefreshPlacedList(Cur.Elements.Count - 1);
        UpdatePreview();
    }

    /// <summary>Stacks new elements so repeated clicks do not pile up in one spot.</summary>
    private (int x, int y) DefaultElementPosition()
    {
        var (w, h) = GetPanelSize();
        int n = Cur.Elements.Count;
        if (h > w) // portrait panel (TX916): column down the left edge
            return (40, 80 + n * 70);
        return (16 + (n % 2) * 112, 16 + (n / 2) * 56); // square/landscape (FX360): 2-column grid
    }

    private void RefreshPlacedList(int selectIndex = -1)
    {
        if (_placedList == null) return;
        _placedList.Items.Clear();
        foreach (var e in Cur.Elements)
            _placedList.Items.Add(PlacedListLabel(e));
        if (selectIndex >= 0 && selectIndex < _placedList.Items.Count)
            _placedList.SelectedIndex = selectIndex;
        else if (_placedList.Items.Count > 0 && _placedList.SelectedIndex < 0)
            _placedList.SelectedIndex = 0;
    }

    /// <summary>Vendor-style list entry: label, coords and any non-default flags.</summary>
    private static string PlacedListLabel(PlacedElement e)
    {
        if (!string.IsNullOrEmpty(e.ImagePath))
            return $"{Path.GetFileName(e.ImagePath)}  [{e.W}x{e.H}]  ({e.X},{e.Y})";
        var m = Measurements.Find(e.Id);
        string label = m?.Label ?? e.Id;
        if (!e.ShowTitle) label += "  [sin título]";
        if (e.Widget == "bar") label += "  [barra]";
        else if (e.Widget == "gauge") label += "  [gauge]";
        return $"{label}  ({e.X},{e.Y})";
    }

    private bool _loadingPlaced;

    private void LoadSelectedPlaced()
    {
        if (_placedList == null || _placedX == null || _placedY == null) return;
        int i = _placedList.SelectedIndex;
        if (i < 0 || i >= Cur.Elements.Count) return;
        var e = Cur.Elements[i];

        // Suppress write-back while pushing model -> controls.
        _loadingPlaced = true;
        try
        {
            _placedX.Value = Math.Max(-1, Math.Min(9999, e.X));
            _placedY.Value = Math.Max(-1, Math.Min(9999, e.Y));
            if (_placedW != null) _placedW.Value = Math.Max(0, Math.Min(9999, e.W));
            if (_placedH != null) _placedH.Value = Math.Max(0, Math.Min(9999, e.H));
            if (_placedTitle != null) _placedTitle.Text = e.Title ?? "";
            if (_placedExtra != null) _placedExtra.Text = e.Extra ?? "";
            if (_titleShowYes != null) _titleShowYes.Checked = e.ShowTitle;
            if (_titleShowNo != null) _titleShowNo.Checked = !e.ShowTitle;
            if (_placedWidget != null) _placedWidget.SelectedIndex = e.Widget switch { "bar" => 1, "gauge" => 2, _ => 0 };
            if (_placedSize != null) _placedSize.Value = (decimal)Math.Max(0, Math.Min(200, e.FontSize));
            ShowPlacedColor(e.Color);
        }
        finally { _loadingPlaced = false; }
    }

    private void UpdateSelectedPlaced()
    {
        if (_loadingPlaced) return;
        if (_placedList == null || _placedX == null || _placedY == null) return;
        int i = _placedList.SelectedIndex;
        if (i < 0 || i >= Cur.Elements.Count) return;
        var el = Cur.Elements[i];
        el.X = (int)_placedX.Value;
        el.Y = (int)_placedY.Value;
        if (_placedW != null) el.W = (int)_placedW.Value;
        if (_placedH != null) el.H = (int)_placedH.Value;
        if (_placedTitle != null) el.Title = _placedTitle.Text;
        if (_placedExtra != null) el.Extra = string.IsNullOrWhiteSpace(_placedExtra.Text) ? null : _placedExtra.Text.Trim();
        if (_titleShowYes != null) el.ShowTitle = _titleShowYes.Checked;
        if (_placedWidget != null && _placedWidget.SelectedIndex >= 0)
            el.Widget = ComboToWidget(_placedWidget.SelectedIndex);
        if (_placedSize != null) el.FontSize = (float)_placedSize.Value;

        var m = Measurements.Find(el.Id);
        _placedList.Items[i] = PlacedListLabel(el);
        UpdatePreview();
    }

    // ---------- Presets ----------

    private string PresetStorePath =>
        Path.Combine(Path.GetDirectoryName(Path.GetFullPath(_configPath)) ?? ".", "presets.json");

    private void BuildPresetsSection()
    {
        AddSectionLabel(_leftPanel, "Presets");
        _presetList = new ListBox
        {
            Location = new Point(8, 34),
            Size = new Size(234, 520),
            BackColor = Color.FromArgb(24, 24, 34),
            ForeColor = Color.White,
            BorderStyle = BorderStyle.FixedSingle,
        };
        _presetList.SelectedIndexChanged += (_, _) => ShowSelectedPreset();
        _leftPanel.Controls.Add(_presetList);

        AddSectionLabel(_rightPanel, "Preset seleccionado");
        _presetInfo = new Label
        {
            Location = new Point(12, 40),
            Size = new Size(430, 180),
            ForeColor = Color.White,
        };
        _rightPanel.Controls.Add(_presetInfo);

        var btnApply = MakeButton("Aplicar al panel actual", 12, 230, 200, 30);
        btnApply.Click += (_, _) => ApplySelectedPreset(false);
        var btnBoth = MakeButton("Aplicar a ambos", 222, 230, 160, 30);
        btnBoth.Click += (_, _) => ApplySelectedPreset(true);
        var btnSave = MakeButton("Guardar lo actual como preset...", 12, 270, 260, 30);
        btnSave.Click += (_, _) => SavePresetDialog();
        var btnDelete = MakeButton("Eliminar preset", 282, 270, 130, 30);
        btnDelete.Click += (_, _) => DeleteSelectedPreset();
        _rightPanel.Controls.AddRange(new Control[] { btnApply, btnBoth, btnSave, btnDelete });

        RefreshPresetList();
    }

    private void RefreshPresetList(string? selectName = null)
    {
        if (_presetList == null) return;
        _presetList.Items.Clear();
        foreach (var p in PanelKit.Presets.PresetLibrary.All(PanelKit.Presets.PresetLibrary.VmaxBackupDir(), PanelKit.Presets.PresetLibrary.IdCoolingProfilesDir(), PresetStorePath))
            _presetList.Items.Add(p);
        int index = 0;
        if (selectName != null)
            for (int i = 0; i < _presetList.Items.Count; i++)
                if (_presetList.Items[i] is PanelKit.Presets.Preset pp && pp.Name == selectName) { index = i; break; }
        if (_presetList.Items.Count > 0) _presetList.SelectedIndex = index;
        else { _presetPreview = null; UpdatePreview(pushLive: false); }
    }

    private void ShowSelectedPreset()
    {
        var p = _presetList?.SelectedItem as PanelKit.Presets.Preset;
        _presetPreview = p == null ? null : (_isTx ? p.Tx : p.Fx);
        if (_presetInfo != null)
        {
            if (p == null) _presetInfo.Text = "";
            else
            {
                var panels = (p.Tx != null ? "TX916 " : "") + (p.Fx != null ? "FX360" : "");
                _presetInfo.Text = $"{p.Name}\nOrigen: {p.Source}\nPaneles: {panels.Trim()}" +
                    (_presetPreview == null
                        ? "\n(no trae configuración para este panel)"
                        : "\nSe muestra abajo; tu configuración no cambia hasta Aplicar.");
            }
        }
        UpdatePreview(pushLive: false);
    }

    /// <summary>Copies the selected preset into the current panel (or both) and rebuilds the editor.</summary>
    private void ApplySelectedPreset(bool toBoth)
    {
        if (_presetList?.SelectedItem is not PanelKit.Presets.Preset p) return;
        if (p.Tx != null && (_isTx || toBoth)) _tx = Clone(p.Tx);
        if (p.Fx != null && (!_isTx || toBoth)) _fx = Clone(p.Fx);
        _presetPreview = null;
        RebuildSections();
        UpdatePreview();
    }

    private void SavePresetDialog()
    {
        var name = Microsoft.VisualBasic.Interaction.InputBox("Nombre del preset:", "Guardar preset", $"Mi preset {DateTime.Now:HH:mm}");
        if (!string.IsNullOrWhiteSpace(name)) SaveCurrentAsPreset(name.Trim());
    }

    /// <summary>Saves both panels' current settings as a user preset (they appear under "Mío").</summary>
    internal void SaveCurrentAsPreset(string name, string? path = null)
    {
        path ??= PresetStorePath;
        var presets = PanelKit.Presets.PresetLibrary.LoadUser(path);
        presets.RemoveAll(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase));
        presets.Add(new PanelKit.Presets.Preset { Name = name, Source = "Mío", Tx = Clone(_tx), Fx = Clone(_fx) });
        PanelKit.Presets.PresetLibrary.SaveUser(path, presets);
        if (path == PresetStorePath) RefreshPresetList(name);
    }

    private void DeleteSelectedPreset()
    {
        if (_presetList?.SelectedItem is not PanelKit.Presets.Preset p) return;
        if (p.Source != "Mío")
        {
            MessageBox.Show(this, "Solo se pueden eliminar los presets guardados por vos.", "Presets");
            return;
        }
        var presets = PanelKit.Presets.PresetLibrary.LoadUser(PresetStorePath);
        presets.RemoveAll(x => string.Equals(x.Name, p.Name, StringComparison.Ordinal));
        PanelKit.Presets.PresetLibrary.SaveUser(PresetStorePath, presets);
        RefreshPresetList();
    }

    private void BrowseFont()    {
        using var dlg = new OpenFileDialog
        {
            Filter = "Fuentes|*.ttf;*.otf|Todos|*.*",
            InitialDirectory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Fonts"),
        };
        if (dlg.ShowDialog() == DialogResult.OK) ApplyFont(dlg.FileName);
    }

    /// <summary>Sets the panel font (null = built-in) and refreshes the editor.</summary>
    internal void ApplyFont(string? path)
    {
        Cur.FontPath = string.IsNullOrWhiteSpace(path) ? null : path;
        if (_fontLabel != null) _fontLabel.Text = Cur.FontPath == null ? "(por defecto)" : Path.GetFileName(Cur.FontPath);
        UpdatePreview();
    }

    /// <summary>The preview's typeface, reloaded only when the configured path changes.</summary>
    private SKTypeface? PreviewTypeface()
    {
        var path = Cur.FontPath;
        if (path == _previewTypefacePath) return _previewTypeface;
        _previewTypeface?.Dispose();
        _previewTypeface = null;
        _previewTypefacePath = path;
        if (!string.IsNullOrWhiteSpace(path) && File.Exists(path))
        {
            try { _previewTypeface = SKTypeface.FromFile(path); } catch { }
        }
        return _previewTypeface;
    }

    /// <summary>Adds an image element: a picture placed on the panel, movable and resizable.</summary>
    private void AddImageElement()    {
        using var dlg = new OpenFileDialog
        {
            Filter = "Imágenes|*.png;*.jpg;*.jpeg;*.bmp;*.gif;*.webp|Todos|*.*",
        };
        if (dlg.ShowDialog(this) != DialogResult.OK) return;

        var (pw, ph) = GetPanelSize();
        int dw = Math.Max(20, pw / 3);
        int dh = dw;
        using (var still = PanelKit.Media.LoadStill(dlg.FileName, pw, ph))
            if (still != null) dh = Math.Max(10, (int)((long)dw * still.Height / Math.Max(1, still.Width)));
        Cur.Elements.Add(new PlacedElement { ImagePath = dlg.FileName, X = 10, Y = 10, W = dw, H = dh });
        RefreshPlacedList(Cur.Elements.Count - 1);
        UpdatePreview();
    }

    private void AddPlacedElement(string id, int x, int y)
    {
        var existing = Cur.Elements.FindIndex(e => e.Id == id);
        if (existing >= 0)
        {
            Cur.Elements[existing].X = x;
            Cur.Elements[existing].Y = y;
            RefreshPlacedList(existing);
        }
        else
        {
            var m = Measurements.Find(id);
            Cur.Elements.Add(new PlacedElement { Id = id, X = x, Y = y, Title = m?.Badge ?? m?.Label ?? id });
            RefreshPlacedList(Cur.Elements.Count - 1);
        }
        UpdatePreview();
    }

    private void RemoveSelectedPlaced()
    {
        if (_placedList == null) return;
        int i = _placedList.SelectedIndex;
        if (i < 0 || i >= Cur.Elements.Count) return;
        Cur.Elements.RemoveAt(i);
        RefreshPlacedList();
        UpdatePreview();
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
               $"Posiciones: título=({s.TitleX},{s.TitleY}) sensores=({s.SensorX},{s.SensorY}) reloj=({s.ClockX},{s.ClockY})\r\n" +
               $"Elementos colocados: {s.Elements.Count}\r\n" +
               $"Administrador: {(WindowsUser.IsAdministrator() ? "sí" : "NO (temperaturas del CPU y ventiladores no se leen)")}";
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

    private CheckBox MakeCheck(string text, int x, int y, bool isChecked, int width = 220)
    {
        return new CheckBox { Text = text, Location = new Point(x, y), Size = new Size(width, 20), Checked = isChecked, ForeColor = Color.White };
    }

    private void AddRightLabel(string text, int x = 12, int y = 0)
    {
        // AutoSize: short labels ("Y:", "Tamaño:") no longer overlap the next control.
        var lbl = new Label { Text = text, Location = new Point(x, y + 3), AutoSize = true, ForeColor = Color.FromArgb(200, 200, 210) };
        _rightPanel.Controls.Add(lbl);
    }

    private void ShowPlacedColor(string? hex)
    {
        if (_placedColor == null) return;
        var c = FrameRenderer.ParseColor(hex);
        _placedColor.BackColor = Color.FromArgb(c.Red, c.Green, c.Blue);
        _placedColor.ForeColor = c.Red + c.Green + c.Blue > 380 ? Color.Black : Color.White;
        _placedColor.Text = string.IsNullOrEmpty(hex) ? "Blanco" : hex;
    }

    private void ShowRingColor()
    {
        if (_ringColorBtn == null) return;
        var c = string.IsNullOrWhiteSpace(Cur.RingColor) ? new SkiaSharp.SKColor(200, 200, 205) : FrameRenderer.ParseColor(Cur.RingColor);
        _ringColorBtn.BackColor = Color.FromArgb(c.Red, c.Green, c.Blue);
        _ringColorBtn.ForeColor = c.Red + c.Green + c.Blue > 380 ? Color.Black : Color.White;
        _ringColorBtn.Text = string.IsNullOrWhiteSpace(Cur.RingColor) ? "Auto" : Cur.RingColor;
    }

    private void PickRingColor()
    {
        var s = Cur;
        var cur = string.IsNullOrWhiteSpace(s.RingColor) ? new SkiaSharp.SKColor(200, 200, 205) : FrameRenderer.ParseColor(s.RingColor);
        using var dlg = new ColorDialog { FullOpen = true, Color = Color.FromArgb(cur.Red, cur.Green, cur.Blue) };
        if (dlg.ShowDialog(this) != DialogResult.OK) return;
        s.RingColor = $"#{dlg.Color.R:X2}{dlg.Color.G:X2}{dlg.Color.B:X2}";
        ShowRingColor();
        UpdatePreview();
    }

    private void PickPlacedColor()
    {
        if (_placedList == null) return;
        int i = _placedList.SelectedIndex;
        if (i < 0 || i >= Cur.Elements.Count) return;
        var el = Cur.Elements[i];
        var cur = FrameRenderer.ParseColor(el.Color);
        using var dlg = new ColorDialog { FullOpen = true, Color = Color.FromArgb(cur.Red, cur.Green, cur.Blue) };
        if (dlg.ShowDialog(this) != DialogResult.OK) return;
        el.Color = $"#{dlg.Color.R:X2}{dlg.Color.G:X2}{dlg.Color.B:X2}";
        ShowPlacedColor(el.Color);
        UpdatePreview();
    }

    /// <summary>File list with a thumbnail per entry (owner-drawn, thumbnails cached).</summary>
    private ListBox MakeFileList(Point location, Size size)
    {
        var list = new ListBox
        {
            Location = location,
            Size = size,
            BackColor = Color.FromArgb(24, 24, 34),
            ForeColor = Color.White,
            BorderStyle = BorderStyle.FixedSingle,
            DrawMode = DrawMode.OwnerDrawFixed,
            ItemHeight = _thumbSize + 8,
            IntegralHeight = false,
        };
        list.DrawItem += (_, e) =>
        {
            if (e.Index < 0) return;
            var path = (string)list.Items[e.Index];
            bool selected = (e.State & DrawItemState.Selected) != 0;
            bool active = string.Equals(path, Cur.Image, StringComparison.OrdinalIgnoreCase);
            using (var bg = new SolidBrush(selected ? Color.FromArgb(60, 70, 110) : Color.FromArgb(24, 24, 34)))
                e.Graphics.FillRectangle(bg, e.Bounds);
            var thumbRect = new Rectangle(e.Bounds.X + 4, e.Bounds.Y + 4, _thumbSize, _thumbSize);
            var thumb = GetThumb(path);
            if (thumb != null) e.Graphics.DrawImage(thumb, thumbRect);
            else e.Graphics.DrawRectangle(Pens.DimGray, thumbRect);
            if (active) using (var pen = new Pen(Color.FromArgb(255, 140, 0), 2)) e.Graphics.DrawRectangle(pen, thumbRect);
            var textRect = new Rectangle(thumbRect.Right + 6, e.Bounds.Y, e.Bounds.Width - _thumbSize - 14, e.Bounds.Height);
            TextRenderer.DrawText(e.Graphics, Path.GetFileName(path), list.Font, textRect, Color.White,
                TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.WordBreak);
        };
        return list;
    }

    /// <summary>Square, centre-cropped thumbnail; decoded once per file.</summary>
    private Image? GetThumb(string path)
    {
        if (_thumbs.TryGetValue(path, out var cached)) return cached;
        Image? thumb = null;
        try
        {
            using var src = PanelKit.Media.IsVideo(path) ? PanelKit.Media.VideoThumbnail(path, _thumbSize * 2, _thumbSize * 2) : PanelKit.Media.LoadStill(path, _thumbSize * 2, _thumbSize * 2);
            if (src != null)
            {
                using var sq = new SKBitmap(_thumbSize, _thumbSize);
                using (var c = new SKCanvas(sq))
                {
                    c.Clear(SKColors.Black);
                    FrameRenderer.DrawFitted(c, src, new SKRect(0, 0, _thumbSize, _thumbSize), "cover");
                }
                thumb = ToGdi(sq);
            }
        }
        catch { }
        _thumbs[path] = thumb;
        return thumb;
    }

    /// <summary>Copies Skia pixels into a GDI bitmap (no encode/decode).</summary>
    private static Bitmap ToGdi(SKBitmap src)
    {
        using var converted = src.ColorType == SKColorType.Bgra8888 && src.AlphaType == SKAlphaType.Premul ? null : src.Copy(SKColorType.Bgra8888);
        var pix = converted ?? src;
        var bmp = new Bitmap(pix.Width, pix.Height, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
        var data = bmp.LockBits(new Rectangle(0, 0, pix.Width, pix.Height), System.Drawing.Imaging.ImageLockMode.WriteOnly, bmp.PixelFormat);
        try
        {
            var buf = new byte[pix.Width * 4];
            var basePtr = pix.GetPixels();
            for (int row = 0; row < pix.Height; row++)
            {
                var srcRow = basePtr + row * pix.RowBytes;
                var dstRow = data.Scan0 + row * data.Stride;
                System.Runtime.InteropServices.Marshal.Copy(srcRow, buf, 0, buf.Length);
                System.Runtime.InteropServices.Marshal.Copy(buf, 0, dstRow, buf.Length);
            }
        }
        finally { bmp.UnlockBits(data); }
        return bmp;
    }

    /// <summary>Background for the preview, decoded once per file/panel and reused on every redraw.
    /// GIFs and videos keep a player alive so the preview animates.</summary>
    private SKBitmap? GetPreviewBackground(string? path, int w, int h)
    {
        if (path == null || !File.Exists(path)) { StopPreviewAnimation(); _bgKey = null; return null; }
        var key = $"{path}|{File.GetLastWriteTimeUtc(path).Ticks}|{w}x{h}";
        if (key == _bgKey)
        {
            var cached = _previewGif != null ? _previewGif.GetCurrentFrame() : _bgCache;
            // A failed load (drive asleep, file busy) must not stick forever: retry it.
            if (cached != null) return cached;
        }

        _bgCache?.Dispose();
        _bgCache = null;
        StopPreviewAnimation();
        _bgKey = key;
        try
        {
            if (PanelKit.Media.IsGif(path) || PanelKit.Media.IsWebp(path))
            {
                // Same decision as Media.Load: WebP (often renamed to .gif) animates too.
                try { _previewGif = new GifPlayer(path, w, h); StartPreviewAnimation(); }
                catch { _bgCache = PanelKit.Media.LoadStill(path, w, h); }
            }
            else if (PanelKit.Media.IsVideo(path))
            {
                // Show the first frame while ffmpeg converts the clip in the background.
                _bgCache = PanelKit.Media.VideoThumbnail(path, w, h);
                string videoPath = path;
                int vw = w, vh = h;
                Task.Run(() =>
                {
                    var gifPath = PanelKit.Media.ConvertVideo(videoPath, vw, vh);
                    if (gifPath == null || IsDisposed || !IsHandleCreated) return;
                    try
                    {
                        BeginInvoke((Action)(() =>
                        {
                            if (_bgKey != key) return; // selection changed meanwhile
                            _previewGif = new GifPlayer(gifPath, vw, vh);
                            StartPreviewAnimation();
                            UpdatePreview(pushLive: false);
                        }));
                    }
                    catch (InvalidOperationException) { /* form closed */ }
                });
            }
            else _bgCache = PanelKit.Media.LoadStill(path, w, h);
        }
        catch { _bgCache = null; }
        return _previewGif != null ? _previewGif.GetCurrentFrame() : _bgCache;
    }

    private void StartPreviewAnimation()
    {
        _lastAnimFrame = null;
        _animTimer.Start();
    }

    private void StopPreviewAnimation()
    {
        // The timer keeps running: it also refreshes real sensor values on a static background.
        _previewGif?.Dispose();
        _previewGif = null;
        _lastAnimFrame = null;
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
                var exts = new[] { "*.png", "*.jpg", "*.jpeg", "*.bmp", "*.gif", "*.webp", "*.mp4", "*.mov", "*.mkv", "*.webm", "*.avi" };
                var files = exts.SelectMany(e => Directory.EnumerateFiles(s.ImageFolder, e)).Take(200);
                foreach (var f in files) if (f != s.Image) _fileList.Items.Add(f);
            }
            catch { }
        }
    }

    private void BrowseImage()
    {
        using var dlg = new OpenFileDialog { Filter = "Images/Video|*.png;*.jpg;*.jpeg;*.bmp;*.gif;*.mp4;*.avi;*.mkv;*.mov;*.webm|All|*.*" };
        if (dlg.ShowDialog() == DialogResult.OK) ApplyPickedFile(dlg.FileName);
    }

    /// <summary>
    /// Selects a file for the panel. Its folder becomes the library, so the file
    /// list keeps every sibling (picking another file adds an item, never replaces).
    /// </summary>
    private void ApplyPickedFile(string path)
    {
        Cur.Image = path;
        var dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(dir) && !string.Equals(Cur.ImageFolder, dir, StringComparison.OrdinalIgnoreCase))
        {
            Cur.ImageFolder = dir;
            if (_folderBox != null) _folderBox.Text = dir;
        }
        if (_imageBox != null) _imageBox.Text = path;
        RefreshFileList();
        UpdatePreview();
    }

    private void SelectBackground()
    {
        using var dlg = new OpenFileDialog { Filter = "Images|*.png;*.jpg;*.jpeg;*.bmp;*.gif|All|*.*" };
        if (dlg.ShowDialog() == DialogResult.OK)
        {
            Cur.Image = dlg.FileName;
            if (_imageBox != null) _imageBox.Text = dlg.FileName;
            UpdatePreview();
        }
    }

    private void ResetBackground()
    {
        Cur.Image = null;
        if (_imageBox != null) _imageBox.Text = "";
        UpdatePreview();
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
        double scale = PreviewScale();
        var (offX, offY) = PreviewOffset();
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
            // Hidden chrome cannot be grabbed in the preview.
            if (elem == "title" && !s.ShowTitle) continue;
            if (elem == "clock" && !s.ShowClock) continue;
            var (ex, ey) = GetElemPos(elem, s, w, h);
            double scale = PreviewScale();
            var (offX, offY) = PreviewOffset();
            int px = (int)(ex * scale + offX);
            int py = (int)(ey * scale + offY);
            double dist = Math.Sqrt((mx - px) * (mx - px) + (my - py) * (my - py));
            if (dist < bestDist) { bestDist = dist; best = elem; }
        }
        return best;
    }

    private void Preview_MouseDown(object? sender, MouseEventArgs e)
    {
        // While a preset is only being previewed, dragging would edit the hidden config.
        if (_presetPreview != null) return;
        if (e.Button == MouseButtons.Right)
        {
            // Right-drag pans the zoomed preview.
            if (!_fitPreview) { _panning = true; _panStart = e.Location; _preview.Capture = true; }
            return;
        }
        if (e.Button != MouseButtons.Left) return;

        // Placed elements take priority (hit test in image coords against the drawn anchor)
        var (ix, iy) = PictureBoxToImage(e.X, e.Y);

        // Image elements resize from their bottom-right handle.
        int grip = ImageResizeHandleAt(ix, iy);
        if (grip >= 0)
        {
            _resizePlacedIndex = grip;
            _preview.Capture = true; // keep the resize alive if the cursor leaves the preview
            if (_placedList != null && grip < _placedList.Items.Count) _placedList.SelectedIndex = grip;
            return;
        }

        int hit = FindPlacedElementAt(ix, iy, out int anchorX, out int anchorY);
        if (hit >= 0)
        {
            _dragPlacedIndex = hit;
            _preview.Capture = true; // keep the drag alive if the cursor leaves the preview
            double dScale = PreviewScale();
            var (dOffX, dOffY) = PreviewOffset();
            _dragOffsetX = e.X - (int)(anchorX * dScale + dOffX);
            _dragOffsetY = e.Y - (int)(anchorY * dScale + dOffY);
            return;
        }

        var elem = FindNearestElement(e.X, e.Y);
        if (elem != null)
        {
            _dragElement = elem;
            _preview.Capture = true;
            var (w, h) = GetPanelSize();
            var s = Cur;
            var (ex, ey) = GetElemPos(elem, s, w, h);
            double scale = PreviewScale();
            int offX = PreviewOffset().offX;
            int offY = PreviewOffset().offY;
            _dragOffsetX = (int)(e.X - (ex * scale + offX));
            _dragOffsetY = (int)(e.Y - (ey * scale + offY));
            return;
        }

        // Round window outline: grab the ring to resize it.
        var (rw, rh) = GetPanelSize();
        if (RingAt(ix, iy, rw, rh, out _))
        {
            if (Cur.RoundRadius <= 0) Cur.RoundRadius = (int)Math.Round(RingRadius(Cur, rw, rh));
            _resizeRing = true;
            _preview.Capture = true;
            return;
        }

        // Background image: resize from its corner handle, move from its body.
        if (string.IsNullOrEmpty(Cur.Image)) return;
        var (pw, ph) = GetPanelSize();
        var (bgx, bgy, bgw, bgh) = Cur.BackgroundRect(pw, ph);
        int bgGrab = (int)Math.Max(6, 10 / PreviewScale());
        if (Math.Abs(ix - (bgx + bgw)) <= bgGrab && Math.Abs(iy - (bgy + bgh)) <= bgGrab)
        {
            if (!Cur.HasCustomBackgroundRect) MaterializeBackgroundRect(bgx, bgy, bgw, bgh);
            _resizeBackground = true;
            _preview.Capture = true;
            return;
        }
        if (ix >= bgx - 4 && ix <= bgx + bgw + 4 && iy >= bgy - 4 && iy <= bgy + bgh + 4)
        {
            if (!Cur.HasCustomBackgroundRect) MaterializeBackgroundRect(bgx, bgy, bgw, bgh);
            _dragBackground = true;
            _preview.Capture = true;
            double bScale = PreviewScale();
            var (bOffX, bOffY) = PreviewOffset();
            _dragOffsetX = e.X - (int)(bgx * bScale + bOffX);
            _dragOffsetY = e.Y - (int)(bgy * bScale + bOffY);
        }
    }

    /// <summary>Scale that makes the whole panel fit inside the preview box.</summary>
    private double FitScale()
    {
        var (w, h) = GetPanelSize();
        return Math.Min((double)_preview.Width / w, (double)_preview.Height / h);
    }

    private double PreviewScale() => _fitPreview ? FitScale() : _previewScale;

    private (int offX, int offY) PreviewOffset()
    {
        var (w, h) = GetPanelSize();
        double scale = PreviewScale();
        int offX = (int)((_preview.Width - w * scale) / 2);
        int offY = (int)((_preview.Height - h * scale) / 2);
        if (!_fitPreview) { offX += _panX; offY += _panY; }
        return (offX, offY);
    }

    /// <summary>Absolute zoom (1.0 = one image pixel per screen pixel); leaves fit mode.</summary>
    private void SetZoom(double scale)
    {
        _fitPreview = false;
        _previewScale = Math.Max(0.1, Math.Min(4.0, scale));
        UpdateZoomLabel();
        UpdatePreview();
    }

    /// <summary>Back to showing the whole panel, resetting any pan.</summary>
    private void FitPreview()
    {
        _fitPreview = true;
        _panX = _panY = 0;
        UpdateZoomLabel();
        UpdatePreview();
    }

    private void UpdateZoomLabel()
    {
        if (_zoomValue == null) return;
        _zoomValue.Text = (int)Math.Round(PreviewScale() * 100) + "%" + (_fitPreview ? " · ajuste" : "");
        // In zoom mode a right-drag pans; hint it with the cursor.
        _preview.Cursor = _fitPreview ? Cursors.Default : Cursors.SizeAll;
    }

    /// <summary>Pans the zoomed preview, clamped so the image cannot be dragged off-screen.</summary>
    private void PanBy(int dx, int dy)
    {
        if (_fitPreview) return;
        var (w, h) = GetPanelSize();
        double scale = PreviewScale();
        int maxX = Math.Max(0, (int)((w * scale - _preview.Width) / 2));
        int maxY = Math.Max(0, (int)((h * scale - _preview.Height) / 2));
        _panX = Math.Max(-maxX, Math.Min(maxX, _panX + dx));
        _panY = Math.Max(-maxY, Math.Min(maxY, _panY + dy));
        UpdatePreview();
    }

    private void Preview_MouseWheel(object? sender, MouseEventArgs e)
    {
        if ((ModifierKeys & Keys.Control) == 0) return;
        if (!_preview.Bounds.Contains(PointToClient(Cursor.Position))) return;
        SetZoom(PreviewScale() * (e.Delta > 0 ? 1.1 : 1 / 1.1));
    }

    /// <summary>Size an image element occupies: its W/H, or the decoded image's own.</summary>
    private (int w, int h) ImageElementSize(PlacedElement e)
    {
        int bw = 0, bh = 0;
        if (!string.IsNullOrEmpty(e.ImagePath))
        {
            var (pw, ph) = GetPanelSize();
            var key = ImgCacheKey(e.ImagePath, pw, ph);
            if (_elemCache.TryGetValue(key, out var bmp)) { bw = bmp.Width; bh = bmp.Height; }
        }
        return (e.W > 0 ? e.W : Math.Max(1, bw), e.H > 0 ? e.H : Math.Max(1, bh));
    }

    /// <summary>
    /// Hit test in image coordinates against what is actually drawn (round layout
    /// spreads measurements on a circle, ignoring stored X/Y; images keep their
    /// rect), approximating each widget's real extent. Returns the topmost match
    /// and its drawn anchor.
    /// </summary>
    private int FindPlacedElementAt(int ix, int iy, out int anchorX, out int anchorY)
    {
        anchorX = anchorY = 0;
        var (w, h) = GetPanelSize();
        bool round = Cur.Layout == "round";
        var snap = PanelRunner.LatestSnapshot ?? Measurements.Sample();
        var items = Measurements.ElementLayout(Cur.Elements, snap, Cur.Layout, w, h);
        var anchorByElem = new Dictionary<PlacedElement, (int x, int y)>();
        foreach (var it in items) anchorByElem[it.e] = (it.x, it.y);

        for (int i = Cur.Elements.Count - 1; i >= 0; i--)
        {
            var e = Cur.Elements[i];
            if (!string.IsNullOrEmpty(e.ImagePath))
            {
                var (dw, dh) = ImageElementSize(e);
                if (ix >= e.X - 4 && ix <= e.X + dw + 4 && iy >= e.Y - 4 && iy <= e.Y + dh + 4)
                {
                    anchorX = e.X;
                    anchorY = e.Y;
                    return i;
                }
                continue;
            }
            if (!anchorByElem.TryGetValue(e, out var pos)) continue;

            var m = Measurements.Find(e.Id);
            string text = m != null && e.ShowTitle ? $"{e.Title}: {m.Format(snap)}" : m?.Format(snap) ?? "";
            float fs = e.FontSize > 0 ? e.FontSize
                : round ? Math.Max(13f, Math.Min(w, h) / 18f) : Math.Max(16, w / 30);
            float trackW = Math.Max(80, fs * 7);
            float textW = Math.Max(20, text.Length * fs * 0.55f);
            string widget = e.Widget == "bar" || e.Widget == "gauge" ? e.Widget : "text";
            bool hit;
            if (widget == "gauge")
            {
                float r = Math.Max(26, fs * 2.2f);
                hit = Math.Abs(ix - pos.x) <= r && Math.Abs(iy - pos.y) <= r;
            }
            else if (widget == "bar")
            {
                hit = round
                    ? Math.Abs(ix - pos.x) <= trackW / 2 + 6 && iy >= pos.y - fs && iy <= pos.y + fs
                    : ix >= pos.x - 6 && ix <= pos.x + trackW + 6 && iy >= pos.y - fs && iy <= pos.y + fs;
            }
            else
            {
                hit = round
                    ? Math.Abs(ix - pos.x) <= textW / 2 + 4 && Math.Abs(iy - pos.y) <= fs
                    : ix >= pos.x - 4 && ix <= pos.x + textW + 4 && Math.Abs(iy - pos.y) <= fs;
            }
            if (!hit) continue;
            anchorX = pos.x;
            anchorY = pos.y;
            return i;
        }
        return -1;
    }

    /// <summary>Radius of the round window outline as drawn (0 config = automatic).</summary>
    private static float RingRadius(PanelSettings s, int w, int h) =>
        s.RoundRadius > 0 ? s.RoundRadius : Math.Min(w, h) * 0.46f;

    /// <summary>True when the point is on the ring stroke; radius is the distance to the centre.</summary>
    private bool RingAt(int ix, int iy, int w, int h, out int radius)
    {
        radius = 0;
        if (Cur.Layout != "round" || !Cur.RoundRing) return false;
        double cx = w / 2.0, cy = h / 2.0;
        double dist = Math.Sqrt((ix - cx) * (ix - cx) + (iy - cy) * (iy - cy));
        radius = (int)Math.Round(dist);
        int grab = (int)Math.Max(6, 8 / PreviewScale());
        return Math.Abs(dist - RingRadius(Cur, w, h)) <= grab;
    }

    /// <summary>Index of the image element whose bottom-right resize handle is under the point, or -1.</summary>
    private int ImageResizeHandleAt(int ix, int iy)
    {
        int grab = (int)Math.Max(6, 10 / PreviewScale());
        for (int i = Cur.Elements.Count - 1; i >= 0; i--)
        {
            var e = Cur.Elements[i];
            if (string.IsNullOrEmpty(e.ImagePath)) continue;
            var (dw, dh) = ImageElementSize(e);
            if (Math.Abs(ix - (e.X + dw)) <= grab && Math.Abs(iy - (e.Y + dh)) <= grab) return i;
        }
        return -1;
    }

    private void Preview_MouseMove(object? sender, MouseEventArgs e)
    {
        // Hover feedback: show what a click would grab.
        if (!_panning && _dragPlacedIndex < 0 && _resizePlacedIndex < 0 && _dragElement == null)
        {
            var (hx, hy) = PictureBoxToImage(e.X, e.Y);
            _preview.Cursor = ImageResizeHandleAt(hx, hy) >= 0 ? Cursors.SizeNWSE
                : FindPlacedElementAt(hx, hy, out _, out _) >= 0 ? Cursors.SizeAll
                : Cursors.Default;
        }
        if (_panning)
        {
            PanBy(e.X - _panStart.X, e.Y - _panStart.Y);
            _panStart = e.Location;
            return;
        }
        if (_resizeRing)
        {
            var (rrx, rry) = PictureBoxToImage(e.X, e.Y);
            var (rw, rh) = GetPanelSize();
            double rcx = rw / 2.0, rcy = rh / 2.0;
            int r = (int)Math.Round(Math.Sqrt((rrx - rcx) * (rrx - rcx) + (rry - rcy) * (rry - rcy)));
            Cur.RoundRadius = Math.Max(1, Math.Min(Math.Min(rw, rh) / 2 - 2, r));
            if (_ringRadius != null)
            {
                _loadingRing = true;
                try { _ringRadius.Value = Math.Max(0, Math.Min(999, Cur.RoundRadius)); }
                finally { _loadingRing = false; }
            }
            UpdatePreview();
            return;
        }
        if (_resizeBackground)
        {
            var (rbx, rby) = PictureBoxToImage(e.X, e.Y);
            Cur.ImageW = Math.Max(8, rbx - Cur.ImageX);
            Cur.ImageH = Math.Max(8, rby - Cur.ImageY);
            SyncBackgroundFields();
            UpdatePreview();
            return;
        }
        if (_dragBackground)
        {
            var (mbx, mby) = PictureBoxToImage(e.X - _dragOffsetX, e.Y - _dragOffsetY);
            Cur.ImageX = mbx;
            Cur.ImageY = mby;
            SyncBackgroundFields();
            UpdatePreview();
            return;
        }
        if (_resizePlacedIndex >= 0 && _resizePlacedIndex < Cur.Elements.Count)
        {
            var (rix, riy) = PictureBoxToImage(e.X, e.Y);
            var rel = Cur.Elements[_resizePlacedIndex];
            int newW = Math.Max(8, rix - rel.X);
            int newH = Math.Max(8, riy - rel.Y);
            rel.W = newW;
            rel.H = newH;
            if (_placedList != null && _placedList.SelectedIndex == _resizePlacedIndex)
            {
                // Suppress write-back: it would re-apply the stale control values.
                _loadingPlaced = true;
                try
                {
                    if (_placedW != null) _placedW.Value = Math.Max(0, Math.Min(9999, newW));
                    if (_placedH != null) _placedH.Value = Math.Max(0, Math.Min(9999, newH));
                }
                finally { _loadingPlaced = false; }
                _placedList.Items[_resizePlacedIndex] = PlacedListLabel(rel);
            }
            UpdatePreview();
            return;
        }
        if (_dragPlacedIndex >= 0)
        {
            var (pix, piy) = PictureBoxToImage(e.X - _dragOffsetX, e.Y - _dragOffsetY);
            var el = Cur.Elements[_dragPlacedIndex];
            if (Cur.Layout == "round")
            {
                // Round layout derives positions from the circle: dragging pins the element
                // where it is dropped (the panel honors the same flag), clamped to the
                // visible round window so it never lands on the bezel.
                var (pw, ph) = GetPanelSize();
                double ccx = pw / 2.0, ccy = ph / 2.0, maxR = Math.Min(pw, ph) * 0.40;
                double ddx = pix - ccx, ddy = piy - ccy;
                double dist = Math.Sqrt(ddx * ddx + ddy * ddy);
                if (dist > maxR)
                {
                    pix = (int)Math.Round(ccx + ddx / dist * maxR);
                    piy = (int)Math.Round(ccy + ddy / dist * maxR);
                }
                el.Pinned = true;
            }
            el.X = pix;
            el.Y = piy;
            if (_placedList != null && _placedList.SelectedIndex == _dragPlacedIndex)
            {
                if (_placedX != null) _placedX.Value = Math.Max(-1, Math.Min(9999, pix));
                if (_placedY != null) _placedY.Value = Math.Max(-1, Math.Min(9999, piy));
                var m = Measurements.Find(el.Id);
                _placedList.Items[_dragPlacedIndex] = $"{m?.Label ?? el.Id}  ({el.X},{el.Y})";
            }
            UpdatePreview();
            return;
        }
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

    private void Preview_MouseUp(object? sender, MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Right)
        {
            _panning = false;
            _preview.Capture = false;
            return;
        }
        _dragElement = null;
        _dragPlacedIndex = -1;
        _resizePlacedIndex = -1;
        _dragBackground = _resizeBackground = _resizeRing = false;
        if (!_panning) _preview.Capture = false;
    }

    // ---------- Preview ----------

    private static string ImgCacheKey(string path, int w, int h)
    {
        long ticks = 0;
        try { ticks = File.GetLastWriteTimeUtc(path).Ticks; } catch { }
        return $"{path}|{ticks}|{w}x{h}";
    }

    private void BackgroundFieldChanged()
    {
        if (_loadingBg) return;
        var s = Cur;
        if (_bgX != null) s.ImageX = (int)_bgX.Value;
        if (_bgY != null) s.ImageY = (int)_bgY.Value;
        if (_bgW != null) s.ImageW = (int)_bgW.Value;
        if (_bgH != null) s.ImageH = (int)_bgH.Value;
        UpdatePreview();
    }

    /// <summary>Model -> controls without firing the write-back handlers.</summary>
    private void SyncBackgroundFields()
    {
        if (_bgX == null || _bgY == null || _bgW == null || _bgH == null) return;
        _loadingBg = true;
        try
        {
            _bgX.Value = Math.Max(-1, Math.Min(9999, Cur.ImageX));
            _bgY.Value = Math.Max(-1, Math.Min(9999, Cur.ImageY));
            _bgW.Value = Math.Max(-1, Math.Min(9999, Cur.ImageW));
            _bgH.Value = Math.Max(-1, Math.Min(9999, Cur.ImageH));
        }
        finally { _loadingBg = false; }
    }

    /// <summary>Fixes the background rect to what is shown now, so a drag starts from the visible state.</summary>
    private void MaterializeBackgroundRect(int x, int y, int w, int h)
    {
        Cur.ImageX = x; Cur.ImageY = y; Cur.ImageW = w; Cur.ImageH = h;
        SyncBackgroundFields();
    }

    /// <summary>Decoded image elements for the preview, cached per file and panel size (animated ones too).</summary>
    private List<(SKBitmap bmp, int x, int y, int w, int h)> BuildPreviewImages(PanelSettings settings, int w, int h)
    {
        var list = new List<(SKBitmap bmp, int x, int y, int w, int h)>();
        foreach (var e in settings.Elements)
        {
            if (string.IsNullOrEmpty(e.ImagePath)) continue;
            var key = ImgCacheKey(e.ImagePath, w, h);
            SKBitmap? bmp;
            if (_elemGifs.TryGetValue(key, out var player)) bmp = player.GetCurrentFrame();
            else if (_elemCache.TryGetValue(key, out var still)) bmp = still;
            else
            {
                bmp = null;
                if (PanelKit.Media.IsGif(e.ImagePath) || PanelKit.Media.IsWebp(e.ImagePath))
                {
                    var (stillFrame, gif) = PanelKit.Media.Load(e.ImagePath, w, h);
                    if (gif != null) { _elemGifs[key] = gif; bmp = gif.GetCurrentFrame(); }
                    else if (stillFrame != null) { _elemCache[key] = stillFrame; bmp = stillFrame; }
                }
                else
                {
                    bmp = PanelKit.Media.LoadStill(e.ImagePath, w, h);
                    if (bmp != null) _elemCache[key] = bmp;
                }
            }
            if (bmp == null) continue;
            list.Add((bmp, e.X, e.Y, e.W, e.H));
        }
        return list;
    }

    private void UpdatePreview(bool pushLive = true)
    {
        try
        {
            // A selected preset previews here; the real settings are untouched until Aplicar.
            var settings = _presetPreview ?? Cur;
            int w = _isTx ? 462 : 240;
            int h = _isTx ? 1920 : 240;
            int rot = settings.Rotation;

            var bg = GetPreviewBackground(settings.Image, w, h);

            // Two compact lines: state, then the media with its own native speed (the panel
            // fps is a refresh ceiling, not the animation speed the file plays at).
            var imgName = string.IsNullOrEmpty(settings.Image) ? "(none)" : Path.GetFileName(settings.Image);
            double mediaFps = _previewGif?.NativeFps ?? 0;
            _statusLabel.ForeColor = Color.FromArgb(120, 200, 120);
            _statusLabel.Text = $"tab={(_isTx ? "TX" : "FX")} section={_section} rot={rot} zoom={(int)Math.Round(PreviewScale() * 100)}% mode={settings.Mode}"
                + $"\nImg={imgName}" + (mediaFps > 0 ? $" ({mediaFps:F0} fps)" : "");
            // Show what the physical panel shows: the runner adds the panel's mounting
            // rotation (FX360 is mounted upside down), so the preview takes it back out.
            int hwRot = _isTx ? 0 : 180;
            int effective = settings.Rotation != 0 ? settings.Rotation : hwRot;
            int viewRot = ((effective - hwRot) % 360 + 360) % 360;

            // Real values from the running loop; sample data keeps the preview meaningful when it is stopped.
            var snap = PanelRunner.LatestSnapshot ?? Measurements.Sample();
            // In the Sensor section always show the sensor block, even in image mode,
            // so the checkboxes and position fields have a visible effect in the preview.
            bool showSampleSensors = settings.Mode == "sensors" || settings.Mode == "combined" || _section == "device";
            string? sensorText = showSampleSensors
                ? snap.ToDisplayString(settings.ShowCpu, settings.ShowGpu, settings.ShowRam,
                    settings.ShowClocks, settings.ShowFans, settings.ShowNames, settings.ShowDisk, settings.ShowNetwork)
                : null;
            bool round = settings.Layout == "round";
            var overlay = Measurements.BuildOverlay(settings.Elements, snap, settings.Layout, w, h);
            if (overlay.Count > 0) sensorText = null;
            var images = BuildPreviewImages(settings, w, h);
            SKRect? bgRect = null;
            if (settings.HasCustomBackgroundRect)
            {
                var (bx, by, bw, bh) = settings.BackgroundRect(w, h);
                bgRect = new SKRect(bx, by, bx + bw, by + bh);
            }
            Bitmap newImg;
            using (var frame = FrameRenderer.RenderBitmap(w, h, settings.ShowTitle ? "ShiniPanDriver" : "", viewRot, bg, sensorText,
                settings.TitleX, settings.TitleY, settings.SensorX, settings.SensorY, settings.ClockX, settings.ClockY,
                overlay.Count > 0 ? overlay : null, round, settings.Fit, settings.ShowClock,
                images.Count > 0 ? images : null, bgRect, settings.RoundRadius, settings.RoundRing, settings.RingColor, PreviewTypeface(), snap.Spectrum))
                newImg = ToGdi(frame);

            // Always compose at the control size with bicubic filtering: PictureBox's own
            // Zoom mode resamples poorly, which made text and photos look jagged.
            var (scale, offX, offY) = (PreviewScale(), PreviewOffset().offX, PreviewOffset().offY);
            var display = new Bitmap(Math.Max(1, _preview.Width), Math.Max(1, _preview.Height));
            using (var g = Graphics.FromImage(display))
            {
                g.Clear(Color.Black);
                g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.HighQuality;
                g.DrawImage(newImg, new Rectangle(offX, offY, (int)Math.Round(w * scale), (int)Math.Round(h * scale)));

                // Selection chrome for image elements: dashed outline + resize handle.
                foreach (var e in settings.Elements)
                {
                    if (string.IsNullOrEmpty(e.ImagePath)) continue;
                    var (dw, dh) = ImageElementSize(e);
                    var r = new Rectangle(
                        offX + (int)Math.Round(e.X * scale), offY + (int)Math.Round(e.Y * scale),
                        Math.Max(2, (int)Math.Round(dw * scale)), Math.Max(2, (int)Math.Round(dh * scale)));
                    using var pen = new Pen(Color.FromArgb(150, 255, 255, 255)) { DashStyle = System.Drawing.Drawing2D.DashStyle.Dash };
                    g.DrawRectangle(pen, r);
                    using var hb = new SolidBrush(Color.FromArgb(230, 0, 160, 255));
                    g.FillRectangle(hb, r.Right - 4, r.Bottom - 4, 8, 8);
                }

                // Background image chrome: outline when moved/resized, handle always.
                if (settings.Image != null)
                {
                    var (bx, by, bw, bh) = settings.BackgroundRect(w, h);
                    var br = new Rectangle(offX + (int)Math.Round(bx * scale), offY + (int)Math.Round(by * scale),
                        Math.Max(2, (int)Math.Round(bw * scale)), Math.Max(2, (int)Math.Round(bh * scale)));
                    if (settings.HasCustomBackgroundRect)
                    {
                        using var bpen = new Pen(Color.FromArgb(140, 255, 200, 80)) { DashStyle = System.Drawing.Drawing2D.DashStyle.Dash };
                        g.DrawRectangle(bpen, br);
                    }
                    using var bhb = new SolidBrush(Color.FromArgb(220, 255, 160, 0));
                    g.FillRectangle(bhb, br.Right - 4, br.Bottom - 4, 8, 8);
                }

                // Round window outline handle (drag the ring to resize it).
                if (round && settings.RoundRing)
                {
                    float rr = RingRadius(settings, w, h);
                    int rhx = offX + (int)Math.Round((w / 2.0 + rr * 0.7071) * scale);
                    int rhy = offY + (int)Math.Round((h / 2.0 + rr * 0.7071) * scale);
                    using var rhb = new SolidBrush(Color.FromArgb(230, 255, 160, 0));
                    g.FillRectangle(rhb, rhx - 4, rhy - 4, 8, 8);
                }
            }
            newImg.Dispose();

            var old = _preview.Image;
            _preview.Image = display;
            old?.Dispose();
            _preview.Refresh();

            if (_deviceInfo != null) _deviceInfo.Text = BuildDiagnostics();
            if (pushLive)
            {
                _liveDirty = true;
                // First edit of a burst goes out immediately so the panels move with the preview.
                if (DateTime.Now - _lastLivePush >= TimeSpan.FromMilliseconds(_liveTimer.Interval))
                    PushLiveNow();
            }
        }
        catch (Exception ex)
        {
            _preview.Image = null;
            _statusLabel.ForeColor = Color.FromArgb(255, 100, 100);
            _statusLabel.Text = $"ERROR: {ex.Message}";
        }
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Escape)
        {
            // Let an open dropdown close first instead of leaving the editor.
            if (ActiveControl is ComboBox { DroppedDown: true } combo)
            {
                combo.DroppedDown = false;
                e.Handled = true;
                return;
            }
            Close();
            e.Handled = true;
            return;
        }
        if (e.Control && e.KeyCode == Keys.S)
        {
            Save();
            e.Handled = true;
            return;
        }
        base.OnKeyDown(e);
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        _liveTimer.Dispose();
        _animTimer.Dispose();
        StopPreviewAnimation();
        // Unsaved edits are dropped: panels go back to the loaded (or just saved) config.
        // After a save the running loop adopts the file, so the live copy stays.
        if (!_saved) PanelRunner.SetLive(null, null);
        _bgCache?.Dispose();
        foreach (var t in _thumbs.Values) t?.Dispose();
        foreach (var b in _elemCache.Values) b.Dispose();
        _elemCache.Clear();
        foreach (var g in _elemGifs.Values) g.Dispose();
        _elemGifs.Clear();
        _lastElemFrames.Clear();
        _preview.Image?.Dispose();
        base.OnFormClosed(e);
    }

    private bool _saved;

    private void Save()
    {
        _config.Tx = _tx;
        _config.Fx = _fx;
        _config.Save(_configPath);
        _saved = true;
        ConfigSaved?.Invoke(); // the running loop adopts the file in place
        Close();
    }
}



