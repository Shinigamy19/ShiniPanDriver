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
}
