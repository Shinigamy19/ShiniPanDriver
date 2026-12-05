using System;
using System.Drawing;
using System.IO;
using System.Windows.Forms;
using PanelKit.Config;

namespace PanelKit.Config;

public class ConfigForm : Form
{
    private readonly string _configPath;
    private AppConfig _config;

    // TX controls
    private ComboBox _txMode = new();
    private TextBox _txImage = new();
    private TextBox _txFolder = new();
    private NumericUpDown _txBrightness = new();
    private NumericUpDown _txFps = new();
    private NumericUpDown _txRotation = new();
    private NumericUpDown _txSlideshow = new();

    // FX controls
    private ComboBox _fxMode = new();
    private TextBox _fxImage = new();
    private TextBox _fxFolder = new();
    private NumericUpDown _fxBrightness = new();
    private NumericUpDown _fxFps = new();
    private NumericUpDown _fxRotation = new();
    private NumericUpDown _fxSlideshow = new();

    public ConfigForm(string configPath)
    {
        _configPath = configPath;
        _config = AppConfig.Load(configPath);

        Text = "PanelKit - Configuración";
        Size = new Size(520, 420);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;

        var tabs = new TabControl { Dock = DockStyle.Fill };
        tabs.TabPages.Add(BuildTab("TX916 (Gabinete)", _config.Tx, isTx: true));
        tabs.TabPages.Add(BuildTab("FX360 (Water)", _config.Fx, isTx: false));

        var btnPanel = new Panel { Dock = DockStyle.Bottom, Height = 45 };
        var btnSave = new Button { Text = "Guardar", Location = new Point(300, 8), Size = new Size(90, 28) };
        var btnCancel = new Button { Text = "Cancelar", Location = new Point(400, 8), Size = new Size(90, 28) };
        btnSave.Click += (_, _) => Save();
        btnCancel.Click += (_, _) => Close();
        btnPanel.Controls.AddRange(new Control[] { btnSave, btnCancel });

        Controls.Add(tabs);
        Controls.Add(btnPanel);
    }

    private TabPage BuildTab(string title, PanelSettings s, bool isTx)
    {
        var page = new TabPage(title);
        int y = 15;

        // Mode
        page.Controls.Add(new Label { Text = "Modo:", Location = new Point(15, y), Size = new Size(100, 20) });
        var mode = new ComboBox { Location = new Point(120, y), Size = new Size(120, 24), DropDownStyle = ComboBoxStyle.DropDownList };
        mode.Items.AddRange(new object[] { "image", "sensors", "combined", "clock" });
        mode.SelectedItem = s.Mode;
        page.Controls.Add(mode);
        if (isTx) _txMode = mode; else _fxMode = mode;
        y += 35;

        // Image path
        page.Controls.Add(new Label { Text = "Imagen:", Location = new Point(15, y), Size = new Size(100, 20) });
        var img = new TextBox { Location = new Point(120, y), Size = new Size(280, 24), Text = s.Image ?? "" };
        var browse = new Button { Text = "...", Location = new Point(405, y - 2), Size = new Size(35, 28) };
        browse.Click += (_, _) => BrowseImage(img);
        page.Controls.Add(img);
        page.Controls.Add(browse);
        if (isTx) _txImage = img; else _fxImage = img;
        y += 35;

        // Brightness
        page.Controls.Add(new Label { Text = "Brillo (0-100):", Location = new Point(15, y), Size = new Size(100, 20) });
        var bright = new NumericUpDown { Location = new Point(120, y), Size = new Size(80, 24), Minimum = 0, Maximum = 100, Value = s.Brightness };
        page.Controls.Add(bright);
        if (isTx) _txBrightness = bright; else _fxBrightness = bright;
        y += 35;

        // FPS
        page.Controls.Add(new Label { Text = "FPS:", Location = new Point(15, y), Size = new Size(100, 20) });
        var fps = new NumericUpDown { Location = new Point(120, y), Size = new Size(80, 24), Minimum = 1, Maximum = 30, Value = s.Fps > 0 ? s.Fps : 2 };
        page.Controls.Add(fps);
        if (isTx) _txFps = fps; else _fxFps = fps;
        y += 35;

        // Rotation
        page.Controls.Add(new Label { Text = "Rotación (°):", Location = new Point(15, y), Size = new Size(100, 20) });
        var rot = new NumericUpDown { Location = new Point(120, y), Size = new Size(80, 24), Minimum = 0, Maximum = 360, Value = s.Rotation };
        page.Controls.Add(rot);
        if (isTx) _txRotation = rot; else _fxRotation = rot;
        y += 35;

        // Slideshow folder
        page.Controls.Add(new Label { Text = "Carpeta slideshow:", Location = new Point(15, y), Size = new Size(120, 20) });
        var folder = new TextBox { Location = new Point(120, y), Size = new Size(250, 24), Text = s.ImageFolder ?? "" };
        var browseF = new Button { Text = "...", Location = new Point(375, y - 2), Size = new Size(35, 28) };
        browseF.Click += (_, _) => BrowseFolder(folder);
        page.Controls.Add(folder);
        page.Controls.Add(browseF);
        if (isTx) _txFolder = folder; else _fxFolder = folder;
        y += 35;

        // Slideshow seconds
        page.Controls.Add(new Label { Text = "Intervalo (s):", Location = new Point(15, y), Size = new Size(100, 20) });
        var ss = new NumericUpDown { Location = new Point(120, y), Size = new Size(80, 24), Minimum = 0, Maximum = 60, Value = s.SlideshowSeconds };
        page.Controls.Add(ss);
        if (isTx) _txSlideshow = ss; else _fxSlideshow = ss;

        return page;
    }

    private void BrowseImage(TextBox target)
    {
        using var dlg = new OpenFileDialog { Filter = "Images|*.png;*.jpg;*.jpeg;*.bmp;*.gif|Video|*.mp4;*.avi;*.mkv;*.mov;*.webm|All|*.*" };
        if (dlg.ShowDialog() == DialogResult.OK) target.Text = dlg.FileName;
    }

    private void BrowseFolder(TextBox target)
    {
        using var dlg = new FolderBrowserDialog();
        if (dlg.ShowDialog() == DialogResult.OK) target.Text = dlg.SelectedPath;
    }

    private void Save()
    {
        // TX
        _config.Tx.Mode = _txMode.SelectedItem?.ToString() ?? "image";
        _config.Tx.Image = string.IsNullOrWhiteSpace(_txImage.Text) ? null : _txImage.Text;
        _config.Tx.ImageFolder = string.IsNullOrWhiteSpace(_txFolder.Text) ? null : _txFolder.Text;
        _config.Tx.Brightness = (int)_txBrightness.Value;
        _config.Tx.Fps = (int)_txFps.Value;
        _config.Tx.Rotation = (int)_txRotation.Value;
        _config.Tx.SlideshowSeconds = (int)_txSlideshow.Value;

        // FX
        _config.Fx.Mode = _fxMode.SelectedItem?.ToString() ?? "image";
        _config.Fx.Image = string.IsNullOrWhiteSpace(_fxImage.Text) ? null : _fxImage.Text;
        _config.Fx.ImageFolder = string.IsNullOrWhiteSpace(_fxFolder.Text) ? null : _fxFolder.Text;
        _config.Fx.Brightness = (int)_fxBrightness.Value;
        _config.Fx.Fps = (int)_fxFps.Value;
        _config.Fx.Rotation = (int)_fxRotation.Value;
        _config.Fx.SlideshowSeconds = (int)_fxSlideshow.Value;

        _config.Save(_configPath);
        MessageBox.Show("Configuración guardada. Reiniciá PanelKit para aplicar.", "Guardado", MessageBoxButtons.OK, MessageBoxIcon.Information);
        Close();
    }
}