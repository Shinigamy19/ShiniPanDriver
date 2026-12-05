using System;
using System.Collections.Generic;
using PanelKit.Config;
using PanelKit.Sensors;

namespace PanelKit.Rendering;

public class Measurement
{
    public string Id { get; }
    public string Label { get; }
    public string Badge { get; }
    public Func<SensorSnapshot, string> Format { get; }

    public Measurement(string id, string label, string badge, Func<SensorSnapshot, string> format)
    {
        Id = id;
        Label = label;
        Badge = badge;
        Format = format;
    }
}

public static class Measurements
{
    public static readonly Measurement[] All =
    {
        new("cpuTemp", "CPU Temperature", "CPU", s => $"{s.CpuTemp:F0}°C"),
        new("gpuTemp", "GPU Temperature", "GPU", s => $"{s.GpuTemp:F0}°C"),
        new("cpuFreq", "CPU Frequency", "CPU", s => $"{s.CpuClock:F0} MHz"),
        new("gpuClock", "GPU Core Clock", "GPU", s => $"{s.GpuClock:F0} MHz"),
        new("cpuUsage", "CPU Usage", "CPU", s => $"{s.CpuLoad:F0}%"),
        new("gpuUsage", "GPU Core Usage", "GPU", s => $"{s.GpuLoad:F0}%"),
        new("cpuPower", "CPU Package", "PWR", s => $"{s.CpuPower:F0} W"),
        new("gpuPower", "GPU Power", "PWR", s => $"{s.GpuPower:F0} W"),
        new("cpuModel", "CPU Model", "CPU", s => s.CpuName),
        new("gpuModel", "GPU Model", "GPU", s => s.GpuName),
        new("gpuMemory", "GPU Memory", "VRAM", s => $"{s.GpuVramUsed:F1}/{s.GpuVramTotal:F1} GB"),
        new("ramUsage", "RAM Usage", "RAM", s => $"{s.RamUsedGb:F1}/{s.RamTotalGb:F1} GB"),
        new("diskUsage", "Disk Usage", "DSK", s => $"{s.DiskUsedGb:F0}/{s.DiskTotalGb:F0} GB"),
        new("netSpeed", "Network Speed", "NET", s => $"↑{s.NetUpKbs:F0} ↓{s.NetDownKbs:F0} KB/s"),
        new("cpuFan", "CPU Fan", "FAN", s => $"{s.CpuFan:F0} RPM"),
        new("gpuFan", "GPU Fan", "FAN", s => $"{s.GpuFan:F0} RPM"),
        new("time", "Time", "TIME", s => s.Time.ToString("HH:mm:ss")),
        new("date", "Date", "DATE", s => s.Time.ToString("yyyy-MM-dd")),
    };

    public static Measurement? Find(string id)
    {
        foreach (var m in All)
            if (m.Id == id) return m;
        return null;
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

    public static List<(string text, int x, int y)> BuildOverlay(IReadOnlyList<PlacedElement>? elements, SensorSnapshot snap)
    {
        var result = new List<(string text, int x, int y)>();
        if (elements == null) return result;
        foreach (var e in elements)
        {
            var m = Find(e.Id);
            if (m == null) continue;
            var value = m.Format(snap);
            if (string.IsNullOrEmpty(value)) continue;

            // Vendor behaviour: label is optional and editable; empty title falls back to the badge.
            string? title = null;
            if (e.ShowTitle)
            {
                title = string.IsNullOrEmpty(e.Title) ? m.Badge : e.Title;
            }
            result.Add((title == null ? value : $"{title}: {value}", e.X, e.Y));
        }
        return result;
    }
}
