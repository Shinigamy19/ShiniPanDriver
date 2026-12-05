using System;
using System.Collections.Generic;
using SkiaSharp;

namespace PanelKit.Rendering;

public static class FrameRenderer
{
    public static byte[] Render(int width, int height, string title = "PANELKIT", int rotationDeg = 0, SKBitmap? background = null, string? sensorText = null,
        int titleX = -1, int titleY = -1, int sensorX = -1, int sensorY = -1, int clockX = -1, int clockY = -1,
        IReadOnlyList<(string text, int x, int y)>? overlay = null)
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

            if (background != null)
            {
                var src = new SKRect(0, 0, background.Width, background.Height);
                var dst = new SKRect(0, 0, width, height);
                c.DrawBitmap(background, src, dst);
            }
            else
            {
                using var p = new SKPaint { IsAntialias = true };
                p.Color = new SKColor(255, 120, 0);
                c.DrawRect(new SKRect(0, 0, width, Math.Min(120, height / 6)), p);
                c.DrawRect(new SKRect(0, height - Math.Min(120, height / 6), width, height), p);
            }

            using var p2 = new SKPaint { IsAntialias = true };
            int tx = titleX >= 0 ? titleX : 24;
            int ty = titleY >= 0 ? titleY : Math.Max(40, height / 8);
            int sx = sensorX >= 0 ? sensorX : 24;
            int sy = sensorY >= 0 ? sensorY : Math.Max(120, height / 2);
            int cx = clockX >= 0 ? clockX : 24;
            int cy = clockY >= 0 ? clockY : Math.Max(80, height / 4);

            p2.Color = SKColors.White;
            using (var f = new SKFont(SKTypeface.Default, Math.Max(24, width / 16)))
                c.DrawText("PANELKIT", tx, ty, SKTextAlign.Left, f, p2);

            p2.Color = SKColors.White;
            using (var f = new SKFont(SKTypeface.Default, Math.Max(18, width / 24)))
                c.DrawText(title, cx, cy, SKTextAlign.Left, f, p2);

            p2.Color = SKColors.White;
            using (var f = new SKFont(SKTypeface.Default, Math.Max(16, width / 32)))
                c.DrawText(DateTime.Now.ToString("HH:mm:ss"), sx, sy, SKTextAlign.Left, f, p2);

            if (!string.IsNullOrEmpty(sensorText))
            {
                p2.Color = new SKColor(100, 255, 100);
                int y = sy + Math.Max(20, width / 30);
                foreach (var line in sensorText.Split('\n'))
                {
                    using var f = new SKFont(SKTypeface.Default, Math.Max(14, width / 40));
                    c.DrawText(line, sx, y, SKTextAlign.Left, f, p2);
                    y += Math.Max(20, width / 30);
                }
            }

            if (overlay != null && overlay.Count > 0)
            {
                using var f = new SKFont(SKTypeface.Default, Math.Max(16, width / 30));
                foreach (var (text, ox, oy) in overlay)
                {
                    if (string.IsNullOrEmpty(text)) continue;
                    p2.Color = new SKColor(40, 40, 40);
                    c.DrawText(text, ox + 2, oy + 2, SKTextAlign.Left, f, p2);
                    p2.Color = SKColors.White;
                    c.DrawText(text, ox, oy, SKTextAlign.Left, f, p2);
                }
            }
        }
        using var img = SKImage.FromBitmap(bmp);
        using var data = img.Encode(SKEncodedImageFormat.Jpeg, 80);
        return data.ToArray();
    }
}