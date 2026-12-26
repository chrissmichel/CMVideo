using System.Diagnostics;
using CMVideo.App.Playback;
using NAudio.Wave;

namespace CMVideo.Tests;

/// <summary>Plays in real time to nowhere, for computers without a sound card, such as GitHub's.</summary>
internal sealed class SilentOutput : IWavePlayer
{
    private static readonly bool NoSoundCard =
        Environment.GetEnvironmentVariable("CMVIDEO_SILENT_TESTS") == "1" || !OutputDevice.FindAll().Any(d => d.Id is not null);

    private readonly ManualResetEventSlim _playing = new();
    private readonly CancellationTokenSource _closed = new();
    private IWaveProvider? _source;

    /// <summary>Uses the real sound card where there is one.</summary>
    public static AudioPlayer CreatePlayer() => NoSoundCard ? new AudioPlayer(_ => new SilentOutput()) : new AudioPlayer();

    public event EventHandler<StoppedEventArgs>? PlaybackStopped;
    public float Volume { get; set; } = 1;
    public PlaybackState PlaybackState => _playing.IsSet ? PlaybackState.Playing : PlaybackState.Paused;
    public WaveFormat OutputWaveFormat => _source!.WaveFormat;

    public void Init(IWaveProvider source)
    {
        _source = source;
        new Thread(Run) { IsBackground = true, Name = "Silent output" }.Start();
    }

    public void Play() => _playing.Set();
    public void Pause() => _playing.Reset();
    public void Stop() => Dispose();
    public void Dispose() => _closed.Cancel();

    private void Run()
    {
        var piece = TimeSpan.FromMilliseconds(20);
        var buffer = new byte[OutputWaveFormat.ConvertLatencyToByteSize((int)piece.TotalMilliseconds)];
        try
        {
            while (true)
            {
                _playing.Wait(_closed.Token);
                var clock = Stopwatch.StartNew();
                for (var played = TimeSpan.Zero; _playing.IsSet; played += piece)
                {
                    if (_source!.Read(buffer) == 0)
                    {
                        PlaybackStopped?.Invoke(this, new StoppedEventArgs());
                        return;
                    }
                    var early = played + piece - clock.Elapsed;
                    if (early > TimeSpan.Zero && _closed.Token.WaitHandle.WaitOne(early)) return;
                    _closed.Token.ThrowIfCancellationRequested();
                }
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception e) { PlaybackStopped?.Invoke(this, new StoppedEventArgs(e)); }
    }
}
