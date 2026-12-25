namespace CMVideo.Core.Library;

/// <summary>Finds the original picture for a track: a cover file beside it first, then art inside the file.</summary>
public static class AlbumArt
{
    private static readonly string[] CoverNames = ["cover", "folder", "front", "albumart", "album"];
    private static readonly string[] ImageExtensions = [".jpg", ".jpeg", ".png"];

    public static byte[]? Find(Track track)
    {
        try
        {
            string folder = Path.GetDirectoryName(track.Path)!;
            foreach (string name in CoverNames.Prepend(track.Album))
            {
                if (name.AsSpan().IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
                    continue;
                foreach (string ext in ImageExtensions)
                {
                    string candidate = Path.Combine(folder, name + ext);
                    if (File.Exists(candidate))
                        return File.ReadAllBytes(candidate);
                }
            }

            using var tagged = TagLib.File.Create(track.Path);
            return tagged.Tag.Pictures.FirstOrDefault()?.Data.Data;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or TagLib.CorruptFileException or TagLib.UnsupportedFormatException)
        {
            return null;
        }
    }
}
