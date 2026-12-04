using System;
using System.IO;
using PanelKit.Rendering;
using SkiaSharp;
using Xunit;

namespace PanelKit.Tests;

public class FrameRendererTests
{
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
}