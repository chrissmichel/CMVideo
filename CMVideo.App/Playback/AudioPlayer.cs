using NAudio.Wave;

namespace CMVideo.App.Playback;

/// <summary>
/// Plays one music file at a time through Windows audio (WASAPI). Files are opened on a
/// background worker, so no call here blocks the window. Events arrive on background threads.
/// </summary>
/// <param name="openOutput">Opens the device with this id, or the Windows default for null. Tests pass a silent one.</param>
public sealed class AudioPlayer(Func<string?, IWavePlayer>? openOutput = null) : ITransport, IDisposable
{
    private readonly Func<string?, IWavePlayer> _openOutput = openOutput ?? OpenWindowsOutput;
    private readonly object _workLock = new();
    private Task _work = Task.CompletedTask;
    private volatile Session? _session;
    private int _latestRequest;
    private volatile bool _wantsToPlay;
    private double _volume = 0.7;
    private string? _deviceId;
    private volatile LoopRange? _loop;
    private volatile Waiting? _waiting; // while no file is open

    public SpectrumAnalyzer Spectrum { get; } = new();

    /// <summary>The song reached its end (not raised by Stop or by switching songs).</summary>
    public event Action? TrackEnded;
    public event Action<string>? Failed;

    public bool IsPlaying => _wantsToPlay;
    public TimeSpan Position => _session?.Source.Position ?? _waiting?.Position ?? TimeSpan.Zero;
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

    /// <summary>Set in turn with Play and Seek, so that a loop never reaches the wrong song.</summary>
    public LoopRange? Loop
    {
        get => _loop;
        set => Post(() =>
        {
            _loop = value;
            if (_session is { } session) session.Source.Loop = value;
        });
    }

    /// <summary>Gets a song ready at some place without opening the file. Resume then plays it from there.</summary>
    public void Prepare(string path, TimeSpan position)
    {
        Stop();
        _waiting = new Waiting(path, position);
    }

    public void Play(string path) => Play(path, TimeSpan.Zero);

    private void Play(string path, TimeSpan position)
    {
        int request = Interlocked.Increment(ref _latestRequest);
        _wantsToPlay = true;
        _waiting = new Waiting(path, position); // so that the time doesn't jump to zero while the file opens
        Post(() =>
        {
            // Pressing Next quickly queues several requests; only the newest is worth opening.
            if (request != Volatile.Read(ref _latestRequest)) return;
            Open(path, position);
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
            var source = new SongSource(path, Spectrum) { Gain = GainFor(_volume), Loop = _loop };
            if (position > TimeSpan.Zero) source.Seek(position);
            var output = _openOutput(_deviceId);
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

    private static IWavePlayer OpenWindowsOutput(string? deviceId)
    {
        var builder = new WasapiPlayerBuilder().WithSharedMode().WithEventSync().WithLatency(100);
        if (OutputDevice.Open(deviceId) is { } device) builder = builder.WithDevice(device);
        return builder.Build();
    }

    public void Pause()
    {
        _wantsToPlay = false;
        Post(() => { if (!_wantsToPlay) _session?.Output.Pause(); });
    }

    public void Resume()
    {
        if (_session is null)
        {
            if (_waiting is { } song) Play(song.Path, song.Position);
            return;
        }
        _wantsToPlay = true;
        Post(() => { if (_wantsToPlay) _session?.Output.Play(); });
    }

    public void Stop()
    {
        Interlocked.Increment(ref _latestRequest);
        _wantsToPlay = false;
        _waiting = null;
        Post(CloseSession);
    }

    public void Seek(TimeSpan position)
    {
        if (_waiting is { } song) _waiting = song with { Position = position };
        Post(() => _session?.Source.Seek(position));
    }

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

    private sealed record Waiting(string Path, TimeSpan Position);
    private sealed record Session(SongSource Source, IWavePlayer Output);
}
