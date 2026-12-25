namespace CMVideo.Core.Library;

/// <summary>One song in the library. Immutable: a rescan produces a new instance.</summary>
public sealed record Track
{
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

public static class AlbumGrouping
{
    public static IReadOnlyList<Album> Group(IEnumerable<Track> tracks) => tracks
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
        })
        .OrderBy(a => a.Artist, StringComparer.CurrentCultureIgnoreCase)
        .ThenBy(a => a.Year)
        .ThenBy(a => a.Title, StringComparer.CurrentCultureIgnoreCase)
        .ToList();
}
