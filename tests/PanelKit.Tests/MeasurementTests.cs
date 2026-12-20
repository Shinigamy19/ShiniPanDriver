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
            "ramUsage", "ramUsedGb", "ramFreeGb", "ramTotalGb", "ramUsedMb", "ramFreeMb", "ramTotalMb",
            "diskUsage", "netSpeed", "netUp", "netDown", "gpuMemUsed", "cpuFan", "gpuFan",
            "time", "timeShort", "date", "dateLong", "weekday", "worldTime", "countdown", "spectrum", "weather",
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
        Assert.Matches(@"^TIME: \d{2}:\d{2}:\d{2}$", overlay[1].text);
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
    public void BuildOverlay_WithCustomTitle_PrefixesValue()
    {
        var elements = new List<PlacedElement>
        {
            new() { Id = "cpuTemp", X = 1, Y = 2, Title = "Procesador" },
        };
        var overlay = Measurements.BuildOverlay(elements, Measurements.Sample());
        Assert.StartsWith("Procesador: ", overlay[0].text);
        Assert.Contains("°C", overlay[0].text);
    }

    [Fact]
    public void BuildOverlay_ShowTitleFalse_RendersValueOnly()
    {
        var elements = new List<PlacedElement>
        {
            new() { Id = "cpuTemp", X = 1, Y = 2, Title = "Procesador", ShowTitle = false },
        };
        var overlay = Measurements.BuildOverlay(elements, Measurements.Sample());
        Assert.DoesNotContain(":", overlay[0].text);
        Assert.Contains("°C", overlay[0].text);
    }

    [Fact]
    public void BuildOverlay_EmptyTitle_FallsBackToBadge()
    {
        var elements = new List<PlacedElement>
        {
            new() { Id = "cpuTemp", X = 1, Y = 2, Title = "", ShowTitle = true },
        };
        var overlay = Measurements.BuildOverlay(elements, Measurements.Sample());
        Assert.StartsWith("CPU: ", overlay[0].text);
    }

    [Fact]
    public void PlacedElement_TitleAndShowTitle_Serialize()
    {
        var cfg = new AppConfig();
        cfg.Tx.Elements.Add(new PlacedElement { Id = "gpuTemp", X = 3, Y = 4, Title = "Placa", ShowTitle = false });
        var path = Path.Combine(Path.GetTempPath(), $"panelkit_test_{System.Guid.NewGuid():N}.json");
        try
        {
            cfg.Save(path);
            var loaded = AppConfig.Load(path);
            Assert.Single(loaded.Tx.Elements);
            Assert.Equal("Placa", loaded.Tx.Elements[0].Title);
            Assert.False(loaded.Tx.Elements[0].ShowTitle);
        }
        finally
        {
            if (File.Exists(path)) File.Delete(path);
        }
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
            Assert.Equal("text", loaded.Tx.Elements[0].Widget);
        }
        finally
        {
            if (File.Exists(path)) File.Delete(path);
        }
    }

    [Fact]
    public void PlacedElement_Widget_Serializes()
    {
        var cfg = new AppConfig();
        cfg.Tx.Elements.Add(new PlacedElement { Id = "cpuUsage", X = 0, Y = 0, Widget = "gauge" });
        cfg.Fx.Elements.Add(new PlacedElement { Id = "ramUsage", X = 0, Y = 0, Widget = "bar" });
        var path = Path.Combine(Path.GetTempPath(), $"panelkit_test_{System.Guid.NewGuid():N}.json");
        try
        {
            cfg.Save(path);
            var loaded = AppConfig.Load(path);
            Assert.Equal("gauge", loaded.Tx.Elements[0].Widget);
            Assert.Equal("bar", loaded.Fx.Elements[0].Widget);
        }
        finally
        {
            if (File.Exists(path)) File.Delete(path);
        }
    }

    [Fact]
    public void BuildOverlay_BarWidget_CarriesNormalizedFraction()
    {
        var elements = new List<PlacedElement>
        {
            new() { Id = "cpuUsage", X = 10, Y = 20, Widget = "bar" },
        };
        var snap = Measurements.Sample(); // CpuLoad = 32
        var overlay = Measurements.BuildOverlay(elements, snap);
        Assert.Single(overlay);
        Assert.Equal("bar", overlay[0].widget);
        Assert.Equal(0.32, overlay[0].norm, 3);
    }

    [Fact]
    public void BuildOverlay_GaugeWidget_CarriesNormalizedFraction()
    {
        var elements = new List<PlacedElement>
        {
            new() { Id = "ramUsage", X = 10, Y = 20, Widget = "gauge" },
        };
        var snap = Measurements.Sample(); // 13.4 / 32 GB
        var overlay = Measurements.BuildOverlay(elements, snap);
        Assert.Equal("gauge", overlay[0].widget);
        Assert.Equal(13.4 / 32.0, overlay[0].norm, 3);
    }

    [Fact]
    public void BuildOverlay_WidgetWithoutNorm_FallsBackToText()
    {
        var elements = new List<PlacedElement>
        {
            new() { Id = "cpuModel", X = 1, Y = 2, Widget = "bar" },
            new() { Id = "time", X = 3, Y = 4, Widget = "gauge" },
        };
        var overlay = Measurements.BuildOverlay(elements, Measurements.Sample());
        Assert.Equal(2, overlay.Count);
        Assert.All(overlay, item => Assert.Equal("text", item.widget));
    }

    [Fact]
    public void Norm_ValuesAreClampedBetweenZeroAndOne()
    {
        var hot = new SensorSnapshot { CpuTemp = 150, CpuLoad = 200, RamUsedGb = 999, RamTotalGb = 32 };
        foreach (var m in Measurements.All)
        {
            var n = m.Norm?.Invoke(hot);
            if (n == null) continue;
            Assert.InRange(n.Value, 0.0, 1.0);
        }

        var cold = new SensorSnapshot { CpuTemp = -10, CpuLoad = -5 };
        foreach (var m in Measurements.All)
        {
            var n = m.Norm?.Invoke(cold);
            if (n == null) continue;
            Assert.InRange(n.Value, 0.0, 1.0);
        }
    }

    [Fact]
    public void Render_WithBarAndGaugeWidgets_ProducesFrame()
    {
        var elements = new List<PlacedElement>
        {
            new() { Id = "cpuUsage", X = 40, Y = 60, Widget = "bar" },
            new() { Id = "gpuUsage", X = 120, Y = 160, Widget = "gauge" },
            new() { Id = "cpuTemp", X = 40, Y = 200, Widget = "text" },
        };
        var overlay = Measurements.BuildOverlay(elements, Measurements.Sample());
        var jpeg = FrameRenderer.Render(240, 240, "t", 0, null, null, -1, -1, -1, -1, -1, -1, overlay);
        Assert.NotEmpty(jpeg);
        // JPEG magic bytes
        Assert.Equal(0xFF, jpeg[0]);
        Assert.Equal(0xD8, jpeg[1]);
    }

    [Fact]
    public void BuildOverlay_CarriesPerElementColorAndSize()
    {
        var overlay = Measurements.BuildOverlay(
            new List<PlacedElement> { new() { Id = "cpuTemp", Color = "#FF0000", FontSize = 30 } },
            Measurements.Sample());
        Assert.Equal("#FF0000", overlay[0].color);
        Assert.Equal(30f, overlay[0].size);
    }

    [Fact]
    public void Needs_OnlyPollsHardwareTheElementsUse()
    {
        var clockOnly = new PanelSettings { Mode = "image", Elements = { new() { Id = "time" }, new() { Id = "weather" } } };
        Assert.False(PanelKit.PanelRunner.Needs(clockOnly).Any);

        var mixed = new PanelSettings { Mode = "image", Elements = { new() { Id = "gpuTemp" }, new() { Id = "cpuFan" } } };
        var n = PanelKit.PanelRunner.Needs(mixed);
        Assert.True(n.Gpu && n.Motherboard);
        Assert.False(n.Cpu || n.Memory || n.Network);

        var disabled = new PanelSettings { Enabled = false, Mode = "sensors" };
        Assert.False(PanelKit.PanelRunner.Needs(disabled).Any);
    }

    [Fact]
    public void ElementLayout_RoundSpreadsElementsOnCircle()
    {
        var elements = new List<PlacedElement>
        {
            new() { Id = "cpuTemp", X = 0, Y = 0 },
            new() { Id = "gpuTemp", X = 0, Y = 0 },
        };
        var items = Measurements.ElementLayout(elements, Measurements.Sample(), "round", 240, 240);
        Assert.Equal(2, items.Count);
        // radius = 240 * 0.35 = 84 centred at 120,120: first at 12 o'clock, second at 6.
        Assert.Equal((120, 36), (items[0].x, items[0].y));
        Assert.Equal((120, 204), (items[1].x, items[1].y));
    }

    [Fact]
    public void ElementLayout_RoundPinnedElementKeepsItsPosition()
    {
        var elements = new List<PlacedElement>
        {
            new() { Id = "cpuTemp", X = 40, Y = 50, Pinned = true },
            new() { Id = "gpuTemp", X = 0, Y = 0 },
        };
        var items = Measurements.ElementLayout(elements, Measurements.Sample(), "round", 240, 240);
        Assert.Equal((40, 50), (items[0].x, items[0].y));
        // The unpinned one keeps its circle slot (index 1 of 2).
        Assert.Equal((120, 204), (items[1].x, items[1].y));
    }

    [Fact]
    public void ElementLayout_MatchesBuildOverlay()
    {
        var elements = new List<PlacedElement>
        {
            new() { Id = "cpuTemp", Widget = "bar" },
            new() { Id = "gpuTemp", Widget = "gauge", Title = "GPU custom" },
        };
        var snap = Measurements.Sample();
        var layout = Measurements.ElementLayout(elements, snap, "round", 240, 240);
        var overlay = Measurements.BuildOverlay(elements, snap, "round", 240, 240);
        Assert.Equal(layout.Count, overlay.Count);
        for (int i = 0; i < layout.Count; i++)
        {
            Assert.Equal(layout[i].text, overlay[i].text);
            Assert.Equal(layout[i].x, overlay[i].x);
            Assert.Equal(layout[i].y, overlay[i].y);
            Assert.Equal(layout[i].widget, overlay[i].widget);
            Assert.Equal(layout[i].norm, overlay[i].norm);
        }
    }

    [Fact]
    public void BackgroundRect_DefaultsToTheWholePanel()
    {
        var s = new PanelSettings();
        Assert.False(s.HasCustomBackgroundRect);
        Assert.Equal((0, 0, 240, 240), s.BackgroundRect(240, 240));

        s.ImageX = 10; s.ImageY = 20; s.ImageW = 100; s.ImageH = 80;
        Assert.True(s.HasCustomBackgroundRect);
        Assert.Equal((10, 20, 100, 80), s.BackgroundRect(240, 240));
    }

    [Fact]
    public void ResolveJpegQuality_ExplicitWinsOverBackendPreferred()
    {
        var s = new PanelSettings();
        Assert.Equal(45, s.ResolveJpegQuality(45));   // auto: the backend's value
        s.JpegQuality = 80;
        Assert.Equal(80, s.ResolveJpegQuality(45));   // explicit wins
        s.JpegQuality = 150;
        Assert.Equal(100, s.ResolveJpegQuality(45));  // clamped
    }

    [Fact]
    public void VendorMeasurements_FormatFromTheSnapshot()
    {
        var s = Measurements.Sample();
        s.Time = new DateTime(2026, 12, 20, 15, 4, 5);
        // Same interpolation as the catalog: the decimal separator follows the OS culture.
        Assert.Equal($"{13.4f:F1} GB", Measurements.Find("ramUsedGb")!.Format(s));
        Assert.Equal($"{18.6f:F1} GB", Measurements.Find("ramFreeGb")!.Format(s));
        Assert.Equal($"{32.0f:F1} GB", Measurements.Find("ramTotalGb")!.Format(s));
        Assert.Equal($"{13.4f * 1024:F0} MB", Measurements.Find("ramUsedMb")!.Format(s));
        Assert.Equal($"{18.6f * 1024:F0} MB", Measurements.Find("ramFreeMb")!.Format(s));
        Assert.Equal($"{32.0f * 1024:F0} MB", Measurements.Find("ramTotalMb")!.Format(s));
        Assert.Equal($"↑{1200:F0} KB/s", Measurements.Find("netUp")!.Format(s));
        Assert.Equal($"↓{45000:F0} KB/s", Measurements.Find("netDown")!.Format(s));
        Assert.Equal($"{6.2f:F1} GB", Measurements.Find("gpuMemUsed")!.Format(s));
        Assert.Matches(@"^\d{2}:\d{2}$", Measurements.Find("timeShort")!.Format(s));
        Assert.Matches(@"^\d{4}-\d{2}-\d{2}$", Measurements.Find("date")!.Format(s));
        Assert.Equal(s.Time.ToString("dddd"), Measurements.Find("weekday")!.Format(s));
        Assert.Contains("2026", Measurements.Find("dateLong")!.Format(s));
    }

    [Fact]
    public void FontPath_Serializes()
    {
        var cfg = new AppConfig();
        cfg.Fx.FontPath = @"C:\Windows\Fonts\arial.ttf";
        var json = System.Text.Json.JsonSerializer.Serialize(cfg);
        var back = System.Text.Json.JsonSerializer.Deserialize<AppConfig>(json)!;
        Assert.Equal(@"C:\Windows\Fonts\arial.ttf", back.Fx.FontPath);
        Assert.Null(back.Tx.FontPath);
    }

    [Fact]
    public void FormatWithExtra_WorldTimeAndCountdown()
    {
        var snap = Measurements.Sample();
        snap.Time = new DateTime(2026, 12, 20, 15, 0, 0);

        var world = new PlacedElement { Id = "worldTime", Extra = "+3" };
        Assert.Equal("18:00", Measurements.FormatWithExtra(world, snap, Measurements.Find("worldTime")!));
        world.Extra = "-5.5";
        Assert.Equal("09:30", Measurements.FormatWithExtra(world, snap, Measurements.Find("worldTime")!));
        world.Extra = null; // no extra: the local time
        Assert.Equal("15:00", Measurements.FormatWithExtra(world, snap, Measurements.Find("worldTime")!));

        var countdown = new PlacedElement { Id = "countdown", Extra = "2026-12-25" };
        Assert.Equal("en 5 días", Measurements.FormatWithExtra(countdown, snap, Measurements.Find("countdown")!));
        countdown.Extra = "2026-12-20";
        Assert.Equal("hoy", Measurements.FormatWithExtra(countdown, snap, Measurements.Find("countdown")!));
        countdown.Extra = "2026-12-18";
        Assert.Equal("hace 2 días", Measurements.FormatWithExtra(countdown, snap, Measurements.Find("countdown")!));
        countdown.Extra = "no es fecha";
        Assert.Equal("sin fecha", Measurements.FormatWithExtra(countdown, snap, Measurements.Find("countdown")!));
    }

    [Fact]
    public void PlacedElement_ImageFields_Serialize()
    {
        var cfg = new AppConfig();
        cfg.Fx.Elements.Add(new PlacedElement { ImagePath = @"C:\img.png", X = 1, Y = 2, W = 30, H = 40 });
        var path = Path.Combine(Path.GetTempPath(), $"panelkit_test_{System.Guid.NewGuid():N}.json");
        try
        {
            cfg.Save(path);
            var loaded = AppConfig.Load(path);
            Assert.Equal(@"C:\img.png", loaded.Fx.Elements[0].ImagePath);
            Assert.Equal((30, 40), (loaded.Fx.Elements[0].W, loaded.Fx.Elements[0].H));
        }
        finally
        {
            if (File.Exists(path)) File.Delete(path);
        }
    }

    [Fact]
    public void PlacedElement_Pinned_Serializes()
    {
        var cfg = new AppConfig();
        cfg.Fx.Elements.Add(new PlacedElement { Id = "cpuTemp", X = 7, Y = 9, Pinned = true });
        var path = Path.Combine(Path.GetTempPath(), $"panelkit_test_{System.Guid.NewGuid():N}.json");
        try
        {
            cfg.Save(path);
            var loaded = AppConfig.Load(path);
            Assert.True(loaded.Fx.Elements[0].Pinned);
            Assert.Equal(7, loaded.Fx.Elements[0].X);
            Assert.Equal(9, loaded.Fx.Elements[0].Y);
        }
        finally
        {
            if (File.Exists(path)) File.Delete(path);
        }
    }
}
