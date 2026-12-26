using CMVideo.App.Services;
using CMVideo.App.Skinning;
using CMVideo.Core.Library;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace CMVideo.App.ViewModels;

public enum Page { Music, NowPlaying, Videos, Settings, Album }

/// <summary>Connects the pages to the player and loads the library.</summary>
public sealed partial class MainViewModel : ObservableObject
{
    private const double MinZoom = 0.7, MaxZoom = 2.2;
    private readonly AppServices _services;
    private Page _pageBeforeSettings, _pageBeforeAlbum;
    private AlbumColor? _viewedColor;
    private bool _scanAgain;
    private Task _scan = Task.CompletedTask;
    private LibrarySnapshot _snapshot = LibrarySnapshot.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsMusic), nameof(IsNowPlaying), nameof(IsVideos), nameof(IsSettings), nameof(IsAlbum), nameof(ShowsSong), nameof(ShowsVisualization))]
    private Page _page;
    /// <summary>The small window has taken the place of the large one.</summary>
    [ObservableProperty] private bool _isMini;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(LibrarySummary))] private bool _isScanning;
    [ObservableProperty] private IReadOnlyList<VideoFile> _videos = [];
    [ObservableProperty, NotifyPropertyChangedFor(nameof(ZoomSlider), nameof(ZoomText))] private double _zoom;

    public MainViewModel(AppServices services)
    {
        _services = services;
        Player = new PlayerViewModel(services);
        Library = new LibraryViewModel(services, Player);
        NowPlaying = new NowPlayingViewModel(services, Player);
        AlbumPage = new AlbumPageViewModel(services, Player);
        Queue = new QueueViewModel(services, Player, Note);
        Settings = new SettingsViewModel(services, this);
        Library.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(Library.Albums)) OnPropertyChanged(nameof(LibrarySummary)); };
        _page = services.Settings.StartPage switch { "Now Playing" => Page.NowPlaying, "Videos" => Page.Videos, _ => Page.Music };
        _zoom = Math.Clamp(services.Settings.Zoom, MinZoom, MaxZoom);

        // Remember each part's skin separately: changing one never changes the other.
        Skins.Library.PropertyChanged += (_, _) => { if (Skins.Library.Current is { } skin) services.Settings.Skin = skin.Name; };
        Skins.Player.PropertyChanged += (_, _) => { if (Skins.Player.Current is { } skin) services.Settings.PlayerSkin = skin.Name; };

        Player.CurrentTrackChanged += () =>
        {
            Library.MarkCurrent(Player.CurrentTrack);
            _ = NowPlaying.ShowAsync(Player.CurrentTrack);
            if (Player.CurrentTrack is { } track) _ = UseColorsOfAsync(track);
        };
        Player.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(Player.PositionSeconds)) Library.ShowPosition(Player.PositionSeconds);
        };
        NowPlaying.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName != nameof(NowPlaying.Background)) return;
            OnPropertyChanged(nameof(ShowsSong));
            OnPropertyChanged(nameof(ShowsVisualization));
            UpdateForPage();
        };
        UpdateForPage();
    }

    public PlayerViewModel Player { get; }
    public LibraryViewModel Library { get; }
    public NowPlayingViewModel NowPlaying { get; }
    public AlbumPageViewModel AlbumPage { get; }
    public SettingsViewModel Settings { get; }
    public QueueViewModel Queue { get; }
    public NoteViewModel Note { get; } = new();
    public Shortcuts Shortcuts => _services.Shortcuts;
    public Appearance Appearance => _services.Appearance;
    public Playback.VideoPlayer VideoPlayer => _services.Video;
    public SkinManager Skins => _services.Skins;
    public string UserSkinFolder => _services.UserSkinFolder;

    public string ZoomText => $"{Zoom * 100:0}%";

    /// <summary>The zoom as a slider position from 0 to 1.</summary>
    public double ZoomSlider => Math.Log(Zoom / MinZoom) / Math.Log(MaxZoom / MinZoom);

    /// <summary>One step is one notch of the mouse wheel.</summary>
    public void ZoomBy(double steps) => Zoom = Math.Clamp(Zoom * Math.Pow(1.1, steps), MinZoom, MaxZoom);

    [RelayCommand]
    private void ResetZoom() => Zoom = 1;

    [RelayCommand]
    private void SetZoomSlider(double position) => Zoom = MinZoom * Math.Pow(MaxZoom / MinZoom, position);

    public bool IsMusic { get => Page == Page.Music; set { if (value) Page = Page.Music; } }
    public bool IsNowPlaying { get => Page == Page.NowPlaying; set { if (value) Page = Page.NowPlaying; } }
    public bool IsVideos { get => Page == Page.Videos; set { if (value) Page = Page.Videos; } }

    public bool IsSettings => Page == Page.Settings;
    public bool IsAlbum => Page == Page.Album;
    public bool ShowsSong => IsNowPlaying && !ShowsVisualization;
    public bool ShowsVisualization => IsNowPlaying && NowPlaying.SelectedEffect is not null;

    /// <summary>The search box is on every page. Typing in it leads to the library.</summary>
    public string SearchText
    {
        get => Library.SearchText;
        set
        {
            if (value == Library.SearchText) return;
            Library.SearchText = value;
            if (value.Length > 0) Page = Page.Music;
            OnPropertyChanged();
        }
    }

    public string LibrarySummary => IsScanning ? "Checking for new files..."
        : $"{Library.SongCount} songs in {Library.AlbumCount} albums, and {Videos.Count} videos.";

    /// <summary>Opens the settings, or returns to the page they were opened from.</summary>
    [RelayCommand]
    private void ToggleSettings()
    {
        if (IsSettings)
        {
            Page = _pageBeforeSettings;
            return;
        }
        _pageBeforeSettings = Page;
        Page = Page.Settings;
        _ = Settings.RefreshAsync();
    }

    [RelayCommand]
    private async Task OpenAlbum(AlbumRow album)
    {
        if (!IsAlbum) _pageBeforeAlbum = Page;
        _viewedColor = await _services.CoverColors.GetAsync(album.Album.Tracks[0]);
        AlbumPage.Open(album);
        Page = Page.Album;
    }

    /// <summary>Opens the album of the song that is playing.</summary>
    [RelayCommand]
    private Task OpenPlayingAlbum() => Library.FindAlbum(Player.CurrentTrack) is { } album ? OpenAlbum(album) : Task.CompletedTask;

    [RelayCommand]
    private void CloseAlbum() => Page = _pageBeforeAlbum;

    [RelayCommand]
    private void OpenNowPlaying() => Page = Player.HasTrack ? Page.NowPlaying : Player.HasMedia ? Page.Videos : Page;

    partial void OnPageChanged(Page oldValue, Page newValue)
    {
        if (oldValue == Page.Settings)
        {
            Settings.StopListening();
            _services.SaveSettings();
        }
        UpdateForPage();
    }

    partial void OnIsMiniChanged(bool value) => UpdateForPage();

    [RelayCommand]
    private void ToggleMini() => IsMini = !IsMini;

    public MiniPlace? MiniPlace { get => _services.Settings.Mini; set => _services.Settings.Mini = value; }

    public bool IsMiniOnTop
    {
        get => _services.Settings.MiniOnTop;
        set
        {
            _services.Settings.MiniOnTop = value;
            OnPropertyChanged();
        }
    }

    /// <summary>The shortcuts that do the same in both windows.</summary>
    public bool DoInPlayer(KeyAction action)
    {
        switch (action)
        {
            case KeyAction.PlayPause when IsAlbum && !IsMini: AlbumPage.PlayPauseCommand.Execute(null); break;
            case KeyAction.PlayPause: Player.PlayPauseCommand.Execute(null); break;
            case KeyAction.NextSong: Player.NextCommand.Execute(null); break;
            case KeyAction.PreviousSong: Player.PreviousCommand.Execute(null); break;
            case KeyAction.LoopPart: if (Player.HasMedia) Player.Loop.PressCommand.Execute(null); break;
            case KeyAction.Mute: Player.ToggleMuteCommand.Execute(null); break;
            case KeyAction.MiniPlayer: ToggleMini(); break;
            default: return false;
        }
        return true;
    }

    private void UpdateForPage()
    {
        Appearance.ShowPage(!IsMini && Page is (Page.Music or Page.Videos or Page.Settings), IsAlbum && !IsMini ? _viewedColor : null);
        Player.IsSlim = IsNowPlaying && NowPlaying.ShowsLandscape; // the landscape is the seek bar there, so the player needs none
    }

    private async Task UseColorsOfAsync(Track track)
    {
        if (await _services.CoverColors.GetAsync(track) is { } color && Player.CurrentTrack == track) Appearance.ShowAlbum(color);
    }

    /// <summary>Shows the saved library at once, then looks for changes on disk.</summary>
    public async Task LoadAsync()
    {
        await ShowSavedLibraryAsync();
        await ShowLastSongAsync();
        await RescanAsync();
    }

    public Task RescanAsync()
    {
        if (!IsScanning) return _scan = ScanAsync();
        _scanAgain = true; // the folders may have changed since that scan began
        return _scan;
    }

    private async Task ScanAsync()
    {
        IsScanning = true;
        try
        {
            do
            {
                _scanAgain = false;
                var folders = _services.Folders;
                if (await Task.Run(() => _services.Scanner.Scan(folders)))
                    await ShowSavedLibraryAsync();
            } while (_scanAgain);
        }
        finally
        {
            IsScanning = false;
        }
    }

    /// <summary>Adds folders to the library, or brings them back when they were hidden.</summary>
    public async Task AddFoldersAsync(IReadOnlyList<string> folders)
    {
        static bool IsIn(string folder, string other) => folder.Equals(other, StringComparison.OrdinalIgnoreCase) || LibraryFilter.IsUnder(folder, other);
        folders = folders.Select(Path.TrimEndingDirectorySeparator).ToList();
        var fresh = folders.Where(f => !_services.Folders.Any(known => IsIn(f, known))).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        UseFolders(_services.Folders.Concat(fresh), _services.Settings.HiddenFolders.Where(h => !folders.Any(f => IsIn(f, h))));

        string what = folders.Count == 1 ? LibraryViewModel.FolderName(folders[0]) : $"{folders.Count} folders";
        if (fresh.Count > 0)
        {
            Note.Show($"Looking through {what}", lasts: true);
            await RescanAsync();
        }
        Library.SelectFolder(folders[0]);
        int songs = Library.AllAlbums.SelectMany(a => a.Album.Tracks).Count(t => folders.Any(f => LibraryFilter.IsUnder(t.Path, f)));
        int videos = Videos.Count(v => folders.Any(f => LibraryFilter.IsUnder(v.Path, f)));
        string found = string.Join(" and ", new[] { Count(songs, "song"), Count(videos, "video") }.Where((_, i) => (i == 0 ? songs : videos) > 0));
        Note.Show(fresh.Count == 0 ? $"{what} is in your library" : found.Length > 0 ? $"Added {what}: {found}" : $"Added {what}. No music or videos in it yet");
    }

    /// <summary>Takes a folder's music and videos out of the library. The files stay where they are.</summary>
    public void RemoveFolder(string folder) =>
        WithUndo($"Removed {LibraryViewModel.FolderName(folder)} from the library", () => UseFolders(_services.Folders.Where(f => f != folder), _services.Settings.HiddenFolders));

    /// <summary>Keeps a folder inside one of the library's folders out of sight.</summary>
    public void HideFolder(string folder) =>
        WithUndo($"{LibraryViewModel.FolderName(folder)} is hidden", () => UseFolders(_services.Settings.Folders, _services.Settings.HiddenFolders.Append(folder)));

    /// <summary>Only folders inside the library's own can be hidden. Those themselves can be removed.</summary>
    public bool CanHide(string folder) => _services.Folders.Any(f => LibraryFilter.IsUnder(folder, f));

    /// <summary>Shows a hidden folder again.</summary>
    public void ShowFolder(string folder) => UseFolders(_services.Settings.Folders, _services.Settings.HiddenFolders.Where(f => f != folder));

    /// <summary>
    /// What was scanned stays in the database until the next scan, so this takes no time and
    /// neither does undoing it.
    /// </summary>
    private void UseFolders(IEnumerable<string>? folders, IEnumerable<string> hidden)
    {
        (_services.Settings.Folders, _services.Settings.HiddenFolders) = (folders?.ToList(), hidden.Distinct(StringComparer.OrdinalIgnoreCase).ToList());
        _services.SaveSettings();
        ShowLibrary();
        Settings.ShowFolders();
    }

    private void WithUndo(string note, Action change)
    {
        var (folders, hidden) = (_services.Settings.Folders, _services.Settings.HiddenFolders);
        change();
        Note.Show(note, undo: () => UseFolders(folders, hidden));
    }

    public void PlayNext(IReadOnlyList<Track> tracks) => Enqueue(tracks, Player.PlayNext, "Plays next");
    public void AddToQueue(IReadOnlyList<Track> tracks) => Enqueue(tracks, Player.AddToQueue, "Added to queue");

    private void Enqueue(IReadOnlyList<Track> tracks, Action<IReadOnlyList<Track>> add, string note)
    {
        if (tracks.Count == 0) return;
        bool starts = Player.CurrentTrack is null;
        add(tracks);
        if (!starts) Note.Show($"{note}: {(tracks.Count == 1 ? tracks[0].Title : Count(tracks.Count, "song"))}");
    }

    private static string Count(int count, string what) => count == 1 ? $"1 {what}" : $"{count:N0} {what}s";

    /// <summary>Folders dropped on the window join the library. Files play right away and are not added to it.</summary>
    public async Task OpenAsync(IReadOnlyList<string> paths)
    {
        var folders = paths.Where(Directory.Exists).ToList();
        var songs = paths.Where(p => LibraryScanner.IsAudio(p) && File.Exists(p)).ToList();
        if (songs.Count > 0)
        {
            var known = songs.Select(Library.FindTrack).ToList();
            var tracks = await Task.Run(() => songs.Select((path, i) => known[i] ?? LibraryScanner.ReadTrack(new FileInfo(path))).ToList());
            Player.PlayTracks(tracks, 0);
        }
        else if (paths.FirstOrDefault(p => LibraryScanner.IsVideo(p) && File.Exists(p)) is { } video)
        {
            Page = Page.Videos;
            PlayVideo(new VideoFile(video, Path.GetFileNameWithoutExtension(video), new FileInfo(video).Length));
        }
        else if (folders.Count == 0)
        {
            Note.Show("CMVideo can't play that kind of file");
        }
        if (folders.Count > 0) await AddFoldersAsync(folders);
    }

    public void ShowInExplorer(string path) => _services.ShowInExplorer(path);

    public void PlayVideo(VideoFile video) => Player.PlayVideo(video);

    /// <summary>The app is about to close.</summary>
    public void SaveEverything()
    {
        _services.SaveSettings();
        Player.RememberAsync().Wait(TimeSpan.FromSeconds(2));
    }

    private async Task ShowLastSongAsync()
    {
        if (await Task.Run(_services.LastSong.Load) is not { Queue.Songs: { } songs } last) return;
        var tracks = await Task.Run(() =>
        {
            var known = _snapshot.Tracks.DistinctBy(t => t.Path, StringComparer.OrdinalIgnoreCase).ToDictionary(t => t.Path, StringComparer.OrdinalIgnoreCase);
            // Files that were dropped on the window are not in the library.
            return songs.Distinct().Select(path => (path, track: known.GetValueOrDefault(path) ?? (File.Exists(path) ? LibraryScanner.ReadTrack(new FileInfo(path)) : null)))
                .Where(s => s.track is not null).ToDictionary(s => s.path, s => s.track);
        });
        Player.Restore(last, tracks.GetValueOrDefault);
    }

    private async Task ShowSavedLibraryAsync()
    {
        _snapshot = await Task.Run(_services.Database.LoadLibrary);
        ShowLibrary();
        if (_services.Settings.LastColor is null) _ = StartWithSomeColorAsync(Library.AllAlbums.Select(a => a.Album).ToList());
    }

    private void ShowLibrary()
    {
        Library.Show(_snapshot.Tracks);
        Videos = LibraryFilter.InFolders(_snapshot.Videos, v => v.Path, _services.Folders, _services.Settings.HiddenFolders).ToList();
        OnPropertyChanged(nameof(LibrarySummary));
    }

    /// <summary>The very first time, before anything has played, borrow the color of the first cover there is.</summary>
    private async Task StartWithSomeColorAsync(IReadOnlyList<Album> albums)
    {
        foreach (var album in albums.Take(20))
        {
            var color = await _services.CoverColors.GetAsync(album.Tracks[0]);
            if (_services.Settings.LastColor is not null) return; // a song started meanwhile
            if (color is null) continue;
            Appearance.ShowAlbum(color);
            return;
        }
    }

    partial void OnZoomChanged(double value) => _services.Settings.Zoom = value;
}
