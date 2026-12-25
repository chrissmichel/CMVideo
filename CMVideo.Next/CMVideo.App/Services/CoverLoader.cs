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
                Directory.CreateDirectory(cacheFolder);
                bitmap.Save(cached, PngBitmapEncoderOptions.Default);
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
