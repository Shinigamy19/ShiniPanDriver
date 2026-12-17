using System;
using PanelKit;
using PanelKit.Rendering;
using Xunit;

namespace PanelKit.Tests;

public class DisplayPowerTests
{
    [Fact]
    public void SuspendAndResume_ToggleDisplayState()
    {
        DisplayPower.Process((IntPtr)0x0004, IntPtr.Zero); // PBT_APMSUSPEND
        Assert.False(DisplayPower.IsOn);

        DisplayPower.Process((IntPtr)0x0012, IntPtr.Zero); // PBT_APMRESUMEAUTOMATIC
        Assert.True(DisplayPower.IsOn);
    }

    [Fact]
    public void BlackJpeg_IsAValidBlackFrame()
    {
        var jpeg = FrameRenderer.BlackJpeg(240, 240);
        Assert.True(jpeg.Length > 2);
        Assert.Equal(0xFF, jpeg[0]);
        Assert.Equal(0xD8, jpeg[1]); // JPEG SOI marker

        using var bmp = SkiaSharp.SKBitmap.Decode(jpeg);
        Assert.NotNull(bmp);
        var p = bmp!.GetPixel(120, 120);
        Assert.True(p.Red < 8 && p.Green < 8 && p.Blue < 8, $"not black: {p}");
    }
}
