using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using SkiaSharp;

namespace PanelKit.Rendering;

/// <summary>
/// Decodes an animated image and provides frames at the correct timing.
/// GIF goes through System.Drawing (GDI+, available on .NET Framework 4.8);
/// anything GDI+ cannot read (animated WebP, often renamed to .gif) goes
/// through SkiaSharp's SKCodec.
/// </summary>
public sealed class GifPlayer : IDisposable
{
    private Image? _image;
    private SKCodec? _codec;
    private readonly FrameDimension? _dimension;
    private readonly int _frameCount;
    private readonly int[] _frameDelays; // ms per frame
    private readonly DateTime _startTime;
    private bool _disposed;

    public int FrameCount => _frameCount;
    public int Width => _image?.Width ?? _codec?.Info.Width ?? 0;
    public int Height => _image?.Height ?? _codec?.Info.Height ?? 0;

    /// <summary>The animation's own speed (frames per second, from its delays).</summary>
    public double NativeFps => _totalMs > 0 ? _frameCount * 1000.0 / _totalMs : 0;

    private readonly long _totalMs;
    private readonly int _targetW, _targetH;
    private SKBitmap? _cached;       // GDI+ path: last frame handed out
    private int _cachedIndex = -1;
    private int _index;             // current frame
    private DateTime _nextFrame;    // when the next frame is due

    // Skia path: frames must be decoded in order (disposal/blending depend on the
    // previous one), so they are decoded once and kept.
    private readonly List<SKBitmap> _frames = new();
    private int _decodedUpTo = -1;

    /// <param name="targetW">Panel width; frames larger than the panel are downscaled once per frame change.</param>
    public GifPlayer(string path, int targetW = 4096, int targetH = 4096)
    {
        _targetW = targetW;
        _targetH = targetH;
        try
        {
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
            // Select first frame
            _image.SelectActiveFrame(_dimension, 0);
        }
        catch
        {
            // GDI+ only knows GIF/bitmap formats; Skia reads WebP and friends.
            _image?.Dispose();
            _image = null;
            _codec = SKCodec.Create(path);
            if (_codec == null) throw;
            _frameCount = Math.Max(1, _codec.FrameCount);
            _frameDelays = new int[_frameCount];
            var info = _codec.FrameInfo;
            for (int i = 0; i < _frameCount; i++)
            {
                int delay = info != null && i < info.Length ? info[i].Duration : 100;
                _frameDelays[i] = delay >= 20 ? delay : 100;
            }
        }

        foreach (var d in _frameDelays) _totalMs += d;
        if (_totalMs <= 0) _totalMs = 100L * Math.Max(1, _frameCount);
        _startTime = DateTime.Now;
        _nextFrame = _startTime.AddMilliseconds(Math.Max(20, _frameDelays[0]));
    }

    /// <summary>
    /// Returns the frame for the current time. The bitmap is owned by the player and
    /// reused until the frame index changes: callers must not dispose it.
    /// </summary>
    public SKBitmap GetCurrentFrame()
    {
        if (_disposed) throw new ObjectDisposedException(nameof(GifPlayer));

        var now = DateTime.Now;
        if (now >= _nextFrame)
        {
            // At most one frame per call: when the panel is slower than the media it
            // plays slightly slower instead of skipping frames (which looks like jumps).
            _index = (_index + 1) % _frameCount;
            _nextFrame = now.AddMilliseconds(Math.Max(20, _frameDelays[_index]));
        }
        int idx = _index;

        if (_image != null)
        {
            if (idx == _cachedIndex && _cached != null) return _cached;

            _image.SelectActiveFrame(_dimension!, idx);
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

        // Skia path: decode every frame up to idx, in order.
        var codec = _codec!;
        var info2 = codec.Info;
        while (_decodedUpTo < idx)
        {
            int next = _decodedUpTo + 1;
            var bmp = new SKBitmap(info2);
            var opts = new SKCodecOptions(next, next == 0 ? -1 : next - 1);
            var res = codec.GetPixels(info2, bmp.GetPixels(), opts);
            if (res != SKCodecResult.Success && res != SKCodecResult.IncompleteInput) { bmp.Dispose(); break; }
            _frames.Add(bmp);
            _decodedUpTo = next;
        }
        if (_frames.Count == 0) return _cached ??= new SKBitmap(1, 1);

        int at = Math.Min(idx, _frames.Count - 1);
        var fullFrame = _frames[at];
        var scaled = FrameRenderer.Downscale(fullFrame, _targetW, _targetH);
        if (!ReferenceEquals(scaled, fullFrame))
        {
            _frames[at] = scaled; // keep the panel-sized copy, drop the big one
            fullFrame.Dispose();
        }
        return scaled;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _image?.Dispose();
        _codec?.Dispose();
        foreach (var f in _frames) f.Dispose();
        _frames.Clear();
        _cached?.Dispose();
        _disposed = true;
    }
}
