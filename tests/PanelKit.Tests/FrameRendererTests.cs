using System;
using System.Collections.Generic;
using System.IO;
using PanelKit.Rendering;
using SkiaSharp;
using Xunit;

namespace PanelKit.Tests;

public class FrameRendererTests
{
    [Fact]
    public void RenderBitmap_RoundRingRadius_IsConfigurable()
    {
        static bool RingLit(SKBitmap bmp, int cx, int cy, int r)
        {
            for (int d = -3; d <= 3; d++)
            {
                var p = bmp.GetPixel(cx + r + d, cy);
                if (p.Red > 140 && p.Green > 140) return true;
            }
            return false;
        }
        using var small = FrameRenderer.RenderBitmap(240, 240, "", roundFrame: true, roundRadius: 60);
        using var big = FrameRenderer.RenderBitmap(240, 240, "", roundFrame: true, roundRadius: 100);
        Assert.True(RingLit(small, 120, 120, 60), "ring at r=60 missing");
        Assert.False(RingLit(small, 120, 120, 100), "unexpected ring at r=100");
        Assert.True(RingLit(big, 120, 120, 100), "ring at r=100 missing");

        using var none = FrameRenderer.RenderBitmap(240, 240, "", roundFrame: true, roundRadius: 100, roundRing: false);
        Assert.False(RingLit(none, 120, 120, 100), "ring should be hidden");

        using var red = FrameRenderer.RenderBitmap(240, 240, "", roundFrame: true, roundRadius: 100, ringColor: "#FF0000");
        bool redLit = false;
        for (int d = -3; d <= 3; d++)
        {
            var q = red.GetPixel(220 + d, 120);
            if (q.Red > 140 && q.Green < 80) redLit = true;
        }
        Assert.True(redLit, "ring should be red");
    }

    [Fact]
    public void RenderBitmap_DrawsBackgroundAtCustomRect()
    {
        using var bg = new SKBitmap(240, 240);
        using (var c = new SKCanvas(bg)) c.Clear(new SKColor(255, 0, 0));
        using var frame = FrameRenderer.RenderBitmap(240, 240, "", 0, bg,
            backgroundRect: new SKRect(100, 100, 140, 140));

        var inside = frame.GetPixel(120, 120);
        var outside = frame.GetPixel(20, 20);
        Assert.True(inside.Red > 200 && inside.Green < 40, $"inside not red: {inside}");
        Assert.False(outside.Red > 200 && outside.Green < 40, $"outside should not be red: {outside}");
    }

    [Fact]
    public void RenderBitmap_DrawsImageOverlay()
    {
        using var src = new SKBitmap(8, 8);
        using (var c = new SKCanvas(src)) c.Clear(new SKColor(255, 0, 0));
        using var frame = FrameRenderer.RenderBitmap(240, 240, "", 0,
            images: new List<(SKBitmap, int, int, int, int)> { (src, 100, 100, 8, 8) });

        var p = frame.GetPixel(104, 104);
        Assert.True(p.Red > 200 && p.Green < 40 && p.Blue < 40, $"expected red, got {p}");
    }

    [Theory]
    [InlineData(240, 240)]
    [InlineData(462, 1920)]
    [InlineData(1920, 462)]
    public void Render_ProducesValidJpegOfRequestedSize(int w, int h)
    {
        var jpeg = FrameRenderer.Render(w, h, "TEST", 0);
        Assert.NotNull(jpeg);
        Assert.True(jpeg.Length > 100, "jpeg too small");
        // JPEG magic bytes
        Assert.Equal(0xFF, jpeg[0]);
        Assert.Equal(0xD8, jpeg[1]);
        // decode back
        using var data = SKData.CreateCopy(jpeg);
        using var img = SKImage.FromEncodedData(data);
        Assert.NotNull(img);
        Assert.Equal(w, img.Width);
        Assert.Equal(h, img.Height);
    }

    [Fact]
    public void Render_WithRotation_DoesNotThrow()
    {
        var jpeg = FrameRenderer.Render(240, 240, "rot", 180);
        Assert.True(jpeg.Length > 100);
    }

    [Fact]
    public void Render_WithBackground_UsesIt()
    {
        using var bg = new SKBitmap(10, 10);
        using (var c = new SKCanvas(bg)) c.Clear(SKColors.Red);
        var jpeg = FrameRenderer.Render(64, 64, "bg", 0, bg);
        Assert.True(jpeg.Length > 100);
    }

    private static SKBitmap Solid(int w, int h, SKColor color)
    {
        var b = new SKBitmap(w, h);
        using (var c = new SKCanvas(b)) c.Clear(color);
        return b;
    }

    [Theory]
    [InlineData("contain", false)] // wide image letterboxed: top row stays background
    [InlineData("cover", true)]    // cover fills the whole frame
    [InlineData("stretch", true)]
    public void DrawFitted_RespectsFitMode(string fit, bool topFilled)
    {
        using var src = Solid(200, 50, SKColors.Red);
        using var dst = Solid(100, 100, SKColors.Black);
        using (var c = new SKCanvas(dst)) FrameRenderer.DrawFitted(c, src, new SKRect(0, 0, 100, 100), fit);
        Assert.Equal(topFilled, dst.GetPixel(50, 2).Red > 200);
        Assert.True(dst.GetPixel(50, 50).Red > 200); // centre always covered
    }

    [Fact]
    public void Downscale_ShrinksLargeAndKeepsSmall()
    {
        using var big = Solid(4000, 1000, SKColors.Blue);
        using var scaled = FrameRenderer.Downscale(big, 240, 240);
        Assert.Equal(240, scaled.Height); // covers the panel's longest side
        Assert.Equal(960, scaled.Width);  // aspect kept

        using var small = Solid(100, 100, SKColors.Blue);
        Assert.Same(small, FrameRenderer.Downscale(small, 240, 240));
    }

    [Fact]
    public void ParseColor_FallsBackToWhite()
    {
        Assert.Equal(SKColors.White, FrameRenderer.ParseColor(null));
        Assert.Equal(SKColors.White, FrameRenderer.ParseColor("nope"));
        Assert.Equal(new SKColor(0xFF, 0x80, 0x00), FrameRenderer.ParseColor("#FF8000"));
    }

    [Fact]
    public void Black_EncodesAnAllBlackJpeg()
    {
        var jpeg = FrameRenderer.Black(240, 240);
        Assert.NotEmpty(jpeg);
        using var bmp = SKBitmap.Decode(jpeg);
        Assert.NotNull(bmp);
        Assert.Equal(240, bmp!.Width);
        var px = bmp.GetPixel(120, 120);
        // JPEG is lossy: black comes back near-black, never a bright value.
        Assert.True(px.Red <= 8 && px.Green <= 8 && px.Blue <= 8, $"pixel {px}");
    }
}
public class FrameRendererChromeTests
{
    [Fact]
    public void RenderBitmap_HiddenTitleAndClock_DrawsNoText()
    {
        using var bmp = FrameRenderer.RenderBitmap(240, 240, "", 0, showClock: false);
        for (int y = 0; y < bmp.Height; y++)
            for (int x = 0; x < bmp.Width; x++)
            {
                var p = bmp.GetPixel(x, y);
                Assert.False(p.Red > 200 && p.Green > 200 && p.Blue > 200, $"white text pixel at {x},{y}");
            }
    }
}
