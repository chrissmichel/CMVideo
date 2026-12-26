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

namespace CMVideo.Tests;

public class ShortcutTests
{
    private static Task Press(TestWindow w, Key key, PhysicalKey physical, RawInputModifiers modifiers = RawInputModifiers.None)
    {
        w.Window.KeyPress(key, modifiers, physical, null);
        return w.Settle(4);
    }

    private static ShortcutRow Row(TestWindow w, KeyAction action) => w.Main.Settings.Shortcuts.SelectMany(g => g.Rows).Single(r => r.Action == action);

    [Fact]
    public void Every_action_is_listed_once_and_no_two_start_with_the_same_keys()
    {
        Assert.Equal(Enum.GetValues<KeyAction>().Order(), Shortcuts.All.Select(a => a.Action).Order());
        var keys = Shortcuts.All.Where(a => a.Keys.Length > 0).ToList();
        Assert.Equal(keys.Count, keys.Select(a => KeyGesture.Parse(a.Keys)).Distinct().Count());
    }

    [Fact]
    public void Changed_keys_survive_a_restart_and_the_rest_is_not_saved()
    {
        string path = Path.Combine(Directory.CreateTempSubdirectory("cmvideo-keys-").FullName, "settings.json");
        var settings = new AppSettings();
        var keys = new Shortcuts(settings);
        Assert.Equal(KeyAction.PlayNext, keys.Set(KeyAction.AddToQueue, new KeyGesture(Key.N, KeyModifiers.Alt)));
        keys.Set(KeyAction.Mute, new KeyGesture(Key.OemComma, KeyModifiers.Control | KeyModifiers.Shift));
        Assert.Equal(3, settings.Shortcuts.Count);
        settings.Save(path);

        var again = new Shortcuts(AppSettings.Load(path));
        Assert.Equal(KeyAction.AddToQueue, again.Find(Key.N, KeyModifiers.Alt));
        Assert.Null(again[KeyAction.PlayNext]);
        Assert.Equal(KeyAction.Mute, again.Find(Key.OemComma, KeyModifiers.Control | KeyModifiers.Shift));
        Assert.Equal(KeyAction.PlayPause, again.Find(Key.Space, KeyModifiers.None));
        again.Reset();
        Assert.Equal(KeyAction.PlayNext, again.Find(Key.N, KeyModifiers.Alt));
    }

    [Fact]
    public void Keys_that_make_no_sense_in_the_file_mean_none()
    {
        var keys = new Shortcuts(new AppSettings { Shortcuts = { ["Mute"] = "Ctrl+Nonsense", ["NoSuchAction"] = "Q" } });
        Assert.Null(keys[KeyAction.Mute]);
        Assert.NotNull(keys[KeyAction.Search]);
    }

    [Theory]
    [InlineData(Key.Q, KeyModifiers.None, false)]
    [InlineData(Key.Q, KeyModifiers.Shift, false)]
    [InlineData(Key.C, KeyModifiers.Control, false)]
    [InlineData(Key.Q, KeyModifiers.Control | KeyModifiers.Alt, false)] // AltGr
    [InlineData(Key.Q, KeyModifiers.Alt, true)]
    [InlineData(Key.F, KeyModifiers.Control, true)]
    [InlineData(Key.F11, KeyModifiers.None, true)]
    public void Typing_is_never_interrupted(Key key, KeyModifiers modifiers, bool works) => Assert.Equal(works, Shortcuts.WorksWhileTyping(key, modifiers));

    [Fact]
    public Task The_selected_song_is_queued_even_after_a_button_took_the_focus() => TestWindow.Run(async w =>
    {
        w.Main.Library.Play(w.Main.Library.Albums[1].Tracks[0]);
        await w.Settle(4);
        w.Click(w.Find("Second Song"));
        await Press(w, Key.Q, PhysicalKey.Q, RawInputModifiers.Alt);
        Assert.Equal("Second Song", w.Main.Player.Queue.Upcoming(1)[0].Title);

        w.Bar.GetVisualDescendants().OfType<Button>().First(b => b.IsEffectivelyVisible && b.Focusable).Focus();
        await Press(w, Key.N, PhysicalKey.N, RawInputModifiers.Alt);
        Assert.Equal("Plays next: Second Song", w.Main.Note.Text);
        Assert.Equal(["Second Song", "Second Song"], w.Main.Player.Queue.Upcoming(2).Select(t => t.Title));
    });

    [Fact]
    public Task Enter_plays_the_selected_song_and_still_presses_buttons() => TestWindow.Run(async w =>
    {
        w.Click(w.Find("Second Song"));
        await Press(w, Key.Enter, PhysicalKey.Enter);
        Assert.Equal("Second Song", w.Main.Player.CurrentTrack?.Title);
        w.Window.GetVisualDescendants().OfType<LibraryView>().Single().FindCover(w.Main.Library.Albums[1])!.Focus();
        await Press(w, Key.Enter, PhysicalKey.Enter);
        Assert.True(w.Main.IsAlbum); // the cover opened its album
        Assert.Equal("Second Song", w.Main.Player.CurrentTrack?.Title);
    });

    [Fact]
    public Task New_keys_are_set_by_pressing_them_and_show_in_the_menu() => TestWindow.Run(async w =>
    {
        w.Main.Library.Play(w.Main.Library.Albums[1].Tracks[0]);
        w.Main.ToggleSettingsCommand.Execute(null);
        w.Main.Settings.Section = "Shortcuts";
        await w.Settle(8);
        var button = w.Window.GetVisualDescendants().OfType<Button>().Single(b => b.DataContext == Row(w, KeyAction.AddToQueue));
        w.Click(w.Middle(button));
        await w.Settle(2);
        Assert.Equal("Press the keys", button.Content);
        await Press(w, Key.LeftShift, PhysicalKey.ShiftLeft, RawInputModifiers.Shift);
        Assert.True(Row(w, KeyAction.AddToQueue).IsListening); // only half of it yet
        await Press(w, Key.Q, PhysicalKey.Q, RawInputModifiers.Shift);
        Assert.Equal("Shift+Q", button.Content);
        w.Screenshot("settings-shortcuts");

        w.Main.IsMusic = true;
        await w.Settle(4);
        w.Click(w.Find("Second Song"));
        await Press(w, Key.Q, PhysicalKey.Q, RawInputModifiers.Alt);
        Assert.NotEqual("Added to queue: Second Song", w.Main.Note.Text); // the old keys are free
        await Press(w, Key.Q, PhysicalKey.Q, RawInputModifiers.Shift);
        Assert.Equal("Added to queue: Second Song", w.Main.Note.Text);
        await MenuTests.RightClick(w, w.Find("Second Song"));
        Assert.Equal("Shift+Q", KeyText.Format(w.Window.Menus.Current!.Items.OfType<MenuItem>().Single(i => (string)i.Header! == "Add to queue").InputGesture));
    });

    [Fact]
    public Task Taking_keys_from_another_action_says_so_and_can_be_undone() => TestWindow.Run(async w =>
    {
        w.Main.ToggleSettingsCommand.Execute(null);
        w.Main.Settings.Section = "Shortcuts";
        await w.Settle(3);
        w.Main.Settings.ListenCommand.Execute(Row(w, KeyAction.AddToQueue));
        await Press(w, Key.Down, PhysicalKey.ArrowDown);
        Assert.True(Row(w, KeyAction.AddToQueue).IsListening); // lists need the arrows
        await Press(w, Key.N, PhysicalKey.N, RawInputModifiers.Alt);
        Assert.Equal(("Alt+N", "None"), (Row(w, KeyAction.AddToQueue).Text, Row(w, KeyAction.PlayNext).Text));
        Assert.Contains("Play next", w.Main.Note.Text);
        w.Main.Note.UndoCommand.Execute(null);
        Assert.Equal(("Alt+Q", "Alt+N"), (Row(w, KeyAction.AddToQueue).Text, Row(w, KeyAction.PlayNext).Text));

        w.Main.Settings.ListenCommand.Execute(Row(w, KeyAction.Mute));
        await Press(w, Key.Back, PhysicalKey.Backspace);
        Assert.Equal("None", Row(w, KeyAction.Mute).Text);
        w.Main.Settings.ListenCommand.Execute(Row(w, KeyAction.Search));
        await Press(w, Key.Escape, PhysicalKey.Escape);
        Assert.Equal("Ctrl+F", Row(w, KeyAction.Search).Text);
        Assert.True(w.Main.IsSettings); // Escape only ended the change
        w.Main.Settings.ResetShortcutsCommand.Execute(null);
        Assert.Equal("Ctrl+M", Row(w, KeyAction.Mute).Text);
    });

    [Fact]
    public Task Letters_typed_in_the_search_stay_letters() => TestWindow.Run(async w =>
    {
        w.Services.Shortcuts.Set(KeyAction.Mute, new KeyGesture(Key.Q, KeyModifiers.None));
        w.Named<TextBox>("SearchBox").Focus();
        w.Window.KeyPress(Key.Q, RawInputModifiers.None, PhysicalKey.Q, "q");
        w.Window.KeyTextInput("q");
        await w.Settle(3);
        Assert.Equal("q", w.Main.SearchText);
        Assert.Equal(0, w.Main.Player.Volume);
    });

    [Fact]
    public Task Artwork_and_landscape_are_two_looks_of_one_page() => TestWindow.Run(async w =>
    {
        w.Main.Library.Play(w.Main.Library.Albums[1].Tracks[0]);
        w.Main.IsNowPlaying = true;
        w.Main.NowPlaying.SongLook = NowPlayingViewModel.Artwork;
        await w.Settle(10);
        w.Screenshot("now-artwork");
        var cover = w.Named<Button>("CoverButton");
        Assert.Equal(cover.Bounds.Width, cover.Bounds.Height, 1.0);
        Assert.False(w.Main.Player.IsSlim); // the player keeps its seek bar, as there is no landscape
        double artwork = cover.Bounds.Width;
        w.Click(w.Find("Landscape"));
        await w.Settle(10);
        Assert.Equal(NowPlayingViewModel.Landscape, w.Services.Settings.Background);
        Assert.True(w.Main.Player.IsSlim);
        Assert.True(cover.Bounds.Width < artwork);

        w.Main.NowPlaying.SongLook = NowPlayingViewModel.Artwork;
        await Press(w, Key.L, PhysicalKey.L, RawInputModifiers.Alt);
        Assert.True(w.Main.NowPlaying.Lyrics.IsOpen);
        Assert.Equal(NowPlayingViewModel.Artwork, w.Main.NowPlaying.SongLook); // lyrics don't change the look
        w.Main.NowPlaying.Background = w.Main.NowPlaying.Backgrounds[2];
        await w.Settle(3);
        Assert.True(w.Main.ShowsVisualization);
        Assert.False(w.Main.ShowsSong);
    });
}
