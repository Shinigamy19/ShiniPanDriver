using System.Collections.Generic;
using System.IO;
using PanelKit.Config;
using PanelKit.Rendering;
using PanelKit.Sensors;
using Xunit;

namespace PanelKit.Tests;

public class MeasurementTests
{
    [Fact]
    public void Catalog_ContainsAllVendorMeasurements()
    {
        string[] expected =
        {
            "cpuTemp", "gpuTemp", "cpuFreq", "gpuClock", "cpuUsage", "gpuUsage",
            "cpuPower", "gpuPower", "cpuModel", "gpuModel", "gpuMemory",
            "ramUsage", "diskUsage", "netSpeed", "cpuFan", "gpuFan", "time", "date",
        };
        foreach (var id in expected)
            Assert.NotNull(Measurements.Find(id));
        Assert.Equal(expected.Length, Measurements.All.Length);
    }

    [Fact]
    public void BuildOverlay_ReturnsFormattedTextForEachPlacedElement()
    {
        var elements = new List<PlacedElement>
        {
            new() { Id = "cpuTemp", X = 10, Y = 20 },
            new() { Id = "time", X = 30, Y = 40 },
            new() { Id = "doesNotExist", X = 0, Y = 0 },
        };
        var overlay = Measurements.BuildOverlay(elements, Measurements.Sample());
        Assert.Equal(2, overlay.Count);
        Assert.Contains("°C", overlay[0].text);
        Assert.Equal(10, overlay[0].x);
        Assert.Equal(20, overlay[0].y);
        Assert.Equal(8, overlay[1].text.Length); // HH:mm:ss
        Assert.Equal(30, overlay[1].x);
    }

    [Fact]
    public void BuildOverlay_EmptyOrNullElements_ReturnsEmpty()
    {
        Assert.Empty(Measurements.BuildOverlay(null, Measurements.Sample()));
        Assert.Empty(Measurements.BuildOverlay(new List<PlacedElement>(), Measurements.Sample()));
    }

    [Fact]
    public void Render_WithOverlay_ProducesValidJpeg()
    {
        var overlay = Measurements.BuildOverlay(
            new List<PlacedElement> { new() { Id = "cpuTemp", X = 10, Y = 20 } },
            Measurements.Sample());
        var jpeg = FrameRenderer.Render(240, 240, "t", 0, null, null, -1, -1, -1, -1, -1, -1, overlay);
        Assert.True(jpeg.Length > 100);
        Assert.Equal(0xFF, jpeg[0]);
        Assert.Equal(0xD8, jpeg[1]);
    }

    [Fact]
    public void PlacedElement_SerializesIntoPanelSettings()
    {
        var cfg = new AppConfig();
        cfg.Tx.Elements.Add(new PlacedElement { Id = "cpuTemp", X = 5, Y = 15 });
        var path = Path.Combine(Path.GetTempPath(), $"panelkit_test_{System.Guid.NewGuid():N}.json");
        try
        {
            cfg.Save(path);
            var loaded = AppConfig.Load(path);
            Assert.Single(loaded.Tx.Elements);
            Assert.Equal("cpuTemp", loaded.Tx.Elements[0].Id);
            Assert.Equal(5, loaded.Tx.Elements[0].X);
            Assert.Equal(15, loaded.Tx.Elements[0].Y);
        }
        finally
        {
            if (File.Exists(path)) File.Delete(path);
        }
    }
}
