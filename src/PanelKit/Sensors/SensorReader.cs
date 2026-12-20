using System;
using System.Collections.Generic;
using System.IO;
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

    /// <summary>Smoothed audio spectrum bands 0..1 (null when the analyzer is off).</summary>
    public float[]? Spectrum { get; set; }

    /// <summary>Overall output loudness 0..1.</summary>
    public float Volume { get; set; }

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

/// <summary>LHM hardware groups to poll; anything off is never opened or updated.</summary>
public class SensorNeeds
{
    public bool Cpu, Gpu, Memory, Motherboard, Network;
    /// <summary>WASAPI loopback for the audio spectrum (independent of LHM).</summary>
    public bool Audio;
    public bool Any => Cpu || Gpu || Memory || Motherboard || Network;
    public override string ToString() =>
        (Any || Audio)
            ? string.Join(",", new[] { Cpu ? "cpu" : null, Gpu ? "gpu" : null, Memory ? "ram" : null, Motherboard ? "fans" : null, Network ? "net" : null, Audio ? "audio" : null }.Where(x => x != null))
            : "none (LHM not loaded)";
}

public class SensorReader : IDisposable
{
    private readonly Computer _computer;
    private bool _opened;
    private readonly float _ramTotalGb;
    private readonly string _systemDrive = Path.GetPathRoot(Environment.SystemDirectory) ?? "C:\\";

    private readonly bool _useLhm;
    private SpectrumAnalyzer? _spectrum;

    public SensorReader() : this(new SensorNeeds { Cpu = true, Gpu = true, Memory = true, Motherboard = true, Network = true }) { }

    public SensorReader(SensorNeeds needs)
    {
        _useLhm = needs.Any;
        if (needs.Audio) _spectrum = new SpectrumAnalyzer();
        _computer = new Computer
        {
            IsCpuEnabled = needs.Cpu,
            IsGpuEnabled = needs.Gpu,
            IsMemoryEnabled = needs.Memory,
            // Super I/O probing is costly ring-0 port I/O: only when a fan value is shown.
            IsMotherboardEnabled = needs.Motherboard,
            // Storage off: SMART polling is the slowest LHM probe; disk usage comes from DriveInfo instead.
            IsStorageEnabled = false,
            IsNetworkEnabled = needs.Network,
        };
        try { _ramTotalGb = new Microsoft.VisualBasic.Devices.ComputerInfo().TotalPhysicalMemory / (1024f * 1024f * 1024f); }
        catch { _ramTotalGb = 0; }
    }

    public void Open()
    {
        _spectrum?.Start();
        if (!_useLhm) return;
        try { _computer.Open(); _opened = true; }
        catch { _opened = false; }
    }

    public SensorSnapshot Read()
    {
        var snap = new SensorSnapshot();
        if (_spectrum != null)
        {
            snap.Spectrum = _spectrum.Levels();
            snap.Volume = _spectrum.Volume;
        }
        if (_useLhm && !_opened) { try { _computer.Open(); _opened = true; } catch { } }
        if (_opened) try
        {
            bool hasDiscreteGpu = _computer.Hardware.Any(h => h.HardwareType == HardwareType.GpuNvidia || h.HardwareType == HardwareType.GpuAmd);
            float ramAvail = 0;
            foreach (var hw in _computer.Hardware)
            {
                // An iGPU would overwrite the dedicated card's values.
                if (hw.HardwareType == HardwareType.GpuIntel && hasDiscreteGpu) continue;

                hw.Update();
                foreach (var sub in hw.SubHardware) sub.Update();

                if (hw.HardwareType == HardwareType.Cpu)
                {
                    snap.CpuName = hw.Name;
                    int tempRank = 0;
                    foreach (var s in hw.Sensors)
                    {
                        if (s.Value is not float v) continue;
                        if (s.SensorType == SensorType.Temperature)
                        {
                            // Package (Intel) / Tctl-Tdie (AMD) is what vendor tools show; cores are a fallback.
                            int rank = s.Name.Contains("Package") || s.Name.Contains("Tctl") || s.Name.Contains("Tdie") ? 3
                                : s.Name.Contains("Core") && !s.Name.Contains("Distance") ? 2 : 1;
                            if (rank > tempRank || (rank == tempRank && rank < 3 && v > snap.CpuTemp)) { snap.CpuTemp = v; tempRank = rank; }
                        }
                        else if (s.SensorType == SensorType.Load && s.Name == "CPU Total")
                            snap.CpuLoad = v;
                        else if (s.SensorType == SensorType.Power && s.Name.Contains("Package"))
                            snap.CpuPower = v;
                        else if (s.SensorType == SensorType.Clock && s.Name.StartsWith("Core #"))
                            snap.CpuClock = Math.Max(snap.CpuClock, v); // fastest core, as vendor tools show
                    }
                }
                else if (hw.HardwareType == HardwareType.GpuNvidia || hw.HardwareType == HardwareType.GpuAmd || hw.HardwareType == HardwareType.GpuIntel)
                {
                    if (!string.IsNullOrEmpty(snap.GpuName)) continue; // first matching GPU wins
                    snap.GpuName = hw.Name;
                    foreach (var s in hw.Sensors)
                    {
                        if (s.Value is not float v) continue;
                        if (s.SensorType == SensorType.Temperature && (s.Name == "GPU Core" || snap.GpuTemp <= 0))
                            snap.GpuTemp = v;
                        else if (s.SensorType == SensorType.Load && (s.Name == "GPU Core" || (snap.GpuLoad <= 0 && s.Name == "D3D 3D")))
                            snap.GpuLoad = v;
                        else if (s.SensorType == SensorType.Clock && s.Name == "GPU Core")
                            snap.GpuClock = v;
                        // LHM reports these in MB; the snapshot is in GB.
                        else if (s.SensorType == SensorType.SmallData && s.Name == "GPU Memory Used")
                            snap.GpuVramUsed = v / 1024f;
                        else if (s.SensorType == SensorType.SmallData && s.Name == "GPU Memory Total")
                            snap.GpuVramTotal = v / 1024f;
                        else if (s.SensorType == SensorType.Power && (s.Name.Contains("Package") || s.Name.Contains("Total") || s.Name.Contains("Board")))
                            snap.GpuPower = Math.Max(snap.GpuPower, v);
                        else if (s.SensorType == SensorType.Fan && snap.GpuFan <= 0)
                            snap.GpuFan = v;
                    }
                }
                else if (hw.HardwareType == HardwareType.Memory)
                {
                    foreach (var s in hw.Sensors)
                    {
                        if (s.Value is not float v || s.SensorType != SensorType.Data) continue;
                        // Physical memory only; "Virtual Memory Used" would otherwise match.
                        if (s.Name == "Memory Used") snap.RamUsedGb = v;
                        else if (s.Name == "Memory Available") ramAvail = v;
                    }
                }
                else if (hw.HardwareType == HardwareType.Motherboard)
                {
                    // Prefer a fan named "CPU"; otherwise the first spinning header (Super I/O usually says "Fan #1").
                    bool named = false;
                    foreach (var sub in hw.SubHardware)
                        foreach (var s in sub.Sensors)
                        {
                            if (s.Value is not float v || s.SensorType != SensorType.Fan) continue;
                            if (s.Name.Contains("CPU") && !named) { snap.CpuFan = v; named = true; }
                            else if (!named && snap.CpuFan <= 0 && v > 0) snap.CpuFan = v;
                        }
                }
                else if (hw.HardwareType == HardwareType.Network)
                {
                    // Sum every adapter: only the active one carries traffic.
                    foreach (var s in hw.Sensors)
                    {
                        if (s.Value is not float v || s.SensorType != SensorType.Throughput) continue;
                        if (s.Name.Contains("Upload")) snap.NetUpKbs += v / 1024f;
                        else if (s.Name.Contains("Download")) snap.NetDownKbs += v / 1024f;
                    }
                }
            }

            snap.RamTotalGb = snap.RamUsedGb + ramAvail > 0 ? snap.RamUsedGb + ramAvail : _ramTotalGb;
        }
        catch { }

        try
        {
            var d = new DriveInfo(_systemDrive);
            const float gb = 1024f * 1024f * 1024f;
            snap.DiskTotalGb = d.TotalSize / gb;
            snap.DiskUsedGb = (d.TotalSize - d.TotalFreeSpace) / gb;
        }
        catch { }

        snap.Time = DateTime.Now;
        return snap;
    }

    public void Dispose()
    {
        _spectrum?.Dispose();
        _spectrum = null;
        if (_opened) try { _computer.Close(); } catch { }
    }
}
