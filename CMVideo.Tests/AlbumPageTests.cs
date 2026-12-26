using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.VisualTree;
using CMVideo.App.Controls;
using CMVideo.App.ViewModels;
using CMVideo.App.Views;
using Xunit;
using Page = CMVideo.App.ViewModels.Page;

namespace CMVideo.Tests;

public class AlbumPageTests
{
    private static AlbumRow Album(TestWindow w, string title) => w.Main.Library.AllAlbums.Single(a => a.Album.Title == title);

    [Fact]
    public Task A_cover_opens_its_album_and_escape_goes_back() => TestWindow.Run(async w =>
    {
        w.Window.Height = 1000;
        await w.Settle(4);
        var cover = w.Window.GetVisualDescendants().OfType<LibraryView>().Single().FindCover(Album(w, "Night Drive"))!;
        w.Click(w.Middle(cover));
        await w.Until(() => w.Main.IsAlbum, "the album page");
        await w.Settle(3);
        w.Screenshot("album-flying");
        await w.Settle(25);
        w.Screenshot("album-page");
        Assert.False(w.Named<StackPanel>("WindowButtons").Children.Count == 0);
        Assert.Equal(1, w.Named<Button>("HeroButton").Opacity);
        Assert.DoesNotContain(w.Window.GetVisualDescendants().OfType<PlayerBar>(), b => b.IsEffectivelyVisible);

        w.Window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
        await w.Settle(25);
        Assert.Equal(Page.Music, w.Main.Page);
        Assert.All(w.Window.GetVisualDescendants().OfType<Button>().Where(b => b.Classes.Contains("cover")), b => Assert.Equal(1, b.Opacity));
    });

    [Fact]
    public Task Opening_and_closing_quickly_leaves_nothing_hidden() => TestWindow.Run(async w =>
    {
        w.Window.Height = 1000;
        await w.Settle(4);
        var page = w.Window.GetVisualDescendants().OfType<LibraryView>().Single();
        for (int i = 0; i < 4; i++)
        {
            await w.Window.OpenAlbumAsync(Album(w, "Night Drive"), page.FindCover(Album(w, "Night Drive"))!);
            await w.Settle(i);
            w.Window.CloseAlbum();
            await w.Settle(i);
        }
        await w.Settle(25);
        Assert.Equal(Page.Music, w.Main.Page);
        Assert.False(w.Window.GetVisualDescendants().OfType<Image>().Single(i => i.Name == "Flyer").IsVisible);
        Assert.All(w.Window.GetVisualDescendants().OfType<Button>().Where(b => b.Classes.Contains("cover")), b => Assert.Equal(1, b.Opacity));
        Assert.Equal(1, page.Opacity);
    });

    [Fact]
    public Task An_album_that_is_not_playing_waits_until_you_press_play() => TestWindow.Run(async w =>
    {
        w.Main.Library.Play(Album(w, "First Light").Tracks[1]);
        await w.Settle(4);
        await w.Main.OpenAlbumCommand.ExecuteAsync(Album(w, "Night Drive"));
        var page = w.Main.AlbumPage;
        Assert.Equal(("Second Song", "Neon", false), (w.Main.Player.Title, page.Title, page.IsPlaying));

        w.Window.KeyPress(Key.Space, RawInputModifiers.None, PhysicalKey.Space, null);
        await w.Settle(4);
        Assert.Equal(("Neon", true, true), (w.Main.Player.Title, page.IsActive, page.IsPlaying));
        Assert.Equal(["Neon", "Motorway"], w.Main.Player.Queue.Tracks.Select(t => t.Title)); // only this album
        page.NextCommand.Execute(null);
        Assert.Equal("Motorway", page.Title);
    });

    [Fact]
    public Task Typing_a_search_leads_to_the_library_from_any_page() => TestWindow.Run(async w =>
    {
        w.Main.Page = Page.NowPlaying;
        await w.Settle(3);
        w.Window.KeyPress(Key.F, RawInputModifiers.Control, PhysicalKey.F, null);
        w.Window.KeyTextInput("neon");
        await w.Settle(4);
        Assert.Equal(Page.Music, w.Main.Page);
        Assert.Equal("Night Drive", Assert.Single(w.Main.Library.Albums).Album.Title);
        w.Window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
        await w.Settle(2);
        Assert.Equal(3, w.Main.Library.Albums.Count);
    });

    [Fact]
    public Task The_playing_album_shows_how_far_it_is() => TestWindow.Run(async w =>
    {
        w.Window.Height = 1100;
        var album = Album(w, "Night Drive");
        w.Main.Library.Play(album.Tracks[1]);
        await w.Settle(6);
        w.Main.Player.PlayPauseCommand.Execute(null);
        w.Main.Player.SeekToCommand.Execute(1.0);
        await w.Until(() => album.Shape?.Songs.All(s => s.Heights is not null) == true, "the graph of the album");
        Assert.InRange(album.PlayedSeconds, 3.9, 4.2); // the first song's three seconds, and one of the second
        Assert.All(w.Main.Library.Albums.Where(a => a != album), a => Assert.Equal(0, a.PlayedSeconds));
        Assert.Contains(w.Window.GetVisualDescendants().OfType<AlbumGraph>(), g => g.PlayedSeconds > 3.9);
    });
}
