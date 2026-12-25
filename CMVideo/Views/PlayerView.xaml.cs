using System;
using System.ComponentModel;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using CMVideo.Models;
using CMVideo.Services;
using CMVideo.ViewModels;
using LibVLCSharp.Platforms.Windows;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media.Imaging;

namespace CMVideo.Views
{
    public sealed partial class PlayerView : UserControl
    {
        public PlayerViewModel ViewModel { get; } = new();

        private readonly DispatcherTimer _hideControlsTimer = new() { Interval = TimeSpan.FromSeconds(3) };
        private readonly ThumbnailService _thumbnailService = new();
        private CancellationTokenSource? _artworkCts;
        private VideoFileItem? _pendingItem;
        private bool _controlsVisible = true;

        public event EventHandler? BackRequested;
        public event EventHandler? PlaybackEnded;
        public event EventHandler? FullScreenToggleRequested;

        /// <summary>Raised when the user collapses the music view back to the mini player.</summary>
        public event EventHandler? MinimizeRequested;

        /// <summary>Empty strip in the top overlay; MainWindow hands it to SetTitleBar while the player is up.</summary>
        public UIElement DragRegion => TopDragRegion;

        public PlayerView()
        {
            InitializeComponent();

            ViewModel.PlaybackEnded += (_, _) => PlaybackEnded?.Invoke(this, EventArgs.Empty);
            ViewModel.PropertyChanged += ViewModel_PropertyChanged;
            _hideControlsTimer.Tick += (_, _) => HideControls();

            // Slider drag detection: the Slider handles pointer events internally,
            // so listen with handledEventsToo to learn when a scrub starts/ends.
            SeekBar.AddHandler(PointerPressedEvent, new PointerEventHandler(SeekBar_PointerPressed), true);
            SeekBar.AddHandler(PointerReleasedEvent, new PointerEventHandler(SeekBar_PointerReleased), true);
            SeekBar.AddHandler(PointerCaptureLostEvent, new PointerEventHandler(SeekBar_PointerReleased), true);
            SeekBar.AddHandler(PointerCanceledEvent, new PointerEventHandler(SeekBar_PointerReleased), true);
        }

        #region Public surface used by MainWindow

        /// <summary>Starts playing a media item; queues it if the VLC engine is still initializing.</summary>
        public void Play(VideoFileItem item)
        {
            if (ViewModel.IsInitialized)
                StartPlayback(item);
            else
                _pendingItem = item;

            ShowControls(restartAutoHide: true);
        }

        private void StartPlayback(VideoFileItem item)
        {
            bool isAudio = item.MediaType == MediaType.Audio;
            // Audio: "artist · album"; video: the raw file name under the display title.
            string subtitle = isAudio
                ? string.Join(" · ", new[] { item.Artist, item.Album }.Where(s => !string.IsNullOrEmpty(s)))
                : item.FileName;

            ViewModel.Play(item.FilePath, item.DisplayTitle, subtitle, isAudio);

            _artworkCts?.Cancel();
            if (isAudio)
            {
                _artworkCts = new CancellationTokenSource();
                _ = LoadArtworkAsync(item, _artworkCts.Token);
            }
        }

        private async Task LoadArtworkAsync(VideoFileItem item, CancellationToken cancellationToken)
        {
            try
            {
                string? path = await Task.Run(
                    () => _thumbnailService.GetOrCreateThumbnailAsync(item.FilePath, MediaType.Audio, cancellationToken, item.Album),
                    cancellationToken);

                if (!cancellationToken.IsCancellationRequested && path != null)
                    ViewModel.Artwork = new BitmapImage(new Uri(path));
            }
            catch (OperationCanceledException)
            {
                // A newer track replaced this one before its art finished loading.
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Now-playing art load failed for {item.FileName}: {ex.Message}");
            }
        }

        public void StopPlayback()
        {
            _pendingItem = null;
            _artworkCts?.Cancel();
            ViewModel.Stop();
            ShowControls(restartAutoHide: false);
        }

        public void TogglePlayPause() => ViewModel.TogglePlayPause();

        public void SeekBy(double seconds)
        {
            ViewModel.SeekBy(seconds);
            ShowControls(restartAutoHide: true);
        }

        public void SetFullScreen(bool isFullScreen)
        {
            FullScreenIcon.Glyph = isFullScreen ? "" : "";
        }

        /// <summary>Tears down the VLC engine; called when the window closes.</summary>
        public void Shutdown()
        {
            _hideControlsTimer.Stop();
            VideoView.MediaPlayer = null;
            ViewModel.Dispose();
        }

        #endregion

        private void VideoView_Initialized(object sender, InitializedEventArgs e)
        {
            VideoView.MediaPlayer = ViewModel.Initialize(e.SwapChainOptions, DispatcherQueue);

            if (_pendingItem is not null)
            {
                var item = _pendingItem;
                _pendingItem = null;
                StartPlayback(item);
            }
        }

        private void ViewModel_PropertyChanged(object? sender, PropertyChangedEventArgs e)
        {
            // Keep controls on screen whenever playback is not running.
            if (e.PropertyName == nameof(ViewModel.IsPlaying))
                ShowControls(restartAutoHide: ViewModel.IsPlaying);
        }

        #region Seek bar scrubbing

        private void SeekBar_PointerPressed(object sender, PointerRoutedEventArgs e)
        {
            ViewModel.IsScrubbing = true;
        }

        private void SeekBar_PointerReleased(object sender, PointerRoutedEventArgs e)
        {
            if (!ViewModel.IsScrubbing)
                return;

            ViewModel.IsScrubbing = false;
            ViewModel.SeekToMs(SeekBar.Value);
        }

        private void SeekBar_ValueChanged(object sender, RangeBaseValueChangedEventArgs e)
        {
            if (ViewModel.IsScrubbing)
                ViewModel.UpdateScrubPreview(e.NewValue);

            UpdateTimeBubble();
        }

        #endregion

        #region Time bubble (follows the seek bar thumb)

        private void SeekBar_SizeChanged(object sender, SizeChangedEventArgs e) => UpdateTimeBubble();
        private void TimeBubble_SizeChanged(object sender, SizeChangedEventArgs e) => UpdateTimeBubble();

        private void UpdateTimeBubble()
        {
            double trackWidth = SeekBar.ActualWidth;
            double bubbleWidth = TimeBubble.ActualWidth;
            if (trackWidth <= 0 || bubbleWidth <= 0)
                return;

            double fraction = SeekBar.Maximum > 0 ? SeekBar.Value / SeekBar.Maximum : 0;
            double target = fraction * trackWidth - bubbleWidth / 2;
            TimeBubbleTransform.X = Math.Clamp(target, 0, Math.Max(0, trackWidth - bubbleWidth));
        }

        #endregion

        #region Control handlers

        private void NavDown_Click(object sender, RoutedEventArgs e)
        {
            // For music the chevron collapses to the mini player; for video it closes the player.
            if (ViewModel.IsAudio)
                MinimizeRequested?.Invoke(this, EventArgs.Empty);
            else
                BackRequested?.Invoke(this, EventArgs.Empty);
        }
        private void PlayPause_Click(object sender, RoutedEventArgs e) => ViewModel.TogglePlayPause();
        private void Rewind_Click(object sender, RoutedEventArgs e) => SeekBy(-10);
        private void Forward_Click(object sender, RoutedEventArgs e) => SeekBy(10);
        private void FullScreen_Click(object sender, RoutedEventArgs e) => FullScreenToggleRequested?.Invoke(this, EventArgs.Empty);

        private void VolumeSlider_ValueChanged(object sender, RangeBaseValueChangedEventArgs e)
        {
            ViewModel.Volume = (int)e.NewValue;
        }

        private void PlayerRoot_DoubleTapped(object sender, DoubleTappedRoutedEventArgs e)
        {
            FullScreenToggleRequested?.Invoke(this, EventArgs.Empty);
        }

        private void PlayerRoot_PointerMoved(object sender, PointerRoutedEventArgs e)
        {
            ShowControls(restartAutoHide: ViewModel.IsPlaying);
        }

        #endregion

        #region Controls auto-hide

        private void ShowControls(bool restartAutoHide)
        {
            if (!_controlsVisible)
            {
                _controlsVisible = true;
                TopBar.Opacity = 1;
                ControlsBar.Opacity = 1;
                TopBar.IsHitTestVisible = true;
                ControlsBar.IsHitTestVisible = true;
            }

            _hideControlsTimer.Stop();
            if (restartAutoHide)
                _hideControlsTimer.Start();
        }

        private void HideControls()
        {
            _hideControlsTimer.Stop();
            // Music keeps its controls on screen permanently; auto-hide is a video affordance.
            if (ViewModel.IsAudio || !ViewModel.IsPlaying || ViewModel.IsScrubbing)
                return;

            _controlsVisible = false;
            TopBar.Opacity = 0;
            ControlsBar.Opacity = 0;
            TopBar.IsHitTestVisible = false;
            ControlsBar.IsHitTestVisible = false;
        }

        #endregion
    }
}
