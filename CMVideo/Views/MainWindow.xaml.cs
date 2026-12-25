using System;
using System.IO;
using System.Linq;
using CMVideo.Models;
using CMVideo.Services;
using CMVideo.ViewModels;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Windows.Storage.Pickers;
using Windows.System;

namespace CMVideo.Views
{
    public sealed partial class MainWindow : Window
    {
        private enum PlayerMode
        {
            None,       // library only
            Video,      // full-window video player
            MusicMini,  // library + docked mini player bar
            MusicFull   // full-window now-playing view
        }

        private readonly MediaLibraryStore _store = new();
        private PlayerMode _mode = PlayerMode.None;
        private string? _currentFilePath;
        private bool _isFullScreen;

        public MainWindow()
        {
            InitializeComponent();

            Title = "CMVideo";
            ExtendsContentIntoTitleBar = true;
            SetTitleBar(AppTitleBar);

            string iconPath = Path.Combine(AppContext.BaseDirectory, "bulbasaur_icon-icons.com_67580.ico");
            if (File.Exists(iconPath))
                AppWindow.SetIcon(iconPath);

            Library.ViewModel.SetStore(_store);
            Music.ViewModel.SetStore(_store);
            Library.MediaSelected += (_, filePath) => ShowPlayer(filePath);
            Music.MediaSelected += (_, filePath) => ShowPlayer(filePath);

            MiniBar.Attach(Player.ViewModel);
            MiniBar.ArtClicked += (_, _) => EnterMusicFull();
            MiniBar.StopRequested += (_, _) => ShowLibrary();

            Player.BackRequested += (_, _) => ShowLibrary();
            Player.PlaybackEnded += (_, _) => ShowLibrary();
            Player.MinimizeRequested += (_, _) => EnterMusicMini();
            Player.FullScreenToggleRequested += (_, _) => ToggleFullScreen();
            Player.ViewModel.ShuffleNextRequested += (_, _) => PlayRandomSibling();

            NavShell.SelectedItem = AllMediaNavItem;

            RootGrid.PreviewKeyDown += RootGrid_PreviewKeyDown;
            Closed += (_, _) => Player.Shutdown();
        }

        /// <summary>Plays a media file directly, e.g. when a path is passed on the command line.</summary>
        public void PlayFile(string filePath) => ShowPlayer(filePath);

        /// <summary>Loads a folder into the library, e.g. when a folder path is passed on the command line.</summary>
        public System.Threading.Tasks.Task OpenLibraryFolderAsync(string folderPath) =>
            _store.LoadFolderAsync(folderPath);

        #region Navigation

        private void NavShell_SelectionChanged(NavigationView sender, NavigationViewSelectionChangedEventArgs args)
        {
            if (args.SelectedItem is not NavigationViewItem item || item.Tag is not string tag)
                return;

            if (tag == "Music")
            {
                Music.CloseAlbum();
                Library.Visibility = Visibility.Collapsed;
                Music.Visibility = Visibility.Visible;
            }
            else if (Enum.TryParse(tag, out LibrarySection section))
            {
                Music.Visibility = Visibility.Collapsed;
                Library.Visibility = Visibility.Visible;
                Library.ViewModel.Section = section;
                if (section == LibrarySection.Recent)
                    Library.ViewModel.ReloadSection();
            }
        }

        private async void NavShell_ItemInvoked(NavigationView sender, NavigationViewItemInvokedEventArgs args)
        {
            if (args.InvokedItemContainer?.Tag as string != "OpenFolder")
                return;

            var picker = new FolderPicker { SuggestedStartLocation = PickerLocationId.VideosLibrary };
            picker.FileTypeFilter.Add("*");
            WinRT.Interop.InitializeWithWindow.Initialize(picker, WinRT.Interop.WindowNative.GetWindowHandle(this));

            var folder = await picker.PickSingleFolderAsync();
            if (folder is not null)
                await _store.LoadFolderAsync(folder.Path);
        }

        #endregion

        #region Recently played

        private void AddToRecent(string filePath)
        {
            var settings = SettingsService.Current;
            settings.RecentFiles.RemoveAll(r => string.Equals(r.Path, filePath, StringComparison.OrdinalIgnoreCase));
            settings.RecentFiles.Insert(0, new RecentEntry { Path = filePath, LastPlayed = DateTime.Now });
            if (settings.RecentFiles.Count > 50)
                settings.RecentFiles.RemoveRange(50, settings.RecentFiles.Count - 50);
            SettingsService.Save(settings);

            RefreshRecentSection();
        }

        private void RefreshRecentSection()
        {
            if (Library.Visibility == Visibility.Visible && Library.ViewModel.Section == LibrarySection.Recent)
                Library.ViewModel.ReloadSection();
        }

        #endregion

        #region Player modes

        private void ShowPlayer(string filePath)
        {
            var item = _store.Items.FirstOrDefault(i =>
                           string.Equals(i.FilePath, filePath, StringComparison.OrdinalIgnoreCase))
                       ?? MediaLibraryStore.CreateItem(filePath);

            _currentFilePath = filePath;
            AddToRecent(filePath);
            AppTitleText.Text = $"CMVideo - {(item.MediaType == MediaType.Audio ? item.DisplayTitle : item.FileName)}";
            Player.Play(item);

            if (item.MediaType == MediaType.Audio)
            {
                // Shuffle can advance tracks while the full now-playing view is open; stay there.
                if (_mode != PlayerMode.MusicFull)
                    EnterMusicMini();
            }
            else
            {
                EnterVideoMode();
            }
        }

        /// <summary>Shuffle: plays a random other file of the same kind from the current file's folder.</summary>
        private void PlayRandomSibling()
        {
            if (_currentFilePath is null)
            {
                ShowLibrary();
                return;
            }

            try
            {
                string extension = Path.GetExtension(_currentFilePath).ToLowerInvariant();
                var sameKind = Array.IndexOf(VideoFileItem.AudioExtensions, extension) >= 0
                    ? VideoFileItem.AudioExtensions
                    : VideoFileItem.VideoExtensions;

                var candidates = Directory.EnumerateFiles(Path.GetDirectoryName(_currentFilePath)!)
                    .Where(f => sameKind.Contains(Path.GetExtension(f).ToLowerInvariant()))
                    .Where(f => !string.Equals(f, _currentFilePath, StringComparison.OrdinalIgnoreCase))
                    .ToList();

                if (candidates.Count == 0)
                {
                    ShowLibrary();
                    return;
                }

                ShowPlayer(candidates[Random.Shared.Next(candidates.Count)]);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Shuffle failed: {ex.Message}");
                ShowLibrary();
            }
        }

        private void EnterVideoMode()
        {
            _mode = PlayerMode.Video;
            NavShell.Visibility = Visibility.Collapsed;
            MiniBar.Visibility = Visibility.Collapsed;
            SetPlayerSurfaceVisible(true);
            SetTitleBar(Player.DragRegion);
            Player.Focus(FocusState.Programmatic);
        }

        private void EnterMusicMini()
        {
            if (_isFullScreen)
                ToggleFullScreen();

            _mode = PlayerMode.MusicMini;
            SetPlayerSurfaceVisible(false);
            SetTitleBar(AppTitleBar);
            NavShell.Visibility = Visibility.Visible;
            MiniBar.Visibility = Visibility.Visible;
        }

        private void EnterMusicFull()
        {
            _mode = PlayerMode.MusicFull;
            NavShell.Visibility = Visibility.Collapsed;
            MiniBar.Visibility = Visibility.Collapsed;
            SetPlayerSurfaceVisible(true);
            SetTitleBar(Player.DragRegion);
            Player.Focus(FocusState.Programmatic);
        }

        /// <summary>Stops playback and returns to the plain library.</summary>
        private void ShowLibrary()
        {
            if (_isFullScreen)
                ToggleFullScreen();

            _mode = PlayerMode.None;
            Player.StopPlayback();
            SetPlayerSurfaceVisible(false);
            SetTitleBar(AppTitleBar);
            MiniBar.Visibility = Visibility.Collapsed;
            NavShell.Visibility = Visibility.Visible;
            AppTitleText.Text = "CMVideo";

            RefreshRecentSection();
        }

        /// <summary>
        /// The player stays Visible so the LibVLC engine (created from VideoView.Initialized)
        /// exists from startup; only opacity and hit-testing change.
        /// </summary>
        private void SetPlayerSurfaceVisible(bool visible)
        {
            Player.Opacity = visible ? 1 : 0;
            Player.IsHitTestVisible = visible;
        }

        #endregion

        private void ToggleFullScreen()
        {
            // The player already covers the whole window (including the title bar row), so no
            // layout has to change here - avoiding the content jump the old row-collapse caused.
            _isFullScreen = !_isFullScreen;
            AppWindow.SetPresenter(_isFullScreen ? AppWindowPresenterKind.FullScreen : AppWindowPresenterKind.Default);
            Player.SetFullScreen(_isFullScreen);
        }

        private void RootGrid_PreviewKeyDown(object sender, KeyRoutedEventArgs e)
        {
            // In MusicMini the library owns the keyboard (e.g. the search box).
            if (_mode != PlayerMode.Video && _mode != PlayerMode.MusicFull)
                return;

            switch (e.Key)
            {
                case VirtualKey.Space:
                    Player.TogglePlayPause();
                    e.Handled = true;
                    break;
                case VirtualKey.Left:
                    Player.SeekBy(-10);
                    e.Handled = true;
                    break;
                case VirtualKey.Right:
                    Player.SeekBy(10);
                    e.Handled = true;
                    break;
                case VirtualKey.F:
                    ToggleFullScreen();
                    e.Handled = true;
                    break;
                case VirtualKey.Escape:
                    if (_isFullScreen)
                        ToggleFullScreen();
                    else if (_mode == PlayerMode.MusicFull)
                        EnterMusicMini();
                    else
                        ShowLibrary();
                    e.Handled = true;
                    break;
            }
        }
    }
}
