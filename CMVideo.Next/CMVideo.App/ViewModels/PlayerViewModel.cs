using Avalonia.Media.Imaging;
using Avalonia.Threading;
using CMVideo.App.Playback;
using CMVideo.App.Services;
using CMVideo.Core.Library;
using CMVideo.Core.Playback;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace CMVideo.App.ViewModels;

/// <summary>The bar at the bottom: what is playing, and every button that controls it.</summary>
public sealed partial class PlayerViewModel : ObservableObject
{
    private readonly AppServices _services;
    private readonly DispatcherTimer _clock;
    private ITransport _active;
    private double _volumeBeforeMute = 0.7;

    [ObservableProperty, NotifyPropertyChangedFor(nameof(NowPlayingText))] private string _title = "";
    [ObservableProperty, NotifyPropertyChangedFor(nameof(NowPlayingText))] private string _subtitle = "";
    [ObservableProperty] private Bitmap? _coverColors;
    [ObservableProperty] private Bitmap? _cover;
    [ObservableProperty] private bool _isPlaying;
    [ObservableProperty] private bool _hasMedia;
    [ObservableProperty] private double _positionSeconds;
    [ObservableProperty] private double _durationSeconds;
    [ObservableProperty] private string _timeText = "";
    [ObservableProperty] private double _volume;
    [ObservableProperty] private string? _error;

    public PlayerViewModel(AppServices services)
    {
        _services = services;
        _active = services.Audio;
        _volume = services.Settings.Volume;
        services.Audio.Volume = services.Video.Volume = _volume;

        services.Audio.TrackEnded += () => Dispatcher.UIThread.Post(() => PlayCurrentOrStop(Queue.TrackEnded()));
        services.Audio.Failed += message => Dispatcher.UIThread.Post(() => Fail(message));
        services.Video.Failed += message => Dispatcher.UIThread.Post(() => Fail(message));
        services.Video.Ended += () => Dispatcher.UIThread.Post(() => PlayCurrentOrStop(null));

        _clock = new DispatcherTimer(TimeSpan.FromMilliseconds(200), DispatcherPriority.Background, (_, _) => Tick());
    }

    public PlayQueue Queue { get; } = new();
    public Track? CurrentTrack { get; private set; }
    public string NowPlayingText => CurrentTrack is { } track ? $"{track.Artist} - {track.Title}" : Title;

    /// <summary>Raised when a different song (or none) becomes the current one.</summary>
    public event Action? CurrentTrackChanged;

    public bool IsShuffling
    {
        get => Queue.Shuffle;
        set { Queue.Shuffle = value; OnPropertyChanged(); }
    }

    public bool IsRepeatOn => Queue.Repeat != RepeatMode.Off;
    public bool IsRepeatOne => Queue.Repeat == RepeatMode.One;
    public string RepeatTip => Queue.Repeat switch
    {
        RepeatMode.All => "Repeating everything",
        RepeatMode.One => "Repeating this song",
        _ => "Repeat is off"
    };

    public void PlayTracks(IReadOnlyList<Track> tracks, int startIndex)
    {
        Queue.Load(tracks, startIndex);
        PlayCurrentOrStop(Queue.Current);
    }

    public void PlayQueueItem(int index)
    {
        Queue.JumpTo(index);
        PlayCurrentOrStop(Queue.Current);
    }

    public void PlayVideo(VideoFile video)
    {
        _services.Audio.Stop();
        SetCurrentTrack(null);
        Cover = null;
        Begin(_services.Video, video.Title, "Video");
        _services.Video.Play(video.Path);
    }

    [RelayCommand]
    private void SetVolume(double volume) => Volume = volume;

    [RelayCommand]
    private void SeekTo(double seconds)
    {
        PositionSeconds = seconds;
        _active.Seek(TimeSpan.FromSeconds(seconds));
    }

    [RelayCommand]
    private void PlayPause()
    {
        if (!HasMedia) return;
        if (_active.IsPlaying) _active.Pause();
        else _active.Resume();
        IsPlaying = _active.IsPlaying;
    }

    [RelayCommand]
    private void Next()
    {
        if (CurrentTrack is not null && Queue.Next() is { } track) PlayCurrentOrStop(track);
    }

    [RelayCommand]
    private void Previous()
    {
        if (CurrentTrack is null) return;
        // As in most players: a few seconds in, Previous restarts the song first.
        if (PositionSeconds > 3 && _services.Settings.PreviousRestartsSong) SeekTo(0);
        else PlayCurrentOrStop(Queue.Previous());
    }

    [RelayCommand]
    private void Stop() => PlayCurrentOrStop(null);

    [RelayCommand]
    private void CycleRepeat()
    {
        Queue.Repeat = Queue.Repeat switch
        {
            RepeatMode.Off => RepeatMode.All,
            RepeatMode.All => RepeatMode.One,
            _ => RepeatMode.Off
        };
        OnPropertyChanged(nameof(IsRepeatOn));
        OnPropertyChanged(nameof(IsRepeatOne));
        OnPropertyChanged(nameof(RepeatTip));
    }

    [RelayCommand]
    private void ToggleMute()
    {
        if (Volume > 0) (_volumeBeforeMute, Volume) = (Volume, 0);
        else Volume = _volumeBeforeMute;
    }

    partial void OnCoverChanged(Bitmap? value) =>
        CoverColors = value?.CreateScaledBitmap(new Avalonia.PixelSize(12, 3), BitmapInterpolationMode.HighQuality);

    partial void OnVolumeChanged(double value)
    {
        _services.Audio.Volume = _services.Video.Volume = value;
        _services.Settings.Volume = value; // written to disk when the app closes
    }

    private void PlayCurrentOrStop(Track? track)
    {
        _services.Video.Stop();
        if (track is null)
        {
            _services.Audio.Stop();
            _clock.Stop();
            (HasMedia, IsPlaying, Title, Subtitle, Cover, TimeText) = (false, false, "", "", null, "");
            PositionSeconds = DurationSeconds = 0;
            SetCurrentTrack(null);
            return;
        }

        Begin(_services.Audio, track.Title, $"{track.Artist}  ·  {track.Album}");
        DurationSeconds = track.Duration.TotalSeconds;
        _services.Audio.Play(track.Path);
        SetCurrentTrack(track);
        _ = ShowCoverAsync(track);
    }

    private void Begin(ITransport transport, string title, string subtitle)
    {
        _active = transport;
        (Title, Subtitle, HasMedia, IsPlaying, Error) = (title, subtitle, true, true, null);
        PositionSeconds = DurationSeconds = 0;
        _clock.Start();
    }

    private async Task ShowCoverAsync(Track track)
    {
        var cover = await _services.Covers.LoadThumbnailAsync(track);
        if (CurrentTrack == track) Cover = cover; // the song may have changed meanwhile
    }

    private void SetCurrentTrack(Track? track)
    {
        CurrentTrack = track;
        OnPropertyChanged(nameof(NowPlayingText));
        CurrentTrackChanged?.Invoke();
    }

    private void Fail(string message)
    {
        string title = Title;
        PlayCurrentOrStop(null);
        Error = $"Couldn't play \"{title}\": {message}";
    }

    private void Tick()
    {
        IsPlaying = _active.IsPlaying;
        if (_active.Duration > TimeSpan.Zero) DurationSeconds = _active.Duration.TotalSeconds;
        PositionSeconds = _active.Position.TotalSeconds;
        TimeText = $"{Format(PositionSeconds)} / {Format(DurationSeconds)}";
    }

    public static string Format(double seconds)
    {
        var time = TimeSpan.FromSeconds(Math.Max(0, seconds));
        return time.TotalHours >= 1 ? time.ToString(@"h\:mm\:ss") : time.ToString(@"m\:ss");
    }
}
