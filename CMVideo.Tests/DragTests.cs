using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.VisualTree;
using CMVideo.App.Controls;
using CMVideo.App.ViewModels;
using Xunit;

namespace CMVideo.Tests;

public class DragTests
{
    private static async Task<SongGraph> PlaySomething(TestWindow w)
    {
        w.Main.Library.Play(w.Main.Library.Albums[0].Tracks[0]);
        await w.Settle(6);
        w.Main.Player.PlayPauseCommand.Execute(null);
        w.Main.Player.SeekToCommand.Execute(0.0);
        await w.Settle(12);
        return w.Named<SongGraph>("Graph");
    }

    private static DragNumber? NumberOn(TestWindow w) => w.Window.GetVisualDescendants().OfType<DragNumber>().SingleOrDefault();

    [Fact]
    public Task Dragging_shows_the_time_above_the_pointer_and_seeks_on_release() => TestWindow.Run(async w =>
    {
        var graph = await PlaySomething(w);
        var start = w.Middle(graph);
        w.Window.MouseDown(start, MouseButton.Left);
        w.Window.MouseMove(start.WithX(start.X + graph.Bounds.Width / 4));
        await w.Settle(12);

        var number = Assert.IsType<DragNumber>(NumberOn(w));
        Assert.Equal("0:02", number.Text); // three quarters of three seconds
        Assert.Equal(1, number.Opacity);
        var middle = number.TranslatePoint(new Point(number.Bounds.Width / 2, number.Bounds.Height), w.Window)!.Value;
        Assert.InRange(middle.X, start.X + graph.Bounds.Width / 4 - 1.5, start.X + graph.Bounds.Width / 4 + 1.5);
        Assert.True(middle.Y < graph.TranslatePoint(default, w.Window)!.Value.Y);
        Assert.InRange(w.Main.Player.PositionSeconds, 0, 0.4); // the song waits for the release
        w.Screenshot("drag-number");

        w.Window.MouseUp(start.WithX(start.X + graph.Bounds.Width / 4), MouseButton.Left);
        Assert.InRange(w.Main.Player.PositionSeconds, 2.2, 2.3);
        await w.Settle(10);
        Assert.Null(NumberOn(w));
    });

    [Fact]
    public Task A_plain_click_shows_no_number_but_holding_does() => TestWindow.Run(async w =>
    {
        var graph = await PlaySomething(w);
        w.Click(w.Middle(graph));
        await w.Settle(2);
        Assert.Null(NumberOn(w));
        Assert.InRange(w.Main.Player.PositionSeconds, 1.4, 1.6);

        w.Window.MouseDown(w.Middle(graph), MouseButton.Left);
        await w.Settle(12);
        Assert.NotNull(NumberOn(w));
        w.Window.MouseUp(w.Middle(graph), MouseButton.Left);
        await w.Settle(10);
        Assert.Null(NumberOn(w));
    });

    [Fact]
    public Task Volume_changes_while_dragging_and_its_number_stays_in_the_window() => TestWindow.Run(async w =>
    {
        await w.Settle(3);
        var ramp = w.Named<VolumeRamp>("Volume");
        var start = w.Middle(ramp);
        w.Window.MouseDown(start, MouseButton.Left);
        w.Window.MouseMove(start.WithX(start.X - 200)); // far past the quiet end, so that this test makes no sound
        await w.Settle(10);
        var number = Assert.IsType<DragNumber>(NumberOn(w));
        Assert.Equal(("0%", 0.0), (number.Text, w.Main.Player.Volume));
        double right = number.TranslatePoint(new Point(number.Bounds.Width, 0), w.Window)!.Value.X;
        Assert.True(right <= w.Window.Width);
        w.Window.MouseUp(start.WithX(start.X - 200), MouseButton.Left);
    });

    [Fact]
    public Task Calm_motion_keeps_the_number_but_not_the_pop() => TestWindow.Run(async w =>
    {
        w.Main.Appearance.Movement = "Calm";
        try
        {
            var graph = await PlaySomething(w);
            var start = w.Middle(graph);
            w.Window.MouseDown(start, MouseButton.Left);
            w.Window.MouseMove(start.WithX(start.X + 40));
            await w.Settle(1);
            var number = Assert.IsType<DragNumber>(NumberOn(w));
            Assert.Equal(Matrix.Identity, number.RenderTransform!.Value);
            Assert.DoesNotContain("moving", w.Window.Classes);
            w.Window.MouseUp(start.WithX(start.X + 40), MouseButton.Left);
        }
        finally { w.Main.Appearance.Movement = "Full"; }
    });
}
