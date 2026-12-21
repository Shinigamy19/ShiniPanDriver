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

    /// <summary>The ID-COOLING theme folder on this machine, if it exists.</summary>
    public static string? IdCoolingProfilesDir()
    {
        var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "HotSpot", "ID-COOLING", "profiles");
        return Directory.Exists(dir) ? dir : null;
    }

    /// <summary>
    /// ID-COOLING round-LCD themes (RLCD_1_5 = 240x240, our water panel) as presets.
    /// Each theme is a folder with a manifest.json describing its widgets
    /// (UUID, position, size, font, colour) and a background video.
    /// </summary>
    public static List<Preset> FromIdCoolingThemes(string? dir)
    {
        var list = new List<Preset>();
        if (dir == null || !Directory.Exists(dir)) return list;
        foreach (var themeDir in Directory.EnumerateDirectories(dir, "*.mPanelTheme"))
        {
            var manifest = Path.Combine(themeDir, "manifest.json");
            if (!File.Exists(manifest)) continue;
            try
            {
                using var doc = JsonDocument.Parse(File.ReadAllText(manifest));
                var root = doc.RootElement;
                var model = root.TryGetProperty("DeviceSerialNumber", out var m) ? m.GetString() : null;
                if (model != "RLCD_1_5") continue; // only the round 1.5" matches the water panel

                var name = root.TryGetProperty("ThemeNameTran", out var tn) && tn.TryGetProperty("Name_en", out var en)
                    ? en.GetString() : Path.GetFileNameWithoutExtension(themeDir);

                var settings = new PanelSettings
                {
                    Layout = "round",
                    Fps = 30,
                    ShowTitle = false,
                    ShowClock = false,
                    RoundRadius = 0,
                    RoundRing = true,
                };

                if (root.TryGetProperty("ThemeBackground", out var bg) && bg.GetString() is { Length: > 0 } bgName)
                {
                    var p = Path.Combine(themeDir, "Images", bgName);
                    if (File.Exists(p)) settings.Image = p;
                }

                if (root.TryGetProperty("Actions", out var actions) && actions.ValueKind == JsonValueKind.Object)
                    foreach (var action in actions.EnumerateObject())
                    {
                        var a = action.Value;
                        var uuid = a.TryGetProperty("UUID", out var u) ? u.GetString() ?? "" : "";
                        if (!a.TryGetProperty("Settings", out var st) || st.ValueKind != JsonValueKind.Object) continue;
                        var el = MapAction(uuid, st);
                        if (el != null) settings.Elements.Add(el);
                    }

                list.Add(new Preset { Name = name ?? "ID-COOLING", Source = "ID-COOLING", Fx = settings });
            }
            catch { /* unreadable theme: skip it */ }
        }
        return list;
    }

    /// <summary>Maps one vendor action to our element (measurement id, widget, position, look).</summary>
    private static PlacedElement? MapAction(string uuid, JsonElement st)
    {
        string? id = uuid switch
        {
            "com.hotspot.stream.system.cpu.temperature" => "cpuTemp",
            "com.hotspot.stream.system.Gpu_Temperature" => "gpuTemp",
            "com.hotspot.stream.system.Cpu_Clock" => "cpuFreq",
            "com.hotspot.stream.system.Gpu_Core_Clock" => "gpuClock",
            _ => null,
        };

        string widget = "text";
        if (uuid.StartsWith("com.hotspot.stream.progressBar", StringComparison.Ordinal))
        {
            widget = "bar";
            var show = st.TryGetProperty("titleParameters", out var tp) && tp.TryGetProperty("showItem", out var si)
                ? si.GetString() : null;
            id = show switch
            {
                "Cpu Usage" => "cpuUsage",
                "Gpu Core Usage" => "gpuUsage",
                "Memory Usage" => "ramUsage",
                "Disk" => "diskUsage",
                "Cpu Temperature" => "cpuTemp",
                "Gpu Temperature" => "gpuTemp",
                _ => null,
            };
        }
        else if (uuid.StartsWith("com.mirabox.streamdock.time", StringComparison.Ordinal)) id = "time";
        else if (uuid.StartsWith("com.mirabox.streamdock.weather", StringComparison.Ordinal)) id = "weather";

        if (id == null) return null;

        int x = st.TryGetProperty("x", out var xx) && xx.ValueKind == JsonValueKind.Number ? (int)xx.GetDouble() : 0;
        int y = st.TryGetProperty("y", out var yy) && yy.ValueKind == JsonValueKind.Number ? (int)yy.GetDouble() : 0;
        float size = 0;
        string? color = null;
        if (st.TryGetProperty("titleParameters", out var t))
        {
            if (t.TryGetProperty("fontSize", out var fs) && fs.ValueKind == JsonValueKind.Number) size = (float)fs.GetDouble();
            if (t.TryGetProperty("color", out var c) && c.GetString() is { Length: > 0 } cs) color = cs;
            if (t.TryGetProperty("foregroundColor", out var fc) && fc.GetString() is { Length: > 0 } fcs) color = fcs;
        }
        if (st.TryGetProperty("fontSize", out var fs2) && fs2.ValueKind == JsonValueKind.Number) size = (float)fs2.GetDouble();
        if (color == null && st.TryGetProperty("color", out var c2) && c2.GetString() is { Length: > 0 } cs2) color = cs2;

        // The vendor layout is absolute inside the round window: pin it so it is kept.
        return new PlacedElement { Id = id, Widget = widget, X = x, Y = y, FontSize = size, Color = color, Pinned = true, ShowTitle = false };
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
    public static List<Preset> All(string? vmaxBackupDir, string? idCoolingDir = null, string? userPresetsPath = null)
    {
        var list = BuiltIn();
        list.AddRange(LoadUser(userPresetsPath));
        list.AddRange(FromVmaxThemes(vmaxBackupDir));
        list.AddRange(FromIdCoolingThemes(idCoolingDir));
        return list;
    }
}
