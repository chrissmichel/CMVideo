using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.VisualTree;
using CMVideo.App.ViewModels;
using Page = CMVideo.App.ViewModels.Page;
using Xunit;

namespace CMVideo.Tests;

public class SongPageTests
{
    private static readonly string Long = string.Join(' ', Enumerable.Range(1, 120).Select(i => $"This is sentence number {i} of a long story about a band."));

    [Theory]
    [InlineData("Landscape", 1280, 800)]
    [InlineData("Landscape", 860, 520)]
    [InlineData("Landscape", 1920, 1080)]
    [InlineData("Artwork", 1280, 800)]
    [InlineData("Artwork", 860, 520)]
    [InlineData("Artwork", 1920, 1080)]
    public Task The_whole_biography_can_be_read(string look, int width, int height) => TestWindow.Run(async w =>
    {
        (w.Window.Width, w.Window.Height) = (width, height);
        w.Main.Library.Play(w.Main.Library.Albums[0].Tracks[0]);
        w.Main.NowPlaying.Background = look;
        w.Main.Page = Page.NowPlaying;
        await w.Settle(6);
        (w.Main.NowPlaying.Biography, w.Main.NowPlaying.BiographyStatus, w.Main.NowPlaying.SourceName) = (Long, null, "Wikipedia");
        w.Main.Player.PlayPauseCommand.Execute(null);
        await w.Settle(4);

        var scroll = w.Named<ScrollViewer>("BiographyScroll");
        var more = w.Named<Button>("MoreButton");
        w.Screenshot($"biography-short-{look}-{width}");
        w.Click(w.Middle(more));
        await w.Settle(4);
        w.Screenshot($"biography-{look}-{width}");

        // "Show less" stays in sight below the text, which scrolls to its last line.
        double bottom = more.TranslatePoint(new Point(0, more.Bounds.Height), w.Window)!.Value.Y;
        Assert.InRange(bottom, 0, height - 72);
        Assert.True(w.Window.InputHitTest(w.Middle(more)) is Visual hit && hit.GetSelfAndVisualAncestors().Contains(more));
        Assert.True(scroll.Viewport.Height >= 40, $"Only {scroll.Viewport.Height} high.");
        Assert.True(scroll.Extent.Height > scroll.Viewport.Height + 200);
        w.Window.MouseMove(w.Middle(scroll));
        w.Window.MouseWheel(w.Middle(scroll), new Vector(0, -2));
        await w.Settle(3);
        Assert.True(scroll.Offset.Y > 20, "The wheel did nothing.");
        for (int i = 0; i < 200; i++) w.Window.MouseWheel(w.Middle(scroll), new Vector(0, -3));
        await w.Settle(3);
        Assert.Equal(scroll.Extent.Height - scroll.Viewport.Height, scroll.Offset.Y, 1);

        w.Click(w.Middle(more));
        await w.Settle(3);
        Assert.Equal(0, scroll.Offset.Y);

        w.Main.NowPlaying.Biography = "One short line.";
        await w.Settle(3);
        Assert.False(more.IsVisible);
    });
}
