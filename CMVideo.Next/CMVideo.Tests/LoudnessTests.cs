using CMVideo.App.Playback;
using CMVideo.App.Services;
using CMVideo.Core.Library;
using Microsoft.Data.Sqlite;
using Xunit;

namespace CMVideo.Tests;

public sealed class LoudnessTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("cmvideo-loudness-").FullName;
    private readonly AppDatabase _database;

    public LoudnessTests() => _database = new AppDatabase(Path.Combine(_root, "library.db"));

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        Directory.Delete(_root, recursive: true);
    }

    private Track Song(string name, Func<double, double>? volume = null)
    {
        string path = Path.Combine(_root, name + ".wav");
        TestAudio.WriteWav(path, 2, volume);
        return new Track { Path = path, Title = name, Artist = "a", Album = "b", SizeBytes = new FileInfo(path).Length };
    }

    [Fact]
    public void Levels_follow_the_song()
    {
        byte[] levels = LoudnessReader.Read(Song("steps", at => at < 0.5 ? 0.5 : 1).Path, CancellationToken.None);
        Assert.Equal(LoudnessReader.Count, levels.Length);
        Assert.All(levels[..58], l => Assert.InRange(l, 120, 135));
        Assert.All(levels[62..118], l => Assert.InRange(l, 245, 255));
    }

    [Fact]
    public async Task Each_song_is_measured_once()
    {
        var song = Song("once");
        using var service = new LoudnessService(_database);
        Assert.False((await service.GetAsync(song))!.WasSaved);
        File.Delete(song.Path); // so it could not be measured again
        Assert.True((await service.GetAsync(song))!.WasSaved);
        Assert.Null(await service.GetAsync(song with { SizeBytes = 1 })); // a changed file is not the same song
    }

    [Fact]
    public async Task A_damaged_file_costs_one_graph_and_not_the_others()
    {
        var damaged = Song("damaged");
        File.WriteAllText(damaged.Path, "this is not music");
        using var service = new LoudnessService(_database);
        var results = await Task.WhenAll(service.GetAsync(damaged), service.GetAsync(Song("fine")), service.GetAsync(Song("also fine")));
        Assert.Null(results[0]);
        Assert.NotNull(results[1]);
        Assert.NotNull(results[2]);
    }
}
