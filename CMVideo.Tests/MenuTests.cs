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

public class MenuTests
{
    internal static async Task<List<string>> RightClick(TestWindow w, Point at)
    {
        w.Window.MouseMove(at);
        w.Window.MouseDown(at, MouseButton.Right);
        w.Window.MouseUp(at, MouseButton.Right);
        await w.Until(() => w.Window.Menus.IsOpen, "a menu opened");
        await w.Settle(8);
        return Rows(w).Select(i => (string)i.Header!).ToList();
    }

    private static IEnumerable<MenuItem> Rows(TestWindow w) => w.Window.Menus.Current!.Items.OfType<MenuItem>();

    private static async Task Choose(TestWindow w, string text)
    {
        var row = Rows(w).Single(i => (string)i.Header! == text);
        w.Click(row.TranslatePoint(new Point(30, 10), w.Window)!.Value);
        await w.Settle(4);
        Assert.False(w.Window.Menus.IsOpen);
    }

    private static Task Press(TestWindow w, Key key, PhysicalKey physical, RawInputModifiers modifiers = RawInputModifiers.None)
    {
        w.Window.KeyPress(key, modifiers, physical, null);
        return w.Settle(4);
    }

    [Fact]
    public Task A_song_can_be_added_to_the_queue_from_its_menu() => TestWindow.Run(async w =>
    {
        w.Main.Library.Play(w.Main.Library.Albums[1].Tracks[0]);
        await w.Settle(4);
        var rows = await RightClick(w, w.Find("Second Song"));
        Assert.Equal(["Play", "Play next", "Add to queue", "Open album", "Play with lyrics", "Copy title and artist", "Show in File Explorer"], rows);
        Assert.Equal(1, w.Window.Menus.Current!.Opacity); // it has finished growing
        Assert.Contains("Alt+Q", w.Window.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible).Select(t => t.Text));
        w.Screenshot("menu-song");
        await Choose(w, "Add to queue");
        Assert.Equal("Second Song", w.Main.Player.Queue.Upcoming(1)[0].Title);
        Assert.Equal("Added to queue: Second Song", w.Main.Note.Text);
        Assert.True(w.Main.Note.IsShown);
    });

    [Fact]
    public Task The_menu_key_opens_the_menu_and_the_arrows_choose() => TestWindow.Run(async w =>
    {
        w.Click(w.Find("Second Song"));
        await w.Settle(2);
        await Press(w, Key.Apps, PhysicalKey.ContextMenu);
        w.Window.KeyRelease(Key.Apps, RawInputModifiers.None, PhysicalKey.ContextMenu, null);
        await w.Until(() => w.Window.Menus.IsOpen, "the menu opened from the keyboard");
        Assert.Equal(1, w.Window.Menus.Current!.Opacity); // no movement from the keyboard
        await Press(w, Key.Down, PhysicalKey.ArrowDown);
        await Press(w, Key.Enter, PhysicalKey.Enter);
        Assert.Equal("Second Song", w.Main.Player.CurrentTrack?.Title);
        Assert.False(w.Window.Menus.IsOpen);
    });

    [Fact]
    public Task A_shortcut_also_works_while_the_menu_is_open_and_escape_only_closes_the_menu() => TestWindow.Run(async w =>
    {
        w.Main.Library.Play(w.Main.Library.Albums[1].Tracks[0]);
        await RightClick(w, w.Find("Second Song"));
        await Press(w, Key.Q, PhysicalKey.Q, RawInputModifiers.Alt);
        Assert.False(w.Window.Menus.IsOpen);
        Assert.Equal("Second Song", w.Main.Player.Queue.Upcoming(1)[0].Title);

        w.Main.ToggleSettingsCommand.Execute(null);
        await w.Settle(3);
        await RightClick(w, w.Middle(w.Named<TextBox>("SearchBox")));
        await Press(w, Key.Escape, PhysicalKey.Escape);
        Assert.False(w.Window.Menus.IsOpen);
        Assert.True(w.Main.IsSettings);
    });

    [Fact]
    public Task Hiding_a_folder_can_be_undone() => TestWindow.Run(async w =>
    {
        int before = w.Main.Library.AlbumCount;
        var cover = w.Window.GetVisualDescendants().OfType<LibraryView>().Single().FindCover(w.Main.Library.Albums[0])!;
        Assert.Contains("Hide this folder", await RightClick(w, w.Middle(cover)));
        await Choose(w, "Hide this folder");
        Assert.Equal(before - 1, w.Main.Library.AlbumCount);
        await w.Settle(8);
        w.Screenshot("menu-undo");
        w.Click(w.Middle(w.Named<Button>("UndoButton")));
        await w.Settle(3);
        Assert.Equal(before, w.Main.Library.AlbumCount);
        Assert.Empty(w.Services.Settings.HiddenFolders);
    });

    [Fact]
    public Task Folders_open_in_the_left_column_and_can_be_removed_and_brought_back() => TestWindow.Run(async w =>
    {
        string? shown = null;
        w.Services.ShowInExplorer = path => shown = path;
        var folder = w.Main.Library.Sidebar.Single(i => i.IsFolder);
        Assert.True(folder.HasFolders);
        w.Main.Library.ToggleFolderCommand.Execute(folder);
        await w.Settle(3);
        Assert.Equal(["First Light", "Night Drive", "密航"], w.Main.Library.Sidebar.Where(i => i.Depth == 1).Select(i => i.Label).Order(StringComparer.Ordinal));
        w.Click(w.Find("Night Drive"));
        await w.Settle(3);
        Assert.Equal("Night Drive", Assert.Single(w.Main.Library.Albums).Album.Title);
        Assert.Equal(["music", "Night Drive"], w.Main.Library.Crumbs.Select(c => c.Label));

        await RightClick(w, w.Find("music"));
        await Choose(w, "Show in File Explorer");
        Assert.Equal(folder.Path, shown);
        await RightClick(w, w.Find("music"));
        await Choose(w, "Remove from library");
        Assert.Empty(w.Main.Library.AllAlbums);
        w.Main.Note.UndoCommand.Execute(null);
        Assert.Equal(3, w.Main.Library.AllAlbums.Count);
    });

    [Fact]
    public Task Empty_space_offers_sorting_and_the_cover_wall() => TestWindow.Run(async w =>
    {
        await RightClick(w, w.Find("Artists"));
        await Choose(w, "Title");
        Assert.Equal(["First Light", "Night Drive", "密航"], w.Main.Library.Albums.Select(a => a.Album.Title));
        await RightClick(w, w.Find("Artists"));
        await Choose(w, "Covers");
        await w.Settle(6);
        w.Screenshot("cover-wall");
        var page = w.Window.GetVisualDescendants().OfType<LibraryView>().Single();
        Assert.All(w.Main.Library.Albums, a => Assert.NotNull(page.FindCover(a)));
        Assert.Contains("Play", await RightClick(w, w.Middle(page.FindCover(w.Main.Library.Albums[1])!)));
    });

    [Fact]
    public Task The_volume_has_its_own_menu_with_the_speakers() => TestWindow.Run(async w =>
    {
        var volume = w.Window.GetVisualDescendants().OfType<DragBar>().First(b => b.Unit == DragUnit.Percent && b.IsEffectivelyVisible);
        var rows = await RightClick(w, w.Middle(volume));
        Assert.Equal(["Unmute", "Play music through", "Windows default"], rows.Take(3));
        Assert.Contains("chosen", Rows(w).ElementAt(2).Classes);
    });

    [Fact]
    public Task Ink_is_a_choice_and_the_look_changes_with_it() => TestWindow.Run(async w =>
    {
        await RightClick(w, w.Find("Second Song"));
        var paper = w.Window.Menus.Current!.Background;
        await Press(w, Key.Escape, PhysicalKey.Escape);
        w.Main.Settings.MenuLook = SettingsViewModel.Ink;
        await RightClick(w, w.Find("Second Song"));
        Assert.NotEqual(paper, w.Window.Menus.Current!.Background);
        Assert.True(w.Services.Settings.InkMenus);
    });

    [Fact]
    public Task The_wheel_over_the_player_changes_the_volume_and_shows_it() => TestWindow.Run(async w =>
    {
        var at = w.Middle(w.Bar);
        w.Window.MouseWheel(at, new Vector(0, 1));
        w.Window.MouseWheel(at, new Vector(0, 1));
        await w.Settle(6);
        Assert.Equal(0.08, w.Main.Player.Volume, 3);
        Assert.Equal("8%", w.Window.GetVisualDescendants().OfType<DragNumber>().Single().Text);
        w.Window.MouseWheel(at, new Vector(0, -1), RawInputModifiers.Shift);
        Assert.Equal(0.07, w.Main.Player.Volume, 3);
        double zoom = w.Main.Zoom;
        w.Window.MouseWheel(at, new Vector(0, 1), RawInputModifiers.Control);
        Assert.True(w.Main.Zoom > zoom);
        Assert.Equal(0.07, w.Main.Player.Volume, 3);
        w.Main.Player.SetVolumeCommand.Execute(0.0);
        await w.Settle(50);
        Assert.DoesNotContain(w.Window.GetVisualDescendants().OfType<DragNumber>(), n => n.Opacity > 0 && n.IsEffectivelyVisible);
    });

    [Fact]
    public Task Dropped_files_play_and_are_not_added_to_the_library() => TestWindow.Run(async w =>
    {
        string folder = Directory.CreateTempSubdirectory("cmvideo-drop-").FullName, path = Path.Combine(folder, "loose.wav");
        TestAudio.WriteWav(path, 2);
        await w.Main.OpenAsync([path]);
        Assert.Equal(path, w.Main.Player.CurrentTrack?.Path);
        Assert.Equal(3, w.Main.Library.AlbumCount);
        await w.Main.OpenAsync([Path.Combine(folder, "notes.txt")]);
        Assert.Contains("can't play", w.Main.Note.Text);
        await w.Main.OpenAsync([folder]);
        Assert.Equal(4, w.Main.Library.AllAlbums.Count);
        w.Main.Player.StopCommand.Execute(null);
    });

    [Fact]
    public Task Short_sounds_hide_until_asked_for() => TestWindow.Run(async w =>
    {
        w.Main.Settings.HideShortSounds = true; // every song here lasts three seconds
        await w.Settle(3);
        Assert.Empty(w.Main.Library.Albums);
        Assert.Equal("11 short sounds are hidden.", w.Main.Library.Rows.OfType<HiddenNote>().Single().Text);
        w.Click(w.Middle(w.Named<Button>("ShortSoundsButton")));
        await w.Settle(3);
        Assert.Equal(3, w.Main.Library.Albums.Count);
        Assert.False(w.Main.Settings.HideShortSounds);
    });
}
