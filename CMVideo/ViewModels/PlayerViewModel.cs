using System;
using System.IO;
using System.Threading.Tasks;
using CMVideo.Common;
using LibVLCSharp.Shared;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml.Media;

namespace CMVideo.ViewModels
{
    /// <summary>
    /// Owns the LibVLC/MediaPlayer pair for the player screen.
    ///
    /// Threading rules this class enforces:
    /// - LibVLC event callbacks arrive on VLC threads; they are marshaled to the UI
    ///   thread via the DispatcherQueue before touching bindable state.
    /// - Potentially blocking LibVLC calls (Stop/Play) are executed on the thread pool,
    ///   serialized by <see cref="_vlcLock"/>, and never from inside a VLC callback.
    /// </summary>
    public class PlayerViewModel : ObservableObject, IDisposable
    {
        private readonly object _vlcLock = new();

        private LibVLC? _libVLC;
        private MediaPlayer? _mediaPlayer;
        private Media? _media;
        private DispatcherQueue? _dispatcher;

        private string _title = string.Empty;
        private string _subtitle = string.Empty;
        private bool _isAudio;
        private ImageSource? _artwork;
        private string _timeText = "00:00 / 00:00";
        private string _elapsedText = "00:00";
        private string _totalText = "00:00";
        private string _playPauseGlyph = ""; // Play
        private double _timeMs;
        private double _lengthMs;
        private int _volume = 50;
        private bool _isLooping;
        private bool _isShuffling;
        private bool _isPlaying;

        /// <summary>True while the user is dragging the seek bar; position updates from VLC are suppressed.</summary>
        public bool IsScrubbing { get; set; }

        /// <summary>Raised on the UI thread when the media finished and looping is off.</summary>
        public event EventHandler? PlaybackEnded;

        /// <summary>Raised on the UI thread when the media finished with shuffle on; the host picks the next file.</summary>
        public event EventHandler? ShuffleNextRequested;

        public bool IsInitialized => _mediaPlayer is not null;

        #region Bindable properties

        public string Title
        {
            get => _title;
            private set => SetProperty(ref _title, value);
        }

        /// <summary>Secondary line for audio: "artist · album" (whichever parts exist).</summary>
        public string Subtitle
        {
            get => _subtitle;
            private set => SetProperty(ref _subtitle, value);
        }

        /// <summary>True while the current media is a music file (now-playing chrome instead of video).</summary>
        public bool IsAudio
        {
            get => _isAudio;
            private set
            {
                if (SetProperty(ref _isAudio, value))
                    OnPropertyChanged(nameof(IsVideo));
            }
        }

        public bool IsVideo => !_isAudio;

        /// <summary>Album art for the current audio track; loaded asynchronously after playback starts.</summary>
        public ImageSource? Artwork
        {
            get => _artwork;
            set => SetProperty(ref _artwork, value);
        }

        public string TimeText
        {
            get => _timeText;
            private set => SetProperty(ref _timeText, value);
        }

        /// <summary>Elapsed time on its own, shown in the bubble that follows the seek bar thumb.</summary>
        public string ElapsedText
        {
            get => _elapsedText;
            private set => SetProperty(ref _elapsedText, value);
        }

        public string TotalText
        {
            get => _totalText;
            private set => SetProperty(ref _totalText, value);
        }

        public string PlayPauseGlyph
        {
            get => _playPauseGlyph;
            private set => SetProperty(ref _playPauseGlyph, value);
        }

        public bool IsPlaying
        {
            get => _isPlaying;
            private set
            {
                if (SetProperty(ref _isPlaying, value))
                    PlayPauseGlyph = value ? "" : "";
            }
        }

        public double TimeMs
        {
            get => _timeMs;
            private set
            {
                if (SetProperty(ref _timeMs, value))
                    UpdateTimeText();
            }
        }

        public double LengthMs
        {
            get => _lengthMs;
            private set
            {
                if (SetProperty(ref _lengthMs, value))
                    UpdateTimeText();
            }
        }

        public int Volume
        {
            get => _volume;
            set
            {
                int clamped = Math.Clamp(value, 0, 100);
                if (SetProperty(ref _volume, clamped) && _mediaPlayer != null)
                    _mediaPlayer.Volume = clamped;
            }
        }

        public bool IsLooping
        {
            get => _isLooping;
            set => SetProperty(ref _isLooping, value);
        }

        /// <summary>When on, the host plays another random file from the same folder after this one ends.</summary>
        public bool IsShuffling
        {
            get => _isShuffling;
            set => SetProperty(ref _isShuffling, value);
        }

        #endregion

        /// <summary>
        /// Creates the LibVLC engine against the VideoView's swap chain. Called exactly once,
        /// from the VideoView.Initialized event.
        /// </summary>
        public MediaPlayer Initialize(string[] swapChainOptions, DispatcherQueue dispatcher)
        {
            if (_mediaPlayer != null)
                return _mediaPlayer;

            _dispatcher = dispatcher;
            _libVLC = new LibVLC(swapChainOptions);
            _mediaPlayer = new MediaPlayer(_libVLC)
            {
                EnableHardwareDecoding = true,
                Volume = _volume
            };

            _mediaPlayer.TimeChanged += OnTimeChanged;
            _mediaPlayer.LengthChanged += OnLengthChanged;
            _mediaPlayer.Playing += OnPlaying;
            _mediaPlayer.Paused += OnPaused;
            _mediaPlayer.Stopped += OnStopped;
            _mediaPlayer.EndReached += OnEndReached;
            _mediaPlayer.EncounteredError += OnEncounteredError;

            return _mediaPlayer;
        }

        #region Playback control (UI thread entry points)

        public void Play(string filePath, string? displayTitle = null, string? subtitle = null, bool isAudio = false)
        {
            if (_libVLC is null || _mediaPlayer is null)
                return;

            var oldMedia = _media;
            var media = new Media(_libVLC, new Uri(filePath));
            _media = media;

            Title = displayTitle ?? Path.GetFileName(filePath);
            Subtitle = subtitle ?? string.Empty;
            IsAudio = isAudio;
            Artwork = null;
            TimeMs = 0;
            LengthMs = 0;

            var mp = _mediaPlayer;
            Task.Run(() =>
            {
                lock (_vlcLock)
                {
                    mp.Stop();
                    oldMedia?.Dispose();
                    mp.Play(media);
                }
            });
        }

        public void TogglePlayPause()
        {
            var mp = _mediaPlayer;
            if (mp is null || _media is null)
                return;

            Task.Run(() =>
            {
                lock (_vlcLock)
                {
                    if (mp.IsPlaying)
                        mp.Pause();
                    else if (mp.State == VLCState.Ended)
                        mp.Play(_media); // restart after natural end
                    else
                        mp.Play();
                }
            });
        }

        public void SeekBy(double seconds)
        {
            var mp = _mediaPlayer;
            if (mp is null || mp.Length <= 0)
                return;

            long target = Math.Clamp(mp.Time + (long)(seconds * 1000), 0, mp.Length);
            mp.Time = target;
            TimeMs = target; // reflect immediately instead of waiting for the next TimeChanged
        }

        public void SeekToMs(double milliseconds)
        {
            var mp = _mediaPlayer;
            if (mp is null || mp.Length <= 0)
                return;

            long target = Math.Clamp((long)milliseconds, 0, mp.Length);
            mp.Time = target;
            TimeMs = target;
        }

        /// <summary>Updates the displayed timestamp while the user drags the seek bar.</summary>
        public void UpdateScrubPreview(double milliseconds)
        {
            ElapsedText = FormatTime(milliseconds);
            TimeText = $"{FormatTime(milliseconds)} / {FormatTime(_lengthMs)}";
        }

        /// <summary>Stops playback when leaving the player screen.</summary>
        public void Stop()
        {
            IsPlaying = false;
            TimeMs = 0;
            LengthMs = 0;
            Title = string.Empty;
            Subtitle = string.Empty;
            IsAudio = false;
            Artwork = null;

            var mp = _mediaPlayer;
            var media = _media;
            _media = null;
            if (mp is null)
                return;

            Task.Run(() =>
            {
                lock (_vlcLock)
                {
                    mp.Stop();
                    media?.Dispose();
                }
            });
        }

        #endregion

        #region LibVLC events (VLC threads - marshal before touching state)

        private void OnTimeChanged(object? sender, MediaPlayerTimeChangedEventArgs e)
        {
            long time = e.Time;
            _dispatcher?.TryEnqueue(() =>
            {
                if (!IsScrubbing)
                    TimeMs = time;
            });
        }

        private void OnLengthChanged(object? sender, MediaPlayerLengthChangedEventArgs e)
        {
            long length = e.Length;
            _dispatcher?.TryEnqueue(() => LengthMs = Math.Max(0, length));
        }

        private void OnPlaying(object? sender, EventArgs e) =>
            _dispatcher?.TryEnqueue(() => IsPlaying = true);

        private void OnPaused(object? sender, EventArgs e) =>
            _dispatcher?.TryEnqueue(() => IsPlaying = false);

        private void OnStopped(object? sender, EventArgs e) =>
            _dispatcher?.TryEnqueue(() => IsPlaying = false);

        private void OnEndReached(object? sender, EventArgs e)
        {
            _dispatcher?.TryEnqueue(() =>
            {
                IsPlaying = false;

                var mp = _mediaPlayer;
                var media = _media;
                if (IsLooping && mp is not null && media is not null)
                {
                    // Never call into LibVLC from its own callback; restart on the thread pool.
                    Task.Run(() =>
                    {
                        lock (_vlcLock)
                        {
                            mp.Stop();
                            mp.Play(media);
                        }
                    });
                }
                else if (IsShuffling)
                {
                    ShuffleNextRequested?.Invoke(this, EventArgs.Empty);
                }
                else
                {
                    TimeMs = 0;
                    PlaybackEnded?.Invoke(this, EventArgs.Empty);
                }
            });
        }

        private void OnEncounteredError(object? sender, EventArgs e)
        {
            _dispatcher?.TryEnqueue(() =>
            {
                IsPlaying = false;
                Title = "Playback error";
                PlaybackEnded?.Invoke(this, EventArgs.Empty);
            });
        }

        #endregion

        private void UpdateTimeText()
        {
            ElapsedText = FormatTime(_timeMs);
            TotalText = FormatTime(_lengthMs);
            TimeText = $"{ElapsedText} / {TotalText}";
        }

        private static string FormatTime(double milliseconds)
        {
            var time = TimeSpan.FromMilliseconds(Math.Max(0, milliseconds));
            return time.TotalHours >= 1 ? time.ToString(@"h\:mm\:ss") : time.ToString(@"mm\:ss");
        }

        public void Dispose()
        {
            var mp = _mediaPlayer;
            _mediaPlayer = null;

            if (mp != null)
            {
                mp.TimeChanged -= OnTimeChanged;
                mp.LengthChanged -= OnLengthChanged;
                mp.Playing -= OnPlaying;
                mp.Paused -= OnPaused;
                mp.Stopped -= OnStopped;
                mp.EndReached -= OnEndReached;
                mp.EncounteredError -= OnEncounteredError;

                lock (_vlcLock)
                {
                    mp.Stop();
                    mp.Dispose();
                }
            }

            _media?.Dispose();
            _media = null;
            _libVLC?.Dispose();
            _libVLC = null;
        }
    }
}
