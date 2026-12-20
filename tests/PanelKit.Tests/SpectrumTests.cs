using System;
using System.Collections.Generic;
using PanelKit.Config;
using PanelKit.Rendering;
using PanelKit.Sensors;
using Xunit;

namespace PanelKit.Tests;

public class SpectrumTests
{
    [Fact]
    public void Fft_FindsTheSineFrequency()
    {
        const int n = 1024;
        const int bin = 64;
        var re = new float[n];
        var im = new float[n];
        for (int i = 0; i < n; i++) re[i] = (float)Math.Sin(2 * Math.PI * bin * i / n);
        SpectrumAnalyzer.Fft(re, im);
        int peak = 0;
        double best = 0;
        for (int i = 1; i < n / 2; i++)
        {
            double mag = Math.Sqrt(re[i] * re[i] + im[i] * im[i]);
            if (mag > best) { best = mag; peak = i; }
        }
        Assert.Equal(bin, peak);
    }

    [Fact]
    public void SpectrumElement_KeepsTheSpectrumWidget()
    {
        var snap = Measurements.Sample();
        snap.Volume = 0.4f;
        var els = new List<PlacedElement> { new() { Id = "spectrum", Widget = "spectrum", X = 5, Y = 6 } };
        var layout = Measurements.ElementLayout(els, snap, "free", 240, 240);
        Assert.Single(layout);
        Assert.Equal("spectrum", layout[0].widget);
        Assert.Equal(0.4, layout[0].norm, 3);
    }

    [Fact]
    public void RenderBitmap_SpectrumWidget_DrawsBars()
    {
        var bands = new float[SpectrumAnalyzer.Bands];
        bands[12] = 1f;
        var overlay = new List<(string text, int x, int y, string widget, double norm, string? color, float size)>
        {
            ("AUDIO", 120, 200, "spectrum", 0, null, 0),
        };
        using var with = FrameRenderer.RenderBitmap(240, 240, "", 0, overlay: overlay, spectrum: bands);
        using var without = FrameRenderer.RenderBitmap(240, 240, "", 0, overlay: overlay);
        bool differs = false;
        for (int y = 180; y < 200 && !differs; y++)
            for (int x = 0; x < 240 && !differs; x++)
                differs = with.GetPixel(x, y) != without.GetPixel(x, y);
        Assert.True(differs, "the spectrum bars changed no pixel");
    }
}
