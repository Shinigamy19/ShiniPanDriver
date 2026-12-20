using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Text.Json;
using PanelKit.Config;
using PanelKit.Sensors;

namespace PanelKit.Rendering;

public class Measurement
{
    public string Id { get; }
    public string Label { get; }
    public string Badge { get; }
    public Func<SensorSnapshot, string> Format { get; }

    /// <summary>
    /// Normalized 0..1 value for bar/gauge widgets, or null when the measurement
    /// has no meaningful fraction (models, time, date...).
    /// </summary>
    public Func<SensorSnapshot, double?>? Norm { get; }

    public Measurement(string id, string label, string badge, Func<SensorSnapshot, string> format,
        Func<SensorSnapshot, double?>? norm = null)
    {
        Id = id;
        Label = label;
        Badge = badge;
        Format = format;
        Norm = norm;
    }
}

public static class Measurements
{
    public static readonly Measurement[] All =
    {
        // 0 means the sensor could not be read (e.g. CPU temps need elevation): say so instead of "0°C".
        new("cpuTemp", "CPU Temperature", "CPU", s => s.CpuTemp > 0 ? $"{s.CpuTemp:F0}°C" : "--", s => Clamp01(s.CpuTemp / 100.0)),
        new("gpuTemp", "GPU Temperature", "GPU", s => s.GpuTemp > 0 ? $"{s.GpuTemp:F0}°C" : "--", s => Clamp01(s.GpuTemp / 100.0)),
        new("cpuFreq", "CPU Frequency", "CPU", s => $"{s.CpuClock:F0} MHz", s => Clamp01(s.CpuClock / 5000.0)),
        new("gpuClock", "GPU Core Clock", "GPU", s => $"{s.GpuClock:F0} MHz", s => Clamp01(s.GpuClock / 3000.0)),
        new("cpuUsage", "CPU Usage", "CPU", s => $"{s.CpuLoad:F0}%", s => Clamp01(s.CpuLoad / 100.0)),
        new("gpuUsage", "GPU Core Usage", "GPU", s => $"{s.GpuLoad:F0}%", s => Clamp01(s.GpuLoad / 100.0)),
        new("cpuPower", "CPU Package", "PWR", s => $"{s.CpuPower:F0} W", s => Clamp01(s.CpuPower / 140.0)),
        new("gpuPower", "GPU Power", "PWR", s => $"{s.GpuPower:F0} W", s => Clamp01(s.GpuPower / 350.0)),
        new("cpuModel", "CPU Model", "CPU", s => s.CpuName),
        new("gpuModel", "GPU Model", "GPU", s => s.GpuName),
        new("gpuMemory", "GPU Memory", "VRAM", s => $"{s.GpuVramUsed:F1}/{s.GpuVramTotal:F1} GB",
            s => s.GpuVramTotal > 0 ? Clamp01(s.GpuVramUsed / s.GpuVramTotal) : null),
        new("ramUsage", "RAM Usage", "RAM", s => $"{s.RamUsedGb:F1}/{s.RamTotalGb:F1} GB",
            s => s.RamTotalGb > 0 ? Clamp01(s.RamUsedGb / s.RamTotalGb) : null),
        new("ramUsedGb", "RAM Used (GB)", "RAM", s => $"{s.RamUsedGb:F1} GB", s => s.RamTotalGb > 0 ? Clamp01(s.RamUsedGb / s.RamTotalGb) : null),
        new("ramFreeGb", "RAM Free (GB)", "RAM", s => $"{Math.Max(0, s.RamTotalGb - s.RamUsedGb):F1} GB"),
        new("ramTotalGb", "RAM Total (GB)", "RAM", s => $"{s.RamTotalGb:F1} GB"),
        new("ramUsedMb", "RAM Used (MB)", "RAM", s => $"{s.RamUsedGb * 1024:F0} MB", s => s.RamTotalGb > 0 ? Clamp01(s.RamUsedGb / s.RamTotalGb) : null),
        new("ramFreeMb", "RAM Free (MB)", "RAM", s => $"{Math.Max(0, s.RamTotalGb - s.RamUsedGb) * 1024:F0} MB"),
        new("ramTotalMb", "RAM Total (MB)", "RAM", s => $"{s.RamTotalGb * 1024:F0} MB"),
        new("diskUsage", "Disk Usage", "DSK", s => $"{s.DiskUsedGb:F0}/{s.DiskTotalGb:F0} GB",
            s => s.DiskTotalGb > 0 ? Clamp01(s.DiskUsedGb / s.DiskTotalGb) : null),
        new("netSpeed", "Network Speed", "NET", s => $"↑{s.NetUpKbs:F0} ↓{s.NetDownKbs:F0} KB/s",
            s => Clamp01((s.NetUpKbs + s.NetDownKbs) / 100000.0)),
        new("netUp", "Network Upload", "NET", s => $"↑{s.NetUpKbs:F0} KB/s", s => Clamp01(s.NetUpKbs / 50000.0)),
        new("netDown", "Network Download", "NET", s => $"↓{s.NetDownKbs:F0} KB/s", s => Clamp01(s.NetDownKbs / 50000.0)),
        new("gpuMemUsed", "GPU Memory Used", "VRAM", s => $"{s.GpuVramUsed:F1} GB",
            s => s.GpuVramTotal > 0 ? Clamp01(s.GpuVramUsed / s.GpuVramTotal) : null),
        new("cpuFan", "CPU Fan", "FAN", s => $"{s.CpuFan:F0} RPM", s => Clamp01(s.CpuFan / 3000.0)),
        new("gpuFan", "GPU Fan", "FAN", s => $"{s.GpuFan:F0} RPM", s => Clamp01(s.GpuFan / 3000.0)),
        new("time", "Time", "TIME", s => s.Time.ToString("HH:mm:ss")),
        new("worldTime", "World Time", "TIME", s => s.Time.ToString("HH:mm")),
        new("countdown", "Countdown", "DATE", s => "sin fecha"),
        new("spectrum", "Audio Spectrum", "AUDIO", s => s.Volume > 0 ? $"{s.Volume * 100:F0}%" : "--", s => s.Volume),
        new("timeShort", "Time (HH:mm)", "TIME", s => s.Time.ToString("HH:mm")),
        new("date", "Date", "DATE", s => s.Time.ToString("yyyy-MM-dd")),
        new("dateLong", "Date (long)", "DATE", s => s.Time.ToString("dddd dd MMM yyyy")),
        new("weekday", "Weekday", "DATE", s => s.Time.ToString("dddd")),
        new("weather", "Weather Query", "WTHR", s => s.Weather != null ? $"{s.Weather.Temp - 273:F0}° {s.Weather.Description}" : "—",
            s => s.Weather != null ? Clamp01((s.Weather.Temp - 200) / 100.0) : null),
    };

    private static double Clamp01(double v) => v < 0 ? 0 : v > 1 ? 1 : v;

    // --- Weather ---
    public static async Task FetchWeatherAsync(SensorSnapshot snap, string city = "Buenos Aires", string? apiKey = null)
    {
        if (string.IsNullOrWhiteSpace(apiKey))
        {
            // Demo fallback — no key needed.
            snap.Weather = new WeatherData { Temp = 298, Humidity = 65, Description = "Parcialmente nublado (demo)" };
            return;
        }
        try
        {
            using var http = new HttpClient();
            var url = $"https://api.openweathermap.org/data/2.5/weather?q={Uri.EscapeDataString(city)}&appid={apiKey}&units=metric&lang=es";
            var json = await http.GetStringAsync(url);
            using var doc = JsonDocument.Parse(json);
            var main = doc.RootElement.GetProperty("main");
            var weather = doc.RootElement.GetProperty("weather")[0];
            snap.Weather = new WeatherData
            {
                Temp = (int)(main.GetProperty("temp").GetDouble() + 273.15), // Kelvin for normalized scale
                Humidity = main.GetProperty("humidity").GetInt32(),
                Description = weather.GetProperty("description").GetString() ?? ""
            };
        }
        catch
        {
            snap.Weather = new WeatherData { Temp = 298, Humidity = 65, Description = "Error API" };
        }
    }

    public sealed class WeatherData
    {
        public int Temp { get; set; } // Kelvin
        public int Humidity { get; set; }
        public string Description { get; set; } = "";
    }

    public static Measurement? Find(string id)
    {
        foreach (var m in All)
            if (m.Id == id) return m;
        return null;
    }

    /// <summary>
    /// Formats an element's value, honoring its extra setting: World Time takes a UTC
    /// offset in hours ("+3", "-5.5") and Countdown a target date ("2027-01-01").
    /// </summary>
    public static string FormatWithExtra(PlacedElement e, SensorSnapshot snap, Measurement m)
    {
        var extra = e.Extra?.Trim();
        if (!string.IsNullOrEmpty(extra))
        {
            if (e.Id == "worldTime" &&
                double.TryParse(extra, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var hours))
                return snap.Time.AddHours(hours).ToString("HH:mm");

            if (e.Id == "countdown" &&
                DateTime.TryParse(extra, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var target))
            {
                int days = (target.Date - snap.Time.Date).Days;
                return days == 0 ? "hoy" : days > 0 ? $"en {days} días" : $"hace {-days} días";
            }
        }
        return m.Format(snap);
    }

    public static SensorSnapshot Sample() => new()
    {
        CpuName = "Ryzen 7 5800X",
        CpuTemp = 55,
        CpuLoad = 32,
        CpuClock = 4500,
        CpuPower = 65,
        CpuFan = 1200,
        GpuName = "RTX 4070",
        GpuTemp = 60,
        GpuLoad = 45,
        GpuClock = 2600,
        GpuPower = 120,
        GpuVramUsed = 6.2f,
        GpuVramTotal = 16,
        RamUsedGb = 13.4f,
        RamTotalGb = 32,
        DiskUsedGb = 512,
        DiskTotalGb = 2000,
        NetUpKbs = 1200,
        NetDownKbs = 45000,
        Time = DateTime.Now,
    };

    /// <summary>
    /// Resolves every placed element with a known measurement to its drawn anchor,
    /// using exactly the layout <see cref="BuildOverlay"/> draws with (so the editor
    /// can hit-test what the user actually sees). In round layout an element dragged
    /// by the user (<see cref="PlacedElement.Pinned"/>) keeps its absolute X/Y; the
    /// rest are spread around a circle (ID-COOLING style).
    /// </summary>
    public static List<(PlacedElement e, string text, string widget, double norm, int x, int y)> ElementLayout(
        IReadOnlyList<PlacedElement>? elements, SensorSnapshot snap,
        string layout = "free", int width = 0, int height = 0)
    {
        var result = new List<(PlacedElement e, string text, string widget, double norm, int x, int y)>();
        if (elements == null) return result;

        var placed = new List<(PlacedElement e, string text, string widget, double norm)>();
        foreach (var e in elements)
        {
            var m = Find(e.Id);
            if (m == null) continue;
            var value = FormatWithExtra(e, snap, m);
            if (string.IsNullOrEmpty(value)) continue;

            // Vendor behaviour: label is optional and editable; empty title falls back to the badge.
            string? title = null;
            if (e.ShowTitle)
            {
                title = string.IsNullOrEmpty(e.Title) ? m.Badge : e.Title;
            }
            string text = title == null ? value : $"{title}: {value}";

            // Widgets needing a fraction fall back to text when the measurement has none.
            string widget = e.Widget is "bar" or "gauge" or "spectrum" ? e.Widget : "text";
            double norm = 0;
            if (widget != "text")
            {
                var n = m.Norm?.Invoke(snap);
                if (n == null) widget = "text";
                else norm = n.Value;
            }

            placed.Add((e, text, widget, norm));
        }

        bool round = layout == "round" && width > 0 && height > 0;
        double cx = width / 2.0;
        double cy = height / 2.0;
        double radius = Math.Min(width, height) * 0.35;
        int count = placed.Count;
        for (int i = 0; i < count; i++)
        {
            var p = placed[i];
            int x, y;
            if (round && !p.e.Pinned)
            {
                double angle = (-90 + i * (360.0 / count)) * Math.PI / 180.0;
                x = (int)Math.Round(cx + radius * Math.Cos(angle));
                y = (int)Math.Round(cy + radius * Math.Sin(angle));
            }
            else
            {
                x = p.e.X;
                y = p.e.Y;
            }
            result.Add((p.e, p.text, p.widget, p.norm, x, y));
        }
        return result;
    }

    /// <summary>
    /// Builds the text overlay. With <paramref name="layout"/> == "round" values are
    /// spread around a circle (ID-COOLING style) unless pinned by a drag; otherwise
    /// the stored absolute positions are used.
    /// Each item carries the widget type ("text"/"bar"/"gauge") and the normalized
    /// 0..1 fraction used by the bar and gauge renderers (0 when not applicable).
    /// </summary>
    public static List<(string text, int x, int y, string widget, double norm, string? color, float size)> BuildOverlay(
        IReadOnlyList<PlacedElement>? elements, SensorSnapshot snap,
        string layout = "free", int width = 0, int height = 0)
    {
        var result = new List<(string text, int x, int y, string widget, double norm, string? color, float size)>();
        foreach (var it in ElementLayout(elements, snap, layout, width, height))
            result.Add((it.text, it.x, it.y, it.widget, it.norm, it.e.Color, it.e.FontSize));
        return result;
    }
}
