using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using CMVideo.Models;

namespace CMVideo.Services
{
    /// <summary>
    /// Holds the scanned media library shared by all sections (files, music, recent).
    /// Scans a folder tree recursively on the thread pool and reads audio tags
    /// (album, artist, track number, duration) during the same pass.
    /// Public members must be used from the UI thread; Changed is raised there.
    /// </summary>
    public class MediaLibraryStore
    {
        private List<VideoFileItem> _items = new();

        public IReadOnlyList<VideoFileItem> Items => _items;
        public bool IsLoading { get; private set; }

        /// <summary>Raised on the UI thread when a scan begins.</summary>
        public event EventHandler? LoadStarted;

        /// <summary>Raised after a scan replaces the item list (also on failure, with an empty list).</summary>
        public event EventHandler? Changed;

        /// <summary>Error message from the last scan, or null when it succeeded.</summary>
        public string? LastError { get; private set; }

        public async Task LoadFolderAsync(string folderPath)
        {
            IsLoading = true;
            LastError = null;
            LoadStarted?.Invoke(this, EventArgs.Empty);
            try
            {
                _items = await Task.Run(() => ScanTree(folderPath));
            }
            catch (Exception ex)
            {
                _items = new List<VideoFileItem>();
                LastError = ex.Message;
            }
            finally
            {
                IsLoading = false;
                Changed?.Invoke(this, EventArgs.Empty);
            }
        }

        private static List<VideoFileItem> ScanTree(string rootPath)
        {
            var supported = VideoFileItem.VideoExtensions.Concat(VideoFileItem.AudioExtensions).ToHashSet();
            var items = new List<VideoFileItem>();

            // Manual walk so one unreadable directory doesn't abort the whole scan.
            var pending = new Stack<string>();
            pending.Push(rootPath);
            while (pending.Count > 0)
            {
                string dir = pending.Pop();
                try
                {
                    foreach (string sub in Directory.EnumerateDirectories(dir))
                        pending.Push(sub);

                    foreach (string file in Directory.EnumerateFiles(dir))
                    {
                        if (!supported.Contains(Path.GetExtension(file).ToLowerInvariant()))
                            continue;

                        var item = new VideoFileItem(file);
                        if (item.MediaType == MediaType.Audio)
                            ReadAudioTags(item);
                        items.Add(item);
                    }
                }
                catch (Exception ex)
                {
                    Debug.WriteLine($"Skipping unreadable directory {dir}: {ex.Message}");
                }
            }

            return items;
        }

        /// <summary>
        /// Builds a standalone item (with audio tags) for a path that may not be in the
        /// store, e.g. a Recent entry or a command-line file.
        /// </summary>
        public static VideoFileItem CreateItem(string path)
        {
            var item = new VideoFileItem(path);
            if (item.MediaType == MediaType.Audio)
                ReadAudioTags(item);
            return item;
        }

        private static void ReadAudioTags(VideoFileItem item)
        {
            try
            {
                using var file = TagLib.File.Create(item.FilePath);
                item.Album = NullIfEmpty(file.Tag.Album);
                item.Artist = NullIfEmpty(file.Tag.FirstPerformer) ?? NullIfEmpty(file.Tag.FirstAlbumArtist);
                item.TagTitle = NullIfEmpty(file.Tag.Title);
                item.TrackNumber = file.Tag.Track;
                item.Year = file.Tag.Year;
                item.DurationMs = file.Properties?.Duration.TotalMilliseconds ?? 0;
            }
            catch (Exception ex)
            {
                // Corrupt or unsupported tags are common; the item just falls back to file info.
                Debug.WriteLine($"Tag read failed for {item.FileName}: {ex.Message}");
            }
        }

        private static string? NullIfEmpty(string? value) =>
            string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    }
}
