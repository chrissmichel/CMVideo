using System.Collections.Generic;
using CMVideo.Common;
using Microsoft.UI.Xaml.Media;

namespace CMVideo.Models
{
    /// <summary>
    /// A group of audio tracks sharing an album (from tags, or the parent folder as fallback).
    /// </summary>
    public class AlbumItem : ObservableObject
    {
        private ImageSource? _thumbnail;
        private bool _isLoadingThumbnail;

        public string AlbumName { get; }
        public string Artist { get; }
        public uint Year { get; }

        /// <summary>Tracks sorted by track number, then file name.</summary>
        public List<VideoFileItem> Tracks { get; }

        /// <summary>Folder of the first track; used for Folder.jpg/{AlbumName}.jpg art lookup.</summary>
        public string FolderPath { get; }

        public string DetailText => Year > 0 ? $"{Artist} · {Year}" : Artist;
        public string TrackCountText => Tracks.Count == 1 ? "1 track" : $"{Tracks.Count} tracks";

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

        public AlbumItem(string albumName, string artist, uint year, List<VideoFileItem> tracks, string folderPath)
        {
            AlbumName = albumName;
            Artist = artist;
            Year = year;
            Tracks = tracks;
            FolderPath = folderPath;
        }
    }
}
