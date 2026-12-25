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
    public enum LibrarySection
    {
        All,
        Videos,
        Music,
        Recent
    }

    /// <summary>
    /// Drives the file-based library sections (All media / Videos / Recent): filtering the
    /// shared MediaLibraryStore by section, search, sort, view options, pagination and
    /// throttled thumbnail loading. All public members must be used from the UI thread.
    /// </summary>
    public class LibraryViewModel : ObservableObject
    {
        private readonly ThumbnailService _thumbnailService = new();
        private readonly SemaphoreSlim _thumbnailSemaphore = new(3, 3);
        private readonly AppSettings _settings = SettingsService.Current;
        private CancellationTokenSource? _thumbnailCts;
        private MediaLibraryStore? _store;

        private List<VideoFileItem> _sectionItems = new();
        private List<VideoFileItem> _filteredItems = new();
        private LibrarySection _section = LibrarySection.All;

        private string _searchText = string.Empty;
        private int _currentPage = 1;
        private int _pageSize = 50;
        private int _totalPages = 1;

        private string _pageInfoText = "Page 1 of 1";
        private string _totalItemsText = "0 items";
        private string _statusText = string.Empty;
        private bool _hasItems;
        private bool _isLoading;

        public ObservableCollection<VideoFileItem> PageItems { get; } = new();

        #region Bindable properties

        public string PageInfoText
        {
            get => _pageInfoText;
            private set => SetProperty(ref _pageInfoText, value);
        }

        public string TotalItemsText
        {
            get => _totalItemsText;
            private set => SetProperty(ref _totalItemsText, value);
        }

        /// <summary>Message shown in the center of the library when there is nothing to display.</summary>
        public string StatusText
        {
            get => _statusText;
            private set => SetProperty(ref _statusText, value);
        }

        public bool HasItems
        {
            get => _hasItems;
            private set => SetProperty(ref _hasItems, value);
        }

        private bool _statusVisible = true;
        public bool StatusVisible
        {
            get => _statusVisible;
            private set => SetProperty(ref _statusVisible, value);
        }

        public bool IsLoading
        {
            get => _isLoading;
            private set => SetProperty(ref _isLoading, value);
        }

        private bool _canGoPrevious;
        public bool CanGoPrevious
        {
            get => _canGoPrevious;
            private set => SetProperty(ref _canGoPrevious, value);
        }

        private bool _canGoNext;
        public bool CanGoNext
        {
            get => _canGoNext;
            private set => SetProperty(ref _canGoNext, value);
        }

        #endregion

        public LibraryViewModel()
        {
            UpdateStatusText();
        }

        /// <summary>Attaches the shared library store. Called once by the host window.</summary>
        public void SetStore(MediaLibraryStore store)
        {
            _store = store;
            store.LoadStarted += (_, _) => IsLoading = true;
            store.Changed += (_, _) =>
            {
                IsLoading = false;
                ReloadSection();
            };
        }

        /// <summary>Which slice of the library this view currently shows.</summary>
        public LibrarySection Section
        {
            get => _section;
            set
            {
                if (SetProperty(ref _section, value))
                {
                    OnPropertyChanged(nameof(SectionTitle));
                    ReloadSection();
                }
            }
        }

        public string SectionTitle => _section switch
        {
            LibrarySection.Videos => "Videos",
            LibrarySection.Music => "Music",
            LibrarySection.Recent => "Recent",
            _ => "All media",
        };

        /// <summary>Re-reads the current section from the store/settings (e.g. after playback updates Recent).</summary>
        public void ReloadSection()
        {
            _sectionItems = _section switch
            {
                LibrarySection.Recent => _settings.RecentFiles
                    .Where(entry => File.Exists(entry.Path))
                    .Select(entry => new VideoFileItem(entry.Path))
                    .ToList(),
                LibrarySection.Videos => (_store?.Items ?? Enumerable.Empty<VideoFileItem>())
                    .Where(i => i.MediaType == MediaType.Video).ToList(),
                LibrarySection.Music => (_store?.Items ?? Enumerable.Empty<VideoFileItem>())
                    .Where(i => i.MediaType == MediaType.Audio).ToList(),
                _ => _store?.Items.ToList() ?? new List<VideoFileItem>(),
            };

            if (_searchText.Length > 0)
            {
                _searchText = string.Empty;
                OnPropertyChanged(nameof(SearchText));
            }

            ApplyFilter();
        }

        public string SearchText
        {
            get => _searchText;
            set
            {
                if (!SetProperty(ref _searchText, value))
                    return;
                ApplyFilter();
            }
        }

        public int PageSize
        {
            get => _pageSize;
            set
            {
                if (value <= 0 || !SetProperty(ref _pageSize, value))
                    return;
                if (_filteredItems.Count > 0)
                {
                    _currentPage = 1;
                    RefreshPage();
                }
            }
        }

        private void ApplyFilter()
        {
            IEnumerable<VideoFileItem> matches = string.IsNullOrWhiteSpace(_searchText)
                ? _sectionItems
                : _sectionItems.Where(v => v.FileName.Contains(_searchText, StringComparison.CurrentCultureIgnoreCase));

            // Recent keeps its own newest-first order; other sections follow the sort flyout.
            _filteredItems = _section == LibrarySection.Recent ? matches.ToList() : Sorted(matches);

            _currentPage = 1;
            RefreshPage();
            UpdateStatusText();
        }

        private void UpdateStatusText()
        {
            if (HasItems)
                return;

            if (_filteredItems.Count == 0 && _sectionItems.Count > 0)
                StatusText = "No results match your search.";
            else if (_section == LibrarySection.Recent)
                StatusText = "Nothing has been played yet.";
            else if (_store?.LastError is string error)
                StatusText = $"Could not read folder: {error}";
            else if (_store is not null && _store.Items.Count > 0)
                StatusText = "No media of this type in the library.";
            else
                StatusText = "Open a folder to browse your videos and music.";
        }

        #region Sorting

        public SortMode SortBy
        {
            get => _settings.SortBy;
            set
            {
                if (_settings.SortBy == value)
                    return;
                _settings.SortBy = value;
                OnPropertyChanged();
                SettingsService.Save(_settings);
                ApplyFilter();
            }
        }

        public bool SortDescending
        {
            get => _settings.SortDescending;
            set
            {
                if (_settings.SortDescending == value)
                    return;
                _settings.SortDescending = value;
                OnPropertyChanged();
                SettingsService.Save(_settings);
                ApplyFilter();
            }
        }

        private List<VideoFileItem> Sorted(IEnumerable<VideoFileItem> items)
        {
            IOrderedEnumerable<VideoFileItem> ordered = _settings.SortBy switch
            {
                SortMode.Size => Order(items, i => i.FileSizeBytes),
                SortMode.Date => Order(items, i => i.DateModified),
                SortMode.Type => Order(items, i => i.Extension, StringComparer.OrdinalIgnoreCase),
                _ => Order(items, i => i.FileName, StringComparer.CurrentCultureIgnoreCase),
            };

            // Name as tie-breaker so equal keys keep a stable, predictable order.
            if (_settings.SortBy != SortMode.Name)
                ordered = ordered.ThenBy(i => i.FileName, StringComparer.CurrentCultureIgnoreCase);

            return ordered.ToList();
        }

        private IOrderedEnumerable<VideoFileItem> Order<TKey>(
            IEnumerable<VideoFileItem> items, Func<VideoFileItem, TKey> key, IComparer<TKey>? comparer = null)
        {
            return _settings.SortDescending
                ? items.OrderByDescending(key, comparer)
                : items.OrderBy(key, comparer);
        }

        #endregion

        #region View options

        public ViewMode ViewMode
        {
            get => _settings.ViewMode;
            set
            {
                if (_settings.ViewMode == value)
                    return;
                _settings.ViewMode = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(IsGridVisible));
                OnPropertyChanged(nameof(IsDetailsVisible));
                SettingsService.Save(_settings);
            }
        }

        public ThumbnailSize ThumbnailSize
        {
            get => _settings.ThumbnailSize;
            set
            {
                if (_settings.ThumbnailSize == value)
                    return;
                _settings.ThumbnailSize = value;
                OnPropertyChanged();
                SettingsService.Save(_settings);
            }
        }

        public bool IsGridVisible => _settings.ViewMode == ViewMode.Grid && HasItems;
        public bool IsDetailsVisible => _settings.ViewMode == ViewMode.Details && HasItems;

        #endregion

        #region Pagination

        public void GoToFirstPage() => GoToPage(1);
        public void GoToPreviousPage() => GoToPage(_currentPage - 1);
        public void GoToNextPage() => GoToPage(_currentPage + 1);
        public void GoToLastPage() => GoToPage(_totalPages);

        private void GoToPage(int page)
        {
            int clamped = Math.Clamp(page, 1, _totalPages);
            if (clamped == _currentPage)
                return;

            _currentPage = clamped;
            RefreshPage();
        }

        private void RefreshPage()
        {
            // Cancel thumbnail work for the page we are leaving and release its bitmaps.
            _thumbnailCts?.Cancel();
            _thumbnailCts = new CancellationTokenSource();

            foreach (var item in PageItems)
            {
                item.Thumbnail = null;
                item.IsLoadingThumbnail = false;
            }

            _totalPages = Math.Max(1, (int)Math.Ceiling((double)_filteredItems.Count / _pageSize));
            _currentPage = Math.Clamp(_currentPage, 1, _totalPages);

            PageItems.Clear();
            foreach (var item in _filteredItems.Skip((_currentPage - 1) * _pageSize).Take(_pageSize))
                PageItems.Add(item);

            HasItems = PageItems.Count > 0;
            StatusVisible = !HasItems;
            OnPropertyChanged(nameof(IsGridVisible));
            OnPropertyChanged(nameof(IsDetailsVisible));
            PageInfoText = $"Page {_currentPage} of {_totalPages}";
            TotalItemsText = _filteredItems.Count == 1 ? "1 item" : $"{_filteredItems.Count} items";
            CanGoPrevious = _currentPage > 1;
            CanGoNext = _currentPage < _totalPages;

            _ = LoadThumbnailsForPageAsync(_thumbnailCts.Token);
        }

        #endregion

        #region Thumbnails

        private async Task LoadThumbnailsForPageAsync(CancellationToken cancellationToken)
        {
            var items = PageItems.ToList();
            var tasks = items.Select(item => LoadThumbnailAsync(item, cancellationToken));
            try
            {
                await Task.WhenAll(tasks);
            }
            catch (OperationCanceledException)
            {
                // Expected when the page changes mid-load.
            }
        }

        private async Task LoadThumbnailAsync(VideoFileItem item, CancellationToken cancellationToken)
        {
            await _thumbnailSemaphore.WaitAsync(cancellationToken);
            try
            {
                if (cancellationToken.IsCancellationRequested)
                    return;

                item.IsLoadingThumbnail = true;
                string? path = await Task.Run(
                    () => _thumbnailService.GetOrCreateThumbnailAsync(item.FilePath, item.MediaType, cancellationToken, item.Album),
                    cancellationToken);

                // We are back on the UI thread here, so creating the BitmapImage is safe.
                if (!cancellationToken.IsCancellationRequested && path != null)
                    item.Thumbnail = new BitmapImage(new Uri(path)) { DecodePixelWidth = 320 };
            }
            catch (OperationCanceledException)
            {
                // Expected when the page changes mid-load.
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Thumbnail load failed for {item.FileName}: {ex.Message}");
            }
            finally
            {
                item.IsLoadingThumbnail = false;
                _thumbnailSemaphore.Release();
            }
        }

        #endregion
    }
}
