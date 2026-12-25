using System;
using CMVideo.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;

namespace CMVideo.Views
{
    /// <summary>
    /// Docked bottom bar shown while music plays with the library still visible.
    /// Binds to the shared PlayerViewModel owned by PlayerView.
    /// </summary>
    public sealed partial class MiniPlayerBar : UserControl
    {
        public PlayerViewModel? ViewModel { get; private set; }

        /// <summary>Raised when the album art is clicked to open the full now-playing view.</summary>
        public event EventHandler? ArtClicked;

        /// <summary>Raised when the stop button is clicked.</summary>
        public event EventHandler? StopRequested;

        public MiniPlayerBar()
        {
            InitializeComponent();

            // Slider drag detection: the Slider handles pointer events internally,
            // so listen with handledEventsToo to learn when a scrub starts/ends.
            SeekBar.AddHandler(PointerPressedEvent, new PointerEventHandler(SeekBar_PointerPressed), true);
            SeekBar.AddHandler(PointerReleasedEvent, new PointerEventHandler(SeekBar_PointerReleased), true);
            SeekBar.AddHandler(PointerCaptureLostEvent, new PointerEventHandler(SeekBar_PointerReleased), true);
            SeekBar.AddHandler(PointerCanceledEvent, new PointerEventHandler(SeekBar_PointerReleased), true);
        }

        /// <summary>Attaches the shared player view model. Called once by MainWindow before first use.</summary>
        public void Attach(PlayerViewModel viewModel)
        {
            ViewModel = viewModel;
            Bindings.Update();
        }

        #region Seek bar scrubbing

        private void SeekBar_PointerPressed(object sender, PointerRoutedEventArgs e)
        {
            if (ViewModel is not null)
                ViewModel.IsScrubbing = true;
        }

        private void SeekBar_PointerReleased(object sender, PointerRoutedEventArgs e)
        {
            if (ViewModel is null || !ViewModel.IsScrubbing)
                return;

            ViewModel.IsScrubbing = false;
            ViewModel.SeekToMs(SeekBar.Value);
        }

        private void SeekBar_ValueChanged(object sender, RangeBaseValueChangedEventArgs e)
        {
            if (ViewModel is not null && ViewModel.IsScrubbing)
                ViewModel.UpdateScrubPreview(e.NewValue);
        }

        #endregion

        private void Art_Click(object sender, RoutedEventArgs e) => ArtClicked?.Invoke(this, EventArgs.Empty);
        private void Stop_Click(object sender, RoutedEventArgs e) => StopRequested?.Invoke(this, EventArgs.Empty);
        private void PlayPause_Click(object sender, RoutedEventArgs e) => ViewModel?.TogglePlayPause();
        private void Rewind_Click(object sender, RoutedEventArgs e) => ViewModel?.SeekBy(-10);
        private void Forward_Click(object sender, RoutedEventArgs e) => ViewModel?.SeekBy(10);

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

        private void VolumeSlider_ValueChanged(object sender, RangeBaseValueChangedEventArgs e)
        {
            if (ViewModel is not null)
                ViewModel.Volume = (int)e.NewValue;
        }
    }
}
