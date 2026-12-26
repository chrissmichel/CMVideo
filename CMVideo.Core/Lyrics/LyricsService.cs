using System.Globalization;
using System.Text.Json;
using CMVideo.Core.Artists;
using CMVideo.Core.Library;
using CMVideo.Core.Web;

namespace CMVideo.Core.Lyrics;

/// <summary>What a search ended with. No lyrics may mean "there are none" or "the services can't be reached now".</summary>
public sealed record LyricsAnswer(SongLyrics? Lyrics, bool WasUnreachable = false);

/// <summary>
/// Finds the words of a song: an .lrc file beside it, then the file's own tags, then LRCLIB, which
/// often knows when each line is sung, then TheAudioDB. Online answers are remembered.
/// </summary>
public sealed class LyricsService(HttpClient http, AppDatabase database, TimeSpan? retryDelay = null)
{
    private static readonly TimeSpan NotFoundLifetime = TimeSpan.FromDays(7);
    private const double SameLength = 3; // seconds; another recording has its lines at other times

    private readonly TimeSpan _retryDelay = retryDelay ?? TimeSpan.FromSeconds(2);

    public async Task<LyricsAnswer> FindAsync(Track track, bool online, CancellationToken cancel)
    {
        if (FindInFiles(track) is { } own) return new LyricsAnswer(own);

        if (database.LoadLyrics(track) is { } saved && (saved.Text is not null || DateTimeOffset.UtcNow - saved.Fetched < NotFoundLifetime))
            return new LyricsAnswer(SongLyrics.Parse(saved.Text, saved.SourceName ?? ""));
        if (!online || track.Artist == "Unknown artist") return new LyricsAnswer(null);

        try
        {
            var (text, source) = await AskLrcLibAsync(track, cancel) is { } found ? (found, "LRCLIB")
                : await AskAudioDbAsync(track, cancel) is { } other ? (other, "TheAudioDB")
                : ((string?)null, (string?)null);
            database.SaveLyrics(track, text, source, DateTimeOffset.UtcNow);
            return new LyricsAnswer(SongLyrics.Parse(text, source ?? ""));
        }
        catch (Exception e) when (WebJson.IsUnreachable(e, cancel))
        {
            return new LyricsAnswer(null, WasUnreachable: true); // not saved, so it is tried again next time
        }
    }

    private static SongLyrics? FindInFiles(Track track)
    {
        try
        {
            string beside = Path.ChangeExtension(track.Path, ".lrc");
            if (File.Exists(beside) && SongLyrics.Parse(File.ReadAllText(beside), Path.GetFileName(beside)) is { } file) return file;
            using var tagged = TagLib.File.Create(track.Path);
            return SongLyrics.Parse(tagged.Tag.Lyrics, "the song's own file");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or TagLib.CorruptFileException or TagLib.UnsupportedFormatException)
        {
            return null;
        }
    }

    private async Task<string?> AskLrcLibAsync(Track track, CancellationToken cancel)
    {
        string song = $"track_name={Uri.EscapeDataString(track.Title)}&artist_name={Uri.EscapeDataString(track.Artist)}";
        string length = Math.Round(track.Duration.TotalSeconds).ToString(CultureInfo.InvariantCulture);
        using (var exact = await GetAsync($"https://lrclib.net/api/get?{song}&album_name={Uri.EscapeDataString(track.Album)}&duration={length}", cancel))
            if (exact is not null && Words(exact.RootElement) is { } words) return words;

        // The album is often written differently, so look at every recording of about the same length.
        using var search = await GetAsync($"https://lrclib.net/api/search?{song}", cancel);
        if (search is null || search.RootElement.ValueKind != JsonValueKind.Array) return null;
        return search.RootElement.EnumerateArray()
            .Where(r => r.TryGetProperty("duration", out var d) && d.ValueKind == JsonValueKind.Number && Math.Abs(d.GetDouble() - track.Duration.TotalSeconds) <= SameLength)
            .OrderBy(r => WebJson.Text(r, "syncedLyrics") is null)
            .Select(Words).FirstOrDefault(w => w is not null);
    }

    private static string? Words(JsonElement record) => WebJson.Text(record, "syncedLyrics") ?? WebJson.Text(record, "plainLyrics");

    private async Task<string?> AskAudioDbAsync(Track track, CancellationToken cancel)
    {
        using var answer = await GetAsync($"https://www.theaudiodb.com/api/v1/json/{ArtistInfoService.AudioDbKey}/searchtrack.php?s={Uri.EscapeDataString(track.Artist)}&t={Uri.EscapeDataString(track.Title)}", cancel);
        return answer is not null && answer.RootElement.ValueKind == JsonValueKind.Object && answer.RootElement.TryGetProperty("track", out var found)
               && found.ValueKind == JsonValueKind.Array && found.GetArrayLength() > 0
            ? WebJson.Text(found[0], "strTrackLyrics")
            : null;
    }

    private Task<JsonDocument?> GetAsync(string url, CancellationToken cancel) => WebJson.GetAsync(http, url, _retryDelay, cancel);
}
