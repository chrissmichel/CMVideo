using Avalonia.Media.Imaging;
using CMVideo.App.Controls;
using CMVideo.App.Services;
using CMVideo.Core.Library;
using CommunityToolkit.Mvvm.ComponentModel;

namespace CMVideo.App.ViewModels;

/// <summary>One line in a track list. Exists so the list can highlight the song that is playing.</summary>
public sealed partial class TrackRow(Track track, int place = 0) : ObservableObject
{
    [ObservableProperty] private bool _isCurrent;

    /// <summary>The shape of the song's graph, once it is known.</summary>
    [ObservableProperty] private double[]? _heights;

    public Track Track => track;
    public string Number => track.Number > 0 ? track.Number.ToString() : place > 0 ? place.ToString() : "";
    public string Length => TimeText.Format(track.Duration.TotalSeconds);

    /// <summary>How long the song is compared with the longest on its album, from 0 to 1.</summary>
    public double Share { get; init; }
}

/// <summary>An album and its songs. The cover and the graph load when the album scrolls into view.</summary>
public sealed partial class AlbumRow : ObservableObject
{
    // Large covers add up, so only the most recently shown ones stay in memory.
    private const int CoversKept = 60;
    private static readonly LinkedList<AlbumRow> WithCover = new();
    private static readonly TimeSpan Opening = TimeSpan.FromSeconds(4);
    private static readonly DateTime Started = DateTime.UtcNow;

    private readonly AppServices _services;
    private Bitmap? _cover;
    private AlbumShape? _shape;
    private bool _coverRequested, _shapeRequested;
    private double _currentStart;

    [ObservableProperty] private double _playedSeconds;

    /// <summary>Whether the song that is playing is on it.</summary>
    [ObservableProperty] private bool _isCurrent;

    public AlbumRow(Album album, AppServices services)
    {
        (Album, _services) = (album, services);
        double longest = Math.Max(1, album.Tracks.Max(t => t.Duration.TotalSeconds));
        Tracks = album.Tracks.Select((t, i) => new TrackRow(t, i + 1) { Share = Math.Max(0.02, t.Duration.TotalSeconds / longest) }).ToList();
    }

    public Album Album { get; }
    public IReadOnlyList<TrackRow> Tracks { get; }
    public string Details => string.Join(", ", new[] { Album.Artist, Album.Year > 0 ? Album.Year.ToString() : "", Album.Genre }.Where(x => x.Length > 0));
    public string ArtistAndYear => Album.Year > 0 ? $"{Album.Artist}, {Album.Year}" : Album.Artist;
    public string Length => Math.Max(1, Math.Round(Album.Tracks.Sum(t => t.Duration.TotalMinutes))) is var minutes and > 1 ? $"{minutes:0} minutes" : "1 minute";
    public string Summary => $"{Details}. {(Tracks.Count == 1 ? "1 song" : $"{Tracks.Count} songs")}, {Length}";

    public Bitmap? Cover
    {
        get
        {
            if (!_coverRequested)
            {
                _coverRequested = true;
                _ = LoadCoverAsync();
            }
            return _cover;
        }
    }

    /// <summary>The graph along the bottom of the album.</summary>
    public AlbumShape? Shape
    {
        get
        {
            if (!_shapeRequested)
            {
                _shapeRequested = true;
                _ = LoadShapeAsync();
            }
            return _shape;
        }
    }

    public void MarkCurrent(Track? track)
    {
        double start = 0;
        foreach (var row in Tracks)
        {
            row.IsCurrent = row.Track.Path == track?.Path;
            if (row.IsCurrent) _currentStart = start;
            start += row.Track.Duration.TotalSeconds;
        }
        IsCurrent = track is not null;
        PlayedSeconds = track is null ? 0 : _currentStart;
    }

    public void ShowPosition(double seconds) => PlayedSeconds = _currentStart + seconds;

    private async Task LoadCoverAsync()
    {
        _cover = await _services.Covers.LoadThumbnailAsync(Album.Tracks[0]);
        if (_cover is null) return;
        OnPropertyChanged(nameof(Cover));

        WithCover.AddLast(this);
        if (WithCover.Count <= CoversKept) return;
        var oldest = WithCover.First!.Value;
        WithCover.RemoveFirst();
        (oldest._cover, oldest._coverRequested) = (null, false); // loads again when next shown
    }

    private async Task LoadShapeAsync()
    {
        // The newest request is served first, so asking from the end gives the first song first.
        var waiting = Tracks.Reverse().Select(row => (Row: row, Task: _services.Loudness.GetAsync(row.Track))).ToList();
        var all = Task.WhenAll(waiting.Select(w => w.Task));
        for (bool finished = false; !finished;)
        {
            // Songs measured before answer at once and appear together. New ones follow in groups.
            finished = await Task.WhenAny(all, Task.Delay(400)) == all;
            bool measured = false;
            foreach (var (row, task) in waiting.Where(w => w.Task.IsCompletedSuccessfully && w.Row.Heights is null))
            {
                if (task.Result is not { } loudness) continue;
                row.Heights = loudness.Heights;
                measured |= !loudness.WasSaved;
            }
            if (Tracks.All(t => t.Heights is null)) continue;
            bool rises = _shape is null && (measured || DateTime.UtcNow - Started < Opening); // not again while scrolling
            _shape = new AlbumShape(Tracks.Select(t => (Math.Max(0.1, t.Track.Duration.TotalSeconds), t.Heights)).ToList(), rises);
            OnPropertyChanged(nameof(Shape));
        }
    }
}
