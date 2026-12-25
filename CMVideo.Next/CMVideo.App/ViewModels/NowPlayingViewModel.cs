using System.Globalization;
using Avalonia.Media.Imaging;
using CMVideo.App.Playback;
using CMVideo.App.Services;
using CMVideo.App.Visuals;
using CMVideo.Core.Artists;
using CMVideo.Core.Library;
using CommunityToolkit.Mvvm.ComponentModel;

namespace CMVideo.App.ViewModels;

/// <summary>The Now Playing page: artist biography, artwork or a visualization, and the queue.</summary>
public sealed partial class NowPlayingViewModel : ObservableObject
{
    public const string Landscape = "Landscape", Artwork = "Artwork";

    private readonly AppServices _services;
    private readonly PlayerViewModel _player;
    private CancellationTokenSource _lookup = new();
    private string? _shownArtist;

    [ObservableProperty, NotifyPropertyChangedFor(nameof(Byline))] private Track? _track;
    [ObservableProperty] private Bitmap? _cover;
    [ObservableProperty] private Bitmap? _artistImage;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(HasLongBiography))] private string? _biography;
    [ObservableProperty] private string? _biographyStatus;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(Credit))] private string? _sourceName;
    [ObservableProperty] private string? _sourceUrl;
    [ObservableProperty] private IReadOnlyList<TrackRow> _queue = [];
    [ObservableProperty] private string _background;

    public NowPlayingViewModel(AppServices services, PlayerViewModel player)
    {
        (_services, _player) = (services, player);
        Lyrics = new LyricsViewModel(services, player);
        Backgrounds = [Landscape, Artwork, .. Effect.All.Select(e => e.Name)];
        _background = Backgrounds.Contains(services.Settings.Background) ? services.Settings.Background : Landscape;
        player.Queue.Changed += UpdateQueue;
    }

    public IReadOnlyList<string> Backgrounds { get; }
    public SpectrumAnalyzer Spectrum => _services.Audio.Spectrum;
    public Effect? SelectedEffect => Effect.All.FirstOrDefault(e => e.Name == Background);
    public bool ShowsArtwork => Background == Artwork;

    /// <summary>The page with the song as a landscape. The other backgrounds share a second page.</summary>
    public bool ShowsLandscape => Background == Landscape;

    public LyricsViewModel Lyrics { get; }
    public PlayerViewModel Player => _player;

    /// <summary>The songs that follow, for the short list on the landscape page.</summary>
    public IReadOnlyList<TrackRow> Next => _player.Queue.Upcoming(6).Select(t => new TrackRow(t)).ToList();

    public string Byline => Track is not { } t ? "" : string.Join(", ", new[] { t.Artist, t.Album, t.Year > 0 ? t.Year.ToString() : "" }.Where(x => x.Length > 0));
    public string? Credit => SourceName is null ? null : $"From {SourceName}.";
    public bool HasLongBiography => Biography is { Length: > 420 };

    /// <summary>The large picture behind the page: the album cover, as in MusicBee.</summary>
    public Bitmap? Backdrop => Cover ?? ArtistImage;

    /// <summary>The small picture under the biography.</summary>
    public Bitmap? Portrait => ArtistImage ?? Cover;

    public void PlayQueueItem(TrackRow row) => _player.PlayQueueItem(Queue.ToList().IndexOf(row));
    public void PlayNext(TrackRow row) => _player.PlayQueueItem(_player.Queue.Tracks.ToList().IndexOf(row.Track));

    public async Task ShowAsync(Track? track)
    {
        Track = track;
        UpdateQueue();
        if (track is null) return;

        _lookup.Cancel();
        _lookup = new CancellationTokenSource();
        var cancel = _lookup.Token;
        try
        {
            await Task.WhenAll(ShowCoverAsync(track, cancel), ShowArtistAsync(track.Artist, cancel));
        }
        catch (OperationCanceledException)
        {
            // Another song started; its own lookup is already running.
        }
    }

    private async Task ShowCoverAsync(Track track, CancellationToken cancel)
    {
        var cover = await _services.Covers.LoadLargeAsync(track);
        cancel.ThrowIfCancellationRequested();
        Cover = cover;
    }

    private async Task ShowArtistAsync(string artist, CancellationToken cancel)
    {
        if (!_services.Settings.LookUpArtists)
        {
            _shownArtist = null;
            (Biography, SourceName, SourceUrl, ArtistImage) = (null, null, null, null);
            BiographyStatus = "Artist lookups are turned off in Settings.";
            return;
        }
        if (artist == _shownArtist) return;
        _shownArtist = null; // until this lookup finishes
        (Biography, SourceName, SourceUrl, ArtistImage) = (null, null, null, null);
        if (artist == "Unknown artist")
        {
            BiographyStatus = "This song has no artist name.";
            return;
        }

        BiographyStatus = $"Looking up {artist}...";
        string language = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;
        ArtistPage? page = await Task.Run(() => _services.Artists.GetAsync(artist, language, cancel), cancel);
        cancel.ThrowIfCancellationRequested();

        if (page is null)
        {
            BiographyStatus = "Couldn't reach the artist services. Trying again with the next song.";
            return;
        }

        _shownArtist = artist;
        (Biography, SourceName, SourceUrl) = (page.Biography, page.SourceName, page.SourceUrl);
        BiographyStatus = page.Biography is null ? $"No biography found for {artist}." : null;
        if (page.ImageUrl is not null)
        {
            var image = await DownloadImageAsync(page.ImageUrl, cancel);
            cancel.ThrowIfCancellationRequested();
            ArtistImage = image;
        }
    }

    private async Task<Bitmap?> DownloadImageAsync(string url, CancellationToken cancel)
    {
        try
        {
            byte[] data = await _services.Http.GetByteArrayAsync(url, cancel);
            return await Task.Run(() => Bitmap.DecodeToWidth(new MemoryStream(data), 700), cancel);
        }
        catch (Exception e) when (e is not OperationCanceledException || !cancel.IsCancellationRequested)
        {
            System.Diagnostics.Debug.WriteLine($"No artist image: {e.Message}");
            return null;
        }
    }

    private void UpdateQueue()
    {
        OnPropertyChanged(nameof(Next));
        var tracks = _player.Queue.Tracks;
        if (Queue.Count != tracks.Count || !Queue.Select(r => r.Track).SequenceEqual(tracks))
            Queue = tracks.Select(t => new TrackRow(t)).ToList();
        for (int i = 0; i < Queue.Count; i++)
            Queue[i].IsCurrent = Track is not null && i == _player.Queue.CurrentIndex;
    }

    partial void OnCoverChanged(Bitmap? value) { OnPropertyChanged(nameof(Backdrop)); OnPropertyChanged(nameof(Portrait)); }
    partial void OnArtistImageChanged(Bitmap? value) { OnPropertyChanged(nameof(Backdrop)); OnPropertyChanged(nameof(Portrait)); }

    partial void OnBackgroundChanged(string value)
    {
        _services.Settings.Background = value;
        OnPropertyChanged(nameof(SelectedEffect));
        OnPropertyChanged(nameof(ShowsArtwork));
        OnPropertyChanged(nameof(ShowsLandscape));
    }
}
