using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.VisualTree;
using CMVideo.App.Controls;
using CMVideo.App.Views;
using Xunit;

namespace CMVideo.Tests;

public class ZoomTests
{
    private static ZoomPanel LibraryZoom(TestWindow w) =>
        w.Window.GetVisualDescendants().OfType<LibraryView>().Single().GetVisualDescendants().OfType<ZoomPanel>().Single();

    [Fact]
    public Task Ctrl_with_the_wheel_or_keys_zooms() => TestWindow.Run(async w =>
    {
        w.Window.MouseWheel(new Point(700, 300), new Vector(0, 2), RawInputModifiers.Control);
        Assert.Equal(1.21, w.Main.Zoom, 3);
        w.Window.KeyPress(Key.OemMinus, RawInputModifiers.Control, PhysicalKey.Minus, null);
        Assert.Equal(1.1, w.Main.Zoom, 3);
        w.Window.KeyPress(Key.D0, RawInputModifiers.Control, PhysicalKey.Digit0, null);
        Assert.Equal(1, w.Main.Zoom);
        await w.Settle(3);
    });

    [Fact]
    public Task Zoom_glides_to_the_new_size() => TestWindow.Run(async w =>
    {
        var zoom = LibraryZoom(w);
        var steps = new List<double>();
        zoom.Stepped += () => steps.Add(zoom.Current);
        w.Main.ZoomBy(3);
        Assert.Equal(1, zoom.Current); // nothing jumps

        for (int i = 0; i < 40 && zoom.Current != w.Main.Zoom; i++) await w.Settle(1);
        Assert.Equal(w.Main.Zoom, zoom.Current);
        Assert.True(steps.Count >= 6, $"Only {steps.Count} steps.");
        Assert.Equal(steps.Order(), steps); // always forward, never past the target
        var changes = steps.Prepend(1).Zip(steps, (a, b) => b - a).ToList();
        Assert.True(changes[^1] < changes.Max() / 5, "It should slow down as it arrives.");
        Assert.Equal(w.Main.Zoom, w.Services.Settings.Zoom);
    });

    [Theory]
    [InlineData(0.7)]
    [InlineData(1.0)]
    [InlineData(1.5)]
    [InlineData(2.2)]
    public Task Songs_fit_the_window_at_every_zoom(double size) => TestWindow.Run(async w =>
    {
        w.Main.Zoom = size;
        await w.Settle(35);
        w.Screenshot($"zoom-{size * 100:0}");
        foreach (var list in w.Window.GetVisualDescendants().OfType<TrackColumnsPanel>())
        {
            double right = list.TranslatePoint(new Point(list.Bounds.Width, 0), w.Window)!.Value.X;
            Assert.InRange(right, 300, 1280);
            Assert.All(list.Children, c => Assert.True(c.Bounds.Width >= 180, $"A song has only {c.Bounds.Width:0} of width."));
        }
    });

    [Fact]
    public Task Columns_follow_the_available_width() => TestWindow.Run(async w =>
    {
        int Columns() => w.Window.GetVisualDescendants().OfType<TrackColumnsPanel>().Max(p => p.Columns);
        int before = Columns();
        w.Main.Zoom = 1.6;
        await w.Settle(35);
        Assert.True(before > Columns(), $"{before} columns became {Columns()}.");
        // Everything has slid home; nothing is left out of place.
        Assert.All(w.Window.GetVisualDescendants().OfType<TrackColumnsPanel>().SelectMany(p => p.Children), c => Assert.Null(c.RenderTransform));
    });

    [Fact]
    public Task What_you_point_at_stays_put_while_zooming() => TestWindow.Run(async w =>
    {
        w.Window.Height = 520;
        await w.Settle(4);
        var albums = w.Window.GetVisualDescendants().OfType<ListBox>().Single(l => l.Name == "AlbumList");
        albums.Scroll!.Offset = new Vector(0, 150);
        await w.Settle(4);
        double Place() => w.Find("Night Drive").Y;
        double before = Place();
        w.Window.MouseMove(new Point(700, before));
        w.Window.MouseWheel(new Point(700, before), new Vector(0, 2), RawInputModifiers.Control);
        await w.Settle(35);
        Assert.InRange(Place(), before - 25, before + 25);
    });

    [Fact]
    public Task Arrow_keys_move_between_columns() => TestWindow.Run(async w =>
    {
        w.Window.Height = 1100; // bring the third album into view
        await w.Settle(3);
        w.Window.MouseDown(w.Find("鏡地獄"), MouseButton.Left);
        w.Window.MouseUp(w.Find("鏡地獄"), MouseButton.Left);
        await w.Settle(2);
        w.Window.KeyPress(Key.Right, RawInputModifiers.None, PhysicalKey.ArrowRight, null);
        await w.Settle(2);
        var selected = w.Window.GetVisualDescendants().OfType<ListBox>().Select(l => l.SelectedItem).OfType<App.ViewModels.TrackRow>().Single();
        Assert.Equal("人のいない島", selected.Track.Title); // five songs make columns of three, so right of song 1 is song 4
    });
}
