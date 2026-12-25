using CMVideo.App.Services;
using CMVideo.App.Skinning;
using CMVideo.Core.Library;
using CommunityToolkit.Mvvm.ComponentModel;

namespace CMVideo.App.ViewModels;

public enum Page { Music, NowPlaying, Videos }

/// <summary>Connects the pages to the player and loads the library.</summary>
public sealed partial class MainViewModel : ObservableObject
{
    private readonly AppServices _services;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsMusic), nameof(IsNowPlaying), nameof(IsVideos))]
    private Page _page;
    [ObservableProperty] private bool _isScanning;
    [ObservableProperty] private IReadOnlyList<VideoFile> _videos = [];
    [ObservableProperty] private Skin? _selectedSkin;

    public MainViewModel(AppServices services)
    {
        _services = services;
        Player = new PlayerViewModel(services);
        Library = new LibraryViewModel(services, Player);
        NowPlaying = new NowPlayingViewModel(services, Player);
        _selectedSkin = services.Skins.Current;

        Player.CurrentTrackChanged += () =>
        {
            Library.MarkCurrent(Player.CurrentTrack);
            _ = NowPlaying.ShowAsync(Player.CurrentTrack);
        };
    }

    public PlayerViewModel Player { get; }
    public LibraryViewModel Library { get; }
    public NowPlayingViewModel NowPlaying { get; }
    public Playback.VideoPlayer VideoPlayer => _services.Video;
    public IReadOnlyList<Skin> Skins => _services.Skins.Skins;

    public bool IsMusic { get => Page == Page.Music; set { if (value) Page = Page.Music; } }
    public bool IsNowPlaying { get => Page == Page.NowPlaying; set { if (value) Page = Page.NowPlaying; } }
    public bool IsVideos { get => Page == Page.Videos; set { if (value) Page = Page.Videos; } }

    /// <summary>Shows the saved library at once, then looks for changes on disk.</summary>
    public async Task LoadAsync()
    {
        await ShowSavedLibraryAsync();
        await RescanAsync();
    }

    public async Task RescanAsync()
    {
        if (IsScanning) return;
        IsScanning = true;
        try
        {
            var folders = _services.Folders;
            if (await Task.Run(() => _services.Scanner.Scan(folders)))
                await ShowSavedLibraryAsync();
        }
        finally
        {
            IsScanning = false;
        }
    }

    public async Task AddFolderAsync(string folder)
    {
        // The first added folder joins the defaults instead of replacing them.
        _services.Settings.Folders = _services.Folders.Append(folder).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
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
        Videos = snapshot.Videos;
    }

    partial void OnSelectedSkinChanged(Skin? value)
    {
        if (value is null) return;
        _services.Skins.Apply(value.Name);
        _services.Settings.Skin = value.Name;
    }
}
