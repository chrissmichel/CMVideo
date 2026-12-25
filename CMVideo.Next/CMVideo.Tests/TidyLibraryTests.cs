using CMVideo.Core.Library;
using Microsoft.Data.Sqlite;
using Xunit;

namespace CMVideo.Tests;

public class TidyLibraryTests
{
    private static Track Song(string path, string artist = "A", string album = "B", int year = 0, double seconds = 200, long size = 5_000_000, int added = 1) =>
        new() { Path = path, Title = path, Artist = artist, Album = album, Year = year, Duration = TimeSpan.FromSeconds(seconds), SizeBytes = size, Added = new DateTime(2020, 1, added) };

    [Theory]
    [InlineData(2, 5_000_000, true)]
    [InlineData(29.9, 5_000_000, true)]
    [InlineData(30, 5_000_000, false)]
    [InlineData(0, 400_000, true)] // unknown length: only small files are sounds
    [InlineData(0, 5_000_000, false)]
    public void Short_sounds_are_told_from_songs(double seconds, long size, bool isSound) => Assert.Equal(isSound, LibraryFilter.IsShortSound(Song("a.wav", seconds: seconds, size: size)));

    [Theory]
    [InlineData("¦õ¤«¦n¤l Yoshiko Sai", "佐井好子 Yoshiko Sai")]
    [InlineData("±K¯è", "密航")]
    [InlineData("Björk", "Björk")]
    [InlineData("Ágætis byrjun", "Ágætis byrjun")]
    [InlineData("Sigur Rós", "Sigur Rós")]
    [InlineData("Motörhead ©1999", "Motörhead ©1999")]
    [InlineData("佐井好子", "佐井好子")]
    [InlineData("", "")]
    public void Only_garbled_names_are_repaired(string name, string expected) => Assert.Equal(expected, NameRepair.Repair(name));

    [Fact]
    public void Albums_sort_every_way_with_unknown_artists_last()
    {
        Track[] tracks =
        [
            Song("1", Track.UnknownArtist, "Alpha", 1990, added: 9),
            Song("2", "Zed", "Beta", 2005, added: 2),
            Song("3", "Abe", "Gamma", 1980, added: 5),
        ];
        string Order(AlbumSort sort) => string.Join(' ', AlbumGrouping.Group(tracks, sort).Select(a => a.Title));
        Assert.Equal("Gamma Beta Alpha", Order(AlbumSort.Artist));
        Assert.Equal("Alpha Beta Gamma", Order(AlbumSort.Title));
        Assert.Equal("Alpha Gamma Beta", Order(AlbumSort.Added)); // newest first
        Assert.Contains(Order(AlbumSort.Year), new[] { "Gamma Alpha Beta", "Beta Alpha Gamma" });
    }

    [Fact]
    public void Folders_can_be_hidden_and_similar_names_are_not_mixed_up()
    {
        string[] files = [@"C:\Music\a.mp3", @"C:\Music\Loops\b.mp3", @"C:\Music\Loops 2\c.mp3", @"C:\Music2\d.mp3"];
        Assert.Equal([files[0], files[2]], LibraryFilter.InFolders(files, f => f, [@"C:\Music"], [@"c:\music\loops"]));
        Assert.Equal(@"C:\Music", LibraryFilter.CommonFolder([Song(files[1]), Song(files[2])]));
    }

    [Fact]
    public void An_older_library_gets_the_dates_without_losing_anything()
    {
        string root = Directory.CreateTempSubdirectory("cmvideo-old-").FullName, file = Path.Combine(root, "library.db"), music = Directory.CreateDirectory(Path.Combine(root, "music")).FullName;
        try
        {
            TestAudio.WriteWav(Path.Combine(music, "a.wav"), 1);
            new LibraryScanner(new AppDatabase(file)).Scan([music], TestContext.Current.CancellationToken);
            using (var connection = new SqliteConnection($"Data Source={file}"))
            {
                connection.Open();
                using var command = connection.CreateCommand();
                command.CommandText = "ALTER TABLE tracks DROP COLUMN added"; // as the last version left it
                command.ExecuteNonQuery();
            }
            SqliteConnection.ClearAllPools();

            var database = new AppDatabase(file);
            Assert.Single(database.LoadLibrary().Tracks);
            new LibraryScanner(database).Scan([music], TestContext.Current.CancellationToken);
            Assert.True(Assert.Single(database.LoadLibrary().Tracks).Added > new DateTime(2020, 1, 1));
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            Directory.Delete(root, recursive: true);
        }
    }
}
