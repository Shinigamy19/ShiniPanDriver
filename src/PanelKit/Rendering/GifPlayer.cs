using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using SkiaSharp;

namespace PanelKit.Rendering;

/// <summary>
/// Decodes an animated GIF and provides frames at the correct timing.
/// Uses System.Drawing (GDI+) which is available on .NET Framework 4.8.
/// </summary>
public sealed class GifPlayer : IDisposable
{
    private readonly Image _image;
    private readonly FrameDimension _dimension;
    private readonly int _frameCount;
    private readonly int[] _frameDelays; // ms per frame
    private readonly DateTime _startTime;
    private bool _disposed;

    public int FrameCount => _frameCount;
    public int Width => _image.Width;
    public int Height => _image.Height;

    public GifPlayer(string path)
    {
        _image = Image.FromFile(path);
        _dimension = new FrameDimension(_image.FrameDimensionsList[0]);
        _frameCount = _image.GetFrameCount(_dimension);
        _frameDelays = new int[_frameCount];

        // Read frame delays from GIF metadata (property 0x5100)
        var prop = _image.GetPropertyItem(0x5100);
        if (prop != null)
        {
            for (int i = 0; i < _frameCount && i * 4 + 3 < prop.Value.Length; i++)
            {
                int delay = BitConverter.ToInt32(prop.Value, i * 4) * 10; // 1/100s → ms
                _frameDelays[i] = delay > 0 ? delay : 100;
            }
        }
        else
        {
            for (int i = 0; i < _frameCount; i++) _frameDelays[i] = 100;
        }

        _startTime = DateTime.Now;
        // Select first frame
        _image.SelectActiveFrame(_dimension, 0);
    }

    /// <summary>Returns the SKBitmap for the current frame based on elapsed time.</summary>
    public SKBitmap GetCurrentFrame()
    {
        if (_disposed) throw new ObjectDisposedException(nameof(GifPlayer));

        // Compute current frame index from elapsed time
        long elapsed = (long)(DateTime.Now - _startTime).TotalMilliseconds;
        long total = 0;
        foreach (var d in _frameDelays) total += d;
        if (total <= 0) total = 100 * _frameCount;
        elapsed %= total;

        int idx = 0;
        long acc = 0;
        for (int i = 0; i < _frameCount; i++)
        {
            acc += _frameDelays[i];
            if (elapsed < acc) { idx = i; break; }
            idx = i;
        }

        _image.SelectActiveFrame(_dimension, idx);

        // Convert to SKBitmap
        using var ms = new MemoryStream();
        _image.Save(ms, ImageFormat.Png);
        ms.Position = 0;
        using var skData = SKData.Create(ms);
        using var skImg = SKImage.FromEncodedData(skData);
        var bmp = new SKBitmap(skImg.Width, skImg.Height);
        using var canvas = new SKCanvas(bmp);
        canvas.DrawImage(skImg, 0, 0);
        return bmp;
    }

    public void Dispose()
    {
        if (!_disposed) { _image.Dispose(); _disposed = true; }
    }
}