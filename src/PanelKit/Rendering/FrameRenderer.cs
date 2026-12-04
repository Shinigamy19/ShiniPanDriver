using System;
using SkiaSharp;

namespace PanelKit.Rendering;

public static class FrameRenderer
{
    public static byte[] Render(int width, int height, string title = "PANELKIT", int rotationDeg = 0)
    {
        var info = new SKImageInfo(width, height, SKColorType.Bgra8888, SKAlphaType.Premul);
        using var bmp = new SKBitmap(info);
        using (var c = new SKCanvas(bmp))
        {
            c.Clear(new SKColor(12, 10, 20));

            if (rotationDeg != 0)
            {
                c.Translate(width / 2f, height / 2f);
                c.RotateDegrees(rotationDeg);
                c.Translate(-width / 2f, -height / 2f);
            }

            using var p = new SKPaint { IsAntialias = true };
            p.Color = new SKColor(255, 120, 0);
            c.DrawRect(new SKRect(0, 0, width, Math.Min(120, height / 6)), p);
            c.DrawRect(new SKRect(0, height - Math.Min(120, height / 6), width, height), p);

            p.Color = SKColors.White;
            using (var f = new SKFont(SKTypeface.Default, Math.Max(24, width / 16)))
                c.DrawText("PANELKIT", 24, Math.Max(40, height / 8), SKTextAlign.Left, f, p);

            p.Color = SKColors.White;
            using (var f = new SKFont(SKTypeface.Default, Math.Max(18, width / 24)))
                c.DrawText(title, 24, Math.Max(80, height / 4), SKTextAlign.Left, f, p);

            p.Color = SKColors.White;
            using (var f = new SKFont(SKTypeface.Default, Math.Max(16, width / 32)))
                c.DrawText(DateTime.Now.ToString("HH:mm:ss"), 24, Math.Max(120, height / 2), SKTextAlign.Left, f, p);
        }
        using var img = SKImage.FromBitmap(bmp);
        using var data = img.Encode(SKEncodedImageFormat.Jpeg, 80);
        return data.ToArray();
    }
}