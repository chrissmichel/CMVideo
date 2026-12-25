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

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsMusic), nameof(IsNowPlaying), nameof(IsVideos), nameof(IsSettings), nameof(IsAlbum), nameof(ShowsLandscape), nameof(ShowsOtherNowPlaying))]
    private Page _page;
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
        Settings = new SettingsViewModel(services, this);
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
            if (e.PropertyName != nameof(NowPlaying.ShowsLandscape)) return;
            OnPropertyChanged(nameof(ShowsLandscape));
            OnPropertyChanged(nameof(ShowsOtherNowPlaying));
            UpdateForPage();
        };
        UpdateForPage();
    }

    public PlayerViewModel Player { get; }
    public LibraryViewModel Library { get; }
    public NowPlayingViewModel NowPlaying { get; }
    public AlbumPageViewModel AlbumPage { get; }
    public SettingsViewModel Settings { get; }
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
    public bool ShowsLandscape => IsNowPlaying && NowPlaying.ShowsLandscape;
    public bool ShowsOtherNowPlaying => IsNowPlaying && !NowPlaying.ShowsLandscape;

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
        if (oldValue == Page.Settings) _services.SaveSettings();
        UpdateForPage();
    }

    private void UpdateForPage()
    {
        Appearance.ShowPage(Page is Page.Music or Page.Videos or Page.Settings, IsAlbum ? _viewedColor : null);
        Player.IsSlim = ShowsLandscape; // the landscape is the seek bar there, so the player needs none
    }

    private async Task UseColorsOfAsync(Track track)
    {
        if (await _services.CoverColors.GetAsync(track) is { } color && Player.CurrentTrack == track) Appearance.ShowAlbum(color);
    }

    /// <summary>Shows the saved library at once, then looks for changes on disk.</summary>
    public async Task LoadAsync()
    {
        await ShowSavedLibraryAsync();
        await RescanAsync();
    }

    public async Task RescanAsync()
    {
        if (IsScanning)
        {
            _scanAgain = true; // the folders may have changed since that scan began
            return;
        }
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

    public Task AddFolderAsync(string folder) =>
        UseFoldersAsync(_services.Folders.Append(folder).Distinct(StringComparer.OrdinalIgnoreCase));

    /// <summary>Takes a folder's music and videos out of the library. The files stay where they are.</summary>
    public Task RemoveFolderAsync(string folder) => UseFoldersAsync(_services.Folders.Where(f => f != folder));

    private async Task UseFoldersAsync(IEnumerable<string> folders)
    {
        _services.Settings.Folders = folders.ToList();
        _services.SaveSettings();
        await RescanAsync();
    }

    public void PlayVideo(VideoFile video) => Player.PlayVideo(video);

    public void SaveSettings() => _services.SaveSettings();

    private async Task ShowSavedLibraryAsync()
    {
        var (snapshot, albums) = await Task.Run(() =>
        {
            var loaded = _services.Database.LoadLibrary();
            return (loaded, loaded.GetAlbums());
        });
        Library.Show(albums);
        Library.MarkCurrent(Player.CurrentTrack);
        if (_services.Settings.LastColor is null) _ = StartWithSomeColorAsync(albums);
        Videos = snapshot.Videos;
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
