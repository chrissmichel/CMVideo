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

    private static string Coming(PlayQueue queue) => string.Join(' ', queue.Upcoming(99).Select(t => t.Title.Replace("Song ", "")));
    private static Track Extra(string name) => new() { Path = name, Title = name, Artist = "A", Album = "B" };

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Added_songs_play_before_the_rest_in_the_order_they_were_added(bool shuffle)
    {
        var queue = new PlayQueue(new Random(3)) { Shuffle = shuffle };
        queue.Load(Songs(4));
        string rest = Coming(queue);
        queue.Append([Extra("x")]);
        queue.Append([Extra("y")]);
        queue.PlayNext([Extra("first")]);
        Assert.Equal($"first x y {rest}", Coming(queue));
        Assert.Equal("first", queue.Next()!.Title);
        Assert.Equal($"x y {rest}", Coming(queue));
    }

    [Fact]
    public void The_same_song_can_be_queued_twice()
    {
        var queue = new PlayQueue();
        queue.Load(Songs(2));
        queue.Append([queue.Current!, queue.Current!]);
        Assert.Equal("0 0 1", Coming(queue));
        queue.Next();
        Assert.Equal("0 1", Coming(queue));
    }

    [Fact]
    public void Songs_that_follow_can_be_moved_removed_and_skipped_to()
    {
        var queue = new PlayQueue();
        queue.Load(Songs(5));
        queue.Move(3, 0);
        Assert.Equal("4 1 2 3", Coming(queue));
        queue.Remove(1);
        Assert.Equal("4 2 3", Coming(queue));
        queue.SkipTo(1);
        Assert.Equal("Song 2", queue.Current!.Title);
        Assert.Equal("3", Coming(queue));
    }

    [Fact]
    public void Adding_to_an_empty_queue_starts_it()
    {
        var queue = new PlayQueue();
        queue.Append(Songs(2));
        Assert.Equal(2, queue.Tracks.Count);
    }

    [Fact]
    public void Between_the_groups_the_user_says_where_a_song_belongs()
    {
        var queue = new PlayQueue();
        queue.Load(Songs(4));
        queue.Append([Extra("x"), Extra("y")]);
        queue.Move(2, 2, asAdded: true); // stays in its place, but joins the added songs
        Assert.Equal(("x y 1 2 3", 3), (Coming(queue), queue.AddedCount));
        queue.Move(0, 2, asAdded: false);
        Assert.Equal(("y 1 x 2 3", 2), (Coming(queue), queue.AddedCount));
        queue.Move(4, 0, asAdded: false); // before an added song there is no choice
        Assert.Equal(("3 y 1 x 2", 3), (Coming(queue), queue.AddedCount));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Added_songs_can_be_cleared_and_brought_back(bool shuffle)
    {
        var queue = new PlayQueue(new Random(3)) { Shuffle = shuffle };
        queue.Load(Songs(4));
        string rest = Coming(queue);
        queue.Append([Extra("x"), Extra("y")]);
        var removed = queue.ClearAdded();
        Assert.Equal((rest, 5 - 1), (Coming(queue), queue.Tracks.Count));
        queue.Restore(removed, 0, wereAdded: true);
        Assert.Equal(($"x y {rest}", 2), (Coming(queue), queue.AddedCount));
        queue.Remove(3);
        queue.Restore([Extra("z")], 3, wereAdded: false);
        Assert.Equal((2, "z"), (queue.AddedCount, queue.Upcoming(4)[3].Title));
        Assert.Empty(new PlayQueue().ClearAdded());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_queue_survives_a_restart(bool shuffle)
    {
        var queue = new PlayQueue(new Random(3)) { Shuffle = shuffle, Repeat = RepeatMode.All };
        queue.Load(Songs(6), 2);
        queue.Append([Extra("x"), queue.Current!]); // the same song twice
        queue.Next();
        var saved = System.Text.Json.JsonSerializer.Deserialize<SavedQueue>(System.Text.Json.JsonSerializer.Serialize(queue.Save()))!;
        var library = queue.Tracks.DistinctBy(t => t.Path).ToDictionary(t => t.Path);

        var again = new PlayQueue();
        Assert.True(again.Load(saved, library.GetValueOrDefault));
        Assert.Equal((queue.Current, Coming(queue), 1, shuffle, RepeatMode.All), (again.Current, Coming(again), again.AddedCount, again.Shuffle, again.Repeat));

        string gone = queue.Upcoming(3)[2].Title;
        library.Remove(queue.Upcoming(3)[2].Path);
        Assert.True(again.Load(saved, library.GetValueOrDefault));
        Assert.Equal(string.Join(' ', Coming(queue).Split(' ').Where(s => s != gone.Replace("Song ", ""))), Coming(again));

        Assert.False(again.Load(saved, _ => null));
        Assert.False(again.Load(saved with { Order = [0, 0, 9] }, library.GetValueOrDefault)); // a damaged file
        Assert.Null(new PlayQueue().Save());
    }
}
