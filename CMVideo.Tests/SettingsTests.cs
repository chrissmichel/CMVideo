using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.VisualTree;
using CMVideo.App.Playback;
using CMVideo.App.Services;
using CMVideo.App.ViewModels;
using CMVideo.App.Views;
using Xunit;
using Page = CMVideo.App.ViewModels.Page;

namespace CMVideo.Tests;

public class SettingsTests
{
    private static T Named<T>(TestWindow w, string name) where T : Control => w.Named<T>(name);

    private static void Click(TestWindow w, Point at)
    {
        w.Window.MouseDown(at, MouseButton.Left);
        w.Window.MouseUp(at, MouseButton.Left);
    }

    private static void Click(TestWindow w, Control c) =>
        Click(w, c.TranslatePoint(new Point(c.Bounds.Width / 2, c.Bounds.Height / 2), w.Window)!.Value);

    [Theory]
    [InlineData("Album", 46, 50)]
    [InlineData("Midnight", 28, 38)]
    public Task The_top_bar_is_slim_and_fits_a_narrow_window(string skin, double least, double most) => TestWindow.Run(async w =>
    {
        w.UseSkins(skin, "Album Wave");
        w.Window.Width = w.Window.MinWidth;
        await w.Settle(4);
        var bar = Named<Border>(w, "TopBar");
        Assert.InRange(bar.Bounds.Height, least, most);
        w.Screenshot("top-bar-narrow");
        var parts = bar.GetVisualDescendants().Concat(Named<StackPanel>(w, "WindowButtons").GetVisualDescendants()).OfType<Control>().Where(c => c is RadioButton or Button or TextBox && c.IsEffectivelyVisible)
            .Select(c => new Rect(c.TranslatePoint(default, w.Window)!.Value, c.Bounds.Size)).OrderBy(r => r.X).ToList();
        Assert.Equal(7, parts.Count); // 3 pages, search, 3 window buttons
        Assert.InRange(parts[3].Center.X, w.Window.Width / 2 - 1, w.Window.Width / 2 + 1); // the search is in the middle
        for (int i = 1; i < parts.Count; i++) Assert.True(parts[i].X >= parts[i - 1].Right - 0.5, $"Part {i} overlaps the one before it.");
        Assert.True(parts[^1].Right <= w.Window.Width + 0.5);
    });

    [Theory]
    [InlineData("Album")]
    [InlineData("Aero")]
    [InlineData("Midnight")]
    public Task Every_section_opens_from_the_side_menu(string skin) => TestWindow.Run(async w =>
    {
        w.UseSkins(skin, skin == "Album" ? "Album Wave" : skin == "Aero" ? "Aero Orb" : "Slate Strip");
        w.Main.Page = Page.Videos;
        await w.Settle(4);
        Click(w, Named<Button>(w, "SettingsButton"));
        await w.Settle(4);
        Assert.True(w.Main.IsSettings);
        var menu = Named<ListBox>(w, "SectionList");
        foreach (string section in w.Main.Settings.Sections)
        {
            Click(w, menu.ContainerFromIndex(w.Main.Settings.Sections.ToList().IndexOf(section))!);
            await w.Settle(3);
            Assert.Equal(section, w.Main.Settings.Section);
            w.Screenshot($"settings-{section}-{skin}".ToLowerInvariant());
        }
        w.Window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
        Assert.Equal(Page.Videos, w.Main.Page); // back where we came from
    });

    [Fact]
    public Task Skins_can_be_picked_on_the_appearance_page() => TestWindow.Run(async w =>
    {
        w.Main.ToggleSettingsCommand.Execute(null);
        w.Main.Settings.Section = "Appearance";
        w.Window.Height = 2000; // all of the page at once
        await w.Settle(6);
        w.Screenshot("settings-appearance-whole");
        Click(w, w.Find("Slate Strip"));
        await w.Settle(2);
        Assert.Equal(("Album", "Slate Strip"), (w.Services.Skins.Library.Current?.Name, w.Services.Skins.Player.Current?.Name));
        Click(w, w.Find("Midnight"));
        await w.Settle(2);
        Assert.Equal(("Midnight", "Slate Strip"), (w.Services.Skins.Library.Current?.Name, w.Services.Skins.Player.Current?.Name));
    });

    [Fact]
    public Task Removing_a_folder_empties_the_library_and_adding_it_back_fills_it() => TestWindow.Run(async w =>
    {
        w.Main.ToggleSettingsCommand.Execute(null);
        w.Main.Settings.Section = "Library";
        await w.Settle(4);
        string folder = Assert.Single(w.Main.Settings.Folders);
        Assert.StartsWith("11 songs in 3 albums", w.Main.LibrarySummary);

        Click(w, w.Find("Remove"));
        await w.Settle(10);
        Assert.Empty(w.Main.Settings.Folders);
        Assert.Empty(w.Main.Library.Albums);
        Assert.True(w.Main.Library.HasNoMusic);
        Assert.Equal(11, Directory.GetFiles(folder, "*.wav", SearchOption.AllDirectories).Length); // the files are untouched
        w.Main.IsMusic = true;
        await w.Settle(2);
        w.Screenshot("library-empty");

        await w.Main.AddFoldersAsync([folder]);
        Assert.Equal(3, w.Main.Library.Albums.Count);
    });

    [Fact]
    public Task Turning_artist_lookups_off_keeps_the_app_offline()
    {
        int requests = 0;
        return TestWindow.Run(async w =>
        {
            w.Main.ToggleSettingsCommand.Execute(null);
            await w.Settle(3);
            Click(w, Named<Avalonia.Controls.Primitives.ToggleButton>(w, "ArtistSwitch"));
            Assert.False(w.Services.Settings.LookUpArtists);
            w.Main.Library.Play(w.Main.Library.Albums[0].Tracks[0]);
            await w.Settle(8);
            Assert.Equal(0, requests);
            Assert.Contains("turned off", w.Main.NowPlaying.BiographyStatus);

            w.Main.Settings.LookUpArtists = true;
            await w.Settle(8);
            Assert.True(requests > 0);
        }, new FakeWebHandler { Reply = _ => { requests++; return null; } });
    }

    [Fact]
    public void Settings_survive_a_restart()
    {
        string path = Path.GetTempFileName();
        try
        {
            new AppSettings { Look = 1, Skin = "Midnight", StartPage = "Videos", LookUpArtists = false, OutputDevice = "x", PreviousRestartsSong = false, Folders = [] }.Save(path);
            var loaded = AppSettings.Load(path);
            Assert.Equal(("Midnight", "Videos", false, "x", false), (loaded.Skin, loaded.StartPage, loaded.LookUpArtists, loaded.OutputDevice, loaded.PreviousRestartsSong));
            Assert.Empty(loaded.Folders!); // no folders on purpose is not the same as never having chosen
            File.WriteAllText(path, "{}");
            Assert.Null(AppSettings.Load(path).Folders);
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void The_library_comes_along_when_the_app_changes_its_name()
    {
        string root = Directory.CreateTempSubdirectory("cmvideo-").FullName;
        string old = Path.Combine(root, "CMVideo.Next"), folder = Path.Combine(root, "CMVideo"), file = Path.Combine(old, "library.db");
        try
        {
            Assert.Equal(folder, AppServices.MoveOldData(old, folder)); // a new user has nothing to move
            Directory.CreateDirectory(old);
            File.WriteAllText(file, "songs");
            using (File.Open(file, FileMode.Open, FileAccess.Read, FileShare.None))
                Assert.Equal(old, AppServices.MoveOldData(old, folder)); // the old app is still running
            Assert.Equal(folder, AppServices.MoveOldData(old, folder));
            Assert.Equal("songs", File.ReadAllText(Path.Combine(folder, "library.db")));

            Directory.CreateDirectory(old);
            File.WriteAllText(file, "other songs");
            Assert.Equal(folder, AppServices.MoveOldData(old, folder)); // never replaces the current library
            Assert.Equal("songs", File.ReadAllText(Path.Combine(folder, "library.db")));
        }
        finally { Directory.Delete(root, true); }
    }

    [Fact]
    public void The_new_look_becomes_the_default_once()
    {
        string path = Path.GetTempFileName();
        try
        {
            File.WriteAllText(path, """{ "Skin": "Midnight", "PlayerSkin": "Slate Strip", "Background": "Alchemy", "Zoom": 0.7 }""");
            var first = AppSettings.Load(path);
            Assert.Equal(("Album", null, "Landscape", 0.7), (first.Skin, first.PlayerSkin, first.Background, first.Zoom)); // everything else stays
            first.Skin = "Midnight";
            first.Save(path);
            Assert.Equal("Midnight", AppSettings.Load(path).Skin); // a choice made after that is kept
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public async Task Changing_the_sound_device_carries_on_with_the_song()
    {
        string wav = Path.Combine(Path.GetTempPath(), $"cmvideo-{Guid.NewGuid():N}.wav");
        TestAudio.WriteWav(wav, 6);
        try
        {
            using var player = new AudioPlayer { Volume = 0 };
            string? failed = null;
            player.Failed += m => failed = m;
            player.Play(wav);
            await Task.Delay(800, TestContext.Current.CancellationToken);
            var device = OutputDevice.FindAll().FirstOrDefault(d => d.Id is not null);
            if (failed is not null || device is null) Assert.Skip("No usable sound device: " + failed);
            player.UseDevice(device.Id);
            await Task.Delay(700, TestContext.Current.CancellationToken);
            Assert.Null(failed);
            Assert.True(player.IsPlaying);
            Assert.InRange(player.Position.TotalSeconds, 0.7, 2.2);
            player.UseDevice("a device that is not there"); // falls back to the default
            await Task.Delay(500, TestContext.Current.CancellationToken);
            Assert.Null(failed);
            Assert.True(player.IsPlaying);
        }
        finally { File.Delete(wav); }
    }
}
