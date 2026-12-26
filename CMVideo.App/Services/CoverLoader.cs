using System.Security.Cryptography;
using System.Text;
using Avalonia.Media.Imaging;
using CMVideo.Core.Library;

namespace CMVideo.App.Services;

/// <summary>Loads album covers in the background. Small copies are kept on disk so lists fill quickly.</summary>
public sealed class CoverLoader(string cacheFolder)
{
    private const int ThumbnailWidth = 480;
    private readonly SemaphoreSlim _slots = new(4, 4);

    public Task<Bitmap?> LoadThumbnailAsync(Track track) => Task.Run(async () =>
    {
        await _slots.WaitAsync();
        try
        {
            string key = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"{track.Path}|{track.SizeBytes}|{ThumbnailWidth}")))[..32];
            string cached = Path.Combine(cacheFolder, key + ".png");
            if (File.Exists(cached))
                return new Bitmap(cached);

            var bitmap = Decode(track, ThumbnailWidth);
            if (bitmap is not null)
            {
                Save(bitmap, cached);
            }
            return bitmap;
        }
        catch (Exception e)
        {
            // A damaged picture should cost one cover, not the whole list.
            System.Diagnostics.Debug.WriteLine($"No cover for {track.Path}: {e.Message}");
            return null;
        }
        finally
        {
            _slots.Release();
        }
    });

    /// <summary>The same cover may be wanted twice at once, so the file only gets its name when it is complete.</summary>
    private static void Save(Bitmap bitmap, string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        string unfinished = $"{path}.{Guid.NewGuid():N}";
        try
        {
            bitmap.Save(unfinished, PngBitmapEncoderOptions.Default);
            File.Move(unfinished, path, overwrite: true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            File.Delete(unfinished); // someone else is reading the finished one: nothing is lost
        }
    }

    public Task<Bitmap?> LoadLargeAsync(Track track) => Task.Run(() =>
    {
        try { return Decode(track, 1200); }
        catch (Exception e)
        {
            System.Diagnostics.Debug.WriteLine($"No cover for {track.Path}: {e.Message}");
            return null;
        }
    });

    private static Bitmap? Decode(Track track, int width)
    {
        byte[]? data = AlbumArt.Find(track);
        return data is null ? null : Bitmap.DecodeToWidth(new MemoryStream(data), width);
    }
}
