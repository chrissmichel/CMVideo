using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using CMVideo.App.Skinning;
using CMVideo.Core.Library;

namespace CMVideo.App.Services;

/// <summary>Finds the color of an album from its cover. Null when it has none.</summary>
public sealed class CoverColorService(CoverLoader covers)
{
    private const int Size = 160; // enough to judge colors by
    private readonly ConcurrentDictionary<string, AlbumColor> _found = new(StringComparer.OrdinalIgnoreCase);

    public async Task<AlbumColor?> GetAsync(Track track)
    {
        if (_found.TryGetValue(track.Path, out var known)) return known;
        using var cover = await covers.LoadThumbnailAsync(track);
        if (cover is null) return null; // not remembered: the file may only have been busy
        return _found[track.Path] = await Task.Run(() => CoverColor.Pick(Pixels(cover)));
    }

    private static byte[] Pixels(Bitmap cover)
    {
        using var small = cover.CreateScaledBitmap(new PixelSize(Size, Size), BitmapInterpolationMode.MediumQuality);
        var pixels = new byte[Size * Size * 4];
        var pinned = GCHandle.Alloc(pixels, GCHandleType.Pinned);
        try { small.CopyPixels(new PixelRect(0, 0, Size, Size), pinned.AddrOfPinnedObject(), pixels.Length, Size * 4); }
        finally { pinned.Free(); }

        if (small.Format == PixelFormats.Rgba8888) // the rule expects blue first
            for (int i = 0; i < pixels.Length; i += 4) (pixels[i], pixels[i + 2]) = (pixels[i + 2], pixels[i]);
        return pixels;
    }
}
