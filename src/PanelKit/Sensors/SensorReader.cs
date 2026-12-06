using System;
using System.Collections.Generic;
using System.Linq;
using LibreHardwareMonitor.Hardware;

namespace PanelKit.Sensors;

public class SensorSnapshot
{
    public string CpuName { get; set; } = "";
    public float CpuTemp { get; set; }
    public float CpuLoad { get; set; }
    public float CpuClock { get; set; }
    public float CpuFan { get; set; }
    public float CpuPower { get; set; }
    public string GpuName { get; set; } = "";
    public float GpuTemp { get; set; }
    public float GpuLoad { get; set; }
    public float GpuClock { get; set; }
    public float GpuVramUsed { get; set; }
    public float GpuVramTotal { get; set; }
    public float GpuFan { get; set; }
    public float GpuPower { get; set; }
    public float RamUsedGb { get; set; }
    public float RamTotalGb { get; set; }
    public float DiskUsedGb { get; set; }
    public float DiskTotalGb { get; set; }
    public float NetUpKbs { get; set; }
    public float NetDownKbs { get; set; }
    public DateTime Time { get; set; } = DateTime.Now;

    public PanelKit.Rendering.Measurements.WeatherData? Weather { get; set; }

    public string ToDisplayString(bool showCpu = true, bool showGpu = true, bool showRam = true, bool showClocks = false, bool showFans = false, bool showNames = true, bool showDisk = true, bool showNetwork = true)
    {
        var lines = new List<string>();
        if (showCpu)
        {
            if (showNames && !string.IsNullOrEmpty(CpuName)) lines.Add($"CPU: {CpuName}");
            lines.Add($"  {CpuTemp:F0}°C  {CpuLoad:F0}%");
            if (showClocks && CpuClock > 0) lines.Add($"  Clock: {CpuClock:F0} MHz");
            if (showFans && CpuFan > 0) lines.Add($"  Fan: {CpuFan:F0} RPM");
        }
        if (showGpu)
        {
            if (showNames && !string.IsNullOrEmpty(GpuName)) lines.Add($"GPU: {GpuName}");
            lines.Add($"  {GpuTemp:F0}°C  {GpuLoad:F0}%");
            if (GpuVramTotal > 0) lines.Add($"  VRAM: {GpuVramUsed:F1}/{GpuVramTotal:F1} GB");
            if (showClocks && GpuClock > 0) lines.Add($"  Clock: {GpuClock:F0} MHz");
            if (showFans && GpuFan > 0) lines.Add($"  Fan: {GpuFan:F0} RPM");
        }
        if (showRam)
        {
            lines.Add($"RAM: {RamUsedGb:F1}/{RamTotalGb:F1} GB");
        }
        if (showDisk && DiskTotalGb > 0)
        {
            lines.Add($"Disk: {DiskUsedGb:F0}/{DiskTotalGb:F0} GB");
        }
        if (showNetwork && (NetUpKbs > 0 || NetDownKbs > 0))
        {
            lines.Add($"Net: ↑{NetUpKbs:F0} ↓{NetDownKbs:F0} KB/s");
        }
        return string.Join("\n", lines);
    }

    public override string ToString() => ToDisplayString();
}

public class SensorReader : IDisposable
{
    private readonly Computer _computer;
    private bool _opened;

    public SensorReader()
    {
        _computer = new Computer
        {
            IsCpuEnabled = true,
            IsGpuEnabled = true,
            IsMemoryEnabled = true,
            IsMotherboardEnabled = true,
            IsStorageEnabled = true,
            IsNetworkEnabled = true,
        };
    }

    public void Open()
    {
        try { _computer.Open(); _opened = true; }
        catch { _opened = false; }
    }

    public SensorSnapshot Read()
    {
        var snap = new SensorSnapshot();
        if (!_opened) { try { _computer.Open(); _opened = true; } catch { } }
        try
        {
            foreach (var hw in _computer.Hardware)
            {
                hw.Update();
                foreach (var sub in hw.SubHardware) sub.Update();

                if (hw.HardwareType == HardwareType.Cpu)
                {
                    snap.CpuName = hw.Name;
                    foreach (var s in hw.Sensors)
                    {
                        if (s.SensorType == SensorType.Temperature)
                        {
                            if (snap.CpuTemp <= 0 || s.Name.Contains("Package") || s.Name.Contains("Tctl") || s.Name.Contains("Tdie") || s.Name.Contains("Core"))
                                snap.CpuTemp = s.Value ?? snap.CpuTemp;
                        }
                        if (s.SensorType == SensorType.Load && (s.Name == "CPU Total" || s.Name.Contains("Total")))
                            snap.CpuLoad = s.Value ?? snap.CpuLoad;
                        if (s.SensorType == SensorType.Power && (s.Name.Contains("Package") || s.Name.Contains("Total")))
                            snap.CpuPower = s.Value ?? snap.CpuPower;
                        if (s.SensorType == SensorType.Clock && s.Name.Contains("Core") && snap.CpuClock <= 0)
                            snap.CpuClock = s.Value ?? 0;
                    }
                }
                if (hw.HardwareType == HardwareType.GpuNvidia || hw.HardwareType == HardwareType.GpuAmd || hw.HardwareType == HardwareType.GpuIntel)
                {
                    snap.GpuName = hw.Name;
                    foreach (var s in hw.Sensors)
                    {
                        if (s.SensorType == SensorType.Temperature && snap.GpuTemp <= 0)
                            snap.GpuTemp = s.Value ?? 0;
                        if (s.SensorType == SensorType.Load && (s.Name == "GPU Core" || s.Name == "D3D 3D" || s.Name.Contains("Core")))
                            snap.GpuLoad = s.Value ?? snap.GpuLoad;
                        if (s.SensorType == SensorType.Clock && s.Name.Contains("Core") && snap.GpuClock <= 0)
                            snap.GpuClock = s.Value ?? 0;
                        if (s.SensorType == SensorType.SmallData && s.Name.Contains("Memory Used"))
                            snap.GpuVramUsed = s.Value ?? 0;
                        if (s.SensorType == SensorType.SmallData && s.Name.Contains("Memory Total"))
                            snap.GpuVramTotal = s.Value ?? 0;
                        if (s.SensorType == SensorType.Power && (s.Name.Contains("Total") || s.Name.Contains("Package") || s.Name.Contains("Board")))
                            snap.GpuPower = s.Value ?? snap.GpuPower;
                    }
                }
                if (hw.HardwareType == HardwareType.Memory)
                {
                    foreach (var s in hw.Sensors)
                    {
                        if (s.SensorType == SensorType.Load && s.Name == "Memory")
                            snap.RamUsedGb = (s.Value ?? 0) / 100f * (snap.RamTotalGb > 0 ? snap.RamTotalGb : 16f);
                        if (s.SensorType == SensorType.Data && s.Name.Contains("Used"))
                            snap.RamUsedGb = s.Value ?? snap.RamUsedGb;
                    }
                }
                if (hw.HardwareType == HardwareType.Storage)
                {
                    foreach (var s in hw.Sensors)
                    {
                        if (s.SensorType == SensorType.Load && s.Name.Contains("Used"))
                            snap.DiskUsedGb = s.Value ?? 0;
                    }
                }
                if (hw.HardwareType == HardwareType.Motherboard)
                {
                    foreach (var s in hw.Sensors)
                    {
                        if (s.SensorType == SensorType.Fan && s.Name.Contains("CPU"))
                            snap.CpuFan = s.Value ?? 0;
                    }
                    foreach (var sub in hw.SubHardware)
                    {
                        foreach (var s in sub.Sensors)
                        {
                            if (s.SensorType == SensorType.Fan && s.Name.Contains("CPU"))
                                snap.CpuFan = s.Value ?? snap.CpuFan;
                            if (s.SensorType == SensorType.Fan && s.Name.Contains("GPU"))
                                snap.GpuFan = s.Value ?? snap.GpuFan;
                        }
                    }
                }
                if (hw.HardwareType == HardwareType.Network)
                {
                    foreach (var s in hw.Sensors)
                    {
                        if (s.SensorType == SensorType.Throughput && s.Name.Contains("Upload"))
                            snap.NetUpKbs = s.Value ?? 0;
                        if (s.SensorType == SensorType.Throughput && s.Name.Contains("Download"))
                            snap.NetDownKbs = s.Value ?? 0;
                    }
                }
            }

            try
            {
                var ci = new Microsoft.VisualBasic.Devices.ComputerInfo();
                snap.RamTotalGb = ci.TotalPhysicalMemory / (1024f * 1024f * 1024f);
            }
            catch { if (snap.RamTotalGb <= 0) snap.RamTotalGb = 16f; }
            if (snap.RamUsedGb <= 0 && snap.RamTotalGb > 0)
                snap.RamUsedGb = snap.RamTotalGb * 0.5f;
        }
        catch { }
        snap.Time = DateTime.Now;
        return snap;
    }

    public void Dispose()
    {
        try { _computer.Close(); } catch { }
    }
}