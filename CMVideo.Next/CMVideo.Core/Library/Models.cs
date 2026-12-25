namespace CMVideo.Core.Library;

/// <summary>One song in the library. Immutable: a rescan produces a new instance.</summary>
public sealed record Track
{
    public const string UnknownArtist = "Unknown artist";

    public required string Path { get; init; }
    public required string Title { get; init; }
    public required string Artist { get; init; }
    public required string Album { get; init; }
    public string Genre { get; init; } = "";
    public int Year { get; init; }
    public int Disc { get; init; }
    public int Number { get; init; }
    public TimeSpan Duration { get; init; }
    public long SizeBytes { get; init; }

    /// <summary>When the file arrived in its folder.</summary>
    public DateTime Added { get; init; }
}

/// <summary>Tracks that share an album name and artist, in playing order.</summary>
public sealed record Album(string Title, string Artist, string Genre, int Year, IReadOnlyList<Track> Tracks);

public sealed record VideoFile(string Path, string Title, long SizeBytes);

/// <summary>What the library looks like at one moment. Safe to hand between threads.</summary>
public sealed record LibrarySnapshot(IReadOnlyList<Track> Tracks, IReadOnlyList<VideoFile> Videos)
{
    public static readonly LibrarySnapshot Empty = new([], []);

    public IReadOnlyList<Album> GetAlbums() => AlbumGrouping.Group(Tracks);
}

public enum AlbumSort { Artist, Title, Year, Added }

public static class AlbumGrouping
{
    public static IReadOnlyList<Album> Group(IEnumerable<Track> tracks, AlbumSort sort = AlbumSort.Artist) => Sort(tracks
        .GroupBy(t => (t.Album, t.Artist))
        .Select(g =>
        {
            var ordered = g.OrderBy(t => t.Disc).ThenBy(t => t.Number)
                .ThenBy(t => t.Title, StringComparer.CurrentCultureIgnoreCase).ToList();
            return new Album(
                g.Key.Album,
                g.Key.Artist,
                ordered.Select(t => t.Genre).FirstOrDefault(x => x.Length > 0) ?? "",
                ordered.Select(t => t.Year).FirstOrDefault(y => y > 0),
                ordered);
        }), sort).ToList();

    private static IEnumerable<Album> Sort(IEnumerable<Album> albums, AlbumSort sort)
    {
        var names = StringComparer.CurrentCultureIgnoreCase;
        var byArtist = albums.OrderBy(a => a.Artist == Track.UnknownArtist).ThenBy(a => a.Artist, names).ThenBy(a => a.Year).ThenBy(a => a.Title, names);
        return sort switch
        {
            AlbumSort.Title => byArtist.OrderBy(a => a.Title, names),
            AlbumSort.Year => byArtist.OrderByDescending(a => a.Year), // newest first, unknown last
            AlbumSort.Added => byArtist.OrderByDescending(a => a.Tracks.Max(t => t.Added)),
            _ => byArtist
        };
    }
}
