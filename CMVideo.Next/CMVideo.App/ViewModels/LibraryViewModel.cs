using System.Collections.ObjectModel;
using CMVideo.App.Services;
using CMVideo.Core.Library;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace CMVideo.App.ViewModels;

/// <summary>A row of the cover wall. Columns is how many covers fit, also when this row has fewer.</summary>
public sealed record CoverLine(IReadOnlyList<AlbumRow> Albums, int Columns);

/// <summary>The line below the albums that says what was left out, and offers to change that.</summary>
public sealed record HiddenNote(string Text, string Action);

/// <summary>A part of the heading, such as Music > Yoshiko Sai. Choosing it goes there.</summary>
public sealed record Crumb(string Label, SidebarItem Target, bool IsFirst, bool IsLast);

/// <summary>The Music page: a sidebar of folders, artists and genres, and the albums that match it.</summary>
public sealed partial class LibraryViewModel(AppServices services, PlayerViewModel player) : ObservableObject
{
    public const string AsList = "List", AsCovers = "Covers";

    private static readonly SidebarItem AllMusic = new(SidebarKind.AllMusic, "All music");
    private static readonly StringComparer Names = StringComparer.CurrentCultureIgnoreCase;
    private static readonly StringComparer Paths = StringComparer.OrdinalIgnoreCase;

    private readonly HashSet<string> _openFolders = new(Paths);
    private Dictionary<string, SortedSet<string>> _subfolders = new(Paths);
    private IReadOnlyList<Track> _scanned = [], _short = [];
    private IReadOnlyList<AlbumRow> _allAlbums = [];
    private AlbumRow? _current;
    private HiddenNote? _note;
    private bool _isLoaded;

    [ObservableProperty] private SidebarItem? _selectedSidebarItem = AllMusic;
    [ObservableProperty] private IReadOnlyList<AlbumRow> _albums = [];

    /// <summary>What the page lists: albums, or lines of covers, and a note at the end when something is hidden.</summary>
    [ObservableProperty] private IReadOnlyList<object> _rows = [];
    [ObservableProperty] private IReadOnlyList<Crumb> _crumbs = [];
    [ObservableProperty] private string _searchText = "";
    [ObservableProperty] private string _statusText = "Loading your library...";
    [ObservableProperty] private bool _hasNoMusic;
    [ObservableProperty] private int _coverColumns = 5;

    public ObservableCollection<SidebarItem> Sidebar { get; } = [AllMusic];

    public int AlbumCount => _allAlbums.Count;
    public int SongCount => _allAlbums.Sum(a => a.Album.Tracks.Count);

    /// <summary>Every album, whatever the search and the sidebar say.</summary>
    public IReadOnlyList<AlbumRow> AllAlbums => _allAlbums;

    public IReadOnlyList<string> Layouts { get; } = [AsList, AsCovers];

    /// <summary>List or Covers.</summary>
    public string? Layout
    {
        get => services.Settings.AlbumLayout == AsCovers ? AsCovers : AsList;
        set
        {
            if (value is null || value == Layout) return; // a list reports null while it is being built
            services.Settings.AlbumLayout = value;
            OnPropertyChanged();
            UpdateRows();
        }
    }

    public AlbumSort Sort
    {
        get => services.Settings.AlbumSort;
        set
        {
            if (value == Sort) return;
            services.Settings.AlbumSort = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(SortText));
            Refresh();
        }
    }

    public static string NameOf(AlbumSort sort) => sort == AlbumSort.Added ? "Recently added" : sort.ToString();
    public string SortText => Sort == AlbumSort.Added ? NameOf(Sort) : "By " + NameOf(Sort).ToLowerInvariant();

    /// <summary>Shows what the last scan found.</summary>
    public void Show(IReadOnlyList<Track> scanned)
    {
        _scanned = scanned;
        _isLoaded = true;
        Refresh();
    }

    /// <summary>Applies the choices about folders, short sounds and order. Nothing is read from disk.</summary>
    public void Refresh()
    {
        if (!_isLoaded) return;
        var settings = services.Settings;
        var tracks = LibraryFilter.InFolders(_scanned, t => t.Path, services.Folders, settings.HiddenFolders).ToList();
        _short = tracks.Where(LibraryFilter.IsShortSound).ToList();
        if (settings.HideShortSounds) tracks = tracks.Where(t => !LibraryFilter.IsShortSound(t)).ToList();

        // Albums that stay the same keep their row, with the cover and the graph it has loaded.
        var before = _allAlbums.ToDictionary(a => (a.Album.Title, a.Album.Artist));
        _allAlbums = AlbumGrouping.Group(tracks, Sort)
            .Select(a => before.TryGetValue((a.Title, a.Artist), out var row) && row.Album.Tracks.SequenceEqual(a.Tracks) ? row : new AlbumRow(a, services)).ToList();

        FindSubfolders();
        UpdateSidebar();
        ApplyFilter();
        MarkCurrent(player.CurrentTrack);
    }

    /// <summary>Plays everything currently listed, starting with the given song.</summary>
    public void Play(TrackRow row)
    {
        var tracks = Albums.SelectMany(a => a.Tracks).Select(t => t.Track).ToList();
        player.PlayTracks(tracks, tracks.IndexOf(row.Track));
    }

    /// <summary>The songs a row of the sidebar stands for.</summary>
    public IReadOnlyList<Track> TracksOf(SidebarItem item) => _allAlbums.Where(a => Matches(item, a.Album)).SelectMany(a => a.Album.Tracks)
        .Where(t => !item.IsFolder || LibraryFilter.IsUnder(t.Path, item.Path!)).ToList();

    /// <summary>The song as the library knows it, for files that come from elsewhere.</summary>
    public Track? FindTrack(string path) => _scanned.FirstOrDefault(t => Paths.Equals(t.Path, path));

    /// <summary>The album this song belongs to.</summary>
    public AlbumRow? FindAlbum(Track? track) => track is null ? null : _allAlbums.FirstOrDefault(a => a.Tracks.Any(t => t.Track.Path == track.Path));

    public void MarkCurrent(Track? track)
    {
        _current?.MarkCurrent(null);
        _current = FindAlbum(track);
        _current?.MarkCurrent(track);
    }

    /// <summary>Moves the dark part of the playing album's graph.</summary>
    public void ShowPosition(double seconds) => _current?.ShowPosition(seconds);

    [RelayCommand]
    private void ToggleFolder(SidebarItem folder)
    {
        if (folder.Path is null || !folder.HasFolders) return;
        if (!_openFolders.Remove(folder.Path)) _openFolders.Add(folder.Path);
        // Closing a folder must not leave the choice on something out of sight.
        bool hidesChoice = !_openFolders.Contains(folder.Path) && SelectedSidebarItem is { IsFolder: true } chosen && LibraryFilter.IsUnder(chosen.Path!, folder.Path);
        if (hidesChoice) SelectedSidebarItem = folder;
        UpdateSidebar();
    }

    /// <summary>Opens the way to a folder and chooses it.</summary>
    public void SelectFolder(string path)
    {
        string? root = services.Folders.FirstOrDefault(f => Paths.Equals(f, path) || LibraryFilter.IsUnder(path, f));
        if (root is null) return;
        for (string? up = Path.GetDirectoryName(path); up is not null && (Paths.Equals(up, root) || LibraryFilter.IsUnder(up, root)); up = Path.GetDirectoryName(up)) _openFolders.Add(up);
        UpdateSidebar();
        if (Sidebar.FirstOrDefault(i => i.IsFolder && Paths.Equals(i.Path, path)) is { } item) SelectedSidebarItem = item;
    }

    [RelayCommand]
    private void GoTo(Crumb crumb)
    {
        if (crumb.Target.Path is { } path) SelectFolder(path);
        else SelectedSidebarItem = crumb.Target;
    }

    [RelayCommand]
    private void ToggleShortSounds()
    {
        services.Settings.HideShortSounds = !services.Settings.HideShortSounds;
        Refresh();
    }

    partial void OnSearchTextChanged(string value) => ApplyFilter();
    partial void OnCoverColumnsChanged(int value) => UpdateRows();

    partial void OnSelectedSidebarItemChanged(SidebarItem? oldValue, SidebarItem? newValue)
    {
        if (newValue is { IsHeading: true })
        {
            // The arrow keys land on a heading in passing: go on in the same direction.
            int heading = Sidebar.IndexOf(newValue), next = heading + (oldValue is not null && Sidebar.IndexOf(oldValue) > heading ? -1 : 1);
            SelectedSidebarItem = next >= 0 && next < Sidebar.Count && Sidebar[next].IsUsable ? Sidebar[next] : oldValue;
            return;
        }
        ApplyFilter();
    }

    private static bool Matches(SidebarItem? item, Album album) => item switch
    {
        { Kind: SidebarKind.Folder } => album.Tracks.Any(t => LibraryFilter.IsUnder(t.Path, item.Path!)),
        { Kind: SidebarKind.Artist } => Names.Equals(album.Artist, item.Label),
        { Kind: SidebarKind.Genre } => Names.Equals(album.Genre, item.Label),
        _ => true
    };

    private static bool Matches(SidebarItem? item, Track track) => item switch
    {
        { Kind: SidebarKind.Folder } => LibraryFilter.IsUnder(track.Path, item.Path!),
        { Kind: SidebarKind.Artist } => Names.Equals(track.Artist, item.Label),
        { Kind: SidebarKind.Genre } => Names.Equals(track.Genre, item.Label),
        _ => true
    };

    private void ApplyFilter()
    {
        string search = SearchText.Trim();
        bool Has(string text) => text.Contains(search, StringComparison.CurrentCultureIgnoreCase);

        Albums = _allAlbums.Where(a => Matches(SelectedSidebarItem, a.Album))
            .Where(a => search.Length == 0 || Has(a.Album.Title) || Has(a.Album.Artist) || a.Album.Tracks.Any(t => Has(t.Title))).ToList();
        int sounds = _short.Count(t => Matches(SelectedSidebarItem, t) && (search.Length == 0 || Has(t.Title) || Has(t.Album) || Has(t.Artist)));
        bool hides = services.Settings.HideShortSounds;
        _note = sounds == 0 ? null
            : hides ? new HiddenNote(sounds == 1 ? "1 short sound is hidden." : $"{sounds:N0} short sounds are hidden.", "Show")
            : new HiddenNote("Sounds under 30 seconds are listed too.", "Hide them");

        if (!_isLoaded) return;
        HasNoMusic = _allAlbums.Count == 0 && _short.Count == 0;
        StatusText = Albums.Count > 0 ? ""
            : HasNoMusic ? "No music found yet. Add the folder where you keep your music."
            : search.Length > 0 ? "Nothing matches that search."
            : "There is no music here.";
        ShowCrumbs();
        UpdateRows();
    }

    private void UpdateRows()
    {
        IEnumerable<object> rows = Layout == AsCovers ? Albums.Chunk(Math.Max(1, CoverColumns)).Select(line => new CoverLine(line, CoverColumns)) : Albums;
        Rows = _note is null ? rows.ToList() : [.. rows, _note];
    }

    private void ShowCrumbs()
    {
        var chosen = SelectedSidebarItem ?? AllMusic;
        var way = new List<SidebarItem> { chosen };
        if (chosen.IsFolder)
        {
            for (string? up = Path.GetDirectoryName(chosen.Path); way[0].Depth > 0 && up is not null; up = Path.GetDirectoryName(up))
                way.Insert(0, new SidebarItem(SidebarKind.Folder, FolderName(up), up, way[0].Depth - 1));
        }
        const int most = 3; // the last ones say the most
        way = way.TakeLast(most).ToList();
        Crumbs = way.Select((item, i) => new Crumb(item.Label, item, i == 0, i == way.Count - 1)).ToList();
    }

    /// <summary>Which folders hold which, looking only at those with music to show.</summary>
    private void FindSubfolders()
    {
        _subfolders = new(Paths);
        foreach (string root in services.Folders)
        {
            foreach (string folder in _allAlbums.SelectMany(a => a.Album.Tracks).Where(t => LibraryFilter.IsUnder(t.Path, root)).Select(t => Path.GetDirectoryName(t.Path)!).Distinct(Paths))
            {
                for (string inner = folder; !Paths.Equals(inner, root) && Path.GetDirectoryName(inner) is { } outer; inner = outer)
                {
                    if (!_subfolders.TryGetValue(outer, out var inside)) _subfolders[outer] = inside = new(Names);
                    if (!inside.Add(inner)) break; // the way up from here is known
                }
            }
        }
    }

    public static string FolderName(string path) => Path.GetFileName(Path.TrimEndingDirectorySeparator(path)) is { Length: > 0 } name ? name : path;

    private void UpdateSidebar()
    {
        var items = new List<SidebarItem> { AllMusic, new(SidebarKind.Heading, SidebarItem.FoldersHeading) };
        foreach (string root in services.Folders) AddFolder(root, 0);
        AddGroup("Artists", SidebarKind.Artist, _allAlbums.Select(a => a.Album.Artist).Where(a => a != Track.UnknownArtist));
        AddGroup("Genres", SidebarKind.Genre, _allAlbums.Select(a => a.Album.Genre));

        // Only what changed is replaced, so the column stays where it was scrolled to.
        var chosen = SelectedSidebarItem;
        int same = 0, sameAtEnd = 0;
        while (same < Math.Min(items.Count, Sidebar.Count) && items[same].Means(Sidebar[same])) same++;
        while (sameAtEnd < Math.Min(items.Count, Sidebar.Count) - same && items[^(sameAtEnd + 1)].Means(Sidebar[^(sameAtEnd + 1)])) sameAtEnd++;
        for (int i = Sidebar.Count - sameAtEnd - 1; i >= same; i--) Sidebar.RemoveAt(i);
        for (int i = same; i < items.Count - sameAtEnd; i++) Sidebar.Insert(i, items[i]);
        for (int i = 0; i < items.Count; i++) (Sidebar[i].IsOpen, Sidebar[i].HasFolders) = (items[i].IsOpen, items[i].HasFolders);
        SelectedSidebarItem = Sidebar.FirstOrDefault(i => i.Means(chosen)) ?? AllMusic;

        void AddFolder(string path, int depth)
        {
            var inside = _subfolders.GetValueOrDefault(path);
            var item = new SidebarItem(SidebarKind.Folder, FolderName(path), path, depth) { HasFolders = inside is not null, IsOpen = inside is not null && _openFolders.Contains(path) };
            items.Add(item);
            if (!item.IsOpen) return;
            foreach (string folder in inside!) AddFolder(folder, depth + 1);
        }

        void AddGroup(string heading, SidebarKind kind, IEnumerable<string> names)
        {
            var found = names.Where(n => n.Length > 0).Distinct(Names).Order(Names).Select(n => new SidebarItem(kind, n)).ToList();
            if (found.Count == 0) return;
            items.Add(new SidebarItem(SidebarKind.Heading, heading));
            items.AddRange(found);
        }
    }
}
