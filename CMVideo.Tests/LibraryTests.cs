using CMVideo.Core.Library;
using Microsoft.Data.Sqlite;
using Xunit;

namespace CMVideo.Tests;

public sealed class LibraryTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("cmvideo-tests-").FullName;
    private readonly string _music;
    private readonly AppDatabase _db;

    public LibraryTests()
    {
        _music = Directory.CreateDirectory(Path.Combine(_root, "music")).FullName;
        _db = new AppDatabase(Path.Combine(_root, "library.db"));
    }

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        Directory.Delete(_root, recursive: true);
    }

    private string AddSong(string name, string title, string album, uint number)
    {
        string path = Path.Combine(_music, name);
        TestAudio.WriteWav(path, seconds: 1);
        using var file = TagLib.File.Create(path);
        (file.Tag.Title, file.Tag.Album, file.Tag.Track) = (title, album, number);
        file.Tag.Performers = ["佐井好子"];
        file.Save();
        return path;
    }

    [Fact]
    public void Scan_saves_tags_and_a_second_scan_finds_nothing_to_do()
    {
        AddSong("b.wav", "春", "密航", 2);
        AddSong("a.wav", "鏡地獄", "密航", 1);
        var scanner = new LibraryScanner(_db);

        Assert.True(scanner.Scan([_music], TestContext.Current.CancellationToken));
        Assert.False(scanner.Scan([_music], TestContext.Current.CancellationToken));

        var album = Assert.Single(_db.LoadLibrary().GetAlbums());
        Assert.Equal("佐井好子", album.Artist);
        Assert.Equal(["鏡地獄", "春"], album.Tracks.Select(t => t.Title));
        Assert.InRange(album.Tracks[0].Duration.TotalSeconds, 0.9, 1.1);
    }

    [Fact]
    public void Deleted_files_leave_the_library()
    {
        string path = AddSong("a.wav", "A", "Album", 1);
        var scanner = new LibraryScanner(_db);
        scanner.Scan([_music], TestContext.Current.CancellationToken);
        File.Delete(path);
        Assert.True(scanner.Scan([_music], TestContext.Current.CancellationToken));
        Assert.Empty(_db.LoadLibrary().Tracks);
    }

    [Fact]
    public void A_missing_folder_does_not_empty_the_library()
    {
        AddSong("a.wav", "A", "Album", 1);
        var scanner = new LibraryScanner(_db);
        scanner.Scan([_music], TestContext.Current.CancellationToken);
        Directory.Move(_music, _music + "-unplugged");
        Assert.False(scanner.Scan([_music], TestContext.Current.CancellationToken));
        Assert.Single(_db.LoadLibrary().Tracks);
    }

    [Fact]
    public void Broken_files_are_listed_by_file_name()
    {
        File.WriteAllText(Path.Combine(_music, "broken.mp3"), "not audio");
        new LibraryScanner(_db).Scan([_music], TestContext.Current.CancellationToken);
        Assert.Equal("broken", Assert.Single(_db.LoadLibrary().Tracks).Title);
    }
}
