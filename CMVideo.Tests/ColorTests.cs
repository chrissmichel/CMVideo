using Avalonia.Media;
using CMVideo.App.Skinning;
using SkiaSharp;
using Xunit;
using Page = CMVideo.App.ViewModels.Page;

namespace CMVideo.Tests;

public class ColorTests
{
    /// <summary>WCAG contrast: 4.5 is the usual minimum for text.</summary>
    private static double Contrast(Color a, Color b)
    {
        static double Part(byte v) => v / 255.0 is var c && c <= 0.04045 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);
        static double Light(Color c) => 0.2126 * Part(c.R) + 0.7152 * Part(c.G) + 0.0722 * Part(c.B);
        double x = Light(a), y = Light(b);
        return (Math.Max(x, y) + 0.05) / (Math.Min(x, y) + 0.05);
    }

    [Fact]
    public void Text_is_readable_whatever_color_the_cover_has()
    {
        var covers = from l in new[] { 0.05, 0.4, 0.75, 0.98 } from c in new[] { 0.0, 0.05, 0.15, 0.3 } from h in Enumerable.Range(0, 24)
                     from ink in new[] { 0, 90, 260 }
                     select new AlbumColor(l, c, h * Math.PI / 12, ink * Math.PI / 180, 0.08);
        foreach (var cover in covers)
            foreach (var set in new[] { cover.Bright(), cover.Soft(), cover.Dark() })
            {
                Assert.True(Contrast(set.Ink, set.Ground) >= 4.5, $"{cover}: text {Contrast(set.Ink, set.Ground):0.0}");
                Assert.True(Contrast(set.Ink, set.Light) >= 4.5, $"{cover}: text on a highlight {Contrast(set.Ink, set.Light):0.0}");
                Assert.True(Contrast(set.BarInk, set.Bar) >= 4.5, $"{cover}: player {Contrast(set.BarInk, set.Bar):0.0}");
                Assert.True(Contrast(set.NumberInk, set.Number) >= 4.5, $"{cover}: drag number");
            }
    }

    private static AlbumColor Pick(params (SKColor Color, int Share)[] parts) => CoverColor.Pick(
        parts.SelectMany(p => Enumerable.Repeat(p.Color, p.Share * 100)).SelectMany(c => new[] { c.Blue, c.Green, c.Red, (byte)255 }).ToArray());

    [Fact]
    public void The_cover_color_is_the_one_you_would_name()
    {
        double Degrees(AlbumColor c) => (c.Hue * 180 / Math.PI + 360) % 360;
        // A mostly black cover with an orange figure is "the orange one".
        var orange = Pick((new SKColor(12, 12, 20), 70), (new SKColor(230, 120, 40), 25), (new SKColor(240, 240, 240), 5));
        Assert.InRange(Degrees(orange), 40, 70);
        Assert.InRange(Degrees(Pick((SKColors.White, 60), (new SKColor(40, 90, 200), 40))), 240, 285);
        // Black and white stays gray instead of being given a color it doesn't have.
        var gray = Pick((SKColors.Black, 50), (SKColors.White, 30), (SKColors.Gray, 20)).Bright();
        Assert.All(gray.All, c => Assert.True(Math.Max(c.R, Math.Max(c.G, c.B)) - Math.Min(c.R, Math.Min(c.G, c.B)) < 12, $"{c} is not gray"));
    }

    private static Color Shown(string name) => ((ISolidColorBrush)LiveColors.Brush(name)).Color;

    [Fact]
    public Task The_app_takes_the_colors_of_the_album_and_fades_to_them() => TestWindow.Run(async w =>
    {
        w.Main.Appearance.Source = Appearance.FromOneColor;
        w.Main.Appearance.OneColor = "Sea";
        await w.Until(() => Shown("ground") == LiveColors.Current!.Ground, "the first color");
        var before = Shown("ground");
        w.Main.Appearance.Source = Appearance.FromAlbum;

        w.Main.Library.Play(w.Main.Library.Albums.Single(a => a.Album.Title == "Night Drive").Tracks[0]);
        await w.Until(() => Shown("ground") != before, "the fade to begin");
        var seen = new HashSet<Color>();
        for (int i = 0; i < 40; i++) { await w.Settle(1); seen.Add(Shown("ground")); }
        Assert.True(seen.Count > 4, "It should fade, not jump.");
        Assert.Equal(LiveColors.Current!.Ground, Shown("ground"));
        var library = Shown("ground");
        Assert.True(library.R > library.B, $"The cover is orange, the page is {library}."); // orange over purple
        w.Screenshot("colors-library");

        w.Main.Page = Page.NowPlaying; // full strength there, pale while browsing
        await w.Until(() => Shown("ground") == LiveColors.Current!.Ground, "the full color");
        Assert.True(Shown("ground").B < library.B - 40);
        w.Screenshot("colors-now-playing");

        w.Main.Appearance.Brightness = "Dark";
        await w.Until(() => Shown("ground") == LiveColors.Current!.Ground, "dark");
        Assert.True(Shown("ground").G < 90);
        Assert.True(w.Services.Settings.Dark);
        w.Screenshot("colors-dark");
        w.Main.Appearance.Brightness = "Light";
    });

    [Fact]
    public void A_skin_with_a_mistyped_live_color_is_refused()
    {
        string file = Path.GetTempFileName();
        try
        {
            File.WriteAllText(file, """{ "name": "Mine", "brushes": { "TextColor": "@imk" } }""");
            Assert.Throws<FormatException>(() => Skin.Load(file));
        }
        finally { File.Delete(file); }
    }
}
