using CMVideo.App.Services;
using Xunit;

namespace CMVideo.Tests;

public class SettingsTests
{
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
}
