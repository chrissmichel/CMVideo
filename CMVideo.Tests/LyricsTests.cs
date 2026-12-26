using Avalonia.Controls;
using Avalonia.VisualTree;
using CMVideo.App.Controls;
using CMVideo.App.ViewModels;
using CMVideo.App.Views;
using CMVideo.Core.Library;
using CMVideo.Core.Lyrics;
using Microsoft.Data.Sqlite;
using Xunit;
using Page = CMVideo.App.ViewModels.Page;

namespace CMVideo.Tests;

public sealed class LyricsTests : IDisposable
{
    private const string Timed = "[00:01.00]line one\n[00:02.00]line two\n[00:02.50]";
    private readonly string _root = Directory.CreateTempSubdirectory("cmvideo-lyrics-").FullName;
    private readonly List<string> _asked = [];
    private readonly FakeWebHandler _web = new();
    private readonly LyricsService _service;
    private readonly Track _song;

    public LyricsTests()
    {
        _service = new LyricsService(new HttpClient(_web), new AppDatabase(Path.Combine(_root, "library.db")), TimeSpan.Zero);
        string path = Path.Combine(_root, "song.wav");
        TestAudio.WriteWav(path, 3);
        _song = new Track { Path = path, Title = "A & B", Artist = "Test Band", Album = "First", Duration = TimeSpan.FromSeconds(3), SizeBytes = 1 };
    }

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        Directory.Delete(_root, recursive: true);
    }

    private void Answer(Func<string, string?> reply) => _web.Reply = url => { _asked.Add(url); return reply(url); };
    private Task<LyricsAnswer> Find(bool online = true) => _service.FindAsync(_song, online, TestContext.Current.CancellationToken);

    [Fact]
    public void Reads_the_usual_ways_of_writing_times()
    {
        var lyrics = SongLyrics.Parse("[ar:Someone]\n[offset:+500]\n[00:10.50][01:00]chorus\n[00:20.5]<00:20.5>two <00:21.0>words\r\n[00:30.00]\n", "test")!;
        Assert.True(lyrics.IsTimed);
        Assert.Equal([(10.0, "chorus"), (20.0, "two words"), (29.5, ""), (59.5, "chorus")], lyrics.Lines.Select(l => (l.Time!.Value.TotalSeconds, l.Text)));
        Assert.Equal([-1, 0, 1, 1, 3], new[] { 5, 12, 25, 40, 70 }.Select(s => lyrics.LineAt(TimeSpan.FromSeconds(s)))); // a pause keeps the line before it
    }

    [Fact]
    public void Plain_text_stays_plain_and_nothing_is_nothing()
    {
        var lyrics = SongLyrics.Parse("\n[ti:Title]\nfirst\n\n[Chorus]\nsecond\n\n", "test")!;
        Assert.False(lyrics.IsTimed);
        Assert.Equal(["first", "", "[Chorus]", "second"], lyrics.Lines.Select(l => l.Text));
        Assert.Null(SongLyrics.Parse("  \n ", "test"));
        Assert.Null(SongLyrics.Parse("[00:01.00]\n[00:02.00]", "test"));
    }

    [Fact]
    public async Task Files_come_first_and_ask_nobody()
    {
        Answer(_ => null);
        using (var tagged = TagLib.File.Create(_song.Path))
        {
            tagged.GetTag(TagLib.TagTypes.Id3v2, true);
            tagged.Tag.Lyrics = "words in the tags";
            tagged.Save();
        }
        Assert.Equal("words in the tags", (await Find()).Lyrics!.Lines[0].Text);
        File.WriteAllText(Path.ChangeExtension(_song.Path, ".lrc"), Timed);
        var beside = (await Find()).Lyrics!;
        Assert.Equal(("song.lrc", true), (beside.Source, beside.IsTimed));
        Assert.Empty(_asked);
    }

    [Fact]
    public async Task Another_recording_must_have_the_same_length()
    {
        Answer(url => url.Contains("/api/search") ? """
            [{"duration":200,"syncedLyrics":"[00:01.00]wrong recording"},{"duration":4,"plainLyrics":"plain"},{"duration":3.4,"syncedLyrics":"[00:01.00]right"}]
            """ : null);
        var lyrics = (await Find()).Lyrics!;
        Assert.Equal(("right", "LRCLIB"), (lyrics.Lines[0].Text, lyrics.Source));
        Assert.Contains(_asked, u => u.Contains("track_name=A%20%26%20B&artist_name=Test%20Band"));
        int before = _asked.Count;
        Assert.Equal("right", (await Find()).Lyrics!.Lines[0].Text);
        Assert.Equal(before, _asked.Count); // remembered
    }

    [Fact]
    public async Task Falls_back_to_the_audio_db_and_remembers_when_there_are_none()
    {
        Answer(url => url.Contains("theaudiodb") ? """{"track":[{"strTrackLyrics":"from there"}]}""" : null);
        Assert.Equal("TheAudioDB", (await Find()).Lyrics!.Source);

        var other = _song with { Path = _song.Path + "2" };
        Answer(_ => null);
        Assert.Equal(new LyricsAnswer(null), await _service.FindAsync(other, true, TestContext.Current.CancellationToken));
        _asked.Clear();
        await _service.FindAsync(other, true, TestContext.Current.CancellationToken);
        Assert.Empty(_asked);
    }

    [Fact]
    public async Task Being_offline_is_not_remembered_as_having_no_lyrics()
    {
        _web.Reply = _ => throw new HttpRequestException("offline");
        Assert.True((await Find()).WasUnreachable);
        Answer(url => url.Contains("lrclib") ? """{"syncedLyrics":"[00:01.00]back"}""" : null);
        Assert.Equal("back", (await Find()).Lyrics!.Lines[0].Text);
    }

    [Fact]
    public async Task Turned_off_means_nothing_is_sent()
    {
        Answer(_ => null);
        Assert.Null((await Find(online: false)).Lyrics);
        Assert.Empty(_asked);
    }
}
