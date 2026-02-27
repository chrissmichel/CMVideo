using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using LibVLCSharp.Shared;
using LibVLCSharp.WPF;
using CMVideo.ViewModels;
using MediaPlayer = LibVLCSharp.Shared.MediaPlayer;

namespace CMVideo.Views.Controls
{
    public partial class MediaControls : UserControl
    {
        private readonly VideoView _videoView;
        private readonly List<string> _files;
        private MediaPlayerViewModel _viewModel;
        private LibVLC _libVLC;
        private MediaPlayer _mediaPlayer;

        public event RoutedEventHandler BackRequested;

        public MediaControls(VideoView videoView, List<string> files)
        {
            _videoView = videoView ?? throw new ArgumentNullException(nameof(videoView));
            _files = files ?? new List<string>();  // must be set before IsLoaded check below

            InitializeComponent();
            Core.Initialize();

            // If the VideoView is already loaded (e.g. navigating back then playing again),
            // init immediately; otherwise wait for the Loaded event.
            if (_videoView.IsLoaded)
                VideoView_Loaded(null, null);
            else
                _videoView.Loaded += VideoView_Loaded;

            Unloaded += MediaControls_Unloaded;
        }

        private void VideoView_Loaded(object sender, RoutedEventArgs e)
        {
            // Initialize LibVLC and MediaPlayer
            _libVLC = new LibVLC("--input-repeat=255");
            _mediaPlayer = new MediaPlayer(_libVLC);
            _videoView.MediaPlayer = _mediaPlayer;

            // Initialize ViewModel with the media player
            _viewModel = new MediaPlayerViewModel(_files, _libVLC, _mediaPlayer);

            // Set DataContext for bindings
            this.DataContext = _viewModel;

            // Setup slider drag events (can't be bound directly in XAML)
            VideoSlider.PreviewMouseLeftButtonDown += VideoSlider_PreviewMouseLeftButtonDown;
            VideoSlider.PreviewMouseLeftButtonUp += VideoSlider_PreviewMouseLeftButtonUp;
            VideoSlider.ValueChanged += VideoSlider_ValueChanged;
        }

        private void VideoSlider_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            _viewModel?.SliderDragStartedCommand.Execute(null);
        }

        private void VideoSlider_PreviewMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            _viewModel?.SliderDragCompletedCommand.Execute(null);
        }

        private void VideoSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            // Update timestamp preview while dragging
            _viewModel?.UpdateSliderPreview(e.NewValue);
        }

        private void BackButton_Click(object sender, RoutedEventArgs e)
        {
            BackRequested?.Invoke(this, new RoutedEventArgs());
        }

        private void MediaControls_Unloaded(object sender, RoutedEventArgs e)
        {
            _videoView.Loaded -= VideoView_Loaded;
            _viewModel?.Dispose();
            _mediaPlayer?.Stop();
            _videoView.MediaPlayer = null;  // detach from the native HWND before disposing
            _mediaPlayer?.Dispose();
            _libVLC?.Dispose();
        }

        public void PauseButton_Click(object sender, RoutedEventArgs e)
        {
            _viewModel?.PlayPauseCommand.Execute(null);
        }

        public void Rewind10_Click(object sender, RoutedEventArgs e)
        {
            _viewModel?.RewindCommand.Execute(null);
        }

        public void Forward10_Click(object sender, RoutedEventArgs e)
        {
            _viewModel?.ForwardCommand.Execute(null);
        }
    }
}
