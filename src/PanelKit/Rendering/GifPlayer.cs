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

    private readonly long _totalMs;
    private readonly int _targetW, _targetH;
    private SKBitmap? _cached;
    private int _cachedIndex = -1;

    /// <param name="targetW">Panel width; frames larger than the panel are downscaled once per frame change.</param>
    public GifPlayer(string path, int targetW = 4096, int targetH = 4096)
    {
        _targetW = targetW;
        _targetH = targetH;
        _image = Image.FromFile(path);
        _dimension = new FrameDimension(_image.FrameDimensionsList[0]);
        _frameCount = _image.GetFrameCount(_dimension);
        _frameDelays = new int[_frameCount];
        for (int i = 0; i < _frameCount; i++) _frameDelays[i] = 100;

        // Read frame delays from GIF metadata (property 0x5100)
        var prop = Array.IndexOf(_image.PropertyIdList, 0x5100) >= 0 ? _image.GetPropertyItem(0x5100) : null;
        if (prop != null)
        {
            for (int i = 0; i < _frameCount && i * 4 + 3 < prop.Value.Length; i++)
            {
                int delay = BitConverter.ToInt32(prop.Value, i * 4) * 10; // 1/100s → ms
                _frameDelays[i] = delay >= 20 ? delay : 100; // browsers treat <20 ms as 100 ms
            }
        }

        foreach (var d in _frameDelays) _totalMs += d;
        if (_totalMs <= 0) _totalMs = 100L * Math.Max(1, _frameCount);
        _startTime = DateTime.Now;
        // Select first frame
        _image.SelectActiveFrame(_dimension, 0);
    }

    /// <summary>
    /// Returns the frame for the current time. The bitmap is owned by the player and
    /// reused until the frame index changes: callers must not dispose it.
    /// </summary>
    public SKBitmap GetCurrentFrame()
    {
        if (_disposed) throw new ObjectDisposedException(nameof(GifPlayer));

        long elapsed = (long)(DateTime.Now - _startTime).TotalMilliseconds % _totalMs;
        int idx = _frameCount - 1;
        long acc = 0;
        for (int i = 0; i < _frameCount; i++)
        {
            acc += _frameDelays[i];
            if (elapsed < acc) { idx = i; break; }
        }
        if (idx == _cachedIndex && _cached != null) return _cached;

        _image.SelectActiveFrame(_dimension, idx);
        using var gdi = new Bitmap(_image.Width, _image.Height, PixelFormat.Format32bppPArgb);
        using (var g = Graphics.FromImage(gdi)) g.DrawImageUnscaled(_image, 0, 0);
        var data = gdi.LockBits(new Rectangle(0, 0, gdi.Width, gdi.Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppPArgb);
        try
        {
            using var full = new SKBitmap();
            full.InstallPixels(new SKImageInfo(gdi.Width, gdi.Height, SKColorType.Bgra8888, SKAlphaType.Premul), data.Scan0, data.Stride);
            var frame = FrameRenderer.Downscale(full, _targetW, _targetH);
            if (ReferenceEquals(frame, full)) frame = full.Copy(); // full only wraps GDI memory
            _cached?.Dispose();
            _cached = frame;
            _cachedIndex = idx;
        }
        finally { gdi.UnlockBits(data); }
        return _cached;
    }

    public void Dispose()
    {
        if (!_disposed) { _image.Dispose(); _cached?.Dispose(); _disposed = true; }
    }
}