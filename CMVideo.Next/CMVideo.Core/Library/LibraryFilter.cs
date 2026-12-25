namespace CMVideo.Core.Library;

/// <summary>
/// Decides what the library shows. It works on what was scanned and forgets nothing, so
/// everything it hides can come back at once.
/// </summary>
public static class LibraryFilter
{
    private static readonly TimeSpan ShortSound = TimeSpan.FromSeconds(30);
    private const long SmallFile = 1_000_000; // bytes

    /// <summary>A sample or a sound effect rather than music. Some files don't say how long they are: then size decides.</summary>
    public static bool IsShortSound(Track track) =>
        track.Duration > TimeSpan.Zero ? track.Duration < ShortSound : track.SizeBytes < SmallFile;

    /// <summary>What lies in one of the folders and in none of the hidden ones.</summary>
    public static IEnumerable<T> InFolders<T>(IEnumerable<T> files, Func<T, string> path, IEnumerable<string> folders, IEnumerable<string> hidden)
    {
        List<string> shown = [.. folders.Select(Prefix)], left = [.. hidden.Select(Prefix)];
        return files.Where(f => IsUnderAny(path(f), shown) && !IsUnderAny(path(f), left));
    }

    public static bool IsUnder(string path, string folder) => path.StartsWith(Prefix(folder), StringComparison.OrdinalIgnoreCase);

    /// <summary>The innermost folder that holds all of these files.</summary>
    public static string? CommonFolder(IReadOnlyList<Track> tracks)
    {
        string? folder = Path.GetDirectoryName(tracks[0].Path);
        while (folder is not null && !tracks.All(t => IsUnder(t.Path, folder))) folder = Path.GetDirectoryName(folder);
        return folder;
    }

    private static bool IsUnderAny(string path, List<string> prefixes) => prefixes.Any(p => path.StartsWith(p, StringComparison.OrdinalIgnoreCase));

    /// <summary>With a separator at the end, so that "Music" doesn't also mean "Music videos".</summary>
    internal static string Prefix(string folder) => Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder)).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
}
