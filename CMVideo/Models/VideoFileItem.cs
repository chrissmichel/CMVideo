using System;
using System.IO;
using CMVideo.Common;
using Microsoft.UI.Xaml.Media;

namespace CMVideo.Models
{
    public enum MediaType
    {
        Video,
        Audio,
        Unknown
    }

    public class VideoFileItem : ObservableObject
    {
        public static readonly string[] VideoExtensions =
        {
            ".mp4", ".avi", ".mkv", ".mov", ".wmv", ".flv", ".webm",
            ".m4v", ".mpg", ".mpeg", ".3gp", ".ogv", ".ts", ".m2ts"
        };

        public static readonly string[] AudioExtensions =
        {
            ".mp3", ".wav", ".flac", ".m4a", ".aac", ".ogg", ".wma", ".opus"
        };

        private ImageSource? _thumbnail;
        private bool _isLoadingThumbnail;

        public string FilePath { get; }
        public string FileName { get; }
        public string FileSizeText { get; }
        public MediaType MediaType { get; }

        // Sort keys captured once at construction.
        public long FileSizeBytes { get; }
        public DateTime DateModified { get; }
        public string Extension { get; }

        // Audio metadata read from tags during the library scan; null/0 when absent.
        public string? Album { get; set; }
        public string? Artist { get; set; }
        public string? TagTitle { get; set; }
        public uint TrackNumber { get; set; }
        public uint Year { get; set; }
        public double DurationMs { get; set; }

        /// <summary>Tag title when present, otherwise the file name without extension.</summary>
        public string DisplayTitle => TagTitle ?? Path.GetFileNameWithoutExtension(FileName);

        public string DurationText
        {
            get
            {
                if (DurationMs <= 0)
                    return string.Empty;
                var time = TimeSpan.FromMilliseconds(DurationMs);
                return time.TotalHours >= 1 ? time.ToString(@"h\:mm\:ss") : time.ToString(@"m\:ss");
            }
        }

        /// <summary>Track number as shown in the album track list; empty when unknown.</summary>
        public string TrackNumberText => TrackNumber > 0 ? TrackNumber.ToString() : string.Empty;

        /// <summary>Extension without the dot, upper-cased, for the details view Type column.</summary>
        public string TypeText => Extension.TrimStart('.').ToUpperInvariant();

        public string DateModifiedText => DateModified == default ? "N/A" : DateModified.ToString("g");

        /// <summary>Artist shown in lists; empty when unknown.</summary>
        public string ArtistText => Artist ?? string.Empty;

        /// <summary>Segoe Fluent Icons glyph used as the placeholder behind the thumbnail.</summary>
        public string MediaGlyph => MediaType == MediaType.Audio ? "" : "";

        public ImageSource? Thumbnail
        {
            get => _thumbnail;
            set => SetProperty(ref _thumbnail, value);
        }

        public bool IsLoadingThumbnail
        {
            get => _isLoadingThumbnail;
            set => SetProperty(ref _isLoadingThumbnail, value);
        }

        public VideoFileItem(string filePath)
        {
            FilePath = filePath;
            FileName = Path.GetFileName(filePath);

            string extension = Path.GetExtension(filePath).ToLowerInvariant();
            Extension = extension;
            if (Array.IndexOf(VideoExtensions, extension) >= 0)
                MediaType = MediaType.Video;
            else if (Array.IndexOf(AudioExtensions, extension) >= 0)
                MediaType = MediaType.Audio;
            else
                MediaType = MediaType.Unknown;

            try
            {
                var fileInfo = new FileInfo(filePath);
                if (fileInfo.Exists)
                {
                    FileSizeBytes = fileInfo.Length;
                    DateModified = fileInfo.LastWriteTime;
                    FileSizeText = $"{fileInfo.Length / (1024.0 * 1024.0):F2} MB";
                }
                else
                {
                    FileSizeText = "N/A";
                }
            }
            catch
            {
                FileSizeText = "N/A";
            }
        }
    }
}
