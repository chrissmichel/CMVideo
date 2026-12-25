using NAudio.Wave;

namespace CMVideo.App.Playback;

/// <summary>
/// Plays one music file at a time through Windows audio (WASAPI). Files are opened on a
/// background worker, so no call here blocks the window. Events arrive on background threads.
/// </summary>
public sealed class AudioPlayer : ITransport, IDisposable
{
    private readonly object _workLock = new();
    private Task _work = Task.CompletedTask;
    private volatile Session? _session;
    private int _latestRequest;
    private volatile bool _wantsToPlay;
    private double _volume = 0.7;
    private string? _deviceId;

    public SpectrumAnalyzer Spectrum { get; } = new();

    /// <summary>The song reached its end (not raised by Stop or by switching songs).</summary>
    public event Action? TrackEnded;
    public event Action<string>? Failed;

    public bool IsPlaying => _wantsToPlay;
    public TimeSpan Position => _session?.Source.Position ?? TimeSpan.Zero;
    public TimeSpan Duration => _session?.Source.Duration ?? TimeSpan.Zero;

    public double Volume
    {
        get => _volume;
        set
        {
            _volume = Math.Clamp(value, 0, 1);
            if (_session is { } session) session.Source.Gain = GainFor(_volume);
        }
    }

    public void Play(string path)
    {
        int request = Interlocked.Increment(ref _latestRequest);
        _wantsToPlay = true;
        Post(() =>
        {
            // Pressing Next quickly queues several requests; only the newest is worth opening.
            if (request != Volatile.Read(ref _latestRequest)) return;
            Open(path, TimeSpan.Zero);
        });
    }

    /// <summary>Plays through this device from now on, carrying on where the song is. Null is the Windows default.</summary>
    public void UseDevice(string? id) => Post(() =>
    {
        if (id == _deviceId) return;
        _deviceId = id;
        if (_session is { } session) Open(session.Source.Path, session.Source.Position);
    });

    private void Open(string path, TimeSpan position)
    {
        CloseSession();
        try
        {
            var source = new TappedSource(path, Spectrum) { Gain = GainFor(_volume) };
            if (position > TimeSpan.Zero) source.Seek(position);
            var builder = new WasapiPlayerBuilder().WithSharedMode().WithEventSync().WithLatency(100);
            if (OutputDevice.Open(_deviceId) is { } device) builder = builder.WithDevice(device);
            var output = builder.Build();
            var session = new Session(source, output);
            output.PlaybackStopped += (_, e) => OnStopped(session, e.Exception);
            _session = session;
            output.Init(new NAudio.Wave.SampleProviders.SampleToWaveProvider(source));
            if (_wantsToPlay) output.Play();
        }
        catch (Exception e)
        {
            CloseSession();
            _wantsToPlay = false;
            Failed?.Invoke(e.Message);
        }
    }

    public void Pause()
    {
        _wantsToPlay = false;
        Post(() => { if (!_wantsToPlay) _session?.Output.Pause(); });
    }

    public void Resume()
    {
        if (_session is null) return;
        _wantsToPlay = true;
        Post(() => { if (_wantsToPlay) _session?.Output.Play(); });
    }

    public void Stop()
    {
        Interlocked.Increment(ref _latestRequest);
        _wantsToPlay = false;
        Post(CloseSession);
    }

    public void Seek(TimeSpan position) => Post(() => _session?.Source.Seek(position));

    public void Dispose()
    {
        Stop();
        lock (_workLock) _work.Wait(TimeSpan.FromSeconds(2));
    }

    private void OnStopped(Session session, Exception? error)
    {
        if (session != _session) return; // we stopped it ourselves
        _wantsToPlay = false;
        if (error is null) TrackEnded?.Invoke();
        else Failed?.Invoke(error.Message);
    }

    private void CloseSession()
    {
        var old = _session;
        _session = null; // first, so OnStopped knows this stop was deliberate
        old?.Output.Dispose();
        old?.Source.Dispose();
        Spectrum.Clear();
    }

    private void Post(Action action)
    {
        lock (_workLock)
        {
            _work = _work.ContinueWith(_ =>
            {
                try { action(); }
                catch (Exception e) { Failed?.Invoke(e.Message); }
            }, TaskScheduler.Default);
        }
    }

    // Hearing is roughly logarithmic; squaring makes the slider feel even.
    private static float GainFor(double volume) => (float)(volume * volume);

    private sealed record Session(TappedSource Source, WasapiPlayer Output);

    /// <summary>Reads the file, shows the samples to the analyzer, then applies the volume.</summary>
    private sealed class TappedSource : ISampleProvider, IDisposable
    {
        private readonly object _lock = new(); // the sound card reads while the user seeks
        private readonly AudioFileReader _reader;
        private readonly SpectrumAnalyzer _spectrum;

        public TappedSource(string path, SpectrumAnalyzer spectrum)
        {
            _reader = new AudioFileReader(path);
            _spectrum = spectrum;
            Path = path;
            Duration = _reader.TotalTime;
        }

        public string Path { get; }
        public float Gain { get; set; } = 1;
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
            lock (_lock) read = _reader.Read(buffer);
            var samples = buffer[..read];
            _spectrum.Write(samples, WaveFormat.Channels, WaveFormat.SampleRate);
            float gain = Gain;
            foreach (ref float s in samples) s *= gain;
            return read;
        }

        public void Dispose()
        {
            lock (_lock) _reader.Dispose();
        }
    }
}
