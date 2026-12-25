using CMVideo.Core.Library;
using CMVideo.Core.Playback;
using Xunit;

namespace CMVideo.Tests;

public class PlayQueueTests
{
    private static List<Track> Songs(int count) => Enumerable.Range(0, count)
        .Select(i => new Track { Path = $"{i}.mp3", Title = $"Song {i}", Artist = "A", Album = "B" }).ToList();

    [Fact]
    public void Next_walks_in_order_and_stops_at_the_end()
    {
        var queue = new PlayQueue();
        queue.Load(Songs(3), 1);
        Assert.Equal("Song 2", queue.Next()!.Title);
        Assert.Null(queue.Next());
        Assert.Equal("Song 2", queue.Current!.Title);
    }

    [Fact]
    public void Repeat_all_wraps_both_ways()
    {
        var queue = new PlayQueue { Repeat = RepeatMode.All };
        queue.Load(Songs(3));
        Assert.Equal("Song 2", queue.Previous()!.Title);
        Assert.Equal("Song 0", queue.Next()!.Title);
    }

    [Fact]
    public void Repeat_one_replays_only_when_the_song_ends_by_itself()
    {
        var queue = new PlayQueue { Repeat = RepeatMode.One };
        queue.Load(Songs(3));
        Assert.Equal("Song 0", queue.TrackEnded()!.Title);
        Assert.Equal("Song 1", queue.Next()!.Title);
    }

    [Fact]
    public void Shuffle_plays_every_song_once_and_previous_retraces_it()
    {
        var queue = new PlayQueue(new Random(1));
        queue.Load(Songs(20), 7);
        queue.Shuffle = true;
        Assert.Equal("Song 7", queue.Current!.Title);

        var played = new List<string> { queue.Current.Title };
        while (queue.Next() is { } track) played.Add(track.Title);
        Assert.Equal(20, played.Distinct().Count());
        Assert.Equal(played[^2], queue.Previous()!.Title);
    }

    [Fact]
    public void Turning_shuffle_off_keeps_the_current_song()
    {
        var queue = new PlayQueue(new Random(2)) { Shuffle = true };
        queue.Load(Songs(10), 4);
        queue.Next();
        var current = queue.Current;
        queue.Shuffle = false;
        Assert.Equal(current, queue.Current);
    }

    [Fact]
    public void Empty_queue_is_harmless()
    {
        var queue = new PlayQueue { Repeat = RepeatMode.All, Shuffle = true };
        queue.Load([]);
        Assert.Null(queue.Next());
        Assert.Null(queue.Previous());
        Assert.Null(queue.TrackEnded());
        Assert.Equal(-1, queue.CurrentIndex);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Upcoming_tells_what_really_plays_next(bool shuffle)
    {
        var queue = new PlayQueue(new Random(3)) { Shuffle = shuffle };
        Assert.Empty(queue.Upcoming(5));
        queue.Load(Songs(8), 2);
        var promised = queue.Upcoming(3).Select(t => t.Title).ToList();
        Assert.Equal(3, promised.Count);
        Assert.Equal(promised, Enumerable.Range(0, 3).Select(_ => queue.Next()!.Title).ToList());
    }
}
