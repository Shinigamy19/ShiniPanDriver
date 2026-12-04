using System;
using System.Collections.Generic;
using System.Linq;
using LibreHardwareMonitor.Hardware;

namespace PanelKit.Sensors;

public class SensorSnapshot
{
    public float CpuTemp { get; set; }
    public float CpuLoad { get; set; }
    public float GpuTemp { get; set; }
    public float GpuLoad { get; set; }
    public float RamUsedGb { get; set; }
    public float RamTotalGb { get; set; }
    public DateTime Time { get; set; } = DateTime.Now;

    public override string ToString() =>
        $"CPU {CpuTemp:F0}°C {CpuLoad:F0}% | GPU {GpuTemp:F0}°C {GpuLoad:F0}% | RAM {RamUsedGb:F1}/{RamTotalGb:F1} GB";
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
        if (!_opened) { _computer.Open(); _opened = true; }
        try
        {
            foreach (var hw in _computer.Hardware)
            {
                hw.Update();
                foreach (var sub in hw.SubHardware) sub.Update();

                if (hw.HardwareType == HardwareType.Cpu)
                {
                    foreach (var s in hw.Sensors)
                    {
                        if (s.SensorType == SensorType.Temperature)
                        {
                            if (snap.CpuTemp <= 0 || s.Name.Contains("Package") || s.Name.Contains("Tctl") || s.Name.Contains("Tdie"))
                                snap.CpuTemp = s.Value ?? snap.CpuTemp;
                        }
                        if (s.SensorType == SensorType.Load && (s.Name == "CPU Total" || s.Name.Contains("Total")))
                            snap.CpuLoad = s.Value ?? snap.CpuLoad;
                    }
                }
                if (hw.HardwareType == HardwareType.GpuNvidia || hw.HardwareType == HardwareType.GpuAmd || hw.HardwareType == HardwareType.GpuIntel)
                {
                    foreach (var s in hw.Sensors)
                    {
                        if (s.SensorType == SensorType.Temperature) snap.GpuTemp = s.Value ?? 0;
                        if (s.SensorType == SensorType.Load && (s.Name == "GPU Core" || s.Name == "D3D 3D")) snap.GpuLoad = s.Value ?? 0;
                    }
                }
                if (hw.HardwareType == HardwareType.Memory)
                {
                    foreach (var s in hw.Sensors)
                    {
                        if (s.SensorType == SensorType.Load && s.Name == "Memory") snap.RamUsedGb = (s.Value ?? 0) / 100f * (snap.RamTotalGb > 0 ? snap.RamTotalGb : 16f);
                        if (s.SensorType == SensorType.Data && s.Name == "Memory Used") snap.RamUsedGb = (s.Value ?? 0);
                        if (s.SensorType == SensorType.Data && s.Name == "Memory Available") { /* compute total */ }
                    }
                }
            }
            // total RAM from OS
            try
            {
                var ci = new Microsoft.VisualBasic.Devices.ComputerInfo();
                snap.RamTotalGb = ci.TotalPhysicalMemory / (1024f * 1024f * 1024f);
            }
            catch { snap.RamTotalGb = 16f; }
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