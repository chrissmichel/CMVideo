using Avalonia;
using Avalonia.Headless;
using Avalonia.Input;
using CMVideo.App.Skinning;
using SkiaSharp;
using Xunit;

namespace CMVideo.Tests;

public class SkinTests
{
    private static readonly Avalonia.Rect Library = new(0, 90, 1280, 590), Player = new(0, 745, 1280, 50);

    [Theory]
    [InlineData("Library", "Album")]
    [InlineData("Player", "Album Wave")]
    public void Skins_of_a_part_define_the_same_things(string part, string reference)
    {
        var skins = Directory.EnumerateFiles(Path.Combine(AppContext.BaseDirectory, "Skins", part), "*.json").Select(Skin.Load).ToList();
        var expected = skins.Single(s => s.Name == reference).Resources.Keys.Order();
        Assert.True(skins.Count >= 2);
        Assert.All(skins, s => Assert.Equal(expected, s.Resources.Keys.Order()));
    }

    [Fact]
    public Task Library_and_player_skins_are_independent() => TestWindow.Run(async w =>
    {
        async Task<(double Library, double Player)> Look(string library, string player)
        {
            w.UseSkins(library, player);
            await w.Settle(5);
            string shot = w.Screenshot($"skins-{library}-{player}".Replace(' ', '-').ToLowerInvariant());
            return (Brightness(shot, Library), Brightness(shot, Player));
        }

        var aero = await Look("Aero", "Aero Orb");
        var mixed = await Look("Aero", "Slate Strip");
        var midnight = await Look("Midnight", "Slate Strip");
        var reversed = await Look("Midnight", "Aero Orb");
        await Look("Midnight", "Amber Orb");

        Assert.InRange(mixed.Library, aero.Library - 4, aero.Library + 4);
        Assert.InRange(mixed.Player, midnight.Player - 1, midnight.Player + 1);
        Assert.InRange(reversed.Player, aero.Player - 1, aero.Player + 1);
        Assert.True(aero.Library > midnight.Library + 80);
        Assert.True(aero.Player > midnight.Player + 80);

        Assert.Equal(("Midnight", "Amber Orb"), (w.Services.Settings.Skin, w.Services.Settings.PlayerSkin));
    });

    [Theory]
    [InlineData("Album Wave")]
    [InlineData("Aero Orb")]
    [InlineData("Slate Strip")]
    public Task Playing_a_song_with_a_cover_keeps_the_bar_the_same_size(string skin) => TestWindow.Run(async w =>
    {
        w.UseSkins("Midnight", skin);
        await w.Settle(4);
        double before = w.Bar.Bounds.Height;
        w.Main.Library.Play(w.Main.Library.Albums.Single(a => a.Album.Title == "Night Drive").Tracks[0]);
        for (int i = 0; i < 20 && w.Main.Player.CoverColors is null; i++) await w.Settle(3);
        await w.Settle(4);
        w.Screenshot("playing-" + skin.Replace(' ', '-').ToLowerInvariant());
        Assert.NotNull(w.Main.Player.CoverColors);
        Assert.InRange(before, 55, 105);
        Assert.Equal(before, w.Bar.Bounds.Height);
    });

    [Fact]
    public Task Midnight_lists_do_not_react_to_the_pointer() => TestWindow.Run(async w =>
    {
        w.UseSkins("Midnight", "Slate Strip");
        w.Window.MouseMove(new Point(900, 670));
        await w.Until(() => w.Main.Library.Albums.All(a => a.Shape is not null), "the graphs are drawn"); // they appear by themselves
        await w.Settle(20);
        byte[] before = File.ReadAllBytes(w.Screenshot("hover-before"));
        foreach (string text in new[] { "Second Song", "First Light", "Rock", "Now Playing" })
        {
            w.Window.MouseMove(w.Find(text));
            await w.Settle(3);
            Assert.True(before.AsSpan().SequenceEqual(File.ReadAllBytes(w.Screenshot("hover-after"))), $"Pointing at \"{text}\" changed the picture.");
        }
    });

    [Fact]
    public Task Text_stays_readable_under_the_pointer_in_aero() => TestWindow.Run(async w =>
    {
        w.UseSkins("Aero", "Aero Orb");
        await w.Settle(3);
        w.Window.MouseMove(w.Find("Second Song"));
        await w.Settle(4);
        string shot = w.Screenshot("hover-aero");
        var at = w.Find("Second Song");
        using var bitmap = SKBitmap.Decode(shot);
        var pixels = from x in Enumerable.Range((int)at.X, 70) from y in Enumerable.Range((int)at.Y - 5, 18) select Light(bitmap.GetPixel(x, y));
        Assert.True(pixels.Max() - pixels.Min() > 150);
    });

    [Fact]
    public void Editing_a_skin_updates_it_and_a_broken_edit_is_ignored()
    {
        string root = Directory.CreateTempSubdirectory("cmvideo-skin-").FullName;
        try
        {
            string file = Path.Combine(Directory.CreateDirectory(Path.Combine(root, "Player")).FullName, "Mine.json");
            void Write(string color) => File.WriteAllText(file, $$"""{ "name": "Mine", "brushes": { "TextColor": "{{color}}" } }""");
            object? Shown(SkinPart p) => p.Current!.Resources["TextColor"].ToString();

            Write("#112233");
            var part = new SkinPart("Player", "Aero Orb", [Path.Combine(AppContext.BaseDirectory, "Skins"), root]);
            part.Select("Mine");
            object? first = Shown(part);
            Assert.True(part.Resources.TryGetResource("OrbFace", null, out _)); // left out, so taken from Aero Orb

            Write("#445566");
            part.Reload();
            object? second = Shown(part);
            Assert.NotEqual(first, second);

            File.WriteAllText(file, "{ \"name\": \"Mine\", \"brushes\": {");
            part.Reload();
            Assert.Equal(second, Shown(part));
        }
        finally { Directory.Delete(root, recursive: true); }
    }

    private static double Light(SKColor p) => (p.Red + p.Green + p.Blue) / 3.0;

    private static double Brightness(string path, Avalonia.Rect area)
    {
        using var bitmap = SKBitmap.Decode(path);
        double sum = 0;
        int count = 0;
        for (int y = (int)area.Top; y < area.Bottom; y += 3)
            for (int x = (int)area.Left; x < area.Right; x += 3, count++)
                sum += Light(bitmap.GetPixel(x, y));
        return sum / count;
    }
}
