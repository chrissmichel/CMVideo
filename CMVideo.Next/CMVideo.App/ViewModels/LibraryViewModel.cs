using CMVideo.App.Services;
using CMVideo.Core.Library;
using CommunityToolkit.Mvvm.ComponentModel;

namespace CMVideo.App.ViewModels;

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
    private AlbumRow? _current;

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
        _allAlbums = albums.Select(a => new AlbumRow(a, services)).ToList();
        _current = null;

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

    /// <summary>The album this song belongs to.</summary>
    public AlbumRow? FindAlbum(Track? track) => track is null ? null : _allAlbums.FirstOrDefault(a => a.Tracks.Any(t => t.Track == track));

    /// <summary>Every album, whatever the search and the sidebar say.</summary>
    public IReadOnlyList<AlbumRow> AllAlbums => _allAlbums;

    public void MarkCurrent(Track? track)
    {
        _current?.MarkCurrent(null);
        _current = FindAlbum(track);
        _current?.MarkCurrent(track);
    }

    /// <summary>Moves the dark part of the playing album's graph.</summary>
    public void ShowPosition(double seconds) => _current?.ShowPosition(seconds);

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
            : "Nothing matches that search.";
    }
}
