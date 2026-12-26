using NAudio.Wave;

namespace CMVideo.App.Playback;

/// <summary>Reads the file, turns back at the end of a loop, shows the samples to the analyzer, then applies the volume.</summary>
public sealed class SongSource : ISampleProvider, IDisposable
{
    private const double FadeTime = 0.005; // seconds; a plain cut from one place to another would click
    private readonly object _lock = new(); // the sound card reads while the user seeks
    private readonly AudioFileReader _reader;
    private readonly SpectrumAnalyzer _spectrum;
    private long _faded = long.MaxValue; // samples since the last turn

    public SongSource(string path, SpectrumAnalyzer spectrum)
    {
        _reader = new AudioFileReader(path);
        _spectrum = spectrum;
        Path = path;
        Duration = _reader.TotalTime;
    }

    public string Path { get; }
    public float Gain { get; set; } = 1;
    public LoopRange? Loop { get; set; }
    public TimeSpan Duration { get; }
    public WaveFormat WaveFormat => _reader.WaveFormat;
    public TimeSpan Position { get { lock (_lock) return _reader.CurrentTime; } }

    public void Seek(TimeSpan position)
    {
        lock (_lock)
            _reader.CurrentTime = TimeSpan.FromTicks(Math.Clamp(position.Ticks, 0, Duration.Ticks));
    }

    public int Read(Span<float> buffer)
    {
        int read;
        lock (_lock) read = Loop is { } loop ? ReadLoop(buffer, loop) : _reader.Read(buffer);
        var samples = buffer[..read];
        _spectrum.Write(samples, WaveFormat.Channels, WaveFormat.SampleRate);
        float gain = Gain;
        foreach (ref float s in samples) s *= gain;
        return read;
    }

    /// <summary>Goes back to the start exactly at the end, or where the file ends if that comes first.</summary>
    private int ReadLoop(Span<float> buffer, LoopRange loop)
    {
        long start = SampleAt(loop.Start), end = SampleAt(loop.End);
        int fade = (int)(FadeTime * WaveFormat.SampleRate) * WaveFormat.Channels, filled = 0;
        bool hasTurned = false;
        while (filled < buffer.Length)
        {
            long at = _reader.Position / sizeof(float), left = end - at;
            int read = left > 0 ? _reader.Read(buffer.Slice(filled, (int)Math.Min(left, buffer.Length - filled))) : 0;
            if (read == 0)
            {
                if (hasTurned) break; // nothing to read there either
                _reader.Position = start * sizeof(float);
                (_faded, hasTurned) = (0, true);
                continue;
            }
            hasTurned = false;
            for (int i = 0; i < read; i++)
            {
                long edge = Math.Min(left - i, _faded < fade ? ++_faded : fade);
                if (edge < fade) buffer[filled + i] *= (float)edge / fade;
            }
            filled += read;
        }
        return filled;
    }

    private long SampleAt(TimeSpan time) => (long)(time.TotalSeconds * WaveFormat.SampleRate) * WaveFormat.Channels;

    public void Dispose()
    {
        lock (_lock) _reader.Dispose();
    }
}
