using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using PanelKit.Config;

namespace PanelKit.Presets;

/// <summary>A named configuration template for one or both panels.</summary>
public sealed class Preset
{
    public string Name { get; set; } = "";
    /// <summary>Where it comes from: "Incluido" (ours) or "Vmax" (imported from the vendor themes).</summary>
    public string Source { get; set; } = "";
    public PanelSettings? Tx { get; set; }
    public PanelSettings? Fx { get; set; }
    public override string ToString() => $"{Name}  ·  {Source}";
}

/// <summary>
/// Preset catalog: our own templates plus the vendor themes that can be read from
/// disk. ID-COOLING's profiles are encrypted/ACL-protected, so they are not importable.
/// </summary>
public static class PresetLibrary
{
    /// <summary>Our own templates, always available.</summary>
    public static List<Preset> BuiltIn() => new()
    {
        new Preset
        {
            Name = "Reloj minimal", Source = "Incluido",
            Tx = new PanelSettings { Mode = "clock", Fps = 30, ShowTitle = false },
            Fx = new PanelSettings { Mode = "clock", Layout = "round", Fps = 30 },
        },
        new Preset
        {
            Name = "Sensores completos", Source = "Incluido",
            Tx = new PanelSettings { Mode = "sensors", Fps = 30, ShowCpu = true, ShowGpu = true, ShowRam = true, ShowClocks = true, ShowFans = true },
            Fx = new PanelSettings { Mode = "sensors", Layout = "round", Fps = 30 },
        },
        new Preset
        {
            Name = "Temperaturas grandes", Source = "Incluido",
            Tx = new PanelSettings
            {
                Fps = 30,
                Elements =
                {
                    new PlacedElement { Id = "cpuTemp", X = 40, Y = 300, FontSize = 90 },
                    new PlacedElement { Id = "gpuTemp", X = 40, Y = 520, FontSize = 90 },
                },
            },
            Fx = new PanelSettings
            {
                Layout = "round", Fps = 30,
                Elements = { new PlacedElement { Id = "cpuTemp", X = 120, Y = 90, FontSize = 40 } },
            },
        },
        new Preset
        {
            Name = "Red y disco", Source = "Incluido",
            Tx = new PanelSettings
            {
                Fps = 30,
                Elements =
                {
                    new PlacedElement { Id = "netUp", X = 40, Y = 300 },
                    new PlacedElement { Id = "netDown", X = 40, Y = 400 },
                    new PlacedElement { Id = "diskUsage", X = 40, Y = 500 },
                },
            },
            Fx = new PanelSettings
            {
                Layout = "round", Fps = 30,
                Elements = { new PlacedElement { Id = "ramUsage", X = 120, Y = 120 } },
            },
        },
        new Preset
        {
            Name = "Espectro de audio", Source = "Incluido",
            Tx = new PanelSettings { Mode = "clock", Fps = 30 },
            Fx = new PanelSettings
            {
                Layout = "round", Fps = 30,
                Elements = { new PlacedElement { Id = "spectrum", Widget = "spectrum", X = 120, Y = 165 } },
            },
        },
    };

    /// <summary>The Vmax theme backup folder on this machine, if it exists.</summary>
    public static string? VmaxBackupDir()
    {
        var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Vmax", "backup");
        return Directory.Exists(dir) ? dir : null;
    }

    /// <summary>Reads the user's own saved presets; empty when the file is missing or broken.</summary>
    public static List<Preset> LoadUser(string? path)
    {
        if (path == null || !File.Exists(path)) return new List<Preset>();
        try { return JsonSerializer.Deserialize<List<Preset>>(File.ReadAllText(path)) ?? new List<Preset>(); }
        catch { return new List<Preset>(); }
    }

    /// <summary>Writes the user's presets, creating the folder when needed.</summary>
    public static void SaveUser(string path, List<Preset> presets)
    {
        var dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        File.WriteAllText(path, JsonSerializer.Serialize(presets, new JsonSerializerOptions { WriteIndented = true }));
    }

    /// <summary>
    /// Imports the readable Vmax themes as presets: name plus the background image
    /// when the referenced file still exists. Themes without usable media are skipped.
    /// </summary>
    public static List<Preset> FromVmaxThemes(string? dir)
    {
        var list = new List<Preset>();
        if (dir == null || !Directory.Exists(dir)) return list;
        foreach (var file in Directory.EnumerateFiles(dir, "*.json"))
        {
            try
            {
                using var doc = JsonDocument.Parse(File.ReadAllText(file));
                var root = doc.RootElement;
                var name = root.TryGetProperty("Name", out var n) && n.GetString() is { Length: > 0 } s
                    ? s : Path.GetFileNameWithoutExtension(file);

                string? image = null;
                if (root.TryGetProperty("BackgroundImage", out var bgi) && bgi.GetString() is { Length: > 0 } bgs && File.Exists(bgs))
                    image = bgs;
                if (image == null && root.TryGetProperty("DisplayImages", out var imgs) && imgs.ValueKind == JsonValueKind.Array)
                    foreach (var im in imgs.EnumerateArray())
                        if (im.TryGetProperty("Image", out var ip) && ip.GetString() is { Length: > 0 } s2 && File.Exists(s2))
                        { image = s2; break; }
                if (image == null) continue;

                list.Add(new Preset
                {
                    Name = name,
                    Source = "Vmax",
                    Tx = new PanelSettings { Image = image, Fit = "cover", Fps = 30 },
                });
            }
            catch { /* unreadable theme: skip it */ }
        }
        return list;
    }

    /// <summary>Every preset: ours first, then the user's saved ones, then the imported vendor themes.</summary>
    public static List<Preset> All(string? vmaxBackupDir, string? userPresetsPath = null)
    {
        var list = BuiltIn();
        list.AddRange(LoadUser(userPresetsPath));
        list.AddRange(FromVmaxThemes(vmaxBackupDir));
        return list;
    }
}
