using NAudio.Dsp;

namespace CMVideo.App.Playback;

/// <summary>
/// Turns the sound being played into 64 frequency bands (bass first, each 0 to 1) for the
/// visualizations. The audio thread writes; the UI thread calls Update once per frame.
/// </summary>
public sealed class SpectrumAnalyzer
{
    public const int BandCount = 64;
    private const int FftPower = 11;
    private const int FftSize = 1 << FftPower;

    private readonly float[] _ring = new float[FftSize];
    private readonly Complex[] _fft = new Complex[FftSize];
    private readonly float[] _window = Enumerable.Range(0, FftSize)
        .Select(i => (float)FastFourierTransform.HannWindow(i, FftSize)).ToArray();
    private int _ringPosition;
    private int _sampleRate = 44100;

    public float[] Bands { get; } = new float[BandCount];

    /// <summary>Slowly falling caps above each band, as in WMP's Bars.</summary>
    public float[] Peaks { get; } = new float[BandCount];

    public float Bass => Average(0, 14);
    public float Middle => Average(14, 40);
    public float Treble => Average(40, BandCount);

    public void Write(ReadOnlySpan<float> samples, int channels, int sampleRate)
    {
        lock (_ring)
        {
            _sampleRate = sampleRate;
            for (int i = 0; i + channels <= samples.Length; i += channels)
            {
                float mono = 0;
                for (int c = 0; c < channels; c++) mono += samples[i + c];
                _ring[_ringPosition] = mono / channels;
                _ringPosition = (_ringPosition + 1) % FftSize;
            }
        }
    }

    public void Clear()
    {
        lock (_ring) Array.Clear(_ring);
    }

    public void Update(double seconds)
    {
        int rate;
        lock (_ring)
        {
            rate = _sampleRate;
            for (int i = 0; i < FftSize; i++)
            {
                _fft[i].X = _ring[(_ringPosition + i) % FftSize] * _window[i];
                _fft[i].Y = 0;
            }
        }
        FastFourierTransform.FFT(true, FftPower, _fft);

        float rise = 1 - MathF.Exp((float)-seconds * 30);
        float fall = 1 - MathF.Exp((float)-seconds * 7);
        for (int b = 0; b < BandCount; b++)
        {
            int from = BinFor(b, rate);
            int to = Math.Max(from + 1, BinFor(b + 1, rate));
            float loudest = 0;
            for (int i = from; i < to && i < FftSize / 2; i++)
                loudest = MathF.Max(loudest, MathF.Sqrt(_fft[i].X * _fft[i].X + _fft[i].Y * _fft[i].Y));

            // Music carries far less energy up high, so lift those bands to keep the picture balanced.
            float decibels = 20 * MathF.Log10(loudest * 4 + 1e-7f) + b * 0.35f;
            float target = Math.Clamp((decibels + 62) / 56, 0, 1);
            Bands[b] += (target - Bands[b]) * (target > Bands[b] ? rise : fall);
            Peaks[b] = MathF.Max(Bands[b], Peaks[b] - (float)seconds * 0.35f);
        }
    }

    private static int BinFor(int band, int sampleRate)
    {
        double hertz = 40 * Math.Pow(16000.0 / 40, band / (double)BandCount);
        return Math.Clamp((int)(hertz * FftSize / sampleRate), 1, FftSize / 2 - 1);
    }

    private float Average(int from, int to)
    {
        float sum = 0;
        for (int i = from; i < to; i++) sum += Bands[i];
        return sum / (to - from);
    }
}
