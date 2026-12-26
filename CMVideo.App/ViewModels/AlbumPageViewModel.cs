using Avalonia.Media.Imaging;
using CMVideo.App.Controls;
using CMVideo.App.Playback;
using CMVideo.App.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace CMVideo.App.ViewModels;

/// <summary>
/// One album filling the window. When it is the one playing, the controls follow the song.
/// Otherwise they offer its first song, and nothing changes until the user presses play.
/// </summary>
public sealed partial class AlbumPageViewModel : ObservableObject
{
    private readonly AppServices _services;
    private readonly PlayerViewModel _player;

    [ObservableProperty, NotifyPropertyChangedFor(nameof(HasAlbum))] private AlbumRow? _album;
    [ObservableProperty] private Bitmap? _cover;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(Title), nameof(Duration), nameof(DurationText))] private TrackRow? _song;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(PositionText))] private double _position;
    [ObservableProperty] private bool _isPlaying;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(Loop))] private bool _isActive;

    public AlbumPageViewModel(AppServices services, PlayerViewModel player)
    {
        (_services, _player) = (services, player);
        player.CurrentTrackChanged += Update;
        player.PropertyChanged += (_, e) =>
        {
            if (Album is not null && e.PropertyName is nameof(player.PositionSeconds) or nameof(player.IsPlaying)) Update();
        };
    }

    public bool HasAlbum => Album is not null;
    public string Title => Song?.Track.Title ?? "";
    public SongLoop? Loop => IsActive ? _player.Loop : null;
    public double Duration => Song?.Track.Duration.TotalSeconds ?? 0;
    public string DurationText => TimeText.Format(Duration);
    public string PositionText => TimeText.Format(Position);

    public void Open(AlbumRow album)
    {
        Album = album;
        Cover = album.Cover; // small but there at once; the large one replaces it when it has loaded
        _ = album.Shape;     // makes sure the songs' graphs are being loaded
        Update();
        _ = LoadCoverAsync(album);
    }

    public void Close() => (Album, Song, Cover) = (null, null, null);

    public void Play(TrackRow row)
    {
        if (Album is not { } album) return;
        _player.PlayTracks(album.Album.Tracks, album.Tracks.ToList().IndexOf(row));
    }

    [RelayCommand]
    private void PlayPause()
    {
        if (IsActive) _player.PlayPauseCommand.Execute(null);
        else if (Song is { } song) Play(song);
    }

    [RelayCommand]
    private void Next()
    {
        if (IsActive) _player.NextCommand.Execute(null);
        else if (Album is { } album) Play(album.Tracks[Math.Min(1, album.Tracks.Count - 1)]);
    }

    [RelayCommand]
    private void Previous()
    {
        if (IsActive) _player.PreviousCommand.Execute(null);
        else if (Song is { } song) Play(song);
    }

    [RelayCommand]
    private void SeekTo(double seconds)
    {
        if (!IsActive && Song is { } song) Play(song);
        _player.SeekToCommand.Execute(seconds);
    }

    private void Update()
    {
        if (Album is not { } album) return;
        var current = album.Tracks.FirstOrDefault(t => t.Track.Path == _player.CurrentTrack?.Path);
        IsActive = current is not null;
        Song = current ?? album.Tracks[0];
        Position = IsActive ? _player.PositionSeconds : 0;
        IsPlaying = IsActive && _player.IsPlaying;
    }

    private async Task LoadCoverAsync(AlbumRow album)
    {
        var large = await _services.Covers.LoadLargeAsync(album.Album.Tracks[0]);
        if (Album == album && large is not null) Cover = large;
    }
}
