using System;
using System.IO;
using System.Linq;
using PanelKit.Presets;
using Xunit;

namespace PanelKit.Tests;

public class PresetTests
{
    [Fact]
    public void BuiltIn_AreNamedAndUnique()
    {
        var all = PresetLibrary.BuiltIn();
        Assert.True(all.Count >= 5);
        Assert.Equal(all.Count, all.Select(p => p.Name).Distinct().Count());
        Assert.All(all, p => Assert.False(string.IsNullOrWhiteSpace(p.Name)));
        Assert.All(all, p => Assert.True(p.Tx != null || p.Fx != null));
        Assert.All(all, p => Assert.Equal("Incluido", p.Source));
    }

    [Fact]
    public void FromVmaxThemes_ReadsNameAndExistingBackground()
    {
        var dir = Path.Combine(Path.GetTempPath(), "pk_themes_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        var img = Path.Combine(dir, "bg.png");
        File.WriteAllBytes(img, new byte[] { 1 });
        File.WriteAllText(Path.Combine(dir, "Theme.json"),
            "{ \"Name\": \"Neon\", \"BackgroundImage\": null, \"DisplayImages\": [ { \"Image\": \"" + img.Replace("\\", "\\\\") + "\" } ] }");
        File.WriteAllText(Path.Combine(dir, "Broken.json"), "{ not json");
        File.WriteAllText(Path.Combine(dir, "Empty.json"), "{ \"Name\": \"Empty\" }");

        var presets = PresetLibrary.FromVmaxThemes(dir);

        Assert.Single(presets);
        Assert.Equal("Neon", presets[0].Name);
        Assert.Equal("Vmax", presets[0].Source);
        Assert.Equal(img, presets[0].Tx!.Image);
        Directory.Delete(dir, true);
    }

    [Fact]
    public void FromVmaxThemes_MissingDir_IsEmpty()
    {
        Assert.Empty(PresetLibrary.FromVmaxThemes(null));
        Assert.Empty(PresetLibrary.FromVmaxThemes(Path.Combine(Path.GetTempPath(), "pk_nope_" + Guid.NewGuid().ToString("N"))));
    }

    [Fact]
    public void UserPresets_RoundTripThroughDisk()
    {
        var path = Path.Combine(Path.GetTempPath(), "pk_presets_" + Guid.NewGuid().ToString("N"), "presets.json");
        Assert.Empty(PresetLibrary.LoadUser(path)); // missing file: empty, no throw

        var mine = new Preset
        {
            Name = "Mi setup",
            Source = "Mío",
            Tx = new PanelKit.Config.PanelSettings { JpegQuality = 80 },
            Fx = new PanelKit.Config.PanelSettings { JpegQuality = 45 },
        };
        PresetLibrary.SaveUser(path, new System.Collections.Generic.List<Preset> { mine });

        var loaded = PresetLibrary.LoadUser(path);
        Assert.Single(loaded);
        Assert.Equal("Mi setup", loaded[0].Name);
        Assert.Equal(80, loaded[0].Tx!.JpegQuality);
        Assert.Equal(45, loaded[0].Fx!.JpegQuality);

        // All() puts them after the built-ins and keeps the vendor import optional.
        var all = PresetLibrary.All(null, null, path);
        Assert.Contains(all, p => p.Name == "Mi setup");
        Assert.True(all.FindIndex(p => p.Name == "Mi setup") >= PresetLibrary.BuiltIn().Count);
        Directory.Delete(Path.GetDirectoryName(path)!, true);
    }

    [Fact]
    public void UserPresets_KeepTheBackground()
    {
        var path = Path.Combine(Path.GetTempPath(), "pk_presets_bg_" + Guid.NewGuid().ToString("N"), "presets.json");
        var mine = new Preset
        {
            Name = "Con fondo",
            Source = "Mío",
            Tx = new PanelKit.Config.PanelSettings { Image = @"E:\Water\b477468df2355669d2ea2f66f21a8e8e.gif" },
            Fx = new PanelKit.Config.PanelSettings { Image = @"E:\Water\pug-dance.gif" },
        };
        PresetLibrary.SaveUser(path, new System.Collections.Generic.List<Preset> { mine });

        var loaded = PresetLibrary.LoadUser(path);

        Assert.Single(loaded);
        Assert.Equal(@"E:\Water\b477468df2355669d2ea2f66f21a8e8e.gif", loaded[0].Tx!.Image);
        Assert.Equal(@"E:\Water\pug-dance.gif", loaded[0].Fx!.Image);
        Directory.Delete(Path.GetDirectoryName(path)!, true);
    }

    [Fact]
    public void FromIdCoolingThemes_MapsTheRoundLcdTheme()
    {
        var dir = Path.Combine(Path.GetTempPath(), "pk_idc_" + Guid.NewGuid().ToString("N"));
        var theme = Path.Combine(dir, "RLCD_1_5-0001.mPanelTheme");
        Directory.CreateDirectory(Path.Combine(theme, "Images"));
        File.WriteAllBytes(Path.Combine(theme, "Images", "fondo.mp4"), new byte[] { 1 });
        File.WriteAllText(Path.Combine(theme, "manifest.json"), @"
        {
          ""DeviceSerialNumber"": ""RLCD_1_5"",
          ""ThemeNameTran"": { ""Name_en"": ""Black Ops"" },
          ""ThemeBackground"": ""fondo.mp4"",
          ""Actions"": {
            ""a1"": { ""UUID"": ""com.hotspot.stream.system.cpu.temperature"",
                      ""Settings"": { ""x"": 100, ""y"": 50, ""titleParameters"": { ""fontSize"": 65, ""color"": ""#ffaa00"" } } },
            ""a2"": { ""UUID"": ""com.hotspot.stream.progressBar.Type_7"",
                      ""Settings"": { ""x"": 10, ""y"": 200, ""titleParameters"": { ""showItem"": ""Cpu Usage"", ""foregroundColor"": ""#00aaff"" } } },
            ""a3"": { ""UUID"": ""com.mirabox.streamdock.titleText2961.action8"",
                      ""Settings"": { ""x"": 1, ""y"": 1, ""text"": ""CPU"" } }
          }
        }");
        // A theme for another LCD model must be ignored.
        var other = Path.Combine(dir, "FLCD_2_73-0001.mPanelTheme");
        Directory.CreateDirectory(other);
        File.WriteAllText(Path.Combine(other, "manifest.json"), @"{ ""DeviceSerialNumber"": ""FLCD_2_73"", ""Actions"": {} }");

        var presets = PresetLibrary.FromIdCoolingThemes(dir);

        Assert.Single(presets);
        var p = presets[0];
        Assert.Equal("Black Ops", p.Name);
        Assert.Equal("ID-COOLING", p.Source);
        Assert.Equal("round", p.Fx!.Layout);
        Assert.Equal(Path.Combine(theme, "Images", "fondo.mp4"), p.Fx.Image);
        Assert.Equal(2, p.Fx.Elements.Count); // the titleText label is not a measurement
        var cpu = p.Fx.Elements.Find(e => e.Id == "cpuTemp")!;
        Assert.Equal((100, 50), (cpu.X, cpu.Y));
        Assert.Equal(65, cpu.FontSize);
        Assert.Equal("#ffaa00", cpu.Color);
        Assert.True(cpu.Pinned);
        var bar = p.Fx.Elements.Find(e => e.Id == "cpuUsage")!;
        Assert.Equal("bar", bar.Widget);
        Assert.Equal("#00aaff", bar.Color);
        Directory.Delete(dir, true);
    }
}
