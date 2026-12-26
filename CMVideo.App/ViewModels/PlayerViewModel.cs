using Avalonia.Media.Imaging;
using Avalonia.Threading;
using CMVideo.App.Controls;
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
    private long _lastSaved;

    [ObservableProperty, NotifyPropertyChangedFor(nameof(NowPlayingText))] private string _title = "";
    [ObservableProperty, NotifyPropertyChangedFor(nameof(NowPlayingText))] private string _subtitle = "";
    [ObservableProperty] private Bitmap? _coverColors;
    [ObservableProperty] private Bitmap? _cover;
    [ObservableProperty] private bool _isPlaying;
    [ObservableProperty, NotifyCanExecuteChangedFor(nameof(PlayPauseCommand)), NotifyPropertyChangedFor(nameof(IsVideo))] private bool _hasMedia;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(PositionText), nameof(PositionOfDuration))] private double _positionSeconds;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(DurationText), nameof(PositionOfDuration))] private double _durationSeconds;
    [ObservableProperty] private double[]? _heights;
    [ObservableProperty] private bool _isSlim;
    [ObservableProperty, NotifyCanExecuteChangedFor(nameof(NextCommand), nameof(PreviousCommand)), NotifyPropertyChangedFor(nameof(IsVideo))] private bool _hasTrack;

    /// <summary>While the user drags through the song: where they are. The song itself plays on.</summary>
    [ObservableProperty] private double _previewSeconds;
    [ObservableProperty] private bool _isSeeking;
    [ObservableProperty] private string _timesText = "";
    [ObservableProperty] private double _volume;
    [ObservableProperty] private string? _error;

    public PlayerViewModel(AppServices services)
    {
        _services = services;
        _active = services.Audio;
        Loop = new SongLoop(() => _active.Position.TotalSeconds);
        _volume = services.Settings.Volume;
        services.Audio.Volume = services.Video.Volume = _volume;

        Loop.Changed += ApplyLoop;
        Loop.Started += () => { if (!_active.IsPlaying) PlayPause(); };

        services.Audio.TrackEnded += () => Dispatcher.UIThread.Post(() => PlayCurrentOrStop(Queue.TrackEnded()));
        services.Audio.Failed += message => Dispatcher.UIThread.Post(() => Fail(message));
        services.Video.Failed += message => Dispatcher.UIThread.Post(() => Fail(message));
        services.Video.Ended += () => Dispatcher.UIThread.Post(() => PlayCurrentOrStop(null));

        _clock = new DispatcherTimer(TimeSpan.FromMilliseconds(200), DispatcherPriority.Background, (_, _) => Tick());
    }

    public PlayQueue Queue { get; } = new();
    public SongLoop Loop { get; }
    public Track? CurrentTrack { get; private set; }
    public bool IsVideo => HasMedia && !HasTrack;
    public string PositionText => TimeText.Format(PositionSeconds);
    public string DurationText => TimeText.Format(DurationSeconds);
    public string PositionOfDuration => HasMedia ? $"{PositionText} of {DurationText}" : "";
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

    /// <summary>Shows the song of last time, paused where it was. Nothing is opened until the user presses play.</summary>
    /// <param name="find">Finds a song by its path, or returns null when it is gone.</param>
    public void Restore(LastSong last, Func<string, Track?> find)
    {
        if (HasMedia || !Queue.Load(last.Queue, find) || Queue.Current is not { } track) return;
        double end = track.Duration.TotalSeconds, at = last.Seconds > 0 && (end <= 0 || last.Seconds < end - 1) ? last.Seconds : 0;
        Begin(_services.Audio, track.Title, track.Artist);
        _services.Audio.Prepare(track.Path, TimeSpan.FromSeconds(at));
        (IsPlaying, DurationSeconds, PositionSeconds) = (false, end, at);
        OnPropertyChanged(nameof(IsShuffling));
        RepeatChanged();
        ShowTrack(track);
    }

    /// <summary>Writes down what is playing and where, for the next start.</summary>
    public Task RememberAsync()
    {
        _lastSaved = Environment.TickCount64;
        return CurrentTrack is not null && Queue.Save() is { } queue ? _services.LastSong.Save(new LastSong(queue, PositionSeconds)) : Task.CompletedTask;
    }

    public void PlayQueueItem(int index)
    {
        Queue.JumpTo(index);
        PlayCurrentOrStop(Queue.Current);
    }

    public void PlayShuffled(IReadOnlyList<Track> tracks)
    {
        IsShuffling = true;
        PlayTracks(tracks, Random.Shared.Next(tracks.Count));
    }

    /// <summary>Goes to one of the upcoming songs. 0 is the next one.</summary>
    public void SkipTo(int place)
    {
        if (place < 0) return;
        Queue.SkipTo(place);
        PlayCurrentOrStop(Queue.Current);
    }

    /// <summary>Puts songs right after the current one. When nothing is playing, they start.</summary>
    public void PlayNext(IReadOnlyList<Track> tracks)
    {
        if (CurrentTrack is null) PlayTracks(tracks, 0);
        else Queue.PlayNext(tracks);
    }

    /// <summary>Puts songs after the others the user added. When nothing is playing, they start.</summary>
    public void AddToQueue(IReadOnlyList<Track> tracks)
    {
        if (CurrentTrack is null) PlayTracks(tracks, 0);
        else Queue.Append(tracks);
    }

    /// <summary>Louder or quieter by a part of the whole range, in whole percents.</summary>
    public void ChangeVolume(double by) => Volume = Math.Clamp(Math.Round(Volume + by, 2), 0, 1);

    public void PlayVideo(VideoFile video)
    {
        _ = RememberAsync(); // the song, as videos aren't remembered
        Loop.Clear();
        _services.Audio.Stop();
        SetCurrentTrack(null);
        Cover = null;
        Begin(_services.Video, video.Title, "Video");
        _services.Video.Play(video.Path);
    }

    [RelayCommand]
    private void SetVolume(double volume) => Volume = volume;

    [RelayCommand]
    private void Preview(double seconds) => PreviewSeconds = seconds;

    [RelayCommand]
    private void SeekTo(double seconds)
    {
        if (seconds >= Loop.End) seconds = Loop.Start ?? 0; // the loop would go there anyway
        PositionSeconds = seconds;
        _active.Seek(TimeSpan.FromSeconds(seconds));
    }

    [RelayCommand(CanExecute = nameof(HasMedia))]
    private void PlayPause()
    {
        if (!HasMedia) return;
        if (_active.IsPlaying) _active.Pause();
        else _active.Resume();
        IsPlaying = _active.IsPlaying;
        if (!IsPlaying) _ = RememberAsync();
    }

    [RelayCommand(CanExecute = nameof(HasTrack))]
    private void Next()
    {
        if (CurrentTrack is not null && Queue.Next() is { } track) PlayCurrentOrStop(track);
    }

    [RelayCommand(CanExecute = nameof(HasTrack))]
    private void Previous()
    {
        if (CurrentTrack is null) return;
        // As in most players: a few seconds in, Previous restarts the song (or the loop) first.
        double start = Loop.IsOn ? Loop.Start ?? 0 : 0;
        if (PositionSeconds > start + 3 && _services.Settings.PreviousRestartsSong) SeekTo(start);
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
        RepeatChanged();
    }

    private void RepeatChanged()
    {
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
        Loop.Clear();
        if (track is null)
        {
            PositionSeconds = 0;
            _ = RememberAsync(); // the last song, from its beginning
            _services.Audio.Stop();
            _clock.Stop();
            (HasMedia, IsPlaying, Title, Subtitle, Cover, TimesText) = (false, false, "", "", null, "");
            PositionSeconds = DurationSeconds = 0;
            SetCurrentTrack(null);
            return;
        }

        Begin(_services.Audio, track.Title, track.Artist);
        DurationSeconds = track.Duration.TotalSeconds;
        _services.Audio.Play(track.Path);
        ShowTrack(track);
        _ = RememberAsync();
    }

    private void ShowTrack(Track track)
    {
        SetCurrentTrack(track);
        _ = ShowCoverAsync(track);
        _ = ShowGraphAsync(track);
    }

    /// <summary>Moves first and loops second: the other way round, the player could turn back twice.</summary>
    private void ApplyLoop(double? from)
    {
        if (from is { } seconds) SeekTo(seconds);
        _active.Loop = Loop.Range;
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

    private async Task ShowGraphAsync(Track track)
    {
        var found = _services.Loudness.GetAsync(track);
        // Usually known already: one song's shape turns straight into the next. If not, go flat meanwhile.
        if (await Task.WhenAny(found, Task.Delay(150)) != found && CurrentTrack == track) Heights = null;
        var loudness = await found;
        if (CurrentTrack == track) Heights = loudness?.Heights;
    }

    private void SetCurrentTrack(Track? track)
    {
        CurrentTrack = track;
        HasTrack = track is not null;
        if (track is null) Heights = null;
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
        TimesText = $"{PositionText} / {DurationText}";
        if (IsPlaying && Environment.TickCount64 - _lastSaved > 10_000) _ = RememberAsync(); // in case the app never gets to close
    }
}
