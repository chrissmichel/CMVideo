using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.VisualTree;
using CMVideo.App.Controls;
using CMVideo.App.Services;
using CMVideo.App.ViewModels;
using CMVideo.App.Views;
using Xunit;
using Page = CMVideo.App.ViewModels.Page;

namespace CMVideo.Tests;

/// <summary>
/// The few things that would really hurt if they broke, done in the real window. How it looks
/// is not tested here, so that the design can change freely.
/// </summary>
public class WindowTests
{
    private const string Song = "Second Song"; // from an album of four

    private static Task Press(TestWindow w, Key key, PhysicalKey physical, RawInputModifiers modifiers = RawInputModifiers.None)
    {
        w.Window.KeyPress(key, modifiers, physical, null);
        return w.Settle(4);
    }

    private static string Queued(TestWindow w) => string.Join(' ', w.Main.Player.Queue.Upcoming(9).Select(t => t.Title.Split(' ')[0]));

    [Fact]
    public Task Double_clicking_a_song_plays_it_and_ctrl_right_plays_the_next() => TestWindow.Run(async w =>
    {
        w.Click(w.Find("Neon"), times: 2);
        await w.Until(() => w.Main.Player.PositionSeconds > 0, "the song plays");
        Assert.Equal("Neon", w.Main.Player.Title);
        await Press(w, Key.Right, PhysicalKey.ArrowRight, RawInputModifiers.Control);
        Assert.Equal("Motorway", w.Main.Player.Title);
    });

    [Fact]
    public Task The_last_song_waits_where_it_was_after_a_restart() => TestWindow.Run(async w =>
    {
        w.Main.Player.PlayTracks(w.Main.Library.Albums[0].Album.Tracks, 1);
        await w.Until(() => w.Main.Player.PositionSeconds > 0, "the song plays");
        w.Main.Player.PlayPauseCommand.Execute(null);
        w.Main.Player.SeekToCommand.Execute(1.5);
        w.Main.SaveEverything();
        w.Services.Audio.Stop();

        var restarted = new MainViewModel(w.Services);
        await restarted.LoadAsync();
        var player = restarted.Player;
        Assert.Equal((Song, false, true), (player.Title, player.IsPlaying, player.HasMedia));
        Assert.Equal(1.5, player.PositionSeconds, 1);
        Assert.Equal(2, player.Queue.UpcomingCount);
        player.PlayPauseCommand.Execute(null);
        await w.Until(() => player.PositionSeconds > 1.7, "it plays on");
        player.StopCommand.Execute(null);
    });

    [Fact]
    public Task Search_and_the_left_column_filter_together() => TestWindow.Run(w =>
    {
        var library = w.Main.Library;
        w.Main.SearchText = "neon";
        Assert.Equal("Night Drive", Assert.Single(library.Albums).Album.Title);
        library.SelectedSidebarItem = library.Sidebar.Single(i => i.Label == "佐井好子");
        Assert.Empty(library.Albums);
        w.Main.SearchText = "";
        Assert.Equal("密航", Assert.Single(library.Albums).Album.Title);
        return Task.CompletedTask;
    });

    [Fact]
    public Task Letters_typed_in_the_search_stay_letters() => TestWindow.Run(async w =>
    {
        w.Main.Player.Volume = 0.01;
        w.Services.Shortcuts.Set(KeyAction.Mute, new KeyGesture(Key.Q, KeyModifiers.None));
        w.Named<TextBox>("SearchBox").Focus();
        w.Window.KeyPress(Key.Q, RawInputModifiers.None, PhysicalKey.Q, "q");
        w.Window.KeyTextInput("q");
        await w.Settle(3);
        Assert.Equal(("q", 0.01), (w.Main.SearchText, w.Main.Player.Volume));
    });

    [Fact]
    public Task A_song_can_be_added_to_the_queue_from_its_menu() => TestWindow.Run(async w =>
    {
        w.Main.Library.Play(w.Main.Library.Albums[1].Tracks[0]);
        await w.Settle(4);
        w.Window.MouseDown(w.Find(Song), MouseButton.Right);
        w.Window.MouseUp(w.Find(Song), MouseButton.Right);
        await w.Until(() => w.Window.Menus.IsOpen, "the menu opened");
        await w.Settle(8);
        var row = w.Window.Menus.Current!.Items.OfType<MenuItem>().Single(i => ((string)i.Header!).Contains("queue"));
        w.Click(w.Middle(row));
        await w.Settle(4);
        Assert.StartsWith("Second", Queued(w));
    });

    [Fact]
    public Task Songs_in_the_queue_can_be_dragged() => TestWindow.Run(async w =>
    {
        w.Main.Player.PlayTracks(w.Main.Library.Albums[0].Album.Tracks, 0);
        w.Main.AddToQueue(w.Main.Library.Albums[1].Album.Tracks);
        w.Main.Player.PlayPauseCommand.Execute(null);
        w.Main.Queue.ToggleCommand.Execute(null);
        await w.Settle(16);
        Assert.Equal("Neon Motorway Second A Last", Queued(w));

        var last = w.Main.Queue.Items.OfType<QueueRow>().Last();
        var from = w.Middle(w.Named<ListBox>("SongList").ContainerFromItem(last)!);
        var to = w.Middle(w.Named<ListBox>("SongList").ContainerFromIndex(0)!);
        w.Window.MouseDown(from, MouseButton.Left);
        for (int i = 1; i <= 4; i++) w.Window.MouseMove(from + (to - from) * i / 4);
        await w.Settle(8);
        Assert.Equal("Neon Motorway Second A Last", Queued(w)); // nothing changes before it is let go
        w.Window.MouseUp(to, MouseButton.Left);
        await w.Settle(8);
        Assert.Equal("Last Neon Motorway Second A", Queued(w));
    });

    [Fact]
    public Task The_mini_player_takes_the_place_of_the_window_and_gives_it_back() => TestWindow.Run(async w =>
    {
        w.Main.Library.Play(w.Main.Library.Albums[0].Tracks[0]);
        await w.Settle(4);
        await Press(w, Key.M, PhysicalKey.M, RawInputModifiers.Control | RawInputModifiers.Shift);
        var mini = Assert.IsType<MiniWindow>(w.Window.Mini);
        Assert.Equal((false, true), (w.Window.IsVisible, mini.IsVisible));
        mini.KeyPress(Key.Space, RawInputModifiers.None, PhysicalKey.Space, null);
        Assert.False(w.Main.Player.IsPlaying);
        mini.Close(); // from the taskbar, or Alt+F4
        await w.Settle(6);
        Assert.Equal((true, false), (w.Window.IsVisible, w.Main.IsMini));
    });

    [Fact]
    public Task Removing_a_folder_leaves_the_files_alone_and_can_be_undone() => TestWindow.Run(async w =>
    {
        string folder = w.Main.Library.Sidebar.Single(i => i.IsFolder).Path!;
        w.Main.RemoveFolder(folder);
        await w.Settle(4);
        Assert.Empty(w.Main.Library.AllAlbums);
        Assert.Equal(11, Directory.GetFiles(folder, "*.wav", SearchOption.AllDirectories).Length);
        w.Main.Note.UndoCommand.Execute(null);
        Assert.Equal(3, w.Main.Library.AllAlbums.Count);
    });

    [Fact]
    public Task Turned_off_lookups_keep_the_app_offline()
    {
        int requests = 0;
        return TestWindow.Run(async w =>
        {
            (w.Main.Settings.LookUpArtists, w.Main.Settings.LookUpLyrics) = (false, false);
            w.Main.Page = Page.NowPlaying;
            w.Main.Library.Play(w.Main.Library.Albums[0].Tracks[0]);
            await w.Settle(3);
            w.Named<ListBox>("Tabs").SelectedIndex = 1; // the lyrics
            await w.Settle(10);
            Assert.Equal(0, requests);
        }, new FakeWebHandler { Reply = _ => { Interlocked.Increment(ref requests); return null; } });
    }

    [Fact]
    public Task Lyrics_are_only_looked_up_when_they_are_opened()
    {
        int requests = 0;
        return TestWindow.Run(async w =>
        {
            w.Main.Page = Page.NowPlaying;
            w.Main.Library.Play(w.Main.Library.Albums[0].Tracks[0]);
            await w.Settle(10);
            Assert.Equal(0, requests);
            w.Named<ListBox>("Tabs").SelectedIndex = 1;
            await w.Until(() => requests > 0, "the lookup");
        }, new FakeWebHandler { Reply = url => { if (url.Contains("lrclib")) Interlocked.Increment(ref requests); return null; } });
    }

    [Theory]
    [InlineData("Landscape", 860, 520)]
    [InlineData("Artwork", 1280, 800)]
    public Task A_long_biography_can_be_read_to_the_end(string look, int width, int height) => TestWindow.Run(async w =>
    {
        (w.Window.Width, w.Window.Height) = (width, height);
        w.Main.Library.Play(w.Main.Library.Albums[0].Tracks[0]);
        w.Main.NowPlaying.Background = look;
        w.Main.Page = Page.NowPlaying;
        await w.Settle(6);
        (w.Main.NowPlaying.Biography, w.Main.NowPlaying.BiographyStatus, w.Main.NowPlaying.SourceName) =
            (string.Join(' ', Enumerable.Range(1, 120).Select(i => $"This is sentence number {i} of a long story.")), null, "Wikipedia");
        await w.Settle(4);
        w.Click(w.Middle(w.Named<Button>("MoreButton")));
        await w.Settle(4);

        var scroll = w.Named<ScrollViewer>("BiographyScroll");
        Assert.True(scroll.Extent.Height > scroll.Viewport.Height + 200);
        for (int i = 0; i < 200; i++) w.Window.MouseWheel(w.Middle(scroll), new Vector(0, -3));
        await w.Settle(3);
        Assert.Equal(scroll.Extent.Height - scroll.Viewport.Height, scroll.Offset.Y, 1.0);
    });

    /// <summary>The times of the songs that follow lost their last digit at every zoom but 100%.</summary>
    [Theory]
    [InlineData("Landscape")]
    [InlineData("Artwork")]
    public Task Zooming_pushes_nothing_over_the_edge(string look) => TestWindow.Run(async w =>
    {
        w.Main.Player.PlayTracks(w.Main.Library.Albums[0].Album.Tracks, 0);
        w.Main.NowPlaying.Background = look;
        w.Main.Page = Page.NowPlaying;
        w.Main.Zoom = 0.85;
        await w.Settle(35);
        var list = w.Named<DockPanel>("NextSongs");
        var zoom = list.FindAncestorOfType<ZoomPanel>()!;
        var times = list.GetVisualDescendants().OfType<TextBlock>().Where(t => t.Classes.Contains("time")).ToList();
        Assert.NotEmpty(times);
        Assert.All(times, t => Assert.True(t.TranslatePoint(new Point(t.Bounds.Width, 0), zoom)!.Value.X <= zoom.Bounds.Width));
    });

    [Theory]
    [InlineData("Album", "Album Wave")]
    [InlineData("Aero", "Aero Orb")]
    [InlineData("Midnight", "Slate Strip")]
    public Task Every_page_opens_in_every_skin(string library, string player) => TestWindow.Run(async w =>
    {
        (w.Window.Width, w.Window.Height) = (860, 520); // the visualizations are slow without a graphics card
        w.UseSkins(library, player);
        w.Main.Library.Play(w.Main.Library.Albums.Single(a => a.Album.Title == "Night Drive").Tracks[0]);
        foreach (var page in new[] { Page.Music, Page.Videos })
        {
            w.Main.Page = page;
            await w.Settle(3);
            w.Draw();
        }
        w.Main.Page = Page.NowPlaying;
        foreach (string background in w.Main.NowPlaying.Backgrounds)
        {
            w.Main.NowPlaying.Background = background;
            await w.Settle(3);
            w.Draw();
        }
        w.Main.ToggleSettingsCommand.Execute(null);
        foreach (string section in w.Main.Settings.Sections)
        {
            w.Main.Settings.Section = section;
            await w.Settle(3);
            w.Draw();
        }
        w.Main.ToggleSettingsCommand.Execute(null);
        await w.Window.OpenAlbumAsync(w.Main.Library.Albums[0]);
        await w.Settle(10);
        w.Draw();
        Assert.True(w.Main.IsAlbum);
    });
}
