using System;
using System.Collections.Generic;
using SkiaSharp;

namespace PanelKit.Rendering;

public static class FrameRenderer
{
    private static readonly SKSamplingOptions HighQuality = new(SKCubicResampler.Mitchell);

    public static byte[] Render(int width, int height, string title = "PANELKIT", int rotationDeg = 0, SKBitmap? background = null, string? sensorText = null,
        int titleX = -1, int titleY = -1, int sensorX = -1, int sensorY = -1, int clockX = -1, int clockY = -1,
        IReadOnlyList<(string text, int x, int y, string widget, double norm, string? color, float size)>? overlay = null, bool roundFrame = false,
        string fit = "contain", bool showClock = true,
        IReadOnlyList<(SKBitmap bmp, int x, int y, int w, int h)>? images = null, SKRect? backgroundRect = null,
        int roundRadius = 0, bool roundRing = true, string? ringColor = null, int jpegQuality = 80, SKTypeface? typeface = null,
        float[]? spectrum = null)
    {
        using var bmp = RenderBitmap(width, height, title, rotationDeg, background, sensorText,
            titleX, titleY, sensorX, sensorY, clockX, clockY, overlay, roundFrame, fit, showClock, images, backgroundRect,
            roundRadius, roundRing, ringColor, typeface, spectrum);
        using var img = SKImage.FromBitmap(bmp);
        using var data = img.Encode(SKEncodedImageFormat.Jpeg, jpegQuality);
        return data.ToArray();
    }

    /// <summary>A fully black JPEG (tiny), used to blank a panel without closing its session.</summary>
    public static byte[] Black(int width, int height, int jpegQuality = 40)
    {
        var info = new SKImageInfo(Math.Max(1, width), Math.Max(1, height), SKColorType.Bgra8888, SKAlphaType.Premul);
        using var bmp = new SKBitmap(info);
        using (var c = new SKCanvas(bmp)) c.Clear(SKColors.Black);
        using var img = SKImage.FromBitmap(bmp);
        using var data = img.Encode(SKEncodedImageFormat.Jpeg, jpegQuality);
        return data.ToArray();
    }

    /// <summary>Same as <see cref="Render"/> but returns the raw frame (caller disposes); used by the preview to skip the JPEG round-trip.</summary>
    public static SKBitmap RenderBitmap(int width, int height, string title = "PANELKIT", int rotationDeg = 0, SKBitmap? background = null, string? sensorText = null,
        int titleX = -1, int titleY = -1, int sensorX = -1, int sensorY = -1, int clockX = -1, int clockY = -1,
        IReadOnlyList<(string text, int x, int y, string widget, double norm, string? color, float size)>? overlay = null, bool roundFrame = false,
        string fit = "contain", bool showClock = true,
        IReadOnlyList<(SKBitmap bmp, int x, int y, int w, int h)>? images = null, SKRect? backgroundRect = null,
        int roundRadius = 0, bool roundRing = true, string? ringColor = null, SKTypeface? typeface = null, float[]? spectrum = null)
    {
        var info = new SKImageInfo(width, height, SKColorType.Bgra8888, SKAlphaType.Premul);
        var bmp = new SKBitmap(info);
        float minSide = Math.Min(width, height);
        var centerPt = new SKPoint(width / 2f, height / 2f);
        using (var c = new SKCanvas(bmp))
        {
            c.Clear(new SKColor(12, 10, 20));

            if (rotationDeg != 0)
            {
                c.Translate(width / 2f, height / 2f);
                c.RotateDegrees(rotationDeg);
                c.Translate(-width / 2f, -height / 2f);
            }

            if (roundFrame)
            {
                // ID-COOLING style round window: the display is the circle marked by the
                // ring, so the image fills it (or its own rect) instead of a small inner
                // circle that left a black halo. Values are arranged around it.
                float outlineR = roundRadius > 0 ? roundRadius : minSide * 0.46f;

                if (background != null)
                {
                    c.Save();
                    using var clip = new SKPath();
                    clip.AddCircle(centerPt.X, centerPt.Y, outlineR);
                    c.ClipPath(clip, SKClipOperation.Intersect, true);
                    var dst = backgroundRect ?? new SKRect(0, 0, width, height);
                    DrawFitted(c, background, dst, "cover");
                    c.Restore();
                }

                if (roundRing)
                {
                    using var po = new SKPaint
                    {
                        IsAntialias = true,
                        Style = SKPaintStyle.Stroke,
                        StrokeWidth = Math.Max(2f, minSide / 80f),
                        Color = string.IsNullOrWhiteSpace(ringColor) ? new SKColor(200, 200, 205) : ParseColor(ringColor),
                    };
                    c.DrawCircle(centerPt.X, centerPt.Y, outlineR, po);
                }
            }
            else if (background != null)
            {
                DrawFitted(c, background, backgroundRect ?? new SKRect(0, 0, width, height), fit);
            }
            else
            {
                using var p = new SKPaint { IsAntialias = true };
                p.Color = new SKColor(255, 120, 0);
                c.DrawRect(new SKRect(0, 0, width, Math.Min(120, height / 6)), p);
                c.DrawRect(new SKRect(0, height - Math.Min(120, height / 6), width, height), p);
            }

            if (images != null)
            {
                // User-placed images: fill their rectangle without distorting them.
                foreach (var (ibmp, ix, iy, iw, ih) in images)
                {
                    if (ibmp == null) continue;
                    int dw = iw > 0 ? iw : ibmp.Width;
                    int dh = ih > 0 ? ih : ibmp.Height;
                    DrawFitted(c, ibmp, new SKRect(ix, iy, ix + dw, iy + dh), "cover");
                }
            }

            using var p2 = new SKPaint { IsAntialias = true };

            // The round window is driven entirely by placed elements, so the fixed
            // chrome (banner, title, clock, sensor block) is suppressed there.
            if (!roundFrame)
            {
                int tx = titleX >= 0 ? titleX : 24;
                int ty = titleY >= 0 ? titleY : Math.Max(40, height / 8);
                int sx = sensorX >= 0 ? sensorX : 24;
                int sy = sensorY >= 0 ? sensorY : Math.Max(120, height / 2);
                int cx = clockX >= 0 ? clockX : 24;
                int cy = clockY >= 0 ? clockY : Math.Max(80, height / 4);

                // Each piece sits at the position the editor labels it with (title / clock / sensors).
                p2.Color = SKColors.White;
                if (!string.IsNullOrEmpty(title))
                    using (var f = new SKFont(typeface ?? SKTypeface.Default, Math.Max(24, width / 16)))
                        c.DrawText(title, tx, ty, SKTextAlign.Left, f, p2);

                if (showClock)
                    using (var f = new SKFont(typeface ?? SKTypeface.Default, Math.Max(18, width / 24)))
                        c.DrawText(DateTime.Now.ToString("HH:mm:ss"), cx, cy, SKTextAlign.Left, f, p2);

                if (!string.IsNullOrEmpty(sensorText))
                {
                    p2.Color = new SKColor(100, 255, 100);
                    int y = sy;
                    using var f = new SKFont(typeface ?? SKTypeface.Default, Math.Max(14, width / 40));
                    foreach (var line in sensorText!.Split('\n'))
                    {
                        c.DrawText(line, sx, y, SKTextAlign.Left, f, p2);
                        y += Math.Max(20, width / 30);
                    }
                }
            }

            if (overlay != null && overlay.Count > 0)
            {
                float autoSize = roundFrame ? Math.Max(13f, minSide / 18f) : Math.Max(16, width / 30);
                var align = roundFrame ? SKTextAlign.Center : SKTextAlign.Left;
                foreach (var (text, ox, oy, widget, norm, color, size) in overlay)
                {
                    if (string.IsNullOrEmpty(text)) continue;
                    float fontSize = size > 0 ? size : autoSize;
                    var fg = ParseColor(color);

                    if (widget == "bar")
                    {
                        DrawProgressBar(c, p2, text, ox, oy, norm, fontSize, align, fg);
                        continue;
                    }
                    if (widget == "gauge")
                    {
                        DrawGauge(c, p2, text, ox, oy, norm, fontSize, fg);
                        continue;
                    }
                    if (widget == "spectrum")
                    {
                        DrawSpectrum(c, spectrum, ox, oy, width, height, roundFrame, minSide);
                        continue;
                    }

                    using var f = Font(fontSize, typeface);
                    float drawX = ox;
                    if (roundFrame)
                    {
                        // Keep long values inside the round frame.
                        float half = f.MeasureText(text) / 2f;
                        drawX = Math.Max(6 + half, Math.Min(width - 6 - half, ox));
                    }
                    DrawShadowed(c, p2, text, drawX, oy, align, f, fg);
                }
            }
        }
        return bmp;
    }

    /// <summary>
    /// Draws <paramref name="src"/> into <paramref name="dst"/> keeping its aspect ratio:
    /// "cover" fills and crops, "stretch" distorts, anything else ("contain") letterboxes.
    /// </summary>
    public static void DrawFitted(SKCanvas c, SKBitmap src, SKRect dst, string? fit)
    {
        var srcRect = new SKRect(0, 0, src.Width, src.Height);
        var target = dst;
        if (fit != "stretch" && src.Width > 0 && src.Height > 0)
        {
            float sx = dst.Width / src.Width, sy = dst.Height / src.Height;
            float s = fit == "cover" ? Math.Max(sx, sy) : Math.Min(sx, sy);
            float w = src.Width * s, h = src.Height * s;
            target = SKRect.Create(dst.MidX - w / 2f, dst.MidY - h / 2f, w, h);
        }
        c.Save();
        c.ClipRect(dst);
        using var img = SKImage.FromBitmap(src);
        c.DrawImage(img, srcRect, target, HighQuality);
        c.Restore();
    }

    /// <summary>
    /// Returns a copy no larger than needed to cover <paramref name="w"/>×<paramref name="h"/>,
    /// so huge photos are scaled once at load instead of every frame. Returns the input when already small.
    /// </summary>
    public static SKBitmap Downscale(SKBitmap src, int w, int h)
    {
        int side = Math.Max(w, h); // covers any rotation of the panel
        double s = Math.Max((double)side / src.Width, (double)side / src.Height);
        if (s >= 1) return src;
        var info = new SKImageInfo(Math.Max(1, (int)Math.Ceiling(src.Width * s)), Math.Max(1, (int)Math.Ceiling(src.Height * s)),
            SKColorType.Bgra8888, SKAlphaType.Premul);
        var dst = new SKBitmap(info);
        src.ScalePixels(dst, HighQuality);
        return dst;
    }

    /// <summary>Parses "#RRGGBB"/"#AARRGGBB"; null/invalid gives white.</summary>
    public static SKColor ParseColor(string? hex) =>
        !string.IsNullOrWhiteSpace(hex) && SKColor.TryParse(hex, out var col) ? col : SKColors.White;

    private static void DrawShadowed(SKCanvas c, SKPaint p, string text, float x, float y, SKTextAlign align, SKFont f, SKColor fg)
    {
        p.Color = new SKColor(0, 0, 0, 160);
        c.DrawText(text, x + 2, y + 2, align, f, p);
        p.Color = fg;
        c.DrawText(text, x, y, align, f, p);
    }

    /// <summary>Vendor-style progress bar: label above a rounded track filled to <paramref name="norm"/>.</summary>
    private static void DrawProgressBar(SKCanvas c, SKPaint p, string text, float x, float y,
        double norm, float fontSize, SKTextAlign align, SKColor fg)
    {
        float trackW = Math.Max(80, fontSize * 7);
        float trackH = Math.Max(8, fontSize * 0.5f);
        float left = align == SKTextAlign.Center ? x - trackW / 2f : x;
        var track = new SKRect(left, y + fontSize * 0.35f, left + trackW, y + fontSize * 0.35f + trackH);

        using (var bg = new SKPaint { IsAntialias = true, Color = new SKColor(60, 60, 70) })
            c.DrawRoundRect(track, trackH / 2f, trackH / 2f, bg);

        float fillW = trackW * (float)norm;
        if (fillW > 1)
        {
            var fill = new SKRect(track.Left, track.Top, track.Left + fillW, track.Bottom);
            using (var fp = new SKPaint { IsAntialias = true, Color = BarColor(norm) })
                c.DrawRoundRect(fill, trackH / 2f, trackH / 2f, fp);
        }

        using var tf = Font(fontSize);
        DrawShadowed(c, p, text, x, y, align, tf, fg);
    }

    /// <summary>Vendor-style circular gauge: arc filled to <paramref name="norm"/> with the value inside.</summary>
    private static void DrawGauge(SKCanvas c, SKPaint p, string text, float x, float y,
        double norm, float fontSize, SKColor fg)
    {
        float r = Math.Max(26, fontSize * 2.2f);
        var center = new SKPoint(x, y);

        using (var track = new SKPaint
        {
            IsAntialias = true,
            Style = SKPaintStyle.Stroke,
            StrokeWidth = Math.Max(5, fontSize * 0.35f),
            Color = new SKColor(60, 60, 70),
        })
            c.DrawCircle(center, r, track);

        using (var arc = new SKPaint
        {
            IsAntialias = true,
            Style = SKPaintStyle.Stroke,
            StrokeWidth = Math.Max(5, fontSize * 0.35f),
            StrokeCap = SKStrokeCap.Round,
            Color = BarColor(norm),
        })
        {
            var rect = new SKRect(center.X - r, center.Y - r, center.X + r, center.Y + r);
            // Start at 12 o'clock, sweep clockwise by the normalized fraction.
            c.DrawArc(rect, -90, (float)(360 * norm), false, arc);
        }

        using var f = Font(Math.Max(12, fontSize * 0.8f));
        DrawShadowed(c, p, text, center.X, center.Y, SKTextAlign.Center, f, fg);
    }

    private static SKFont Font(float size, SKTypeface? typeface = null) => new(typeface ?? SKTypeface.Default, size) { Subpixel = true, Edging = SKFontEdging.Antialias };

    /// <summary>Green -> amber -> red as the value fills up.</summary>
    private static SKColor BarColor(double norm)
    {
        if (norm < 0.5) return new SKColor(80, 200, 120);
        if (norm < 0.8) return new SKColor(240, 180, 60);
        return new SKColor(230, 90, 80);
    }

    /// <summary>
    /// Audio spectrum: one rounded bar per band, cyan fading to violet. Centred inside
    /// the round window; anchored at (x, y) otherwise.
    /// </summary>
    private static void DrawSpectrum(SKCanvas c, float[]? bands, float x, float y, int width, int height, bool roundFrame, float minSide)
    {
        if (bands == null || bands.Length == 0) return;
        int n = bands.Length;
        float areaW = roundFrame ? minSide * 0.56f : Math.Max(120, width - 2 * x);
        float maxH = roundFrame ? minSide * 0.16f : Math.Max(40, height / 6f);
        float left = roundFrame ? width / 2f - areaW / 2f : x;
        float baseY = roundFrame ? y + maxH / 2f : y;
        float gap = areaW / n;
        float barW = Math.Max(2, gap * 0.65f);
        using var paint = new SKPaint { IsAntialias = true };
        for (int i = 0; i < n; i++)
        {
            float t = n > 1 ? (float)i / (n - 1) : 0;
            float v = Math.Max(0, Math.Min(1, bands[i]));
            float h = Math.Max(2, v * maxH);
            paint.Color = new SKColor(
                (byte)(0x7D + (0x6D - 0x7D) * t),
                (byte)(0xE8 + (0x28 - 0xE8) * t),
                (byte)(0xFF + (0xD9 - 0xFF) * t));
            float bx = left + i * gap;
            c.DrawRoundRect(new SKRect(bx, baseY - h, bx + barW, baseY), barW / 2f, barW / 2f, paint);
        }
    }
}

