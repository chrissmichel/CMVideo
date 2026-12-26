using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.VisualTree;
using CMVideo.App.Controls;
using CMVideo.App.Services;
using CMVideo.App.ViewModels;
using Page = CMVideo.App.ViewModels.Page;
using Xunit;

namespace CMVideo.Tests;

/// <summary>The hand means that a click does something. This looks at every control on every page.</summary>
public class CursorTests
{
    private static string CursorAt(TestWindow w, Point at) => (w.Window.InputHitTest(at) as InputElement)?.Cursor?.ToString() ?? "Arrow";

    private static bool IsClickable(Control c) => c switch
    {
        RepeatButton => false,
        Button button => !button.Classes.Contains("caption"),
        ComboBox => true,
        DragBar => true,
        ListBoxItem { Parent: ListBox list } => !list.Classes.Contains("double") && new[] { "side", "choice", "cards", "tabs" }.Any(list.Classes.Contains),
        _ => false
    };

    /// <summary>What is really under the pointer has the right cursor, for everything in the window that can be reached.</summary>
    private static void Check(TestWindow w, string page)
    {
        int hands = 0;
        var wrong = new List<string>();
        for (double y = 4; y < w.Window.Height; y += 9)
        for (double x = 4; x < w.Window.Width; x += 9)
        {
            if (w.Window.InputHitTest(new Point(x, y)) is not Control hit) continue;
            var around = hit.GetSelfAndVisualAncestors().OfType<Control>().ToList();
            var owner = around.FirstOrDefault(c => IsClickable(c) || c is TextBox || c is ListBoxItem || c.Classes.Contains("grip") || c.Classes.Contains("caption"));
            bool isHeading = owner is ListBoxItem { DataContext: SidebarItem { IsHeading: true } };
            string expected = owner is TextBox ? "Ibeam" : owner?.Classes.Contains("grip") == true ? "SizeNorthSouth" : owner is not null && IsClickable(owner) && !isHeading ? "Hand" : "Arrow";
            string found = CursorAt(w, new Point(x, y));
            if (expected == "Hand") hands++;
            if (!string.Equals(found, expected, StringComparison.OrdinalIgnoreCase)) wrong.Add($"{page} {x},{y}: {owner?.GetType().Name} {owner?.Name} should be {expected}, is {found}");
        }
        Assert.True(wrong.Count == 0, string.Join('\n', wrong.DistinctBy(l => l[(l.IndexOf(':') + 1)..])));
        Assert.True(hands > 20, $"{page}: only {hands}");
    }

    [Fact]
    public Task Before_anything_plays_the_player_is_not_clickable() => TestWindow.Run(async w =>
    {
        Assert.False(w.Main.Player.PlayPauseCommand.CanExecute(null));
        var play = w.Window.GetVisualDescendants().OfType<Button>().First(b => b.Command == w.Main.Player.PlayPauseCommand);
        Assert.Equal("Arrow", CursorAt(w, w.Middle(play)));
        Check(w, "nothing playing");
        w.Main.Library.Play(w.Main.Library.Albums[0].Tracks[0]);
        await w.Settle(4);
        Assert.Equal("Hand", CursorAt(w, w.Middle(play)));
    });

    [Theory]
    [InlineData("Album", "Album Wave")]
    [InlineData("Aero", "Aero Orb")]
    [InlineData("Midnight", "Slate Strip")]
    public Task The_hand_shows_where_a_click_does_something(string library, string player) => TestWindow.Run(async w =>
    {
        w.UseSkins(library, player);
        w.Main.Library.Play(w.Main.Library.Albums[0].Tracks[0]);
        await w.Settle(4);
        Check(w, "library");
        w.Main.Queue.ToggleCommand.Execute(null);
        await w.Settle(14);
        Check(w, "queue");
        w.Main.Queue.ToggleCommand.Execute(null);
        await w.Settle(12);
        w.Main.Library.Layout = w.Main.Library.Layouts[^1];
        await w.Settle(4);
        Check(w, "covers");
        w.Main.Page = Page.NowPlaying;
        foreach (string look in w.Main.NowPlaying.Backgrounds)
        {
            w.Main.NowPlaying.Background = look;
            await w.Settle(3);
            Check(w, look);
        }
        w.Main.Page = Page.Videos;
        await w.Settle(3);
        Check(w, "videos");
        w.Main.ToggleSettingsCommand.Execute(null);
        foreach (string section in w.Main.Settings.Sections)
        {
            w.Main.Settings.Section = section;
            await w.Settle(2);
            Check(w, section);
        }
        w.Main.ToggleSettingsCommand.Execute(null);
        await w.Window.OpenAlbumAsync(w.Main.Library.Albums[0]);
        await w.Settle(14);
        Check(w, "album");
    });

    [Fact]
    public Task Tips_show_the_keys_as_they_are_now() => TestWindow.Run(async w =>
    {
        w.Main.Shortcuts.Set(KeyAction.Mute, new KeyGesture(Key.J, KeyModifiers.Alt));
        w.UseSkins("Midnight", "Slate Strip");
        await w.Settle(3);
        var mute = w.Window.GetVisualDescendants().OfType<Button>().First(b => b.Command == w.Main.Player.ToggleMuteCommand);
        ToolTip.SetIsOpen(mute, true);
        Assert.Equal("Mute (Alt+J)", ToolTip.GetTip(mute));
        ToolTip.SetIsOpen(mute, false);
    });
}
