using Avalonia.Media.Imaging;
using CMVideo.App.Services;
using CMVideo.Core.Library;
using CommunityToolkit.Mvvm.ComponentModel;

namespace CMVideo.App.ViewModels;

/// <summary>One line in a track list. Exists so the list can highlight the song that is playing.</summary>
public sealed partial class TrackRow(Track track) : ObservableObject
{
    [ObservableProperty] private bool _isCurrent;

    public Track Track => track;
    public string Number => track.Number > 0 ? track.Number.ToString() : "";
    public string Length => PlayerViewModel.Format(track.Duration.TotalSeconds);
}

/// <summary>An album and its songs. The cover loads when the album scrolls into view.</summary>
public sealed class AlbumRow(Album album, CoverLoader covers) : ObservableObject
{
    // Large covers add up, so only the most recently shown ones stay in memory.
    private const int CoversKept = 60;
    private static readonly LinkedList<AlbumRow> WithCover = new();

    private Bitmap? _cover;
    private bool _coverRequested;

    public Album Album => album;
    public IReadOnlyList<TrackRow> Tracks { get; } = album.Tracks.Select(t => new TrackRow(t)).ToList();
    public string Details => string.Join("   ·   ", new[] { album.Artist, album.Year > 0 ? album.Year.ToString() : "", album.Genre }.Where(x => x.Length > 0));
    public string Length => $"{Math.Max(1, Math.Round(album.Tracks.Sum(t => t.Duration.TotalMinutes))):0} min";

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

    private async Task LoadCoverAsync()
    {
        _cover = await covers.LoadThumbnailAsync(album.Tracks[0]);
        if (_cover is null) return;
        OnPropertyChanged(nameof(Cover));

        WithCover.AddLast(this);
        if (WithCover.Count <= CoversKept) return;
        var oldest = WithCover.First!.Value;
        WithCover.RemoveFirst();
        (oldest._cover, oldest._coverRequested) = (null, false); // loads again when next shown
    }
}

public enum SidebarKind { Heading, AllMusic, Artist, Genre }

public sealed record SidebarItem(SidebarKind Kind, string Label)
{
    public bool IsHeading => Kind == SidebarKind.Heading;
    public bool IsSelectable => !IsHeading;
}

/// <summary>The Music page: a sidebar of artists and genres, and the albums that match it.</summary>
public sealed partial class LibraryViewModel(AppServices services, PlayerViewModel player) : ObservableObject
{
    private static readonly SidebarItem AllMusic = new(SidebarKind.AllMusic, "All music");
    private IReadOnlyList<AlbumRow> _allAlbums = [];

    [ObservableProperty] private IReadOnlyList<SidebarItem> _sidebar = [AllMusic];
    [ObservableProperty] private SidebarItem? _selectedSidebarItem = AllMusic;
    [ObservableProperty] private IReadOnlyList<AlbumRow> _albums = [];
    [ObservableProperty] private string _searchText = "";
    [ObservableProperty] private string _statusText = "Loading your library...";
    [ObservableProperty] private bool _hasNoMusic;

    public int AlbumCount => _allAlbums.Count;
    public int SongCount => _allAlbums.Sum(a => a.Album.Tracks.Count);

    public void Show(IReadOnlyList<Album> albums)
    {
        _allAlbums = albums.Select(a => new AlbumRow(a, services.Covers)).ToList();

        var sidebar = new List<SidebarItem> { AllMusic };
        AddGroup("Artists", SidebarKind.Artist, albums.Select(a => a.Artist));
        AddGroup("Genres", SidebarKind.Genre, albums.Select(a => a.Genre));

        var selected = SelectedSidebarItem;
        Sidebar = sidebar;
        SelectedSidebarItem = sidebar.FirstOrDefault(i => i == selected) ?? AllMusic;
        ApplyFilter();

        void AddGroup(string heading, SidebarKind kind, IEnumerable<string> names)
        {
            var items = names.Where(n => n.Length > 0).Distinct(StringComparer.CurrentCultureIgnoreCase)
                .Order(StringComparer.CurrentCultureIgnoreCase).Select(n => new SidebarItem(kind, n)).ToList();
            if (items.Count == 0) return;
            sidebar.Add(new SidebarItem(SidebarKind.Heading, heading));
            sidebar.AddRange(items);
        }
    }

    /// <summary>Plays everything currently listed, starting with the given song.</summary>
    public void Play(TrackRow row)
    {
        var tracks = Albums.SelectMany(a => a.Tracks).Select(t => t.Track).ToList();
        player.PlayTracks(tracks, tracks.IndexOf(row.Track));
    }

    public void MarkCurrent(Track? track)
    {
        foreach (var row in _allAlbums.SelectMany(a => a.Tracks))
            row.IsCurrent = row.Track == track;
    }

    partial void OnSearchTextChanged(string value) => ApplyFilter();
    partial void OnSelectedSidebarItemChanged(SidebarItem? value) => ApplyFilter();

    private void ApplyFilter()
    {
        string search = SearchText.Trim();
        var ignoreCase = StringComparison.CurrentCultureIgnoreCase;

        Albums = _allAlbums
            .Where(a => SelectedSidebarItem switch
            {
                { Kind: SidebarKind.Artist } s => a.Album.Artist.Equals(s.Label, ignoreCase),
                { Kind: SidebarKind.Genre } s => a.Album.Genre.Equals(s.Label, ignoreCase),
                _ => true
            })
            .Where(a => search.Length == 0
                        || a.Album.Title.Contains(search, ignoreCase)
                        || a.Album.Artist.Contains(search, ignoreCase)
                        || a.Album.Tracks.Any(t => t.Title.Contains(search, ignoreCase)))
            .ToList();

        HasNoMusic = _allAlbums.Count == 0;
        StatusText = Albums.Count > 0 ? ""
            : _allAlbums.Count == 0 ? "No music found yet. Add the folder where you keep your music."
            : "Nothing matches your search.";
    }
}
