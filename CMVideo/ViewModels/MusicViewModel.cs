using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using CMVideo.Common;
using CMVideo.Models;
using CMVideo.Services;
using Microsoft.UI.Xaml.Media.Imaging;

namespace CMVideo.ViewModels
{
    /// <summary>
    /// Drives the Music section: groups the store's audio files into albums
    /// (album tag, falling back to the parent folder name) and exposes the
    /// drill-in state for a selected album. UI-thread only.
    /// </summary>
    public class MusicViewModel : ObservableObject
    {
        private readonly ThumbnailService _thumbnailService = new();
        private readonly SemaphoreSlim _thumbnailSemaphore = new(3, 3);
        private CancellationTokenSource? _thumbnailCts;
        private MediaLibraryStore? _store;

        private List<AlbumItem> _allAlbums = new();
        private string _searchText = string.Empty;
        private AlbumItem? _selectedAlbum;
        private bool _isLoading;
        private string _statusText = "Open a folder to browse your music.";
        private bool _statusVisible = true;

        public ObservableCollection<AlbumItem> Albums { get; } = new();
        public ObservableCollection<VideoFileItem> Tracks { get; } = new();

        #region Bindable properties

        public bool IsLoading
        {
            get => _isLoading;
            private set => SetProperty(ref _isLoading, value);
        }

        public string StatusText
        {
            get => _statusText;
            private set => SetProperty(ref _statusText, value);
        }

        public bool StatusVisible
        {
            get => _statusVisible;
            private set => SetProperty(ref _statusVisible, value);
        }

        /// <summary>Non-null while the track list of one album is shown.</summary>
        public AlbumItem? SelectedAlbum
        {
            get => _selectedAlbum;
            set
            {
                if (!SetProperty(ref _selectedAlbum, value))
                    return;

                Tracks.Clear();
                if (value is not null)
                {
                    foreach (var track in value.Tracks)
                        Tracks.Add(track);
                }
                OnPropertyChanged(nameof(IsAlbumOpen));
                OnPropertyChanged(nameof(IsAlbumGridVisible));
                OnPropertyChanged(nameof(IsToolbarVisible));
            }
        }

        public bool IsAlbumOpen => _selectedAlbum is not null;
        public bool IsAlbumGridVisible => _selectedAlbum is null && !_statusVisible;
        public bool IsToolbarVisible => _selectedAlbum is null;

        #endregion

        /// <summary>Attaches the shared library store. Called once by the host window.</summary>
        public void SetStore(MediaLibraryStore store)
        {
            _store = store;
            store.LoadStarted += (_, _) => IsLoading = true;
            store.Changed += (_, _) =>
            {
                IsLoading = false;
                Rebuild();
            };
        }

        public string SearchText
        {
            get => _searchText;
            set
            {
                if (SetProperty(ref _searchText, value))
                    RefreshAlbums();
            }
        }

        private void Rebuild()
        {
            SelectedAlbum = null;
            if (_searchText.Length > 0)
            {
                _searchText = string.Empty;
                OnPropertyChanged(nameof(SearchText));
            }

            var audio = (_store?.Items ?? Enumerable.Empty<VideoFileItem>())
                .Where(i => i.MediaType == MediaType.Audio);

            _allAlbums = audio
                .GroupBy(GetAlbumKey, StringComparer.CurrentCultureIgnoreCase)
                .Select(group =>
                {
                    var tracks = group
                        .OrderBy(t => t.TrackNumber == 0 ? uint.MaxValue : t.TrackNumber)
                        .ThenBy(t => t.FileName, StringComparer.CurrentCultureIgnoreCase)
                        .ToList();

                    var artists = tracks.Select(t => t.Artist).OfType<string>().Distinct().ToList();
                    string artist = artists.Count switch
                    {
                        0 => "Unknown artist",
                        1 => artists[0],
                        _ => "Various artists"
                    };
                    uint year = tracks.Select(t => t.Year).FirstOrDefault(y => y > 0);
                    string folder = Path.GetDirectoryName(tracks[0].FilePath) ?? string.Empty;

                    return new AlbumItem(group.Key, artist, year, tracks, folder);
                })
                .OrderBy(a => a.AlbumName, StringComparer.CurrentCultureIgnoreCase)
                .ToList();

            RefreshAlbums();
        }

        private static string GetAlbumKey(VideoFileItem item)
        {
            if (item.Album is not null)
                return item.Album;

            string? folder = Path.GetFileName(Path.GetDirectoryName(item.FilePath));
            return string.IsNullOrWhiteSpace(folder) ? "Unknown album" : folder;
        }

        private void RefreshAlbums()
        {
            _thumbnailCts?.Cancel();
            _thumbnailCts = new CancellationTokenSource();

            foreach (var album in Albums)
            {
                album.Thumbnail = null;
                album.IsLoadingThumbnail = false;
            }

            var visible = string.IsNullOrWhiteSpace(_searchText)
                ? _allAlbums
                : _allAlbums.Where(a =>
                    a.AlbumName.Contains(_searchText, StringComparison.CurrentCultureIgnoreCase) ||
                    a.Artist.Contains(_searchText, StringComparison.CurrentCultureIgnoreCase)).ToList();

            Albums.Clear();
            foreach (var album in visible)
                Albums.Add(album);

            StatusVisible = Albums.Count == 0;
            StatusText = _allAlbums.Count == 0
                ? "Open a folder to browse your music."
                : "No albums match your search.";
            OnPropertyChanged(nameof(IsAlbumGridVisible));

            _ = LoadAlbumArtAsync(_thumbnailCts.Token);
        }

        #region Album art

        private async Task LoadAlbumArtAsync(CancellationToken cancellationToken)
        {
            var tasks = Albums.ToList().Select(album => LoadAlbumArtAsync(album, cancellationToken));
            try
            {
                await Task.WhenAll(tasks);
            }
            catch (OperationCanceledException)
            {
                // Expected when the album list changes mid-load.
            }
        }

        private async Task LoadAlbumArtAsync(AlbumItem album, CancellationToken cancellationToken)
        {
            await _thumbnailSemaphore.WaitAsync(cancellationToken);
            try
            {
                if (cancellationToken.IsCancellationRequested || album.Tracks.Count == 0)
                    return;

                album.IsLoadingThumbnail = true;
                var firstTrack = album.Tracks[0];
                string? path = await Task.Run(
                    () => _thumbnailService.GetOrCreateThumbnailAsync(
                        firstTrack.FilePath, MediaType.Audio, cancellationToken, album.AlbumName),
                    cancellationToken);

                if (!cancellationToken.IsCancellationRequested && path != null)
                    album.Thumbnail = new BitmapImage(new Uri(path)) { DecodePixelWidth = 320 };
            }
            catch (OperationCanceledException)
            {
                // Expected when the album list changes mid-load.
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Album art load failed for {album.AlbumName}: {ex.Message}");
            }
            finally
            {
                album.IsLoadingThumbnail = false;
                _thumbnailSemaphore.Release();
            }
        }

        #endregion
    }
}
