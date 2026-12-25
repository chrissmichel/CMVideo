namespace CMVideo.Core.Library;

/// <summary>
/// Brings the database in line with the folders on disk. Only new or changed files are opened,
/// so repeat scans are quick. Media files are read, never written.
/// </summary>
public sealed class LibraryScanner(AppDatabase database)
{
    private static readonly HashSet<string> AudioExtensions = new(StringComparer.OrdinalIgnoreCase)
        { ".mp3", ".flac", ".m4a", ".aac", ".wma", ".wav" };

    private static readonly HashSet<string> VideoExtensions = new(StringComparer.OrdinalIgnoreCase)
        { ".mp4", ".mkv", ".avi", ".mov", ".webm", ".wmv", ".m4v" };

    public static bool IsAudio(string path) => AudioExtensions.Contains(Path.GetExtension(path));
    public static bool IsVideo(string path) => VideoExtensions.Contains(Path.GetExtension(path));

    /// <summary>Returns true when anything changed.</summary>
    public bool Scan(IEnumerable<string> folders, CancellationToken cancel = default)
    {
        var known = database.LoadStamps();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var tracks = new List<(Track, long)>();
        var videos = new List<(VideoFile, long)>();
        var dates = new List<(string, DateTime)>();
        var options = new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true };
        var roots = folders.Select(LibraryFilter.Prefix).ToList();
        var scannedRoots = roots.Where(Directory.Exists).ToList();

        foreach (string folder in scannedRoots)
        {
            foreach (var file in new DirectoryInfo(folder).EnumerateFiles("*", options))
            {
                cancel.ThrowIfCancellationRequested();
                bool isAudio = AudioExtensions.Contains(file.Extension);
                if ((!isAudio && !VideoExtensions.Contains(file.Extension)) || !seen.Add(file.FullName))
                    continue;

                var stamp = new FileStamp(file.Length, file.LastWriteTimeUtc.Ticks);
                if (known.TryGetValue(file.FullName, out var old) && old.Stamp == stamp)
                {
                    if (!old.HasAdded) dates.Add((file.FullName, file.CreationTimeUtc));
                    continue;
                }

                if (isAudio)
                    tracks.Add((ReadTrack(file), stamp.ModifiedTicks));
                else
                    videos.Add((new VideoFile(file.FullName, Path.GetFileNameWithoutExtension(file.Name), file.Length), stamp.ModifiedTicks));
            }
        }

        // Forget files that are gone, and files in folders the user took out. A folder that is
        // still wanted but can't be read now, such as an unplugged drive, keeps its files.
        static bool IsUnder(string path, List<string> roots) => roots.Any(r => path.StartsWith(r, StringComparison.OrdinalIgnoreCase));
        var removed = known.Keys
            .Where(p => !seen.Contains(p) && (IsUnder(p, scannedRoots) || !IsUnder(p, roots)))
            .ToList();

        if (tracks.Count + videos.Count + removed.Count + dates.Count == 0)
            return false;

        database.ApplyScan(tracks, videos, removed, dates);
        return true;
    }

    /// <summary>Reads one song, which doesn't have to be in the library.</summary>
    public static Track ReadTrack(FileInfo file)
    {
        string fallbackTitle = Path.GetFileNameWithoutExtension(file.Name);
        string fallbackAlbum = file.Directory?.Name ?? "Unknown album";
        try
        {
            using var tagged = TagLib.File.Create(file.FullName);
            var tag = tagged.Tag;
            return new Track
            {
                Path = file.FullName,
                Title = Clean(tag.Title) ?? fallbackTitle,
                Artist = Clean(tag.FirstAlbumArtist) ?? Clean(tag.FirstPerformer) ?? Track.UnknownArtist,
                Album = Clean(tag.Album) ?? fallbackAlbum,
                Genre = Clean(tag.FirstGenre) ?? "",
                Year = (int)tag.Year,
                Disc = (int)tag.Disc,
                Number = (int)tag.Track,
                Duration = tagged.Properties?.Duration ?? TimeSpan.Zero,
                SizeBytes = file.Length,
                Added = file.CreationTimeUtc
            };
        }
        catch (Exception e) when (e is TagLib.CorruptFileException or TagLib.UnsupportedFormatException or IOException or UnauthorizedAccessException)
        {
            // Unreadable tags still leave a playable file, so list it under its file name.
            return new Track
            {
                Path = file.FullName, Title = fallbackTitle, Artist = Track.UnknownArtist, Album = fallbackAlbum,
                SizeBytes = file.Length, Added = file.CreationTimeUtc
            };
        }
    }

    private static string? Clean(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();
}
