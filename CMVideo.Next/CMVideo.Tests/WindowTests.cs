using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.VisualTree;
using CMVideo.App.Playback;
using CMVideo.App.ViewModels;
using Page = CMVideo.App.ViewModels.Page;
using CMVideo.App.Visuals;
using SkiaSharp;
using Xunit;

namespace CMVideo.Tests;

public class WindowTests
{
    [Fact]
    public Task Library_lists_albums_and_both_skins_draw() => TestWindow.Run(async w =>
    {
        Assert.Equal(["First Light", "Night Drive", "密航"], w.Main.Library.Albums.Select(a => a.Album.Title));
        w.Screenshot("library-aero");
        var aero = AverageColor(w.Screenshot("library-aero"));
        w.Main.SelectedSkin = w.Main.Skins.Single(s => s.Name == "Midnight");
        await w.Settle();
        var midnight = AverageColor(w.Screenshot("library-midnight"));
        Assert.True(aero > midnight + 80, $"Expected Aero ({aero:0}) to be much brighter than Midnight ({midnight:0}).");
    });

    [Fact]
    public Task Search_and_sidebar_filter_together() => TestWindow.Run(w =>
    {
        var library = w.Main.Library;
        library.SearchText = "neon";
        Assert.Equal("Night Drive", Assert.Single(library.Albums).Album.Title);
        library.SelectedSidebarItem = library.Sidebar.Single(i => i.Label == "佐井好子");
        Assert.Empty(library.Albums);
        Assert.Equal("Nothing matches your search.", library.StatusText);
        library.SearchText = "";
        Assert.Equal("密航", Assert.Single(library.Albums).Album.Title);
        return Task.CompletedTask;
    });

    [Fact]
    public Task Double_clicking_a_song_plays_it_and_ctrl_right_plays_the_next() => TestWindow.Run(async w =>
    {
        var title = w.Window.GetVisualDescendants().OfType<TextBlock>().First(t => t.Text == "Neon" && t.IsEffectivelyVisible);
        var point = title.TranslatePoint(new Avalonia.Point(5, 5), w.Window)!.Value;
        for (int i = 0; i < 2; i++)
        {
            w.Window.MouseDown(point, MouseButton.Left);
            w.Window.MouseUp(point, MouseButton.Left);
        }
        await w.Settle();
        Assert.Equal("Neon", w.Main.Player.Title);
        Assert.True(w.Main.Library.Albums.SelectMany(a => a.Tracks).Single(t => t.IsCurrent).Track.Title == "Neon");
        w.Screenshot("library-playing");

        w.Window.KeyPress(Key.Right, RawInputModifiers.Control, PhysicalKey.ArrowRight, null);
        await w.Settle(3);
        Assert.Equal("Motorway", w.Main.Player.Title);
        w.Main.Player.StopCommand.Execute(null);
        Assert.False(w.Main.Player.HasMedia);
    });

    [Fact]
    public Task Now_playing_shows_the_artist_with_credit() => TestWindow.Run(async w =>
    {
        w.Main.Page = Page.NowPlaying;
        w.Main.Library.Play(w.Main.Library.Albums[^1].Tracks[1]);
        await w.Settle(15);
        Assert.StartsWith("A singer-songwriter", w.Main.NowPlaying.Biography);
        Assert.Equal("TheAudioDB", w.Main.NowPlaying.SourceName);
        Assert.Equal(11, w.Main.NowPlaying.Queue.Count);
        w.Screenshot("now-playing");
    }, new FakeWebHandler
    {
        Reply = url => url.Contains("musicbrainz") ? """{"artists":[{"id":"x","score":100}]}"""
            : url.Contains("theaudiodb") ? """{"artists":[{"idArtist":"1","strBiographyEN":"A singer-songwriter used as sample text for this test."}]}"""
            : null
    });

    [Theory]
    [InlineData("Alchemy")]
    [InlineData("Battery")]
    [InlineData("Bars and Waves")]
    public Task Visualizations_draw_and_move(string name) => TestWindow.Run(async w =>
    {
        // These run on the processor here instead of the graphics card, so keep the picture small.
        (w.Window.Width, w.Window.Height) = (860, 520);
        w.Main.NowPlaying.Background = name;
        w.Main.Page = Page.NowPlaying;
        var random = new Random(3);
        var spectrum = w.Main.NowPlaying.Spectrum;
        async Task PlayNoise()
        {
            for (int i = 0; i < 6; i++)
            {
                float low = 0;
                var samples = Enumerable.Range(0, 2048).Select(n =>
                {
                    float white = random.NextSingle() - 0.5f;
                    low += (white - low) * 0.08f;
                    return low * 2.2f + white * 0.05f + 0.25f * MathF.Sin(n * 0.0085f);
                }).ToArray();
                spectrum.Write(samples, 1, 44100);
                await w.Settle(2);
            }
        }

        await PlayNoise();
        byte[] first = File.ReadAllBytes(w.Screenshot("visual-" + name.Replace(' ', '-').ToLowerInvariant()));
        await PlayNoise();
        string second = w.Screenshot("visual-check-" + name.Replace(' ', '-').ToLowerInvariant());
        Assert.NotEqual(first, File.ReadAllBytes(second));
        Assert.True(w.Window.GetVisualDescendants().OfType<VisualizerView>().Single().FramesDrawn > 10);
    });

    private static double AverageColor(string path)
    {
        using var bitmap = SKBitmap.Decode(path);
        return bitmap.Pixels.Where((_, i) => i % 97 == 0).Average(p => (p.Red + p.Green + p.Blue) / 3.0);
    }
}

public class SkinTests
{
    [Fact]
    public void Every_skin_defines_everything_aero_does()
    {
        var skins = Directory.EnumerateFiles(Path.Combine(AppContext.BaseDirectory, "Skins"), "skin.json", SearchOption.AllDirectories)
            .Select(App.Skinning.Skin.Load).ToList();
        var aero = skins.Single(s => s.Name == "Aero");
        Assert.True(skins.Count >= 2);
        foreach (var skin in skins)
        {
            Assert.Empty(aero.Brushes.Keys.Except(skin.Brushes.Keys));
            Assert.Empty(skin.Brushes.Keys.Except(aero.Brushes.Keys));
            Assert.Empty(aero.Corners.Keys.Except(skin.Corners.Keys));
        }
    }
}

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
        using var player = new AudioPlayer { Volume = 0 };
        // Continue on another thread: the player raises this from its own sound thread.
        var ended = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var failed = new TaskCompletionSource<string>();
        player.TrackEnded += ended.SetResult;
        player.Failed += m => failed.TrySetResult(m);
        player.Play(_wav);

        await Task.Delay(700, TestContext.Current.CancellationToken);
        if (failed.Task.IsCompleted) Assert.Skip("No usable sound device: " + await failed.Task);
        Assert.InRange(player.Position.TotalSeconds, 0.2, 1.2);
        player.Seek(TimeSpan.FromSeconds(2.5));
        await ended.Task.WaitAsync(TimeSpan.FromSeconds(3), TestContext.Current.CancellationToken);
        Assert.False(player.IsPlaying);
    }
}
