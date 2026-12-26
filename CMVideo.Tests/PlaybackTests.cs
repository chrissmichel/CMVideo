using CMVideo.App.Playback;
using Xunit;

namespace CMVideo.Tests;

public sealed class PlaybackTests : IDisposable
{
    private readonly string _wav = Path.Combine(Path.GetTempPath(), $"cmvideo-{Guid.NewGuid():N}.wav");
    public void Dispose() => File.Delete(_wav);

    [Fact]
    public void Analyzer_puts_a_tone_in_the_right_band()
    {
        var spectrum = new SpectrumAnalyzer();
        spectrum.Write(Enumerable.Range(0, 2048).Select(i => MathF.Sin(i * 2 * MathF.PI * 1000 / 44100)).ToArray(), 1, 44100);
        for (int i = 0; i < 30; i++) spectrum.Update(0.016);
        int loudest = Array.IndexOf(spectrum.Bands, spectrum.Bands.Max());
        double hertz = 40 * Math.Pow(400, loudest / 64.0);
        Assert.InRange(hertz, 800, 1200);
    }

    [Fact]
    public async Task Audio_plays_seeks_and_reports_the_end()
    {
        TestAudio.WriteWav(_wav, 3);
        using var player = SilentOutput.CreatePlayer();
        player.Volume = 0;
        // Continue on another thread: the player raises this from its own sound thread.
        var ended = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var failed = new TaskCompletionSource<string>();
        player.TrackEnded += ended.SetResult;
        player.Failed += m => failed.TrySetResult(m);
        player.Play(_wav);

        var clock = System.Diagnostics.Stopwatch.StartNew();
        while (player.Position.TotalSeconds < 0.5 && !failed.Task.IsCompleted && clock.Elapsed.TotalSeconds < 5)
            await Task.Delay(20, TestContext.Current.CancellationToken);
        if (failed.Task.IsCompleted) Assert.Skip("No usable sound device: " + await failed.Task);
        Assert.InRange(player.Position.TotalSeconds, 0.5, clock.Elapsed.TotalSeconds + 0.5); // in real time, give or take what waits in the device
        player.Seek(TimeSpan.FromSeconds(2.5));
        await ended.Task.WaitAsync(TimeSpan.FromSeconds(3), TestContext.Current.CancellationToken);
        Assert.False(player.IsPlaying);
    }

    [Fact]
    public async Task A_prepared_song_waits_and_then_plays_from_its_place()
    {
        TestAudio.WriteWav(_wav, 3);
        using var player = SilentOutput.CreatePlayer();
        player.Volume = 0;
        player.Prepare(_wav, TimeSpan.FromSeconds(1));
        player.Seek(TimeSpan.FromSeconds(1.5));
        await Task.Delay(200, TestContext.Current.CancellationToken);
        Assert.Equal((false, 1.5), (player.IsPlaying, player.Position.TotalSeconds));
        player.Resume();
        var clock = System.Diagnostics.Stopwatch.StartNew();
        while (player.Position.TotalSeconds < 1.7 && clock.Elapsed.TotalSeconds < 5)
        {
            Assert.True(player.Position.TotalSeconds >= 1.49, "It jumped back.");
            await Task.Delay(5, TestContext.Current.CancellationToken);
        }
        Assert.InRange(player.Position.TotalSeconds, 1.7, 3);
    }

    [Fact]
    public async Task Changing_the_sound_device_carries_on_with_the_song()
    {
        string wav = Path.Combine(Path.GetTempPath(), $"cmvideo-{Guid.NewGuid():N}.wav");
        TestAudio.WriteWav(wav, 6);
        try
        {
            using var player = new AudioPlayer { Volume = 0 };
            string? failed = null;
            player.Failed += m => failed = m;
            player.Play(wav);
            await Task.Delay(800, TestContext.Current.CancellationToken);
            var device = OutputDevice.FindAll().FirstOrDefault(d => d.Id is not null);
            if (failed is not null || device is null) Assert.Skip("No usable sound device: " + failed);
            player.UseDevice(device.Id);
            await Task.Delay(700, TestContext.Current.CancellationToken);
            Assert.Null(failed);
            Assert.True(player.IsPlaying);
            Assert.InRange(player.Position.TotalSeconds, 0.7, 2.2);
            player.UseDevice("a device that is not there"); // falls back to the default
            await Task.Delay(500, TestContext.Current.CancellationToken);
            Assert.Null(failed);
            Assert.True(player.IsPlaying);
        }
        finally { File.Delete(wav); }
    }
}
