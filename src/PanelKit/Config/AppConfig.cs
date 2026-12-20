using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace PanelKit.Config;

public class PanelSettings
{
    [JsonPropertyName("enabled")] public bool Enabled { get; set; } = true;
    [JsonPropertyName("port")] public string? Port { get; set; } // COM port for TX (DLS)
    [JsonPropertyName("brightness")] public int Brightness { get; set; } = 80;
    [JsonPropertyName("fps")] public int Fps { get; set; } = 2;

    /// <summary>JPEG quality sent to this panel; 0 = automatic (the backend's preferred value).</summary>
    [JsonPropertyName("jpegQuality")] public int JpegQuality { get; set; }

    /// <summary>TTF/OTF file for the text on this panel; null = the built-in font.</summary>
    [JsonPropertyName("fontPath")] public string? FontPath { get; set; }

    /// <summary>Explicit quality wins; otherwise the backend's own value (what the device sustains).</summary>
    public int ResolveJpegQuality(int backendPreferred) => JpegQuality > 0 ? Math.Min(100, JpegQuality) : backendPreferred;
    [JsonPropertyName("rotation")] public int Rotation { get; set; } = 0;

    /// <summary>"free" = absolute element positions; "round" = ID-COOLING style circular window.</summary>
    [JsonPropertyName("layout")] public string Layout { get; set; } = "free";

    /// <summary>Radius of the round window outline in panel pixels; 0 = automatic.</summary>
    [JsonPropertyName("roundRadius")] public int RoundRadius { get; set; }

    /// <summary>Draws the round window outline.</summary>
    [JsonPropertyName("roundRing")] public bool RoundRing { get; set; } = true;

    /// <summary>Ring colour as "#RRGGBB"; null = the default light grey.</summary>
    [JsonPropertyName("ringColor")] public string? RingColor { get; set; }
    [JsonPropertyName("mode")] public string Mode { get; set; } = "image"; // image | clock | sensors | combined
    [JsonPropertyName("image")] public string? Image { get; set; }
    [JsonPropertyName("imageFolder")] public string? ImageFolder { get; set; }
    [JsonPropertyName("imageFit")] public string Fit { get; set; } = "cover"; // cover | contain | stretch
    [JsonPropertyName("slideshowSeconds")] public int SlideshowSeconds { get; set; } = 0;

    // Background image rect in panel pixels; -1 (default) fills the panel.
    [JsonPropertyName("imageX")] public int ImageX { get; set; } = -1;
    [JsonPropertyName("imageY")] public int ImageY { get; set; } = -1;
    [JsonPropertyName("imageW")] public int ImageW { get; set; } = -1;
    [JsonPropertyName("imageH")] public int ImageH { get; set; } = -1;

    /// <summary>True when the background was moved or resized away from filling the panel.</summary>
    [JsonIgnore] public bool HasCustomBackgroundRect => ImageX >= 0 || ImageY >= 0 || ImageW > 0 || ImageH > 0;

    /// <summary>Background image rect in panel pixels (the whole panel by default).</summary>
    public (int x, int y, int w, int h) BackgroundRect(int panelW, int panelH)
    {
        int x = ImageX >= 0 ? ImageX : 0;
        int y = ImageY >= 0 ? ImageY : 0;
        int w = ImageW > 0 ? ImageW : Math.Max(1, panelW - x);
        int h = ImageH > 0 ? ImageH : Math.Max(1, panelH - y);
        return (x, y, w, h);
    }
    // Sensor display options
    [JsonPropertyName("showCpu")] public bool ShowCpu { get; set; } = true;
    [JsonPropertyName("showGpu")] public bool ShowGpu { get; set; } = true;
    [JsonPropertyName("showRam")] public bool ShowRam { get; set; } = true;
    [JsonPropertyName("showClocks")] public bool ShowClocks { get; set; } = true;
    [JsonPropertyName("showFans")] public bool ShowFans { get; set; } = false;
    [JsonPropertyName("showNames")] public bool ShowNames { get; set; } = true;
    [JsonPropertyName("showDisk")] public bool ShowDisk { get; set; } = true;
    [JsonPropertyName("showNetwork")] public bool ShowNetwork { get; set; } = true;
    // Fixed chrome of the free layout (title text and HH:mm:ss clock)
    [JsonPropertyName("showTitle")] public bool ShowTitle { get; set; } = true;
    [JsonPropertyName("showClock")] public bool ShowClock { get; set; } = true;
    // Element positions (-1 = auto/default)
    [JsonPropertyName("titleX")] public int TitleX { get; set; } = -1;
    [JsonPropertyName("titleY")] public int TitleY { get; set; } = -1;
    [JsonPropertyName("sensorX")] public int SensorX { get; set; } = -1;
    [JsonPropertyName("sensorY")] public int SensorY { get; set; } = -1;
    [JsonPropertyName("clockX")] public int ClockX { get; set; } = -1;
    [JsonPropertyName("clockY")] public int ClockY { get; set; } = -1;
    // Placed measurement elements (vendor-style gallery drag & drop)
    [JsonPropertyName("elements")] public List<PlacedElement> Elements { get; set; } = new();
    // Weather
    [JsonPropertyName("weatherCity")] public string WeatherCity { get; set; } = "Buenos Aires";
    [JsonPropertyName("weatherApiKey")] public string? WeatherApiKey { get; set; }
}

public class PlacedElement
{
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    [JsonPropertyName("x")] public int X { get; set; }
    [JsonPropertyName("y")] public int Y { get; set; }

    /// <summary>Optional label shown before the value (e.g. "CPU"). Null/empty falls back to the measurement badge.</summary>
    [JsonPropertyName("title")] public string? Title { get; set; }

    /// <summary>Extra per-element value: UTC offset for World Time ("+3"), target date for Countdown ("2027-01-01").</summary>
    [JsonPropertyName("extra")] public string? Extra { get; set; }

    /// <summary>When false only the value is rendered, without the label.</summary>
    [JsonPropertyName("showTitle")] public bool ShowTitle { get; set; } = true;

    /// <summary>Widget type: "text" (default), "bar" (progress bar) or "gauge" (circular gauge).</summary>
    [JsonPropertyName("widget")] public string Widget { get; set; } = "text";

    /// <summary>Text colour as "#RRGGBB"; null = white.</summary>
    [JsonPropertyName("color")] public string? Color { get; set; }

    /// <summary>Font size in panel pixels; 0 = automatic (scaled to the panel).</summary>
    [JsonPropertyName("fontSize")] public float FontSize { get; set; }

    /// <summary>
    /// True once the element was dragged in round layout: its X/Y are then used
    /// as-is instead of the automatic circle position.
    /// </summary>
    [JsonPropertyName("pinned")] public bool Pinned { get; set; }

    /// <summary>When set, the element draws this image file instead of a measurement.</summary>
    [JsonPropertyName("imagePath")] public string? ImagePath { get; set; }

    /// <summary>Image width in panel pixels; 0 = the image's own size.</summary>
    [JsonPropertyName("w")] public int W { get; set; }

    /// <summary>Image height in panel pixels; 0 = the image's own size.</summary>
    [JsonPropertyName("h")] public int H { get; set; }
}

public class AppConfig
{
    [JsonPropertyName("tx")] public PanelSettings Tx { get; set; } = new() { Port = "COM8", Rotation = 0 };
    [JsonPropertyName("fx")] public PanelSettings Fx { get; set; } = new() { Rotation = 180 };
    [JsonPropertyName("duration")] public int Duration { get; set; } = 0;

    public static AppConfig Load(string path)
    {
        if (!File.Exists(path)) return new AppConfig();
        var json = File.ReadAllText(path);
        return JsonSerializer.Deserialize<AppConfig>(json, new JsonSerializerOptions { PropertyNameCaseInsensitive = true }) ?? new AppConfig();
    }

    public void Save(string path)
    {
        var json = JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true });
        File.WriteAllText(path, json);
    }

    public static string DefaultPath => Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "panelkit.json");
}