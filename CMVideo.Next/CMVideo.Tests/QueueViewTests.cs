using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.VisualTree;
using CMVideo.App.ViewModels;
using CMVideo.App.Views;
using CMVideo.Core.Library;
using Xunit;

namespace CMVideo.Tests;

public class QueueViewTests
{
    /// <summary>Plays the first song of an album of four, with two songs of another album added, and opens the queue.</summary>
    private static async Task Open(TestWindow w)
    {
        w.Main.Player.PlayTracks(w.Main.Library.Albums[0].Album.Tracks, 0);
        w.Main.AddToQueue(w.Main.Library.Albums[1].Album.Tracks);
        w.Main.Player.PlayPauseCommand.Execute(null);
        w.Click(w.Middle(w.Named<Button>("QueueButton")));
        await w.Settle(16);
    }

    private static QueueView Panel(TestWindow w) => w.Window.GetVisualDescendants().OfType<QueueView>().Single();
    private static string Shown(TestWindow w) => string.Join(" | ", w.Main.Queue.Items.Select(i => i is QueueRow row ? row.Track.Title.Split(' ')[0] : ((QueueHeading)i).Text));
    private static QueueRow Row(TestWindow w, string title) => w.Main.Queue.Items.OfType<QueueRow>().First(r => r.Track.Title.StartsWith(title));
    private static Point PlaceOf(TestWindow w, string title) => w.Middle(w.Named<ListBox>("SongList").ContainerFromItem(Row(w, title))!);

    private static async Task Press(TestWindow w, Key key, PhysicalKey physical, RawInputModifiers modifiers = RawInputModifiers.None)
    {
        w.Window.KeyPress(key, modifiers, physical, null);
        await w.Settle(4);
    }

    [Fact]
    public Task It_shows_what_was_added_and_what_follows() => TestWindow.Run(async w =>
    {
        Assert.False(Panel(w).IsVisible);
        await Open(w);
        Assert.True(Panel(w).IsVisible);
        Assert.Equal(w.Window.Width, Panel(w).TranslatePoint(new Point(Panel(w).Bounds.Width, 0), w.Window)!.Value.X, 1);
        Assert.Equal(("You added", "Neon | Motorway | Then from First Light | Second | A | Last"), (w.Main.Queue.TopHeading, Shown(w)));
        w.Screenshot("queue");

        w.Main.Player.NextCommand.Execute(null);
        Assert.Equal("Motorway | Then from First Light | Second | A | Last", Shown(w));
        await Press(w, Key.Q, PhysicalKey.Q, RawInputModifiers.Control);
        Assert.False(Panel(w).IsVisible);
        w.Main.Queue.ToggleCommand.Execute(null);
        w.Main.Player.StopCommand.Execute(null);
        await w.Settle(4);
        Assert.True(w.Main.Queue.IsEmpty);
        await Press(w, Key.Escape, PhysicalKey.Escape);
        Assert.False(w.Main.Queue.IsOpen);
    });

    [Fact]
    public Task Songs_are_dragged_within_and_between_the_groups() => TestWindow.Run(async w =>
    {
        await Open(w);
        async Task Drag(string song, double by, Func<Task>? before = null)
        {
            var at = PlaceOf(w, song);
            w.Window.MouseDown(at, MouseButton.Left);
            for (int i = 1; i <= 4; i++) w.Window.MouseMove(at.WithY(at.Y + by * i / 4));
            await w.Settle(8);
            if (before is not null) await before();
            w.Window.MouseUp(at.WithY(at.Y + by), MouseButton.Left);
            await w.Settle(10);
            Assert.False(w.Window.GetVisualDescendants().OfType<Border>().Single(b => b.Name == "Lifted").IsVisible);
            Assert.All(w.Main.Queue.Items.OfType<QueueRow>(), r => Assert.False(r.IsLifted));
            Assert.All(w.Named<ListBox>("SongList").GetRealizedContainers(), c => Assert.Null(c.RenderTransform));
        }

        await Drag("Last", -48, () =>
        {
            w.Screenshot("queue-drag");
            var lifted = w.Window.GetVisualDescendants().OfType<Border>().Single(b => b.Name == "Lifted");
            var cut = lifted.GetVisualAncestors().TakeWhile(v => v != w.Window).Where(v => v.ClipToBounds && lifted.TranslatePoint(default, v)!.Value.X < 0);
            Assert.Equal([], cut.Select(v => $"{v.GetType().Name} {(v as Control)?.Name}")); // it may stick out of the panel
            Assert.Equal("Neon | Motorway | Then from First Light | Second | A | Last", Shown(w)); // nothing changes before it is let go
            return Task.CompletedTask;
        });
        Assert.Equal("Neon | Motorway | Then from First Light | Second | Last | A", Shown(w));
        await Drag("Last", -48 - 52);
        Assert.Equal("Neon | Motorway | Last | Then from First Light | Second | A", Shown(w));
        Assert.Equal(3, w.Main.Player.Queue.AddedCount);
        await Drag("Neon", 400); // far below everything: the last place
        Assert.Equal("Motorway | Last | After that | Second | A | Neon", Shown(w));

        await Drag("Motorway", 150, () => Press(w, Key.Escape, PhysicalKey.Escape));
        Assert.Equal("Motorway | Last | After that | Second | A | Neon", Shown(w));
        await Drag("Motorway", 100, async () =>
        {
            w.Main.Player.NextCommand.Execute(null); // it starts playing while it is in the hand
            await w.Settle(8);
        });
        Assert.Equal("Last | After that | Second | A | Neon", Shown(w));
    });

    [Fact]
    public Task Songs_can_be_moved_and_removed_with_the_keyboard() => TestWindow.Run(async w =>
    {
        await Open(w);
        w.Click(PlaceOf(w, "Second"));
        await Press(w, Key.Up, PhysicalKey.ArrowUp, RawInputModifiers.Alt);
        Assert.Equal("Neon | Motorway | Second | Then from First Light | A | Last", Shown(w));
        await Press(w, Key.Up, PhysicalKey.ArrowUp, RawInputModifiers.Alt);
        Assert.Equal("Neon | Second | Motorway | Then from First Light | A | Last", Shown(w));
        await Press(w, Key.Down, PhysicalKey.ArrowDown);
        await Press(w, Key.Down, PhysicalKey.ArrowDown); // passes the heading
        Assert.Equal("A", w.Main.Queue.Selected!.Track.Title.Split(' ')[0]);

        await Press(w, Key.Delete, PhysicalKey.Delete);
        await Press(w, Key.Delete, PhysicalKey.Delete); // goes on with the next one
        Assert.Equal("Neon | Second | Motorway", Shown(w));
        w.Click(w.Middle(w.Named<Button>("UndoButton")));
        Assert.Equal("Neon | Second | Motorway | Then from First Light | Last", Shown(w));

        w.Click(w.Middle(w.Named<Button>("ClearButton")));
        await w.Settle(4);
        Assert.Equal(("Next from First Light", "Last"), (w.Main.Queue.TopHeading, Shown(w)));
        w.Click(w.Middle(w.Named<Button>("UndoButton")));
        Assert.Equal("Neon | Second | Motorway | Then from First Light | Last", Shown(w));
    });

    [Fact]
    public Task The_selected_song_has_a_remove_button_and_a_double_click_plays() => TestWindow.Run(async w =>
    {
        await Open(w);
        w.Click(PlaceOf(w, "Neon"));
        await w.Settle(3);
        w.Click(w.Middle(w.Named<Button>("RemoveButton")));
        await w.Settle(3);
        Assert.Equal("Motorway | Then from First Light | Second | A | Last", Shown(w));
        w.Click(PlaceOf(w, "Second"), times: 2);
        await w.Settle(3);
        Assert.Equal("Second Song", w.Main.Player.CurrentTrack!.Title);

        var rows = await MenuTests.RightClick(w, PlaceOf(w, "Last"));
        Assert.Equal(["Play now", "Move up", "Move down", "Remove from the queue", "Open album", "Copy title and artist", "Show in File Explorer"], rows);
    });

    [Fact]
    public Task A_long_queue_scrolls_while_dragging() => TestWindow.Run(async w =>
    {
        var songs = Enumerable.Range(0, 300).Select(i => new Track { Path = $"{i}.mp3", Title = $"S{i}", Artist = "A", Album = "B" }).ToList();
        w.Main.Player.PlayTracks(w.Main.Library.Albums[0].Album.Tracks, 0);
        w.Main.AddToQueue(songs);
        w.Main.Player.PlayPauseCommand.Execute(null);
        w.Main.Queue.ToggleCommand.Execute(null);
        await w.Settle(16);
        Assert.InRange(w.Named<ListBox>("SongList").GetRealizedContainers().Count(), 5, 40);
        var at = PlaceOf(w, "S1");
        w.Window.MouseDown(at, MouseButton.Left);
        w.Window.MouseMove(at.WithY(at.Y + 30));
        w.Window.MouseMove(at.WithY(Panel(w).TranslatePoint(new Point(0, Panel(w).Bounds.Height - 20), w.Window)!.Value.Y));
        await w.Settle(30);
        w.Window.MouseUp(at.WithY(700), MouseButton.Left);
        await w.Settle(8);
        int place = w.Main.Queue.Items.IndexOf(w.Main.Queue.Items.OfType<QueueRow>().Single(r => r.Track.Title == "S1"));
        Assert.True(place > 14, $"It only got to {place}.");
        Assert.Equal(songs.Count + 4, w.Main.Queue.Items.Count); // and none was lost
    });
}
