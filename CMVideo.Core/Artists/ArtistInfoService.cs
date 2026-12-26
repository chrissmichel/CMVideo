using System.Text.Json;
using CMVideo.Core.Library;
using CMVideo.Core.Web;
using static CMVideo.Core.Web.WebJson;

namespace CMVideo.Core.Artists;

/// <summary>An artist's page. SourceName and SourceUrl must be shown with it: both sources require credit.</summary>
public sealed record ArtistPage(string Name, string? Biography, string? ImageUrl, string? SourceName, string? SourceUrl);

/// <summary>
/// Looks artists up online and remembers the answer.
/// MusicBrainz says who the artist is, TheAudioDB has the biography and photo, and Wikipedia
/// fills in when TheAudioDB has no biography.
/// </summary>
public sealed class ArtistInfoService(HttpClient http, AppDatabase database, TimeSpan? retryDelay = null)
{
    internal const string AudioDbKey = "123"; // TheAudioDB's published free key
    private static readonly TimeSpan FoundLifetime = TimeSpan.FromDays(90);
    private static readonly TimeSpan NotFoundLifetime = TimeSpan.FromDays(7);

    private readonly TimeSpan _retryDelay = retryDelay ?? TimeSpan.FromSeconds(2);
    private readonly SemaphoreSlim _oneAtATime = new(1, 1); // stay polite to free services

    public ArtistPage? GetSaved(string artist) => database.LoadArtist(artist)?.Page;

    /// <summary>
    /// Returns the artist's page, or null when the services could not be reached.
    /// A failed lookup is not saved, so it is tried again next time.
    /// </summary>
    public async Task<ArtistPage?> GetAsync(string artist, string language, CancellationToken cancel)
    {
        var saved = database.LoadArtist(artist);
        if (saved is { } hit)
        {
            var lifetime = hit.Page.Biography is null ? NotFoundLifetime : FoundLifetime;
            if (DateTimeOffset.UtcNow - hit.Fetched < lifetime)
                return hit.Page;
        }

        await _oneAtATime.WaitAsync(cancel);
        try
        {
            var page = await LookUpAsync(artist, language, cancel);
            database.SaveArtist(page, DateTimeOffset.UtcNow);
            return page;
        }
        catch (Exception e) when (IsUnreachable(e, cancel))
        {
            return saved?.Page;
        }
        finally
        {
            _oneAtATime.Release();
        }
    }

    private async Task<ArtistPage> LookUpAsync(string artist, string language, CancellationToken cancel)
    {
        var notFound = new ArtistPage(artist, null, null, null, null);

        string query = Uri.EscapeDataString($"artist:\"{artist.Replace("\"", "")}\"");
        using var search = await GetJsonAsync($"https://musicbrainz.org/ws/2/artist?query={query}&fmt=json&limit=1", cancel);
        if (search is null || !search.RootElement.TryGetProperty("artists", out var matches) || matches.GetArrayLength() == 0)
            return notFound;

        // A weak match means a different artist. No biography is better than the wrong one.
        var match = matches[0];
        if (match.GetProperty("score").GetInt32() < 90)
            return notFound;
        string id = match.GetProperty("id").GetString()!;

        string? image = null;
        using (var audioDb = await GetJsonAsync($"https://www.theaudiodb.com/api/v1/json/{AudioDbKey}/artist-mb.php?i={id}", cancel))
        {
            if (audioDb is not null && audioDb.RootElement.TryGetProperty("artists", out var found) && found.ValueKind == JsonValueKind.Array && found.GetArrayLength() > 0)
            {
                var entry = found[0];
                image = Text(entry, "strArtistFanart") ?? Text(entry, "strArtistThumb");
                string? bio = Text(entry, "strBiography" + language.ToUpperInvariant())
                              ?? Text(entry, "strBiographyEN") ?? Text(entry, "strBiography");
                if (bio is not null)
                    return new ArtistPage(artist, bio, image, "TheAudioDB", $"https://www.theaudiodb.com/artist/{Text(entry, "idArtist")}");
            }
        }

        var wiki = await LookUpWikipediaAsync(id, language, cancel);
        return wiki is null
            ? notFound with { ImageUrl = image }
            : new ArtistPage(artist, wiki.Value.Text, image, "Wikipedia", wiki.Value.Url);
    }

    private async Task<(string Text, string Url)?> LookUpWikipediaAsync(string musicBrainzId, string language, CancellationToken cancel)
    {
        using var details = await GetJsonAsync($"https://musicbrainz.org/ws/2/artist/{musicBrainzId}?inc=url-rels&fmt=json", cancel);
        if (details is null || !details.RootElement.TryGetProperty("relations", out var relations))
            return null;

        string? wikidataId = relations.EnumerateArray()
            .Where(r => Text(r, "type") == "wikidata")
            .Select(r => r.GetProperty("url").GetProperty("resource").GetString()!.Split('/')[^1])
            .FirstOrDefault();
        if (wikidataId is null)
            return null;

        using var links = await GetJsonAsync($"https://www.wikidata.org/w/api.php?action=wbgetentities&ids={wikidataId}&props=sitelinks&format=json", cancel);
        if (links is null || !links.RootElement.GetProperty("entities").GetProperty(wikidataId).TryGetProperty("sitelinks", out var sites) || sites.ValueKind != JsonValueKind.Object)
            return null;

        foreach (string lang in new[] { language, "en" }.Distinct())
        {
            if (!sites.TryGetProperty(lang + "wiki", out var site))
                continue;
            string title = Uri.EscapeDataString(site.GetProperty("title").GetString()!);
            using var article = await GetJsonAsync($"https://{lang}.wikipedia.org/w/api.php?action=query&prop=extracts&explaintext=1&exsectionformat=plain&redirects=1&format=json&formatversion=2&titles={title}", cancel);
            string? text = article is null ? null : Text(article.RootElement.GetProperty("query").GetProperty("pages")[0], "extract");
            if (text is not null)
                return (text, $"https://{lang}.wikipedia.org/wiki/{title}");
        }
        return null;
    }

    private Task<JsonDocument?> GetJsonAsync(string url, CancellationToken cancel) => WebJson.GetAsync(http, url, _retryDelay, cancel);
}
