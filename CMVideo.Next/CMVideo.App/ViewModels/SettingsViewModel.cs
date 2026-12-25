using Avalonia.Media;
using Avalonia.Media.Immutable;
using CMVideo.App.Playback;
using CMVideo.App.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace CMVideo.App.ViewModels;

public sealed record Shortcut(string Keys, string Action);

/// <summary>An album offered on the Appearance page, with the colors it gives the app.</summary>
public sealed record AlbumTile(AlbumRow Album, IReadOnlyList<IBrush> Colors);

/// <summary>
/// The settings page. To add a section, add its name to Sections and a panel with the same
/// name to SettingsView. Every change applies at once; there is nothing to confirm.
/// </summary>
public sealed partial class SettingsViewModel : ObservableObject
{
    private readonly AppServices _services;

    [ObservableProperty] private string _section = "General";
    [ObservableProperty] private IReadOnlyList<string> _folders = [];
    [ObservableProperty] private IReadOnlyList<OutputDevice> _outputs = [OutputDevice.Default];
    [ObservableProperty] private OutputDevice? _output = OutputDevice.Default;
    [ObservableProperty] private IReadOnlyList<AlbumTile> _tiles = [];

    public SettingsViewModel(AppServices services, MainViewModel main)
    {
        (_services, Main) = (services, main);
        ShowFolders();
        services.Appearance.PropertyChanged += (_, e) => { if (string.IsNullOrEmpty(e.PropertyName) && main.IsSettings) _ = ShowTilesAsync(); };
    }

    public MainViewModel Main { get; }

    public IReadOnlyList<string> Sections { get; } = ["General", "Appearance", "Library", "Sound", "Shortcuts", "About"];
    public IReadOnlyList<string> StartPages { get; } = ["Music", "Now Playing", "Videos"];

    public IReadOnlyList<Shortcut> Shortcuts { get; } =
    [
        new("Space", "Play or pause"),
        new("Ctrl + Right", "Next song"),
        new("Ctrl + Left", "Previous song"),
        new("Enter", "Play the selected song"),
        new("Ctrl + wheel", "Zoom in or out"),
        new("Ctrl + 0", "Reset zoom"),
        new("Ctrl + F", "Search"),
        new("Ctrl + M", "Mute"),
        new("F11", "Full screen"),
        new("Escape", "Go back"),
        new("Ctrl + ,", "Open or close settings"),
    ];

    public string Version => $"Version {typeof(SettingsViewModel).Assembly.GetName().Version?.ToString(3)}";

    public string StartPage
    {
        get => _services.Settings.StartPage;
        set { if (value is not null) _services.Settings.StartPage = value; }
    }

    public bool LookUpArtists
    {
        get => _services.Settings.LookUpArtists;
        set
        {
            _services.Settings.LookUpArtists = value;
            _ = Main.NowPlaying.ShowAsync(Main.Player.CurrentTrack); // show or hide the biography right away
        }
    }

    public bool LookUpLyrics
    {
        get => _services.Settings.LookUpLyrics;
        set
        {
            _services.Settings.LookUpLyrics = value;
            Main.NowPlaying.Lyrics.Refresh();
        }
    }

    public bool PreviousRestartsSong
    {
        get => _services.Settings.PreviousRestartsSong;
        set => _services.Settings.PreviousRestartsSong = value;
    }

    /// <summary>Headphones and speakers come and go, so look each time the page opens.</summary>
    public async Task RefreshAsync()
    {
        ShowFolders();
        _ = ShowTilesAsync();
        var found = await Task.Run(OutputDevice.FindAll);
        string? chosen = _services.Settings.OutputDevice;
        if (chosen is not null && found.All(d => d.Id != chosen)) found = [.. found, new OutputDevice(chosen, "Not connected (using the Windows default)")];
        Outputs = found;
        Output = found.First(d => d.Id == chosen);
    }

    /// <summary>Plays an album from the Appearance page, to see its colors.</summary>
    [RelayCommand]
    private void PlayTile(AlbumTile tile) => Main.Player.PlayTracks(tile.Album.Album.Tracks, 0);

    /// <summary>The first few albums that have a cover, each with the colors it would give.</summary>
    private async Task ShowTilesAsync()
    {
        const int most = 5, look = 40;
        var tiles = new List<AlbumTile>();
        foreach (var album in Main.Library.AllAlbums.Take(look))
        {
            if (tiles.Count == most) break;
            if (await _services.CoverColors.GetAsync(album.Album.Tracks[0]) is not { } color) continue;
            var set = _services.Appearance.ColorsFor(color);
            tiles.Add(new AlbumTile(album, new[] { set.Ground, set.Light, set.Quiet, set.Ink }.Select(c => (IBrush)new ImmutableSolidColorBrush(c)).ToList()));
        }
        Tiles = tiles;
    }

    [RelayCommand]
    private async Task RemoveFolder(string folder)
    {
        await Main.RemoveFolderAsync(folder);
        ShowFolders();
    }

    [RelayCommand]
    private Task Rescan() => Main.RescanAsync();

    public void ShowFolders() => Folders = _services.Folders;

    partial void OnOutputChanged(OutputDevice? value)
    {
        if (value is null || value.Id == _services.Settings.OutputDevice) return; // the list was only refreshed
        _services.Settings.OutputDevice = value.Id;
        _services.Audio.UseDevice(value.Id);
    }
}
