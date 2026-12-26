using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.VisualTree;
using CMVideo.App.Controls;
using CMVideo.App.ViewModels;
using CMVideo.App.Views;
using Xunit;

namespace CMVideo.Tests;

public class MiniWindowTests
{
    private static async Task<MiniWindow> Open(TestWindow w)
    {
        w.Main.Library.Play(w.Main.Library.Albums.Single(a => a.Album.Title == "Night Drive").Tracks[0]);
        await w.Settle(4);
        w.Click(w.Middle(w.Named<Button>("MiniButton")));
        await w.Settle(6);
        return Assert.IsType<MiniWindow>(w.Window.Mini);
    }

    private static T Named<T>(Window window, string name) where T : Control => window.GetVisualDescendants().OfType<T>().First(c => c.Name == name && c.IsEffectivelyVisible);
    private static Point Middle(Window window, Control c) => c.TranslatePoint(new Point(c.Bounds.Width / 2, c.Bounds.Height / 2), window)!.Value;

    private static void Click(Window window, Control c)
    {
        window.MouseMove(Middle(window, c));
        window.MouseDown(Middle(window, c), MouseButton.Left);
        window.MouseUp(Middle(window, c), MouseButton.Left);
    }

    private static void Screenshot(Window window, string name)
    {
        using var frame = window.CaptureRenderedFrame()!;
        using var file = File.Create(Path.Combine(TestWindow.ScreenshotFolder, name + ".png"));
        frame.Save(file, Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default);
    }

    [Fact]
    public Task It_takes_the_place_of_the_window_and_gives_it_back() => TestWindow.Run(async w =>
    {
        var mini = await Open(w);
        Assert.Equal((false, true, true), (w.Window.IsVisible, mini.IsVisible, mini.Topmost));
        Screenshot(mini, "mini");
        var controls = mini.GetVisualDescendants().OfType<Border>().First(b => b.Name == "Controls");
        Assert.False(controls.IsVisible); // only the cover and the landscape

        mini.MouseMove(new Point(100, 100));
        await w.Settle(10);
        Assert.Equal((true, 1.0), (controls.IsVisible, controls.Opacity));
        Screenshot(mini, "mini-controls");
        Assert.True(w.Main.Player.IsPlaying);
        Click(mini, Named<Button>(mini, "PlayButton"));
        Assert.False(w.Main.Player.IsPlaying);
        Click(mini, Named<ToggleButton>(mini, "PinButton"));
        Assert.Equal((false, false), (mini.Topmost, w.Services.Settings.MiniOnTop));

        w.Main.Player.NextCommand.Execute(null); // while the large window is hidden
        await w.Settle(6);
        Click(mini, Named<Button>(mini, "BackButton"));
        await w.Settle(6);
        Assert.Equal((true, false, null), (w.Window.IsVisible, mini.IsVisible, w.Window.Mini));
        var titles = w.Named<StackPanel>("Titles");
        Assert.Equal(1, titles.Opacity);
        Assert.Contains(titles.GetVisualDescendants().OfType<TextBlock>(), t => t.Text == "Motorway");
        w.Main.IsMiniOnTop = true;
    });

    [Fact]
    public Task Made_flat_it_is_a_strip_and_it_remembers_its_size() => TestWindow.Run(async w =>
    {
        var mini = await Open(w);
        (mini.Width, mini.Height) = (400, 72);
        await w.Settle(4);
        Assert.False(mini.GetVisualDescendants().OfType<Grid>().First(g => g.Name == "Tall").IsVisible);
        Screenshot(mini, "mini-strip");
        Click(mini, Named<Button>(mini, "PlayButton"));
        Assert.False(w.Main.Player.IsPlaying);

        mini.Close(); // from the taskbar, or Alt+F4
        await w.Settle(6);
        Assert.Equal((true, false), (w.Window.IsVisible, w.Main.IsMini));
        w.Main.ToggleMiniCommand.Execute(null);
        await w.Settle(4);
        Assert.Equal((400.0, 72.0), (w.Window.Mini!.Width, w.Window.Mini.Height));
        w.Main.IsMini = false;
    });

    [Fact]
    public Task Shortcuts_the_wheel_and_the_menu_work_in_it() => TestWindow.Run(async w =>
    {
        var mini = await Open(w);
        mini.KeyPress(Key.Space, RawInputModifiers.None, PhysicalKey.Space, null);
        Assert.False(w.Main.Player.IsPlaying);
        mini.MouseWheel(new Point(100, 100), new Vector(0, 1));
        Assert.Equal((0.04, "Volume 4%"), (w.Main.Player.Volume, w.Main.Note.Text.Replace("\u00a0", "").Replace(" %", "%")));
        w.Main.Player.Volume = 0;

        mini.MouseDown(new Point(100, 60), MouseButton.Right);
        mini.MouseUp(new Point(100, 60), MouseButton.Right);
        await w.Settle(8);
        var rows = w.Window.Menus.Current!.Items.OfType<MenuItem>().ToList();
        Assert.Equal(["Back to the full window", "Keep on top", "Add to queue", "Open album", "Show lyrics", "Copy title and artist", "Show in File Explorer"], rows.Select(r => (string)r.Header!));
        rows.Single(r => (string)r.Header! == "Show lyrics").RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(MenuItem.ClickEvent));
        w.Window.Menus.Current.Close();
        await w.Settle(6);
        Assert.Equal((true, true), (w.Window.IsVisible, w.Main.NowPlaying.Lyrics.IsOpen)); // the lyrics are in the large window

        w.Window.KeyPress(Key.M, RawInputModifiers.Control | RawInputModifiers.Shift, PhysicalKey.M, null);
        await w.Settle(4);
        Assert.True(w.Main.IsMini);
        w.Window.Mini!.KeyPress(Key.M, RawInputModifiers.Control | RawInputModifiers.Shift, PhysicalKey.M, null);
        await w.Settle(4);
        Assert.False(w.Main.IsMini);
    });

    [Fact]
    public Task Every_control_in_it_shows_the_hand() => TestWindow.Run(async w =>
    {
        var mini = await Open(w);
        foreach (var (width, height) in new[] { (320, 416), (400, 72) })
        {
            (mini.Width, mini.Height) = (width, height);
            mini.MouseMove(new Point(30, 30));
            await w.Settle(10);
            foreach (var c in mini.GetVisualDescendants().OfType<Control>().Where(c => c is Button or DragBar && c.IsEffectivelyVisible))
                Assert.Equal("Hand", c.Cursor?.ToString());
        }
        w.Main.IsMini = false;
    });
}
