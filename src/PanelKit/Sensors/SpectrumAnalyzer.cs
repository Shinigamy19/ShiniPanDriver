using System;
using NAudio.Wave;

namespace PanelKit.Sensors;

/// <summary>
/// Captures what the default output device plays (WASAPI loopback), runs an FFT and
/// exposes log-spaced band levels 0..1 with fast attack and slow decay.
/// </summary>
public sealed class SpectrumAnalyzer : IDisposable
{
    public const int Bands = 24;
    private const int FftSize = 1024;
    private const float MinHz = 40;
    private const float MaxHz = 16000;

    private WasapiLoopbackCapture? _capture;
    private readonly object _sync = new();
    private readonly float[] _mono = new float[8192];
    private int _monoCount;
    private readonly float[] _raw = new float[Bands];     // latest FFT result
    private readonly float[] _levels = new float[Bands];  // smoothed, exposed
    private DateTime _lastUpdate = DateTime.Now;
    private float _volume;

    /// <summary>True once the loopback device was opened.</summary>
    public bool Running => _capture != null;

    /// <summary>Overall loudness 0..1 (RMS) of the latest block.</summary>
    public float Volume { get { lock (_sync) return _volume; } }

    public void Start()
    {
        if (_capture != null) return;
        try
        {
            _capture = new WasapiLoopbackCapture(); // the default output device
            _capture.DataAvailable += OnData;
            _capture.StartRecording();
        }
        catch
        {
            _capture?.Dispose();
            _capture = null;
        }
    }

    private void OnData(object? sender, WaveInEventArgs e)
    {
        var fmt = _capture?.WaveFormat;
        if (fmt == null || fmt.Encoding != WaveFormatEncoding.IeeeFloat) return;
        int channels = Math.Max(1, fmt.Channels);
        int samples = e.BytesRecorded / 4; // 32-bit float
        var buffer = e.Buffer;

        lock (_sync)
        {
            int frames = samples / channels;
            for (int fr = 0; fr < frames; fr++)
            {
                float sum = 0;
                for (int ch = 0; ch < channels; ch++) sum += BitConverter.ToSingle(buffer, (fr * channels + ch) * 4);
                int at = _monoCount + fr;
                if (at < _mono.Length) _mono[at] = sum / channels;
            }
            _monoCount += frames;

            while (_monoCount >= FftSize)
            {
                ProcessBlock(_mono, fmt.SampleRate);
                Array.Copy(_mono, FftSize, _mono, 0, _monoCount - FftSize);
                _monoCount -= FftSize;
            }
        }
    }

    private void ProcessBlock(float[] mono, int sampleRate)
    {
        var re = new float[FftSize];
        var im = new float[FftSize];
        double sumSq = 0;
        for (int i = 0; i < FftSize; i++)
        {
            // Hann window keeps the spectrum clean.
            double w = 0.5 - 0.5 * Math.Cos(2 * Math.PI * i / (FftSize - 1));
            double v = mono[i] / (FftSize / 8.0); // per-channel sum, roughly normalized
            re[i] = (float)(v * w);
            sumSq += v * v;
        }
        _volume = (float)Math.Min(1.0, Math.Sqrt(sumSq / FftSize) * 4);
        Fft(re, im);
        MapBands(re, im, sampleRate);
    }

    /// <summary>In-place iterative radix-2 FFT (length must be a power of two).</summary>
    public static void Fft(float[] re, float[] im)
    {
        int n = re.Length;
        for (int i = 1, j = 0; i < n; i++)
        {
            int bit = n >> 1;
            for (; (j & bit) != 0; bit >>= 1) j ^= bit;
            j ^= bit;
            if (i < j) { (re[i], re[j]) = (re[j], re[i]); (im[i], im[j]) = (im[j], im[i]); }
        }
        for (int len = 2; len <= n; len <<= 1)
        {
            double ang = -2 * Math.PI / len;
            float wRe = (float)Math.Cos(ang), wIm = (float)Math.Sin(ang);
            for (int i = 0; i < n; i += len)
            {
                float curRe = 1, curIm = 0;
                for (int k = 0; k < len / 2; k++)
                {
                    float uRe = re[i + k], uIm = im[i + k];
                    float vRe = re[i + k + len / 2] * curRe - im[i + k + len / 2] * curIm;
                    float vIm = re[i + k + len / 2] * curIm + im[i + k + len / 2] * curRe;
                    re[i + k] = uRe + vRe; im[i + k] = uIm + vIm;
                    re[i + k + len / 2] = uRe - vRe; im[i + k + len / 2] = uIm - vIm;
                    float nextRe = curRe * wRe - curIm * wIm;
                    curIm = curRe * wIm + curIm * wRe;
                    curRe = nextRe;
                }
            }
        }
    }

    /// <summary>Log-spaced bands (MinHz..MaxHz) from the FFT magnitudes, normalized 0..1.</summary>
    private void MapBands(float[] re, float[] im, int sampleRate)
    {
        int bins = FftSize / 2;
        double binHz = (double)sampleRate / FftSize;
        double ratio = MaxHz / MinHz;
        for (int b = 0; b < Bands; b++)
        {
            double lo = MinHz * Math.Pow(ratio, (double)b / Bands);
            double hi = MinHz * Math.Pow(ratio, (double)(b + 1) / Bands);
            int i0 = Math.Max(1, (int)(lo / binHz)), i1 = Math.Min(bins - 1, (int)(hi / binHz));
            if (i1 < i0) i1 = i0;
            float mag = 0;
            for (int i = i0; i <= i1; i++)
                mag = Math.Max(mag, (float)Math.Sqrt(re[i] * re[i] + im[i] * im[i]));
            // dB scale: -70 dB .. 0 dB -> 0..1
            double db = 20 * Math.Log10(mag + 1e-9);
            _raw[b] = (float)Math.Max(0, Math.Min(1, (db + 70) / 70));
        }
    }

    /// <summary>Current band levels with attack/decay smoothing; call it once per rendered frame.</summary>
    public float[] Levels()
    {
        lock (_sync)
        {
            var now = DateTime.Now;
            double dt = Math.Max(0.001, (now - _lastUpdate).TotalSeconds);
            _lastUpdate = now;
            double attack = 1 - Math.Exp(-dt / 0.02);   // ~20 ms
            double decay = 1 - Math.Exp(-dt / 0.25);    // ~250 ms
            for (int i = 0; i < Bands; i++)
            {
                float target = _raw[i];
                double k = target > _levels[i] ? attack : decay;
                _levels[i] += (float)((target - _levels[i]) * k);
            }
            return (float[])_levels.Clone();
        }
    }

    public void Dispose()
    {
        var cap = _capture;
        _capture = null;
        if (cap != null)
        {
            try { cap.StopRecording(); } catch { }
            try { cap.DataAvailable -= OnData; cap.Dispose(); } catch { }
        }
    }
}
