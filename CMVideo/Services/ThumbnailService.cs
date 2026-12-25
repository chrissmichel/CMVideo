using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using CMVideo.Models;

namespace CMVideo.Services
{
    /// <summary>
    /// Produces (and caches on disk) thumbnail images for media files.
    /// Pure file work — no UI types — so it is safe to call from any thread.
    /// </summary>
    public class ThumbnailService
    {
        private readonly string _thumbnailCacheFolder;
        private readonly string[] _commonAlbumArtNames =
        {
            "folder.jpg", "cover.jpg", "album.jpg", "albumart.jpg", "front.jpg", "artwork.jpg",
            "folder.png", "cover.png", "album.png", "albumart.png"
        };

        public ThumbnailService()
        {
            string appDataPath = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            _thumbnailCacheFolder = Path.Combine(appDataPath, "CMVideo", "Thumbnails");
            Directory.CreateDirectory(_thumbnailCacheFolder);
        }

        /// <summary>
        /// Returns the path to a cached thumbnail for the media file, generating it if needed.
        /// Returns null when no thumbnail could be produced.
        /// </summary>
        public async Task<string?> GetOrCreateThumbnailAsync(string filePath, MediaType mediaType, CancellationToken cancellationToken = default, string? albumName = null)
        {
            if (string.IsNullOrEmpty(filePath))
                return null;

            cancellationToken.ThrowIfCancellationRequested();

            string cachedThumbnail = GetCachedThumbnailPath(filePath);
            if (File.Exists(cachedThumbnail))
                return cachedThumbnail;

            cancellationToken.ThrowIfCancellationRequested();

            string? thumbnailPath = mediaType switch
            {
                MediaType.Video => await ExtractVideoThumbnailAsync(filePath, cachedThumbnail),
                MediaType.Audio => await ExtractAudioThumbnailAsync(filePath, cachedThumbnail, albumName),
                _ => null
            };

            cancellationToken.ThrowIfCancellationRequested();

            return !string.IsNullOrEmpty(thumbnailPath) && File.Exists(thumbnailPath) ? thumbnailPath : null;
        }

        private async Task<string?> ExtractVideoThumbnailAsync(string videoPath, string outputPath)
        {
            try
            {
                using var extractor = new LibVLCThumbnailExtractor();
                return await extractor.ExtractThumbnailAsync(videoPath, outputPath);
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"LibVLC thumbnail extraction error: {ex.Message}");
                return null;
            }
        }

        private async Task<string?> ExtractAudioThumbnailAsync(string audioPath, string outputPath, string? albumName = null)
        {
            return await Task.Run(() =>
            {
                try
                {
                    // First, try album art sitting next to the file
                    string? folderPath = Path.GetDirectoryName(audioPath);
                    if (folderPath != null)
                    {
                        string? folderAlbumArt = FindFolderAlbumArt(folderPath, albumName);
                        if (!string.IsNullOrEmpty(folderAlbumArt) && File.Exists(folderAlbumArt))
                        {
                            File.Copy(folderAlbumArt, outputPath, true);
                            return outputPath;
                        }
                    }

                    // Then embedded album art via TagLib
                    try
                    {
                        var file = TagLib.File.Create(audioPath);
                        if (file.Tag.Pictures.Length > 0)
                        {
                            File.WriteAllBytes(outputPath, file.Tag.Pictures[0].Data.Data);
                            return outputPath;
                        }
                    }
                    catch (Exception tagEx)
                    {
                        Debug.WriteLine($"TagLib extraction error: {tagEx.Message}");
                    }
                }
                catch (Exception ex)
                {
                    Debug.WriteLine($"Audio thumbnail extraction error: {ex.Message}");
                }

                return null;
            });
        }

        private string? FindFolderAlbumArt(string folderPath, string? albumName = null)
        {
            try
            {
                // "{AlbumName}.jpg/png" next to the tracks takes priority over generic names.
                if (!string.IsNullOrWhiteSpace(albumName) && albumName.IndexOfAny(Path.GetInvalidFileNameChars()) < 0)
                {
                    foreach (string ext in new[] { ".jpg", ".jpeg", ".png" })
                    {
                        string namedArt = Path.Combine(folderPath, albumName + ext);
                        if (File.Exists(namedArt))
                            return namedArt;
                    }
                }

                foreach (string albumArtName in _commonAlbumArtNames)
                {
                    string albumArtPath = Path.Combine(folderPath, albumArtName);
                    if (File.Exists(albumArtPath))
                        return albumArtPath;
                }

                return Directory.EnumerateFiles(folderPath, "*.jpg")
                    .Concat(Directory.EnumerateFiles(folderPath, "*.jpeg"))
                    .Concat(Directory.EnumerateFiles(folderPath, "*.png"))
                    .FirstOrDefault();
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"Error finding folder album art: {ex.Message}");
                return null;
            }
        }

        private string GetCachedThumbnailPath(string filePath)
        {
            byte[] hash = MD5.HashData(Encoding.UTF8.GetBytes(filePath));
            string fileHash = Convert.ToHexString(hash).ToLowerInvariant();
            return Path.Combine(_thumbnailCacheFolder, $"{fileHash}.jpg");
        }
    }
}
