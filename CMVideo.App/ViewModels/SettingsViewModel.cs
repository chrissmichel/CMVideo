using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using CMVideo.App.Controls;
using CMVideo.App.Playback;
using CMVideo.App.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace CMVideo.App.ViewModels;

/// <summary>One action on the Shortcuts page.</summary>
public sealed partial class ShortcutRow(KeyActionInfo info) : ObservableObject
{
    [ObservableProperty, NotifyPropertyChangedFor(nameof(Text))] private string _keys = "";

    /// <summary>Waiting for the user to press the new keys.</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(Text))] private bool _isListening;

    public KeyAction Action => info.Action;
    public string Name => info.Name;
    public string Text => IsListening ? "Press the keys" : Keys.Length > 0 ? Keys : "None";
}

public sealed record ShortcutGroup(string Name, IReadOnlyList<ShortcutRow> Rows);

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
    [ObservableProperty, NotifyPropertyChangedFor(nameof(HidesFolders))] private IReadOnlyList<string> _hiddenFolders = [];
    [ObservableProperty] private IReadOnlyList<OutputDevice> _outputs = [OutputDevice.Default];
    [ObservableProperty] private OutputDevice? _output = OutputDevice.Default;
    [ObservableProperty] private IReadOnlyList<AlbumTile> _tiles = [];

    public SettingsViewModel(AppServices services, MainViewModel main)
    {
        (_services, Main) = (services, main);
        ShowFolders();
        ShowShortcuts();
        services.Appearance.PropertyChanged += (_, e) => { if (string.IsNullOrEmpty(e.PropertyName) && main.IsSettings) _ = ShowTilesAsync(); };
    }

    public MainViewModel Main { get; }
    public bool HidesFolders => HiddenFolders.Count > 0;

    public IReadOnlyList<string> Sections { get; } = ["General", "Appearance", "Library", "Sound", "Shortcuts", "About"];
    public IReadOnlyList<string> StartPages { get; } = ["Music", "Now Playing", "Videos"];

    public const string Paper = "Paper", Ink = "Ink";
    public IReadOnlyList<string> MenuLooks { get; } = [Paper, Ink];

    public string MenuLook
    {
        get => _services.Settings.InkMenus ? Ink : Paper;
        set { if (value is not null) _services.Settings.InkMenus = value == Ink; }
    }

    public IReadOnlyList<ShortcutGroup> Shortcuts { get; } = Services.Shortcuts.All.GroupBy(a => a.Group).Select(g => new ShortcutGroup(g.Key, g.Select(a => new ShortcutRow(a)).ToList())).ToList();

    /// <summary>These belong to the mouse or to Windows, so they always stay the same.</summary>
    public IReadOnlyList<KeyValuePair<string, string>> FixedShortcuts { get; } =
    [
        new("Go back", "Escape"),
        new("Open the right-click menu", "Menu key"),
        new("Change the volume", "Wheel over the player"),
        new("Zoom", "Ctrl+Wheel"),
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

    public bool HideShortSounds
    {
        get => _services.Settings.HideShortSounds;
        set { if (value != HideShortSounds) Main.Library.ToggleShortSoundsCommand.Execute(null); }
    }

    public Task RefreshAsync()
    {
        ShowFolders();
        OnPropertyChanged(nameof(HideShortSounds)); // the library can change it too
        _ = ShowTilesAsync();
        return FindOutputsAsync();
    }

    /// <summary>Headphones and speakers come and go, so look each time they are shown.</summary>
    public async Task FindOutputsAsync()
    {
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
    private void RemoveFolder(string folder) => Main.RemoveFolder(folder);

    [RelayCommand]
    private void ShowFolder(string folder) => Main.ShowFolder(folder);

    [RelayCommand]
    private Task Rescan() => Main.RescanAsync();

    public void ShowFolders() => (Folders, HiddenFolders) = (_services.Folders, _services.Settings.HiddenFolders.ToList());

    private IEnumerable<ShortcutRow> AllShortcuts => Shortcuts.SelectMany(g => g.Rows);

    private void ShowShortcuts()
    {
        foreach (var row in AllShortcuts) row.Keys = KeyText.Format(_services.Shortcuts[row.Action]);
    }

    [RelayCommand]
    private void Listen(ShortcutRow row)
    {
        StopListening();
        row.IsListening = true;
    }

    public void StopListening()
    {
        foreach (var row in AllShortcuts) row.IsListening = false;
    }

    [RelayCommand]
    private void ResetShortcuts()
    {
        var before = _services.Shortcuts.Remember();
        StopListening();
        _services.Shortcuts.Reset();
        ShowShortcuts();
        Main.Note.Show("The original shortcuts are back", undo: () => { before(); ShowShortcuts(); });
    }

    /// <summary>Takes the next keys for the shortcut that is being changed. False when none is.</summary>
    public bool Press(Key key, KeyModifiers modifiers)
    {
        if (AllShortcuts.FirstOrDefault(r => r.IsListening) is not { } row) return false;
        bool isHalfway = key is Key.None or Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt or Key.LeftShift or Key.RightShift or Key.LWin or Key.RWin
            or Key.System or Key.ImeProcessed or Key.DeadCharProcessed or Key.CapsLock or Key.NumLock;
        if (isHalfway) return true;
        if (key == Key.Escape)
        {
            StopListening();
            return true;
        }
        var keys = new KeyGesture(key, modifiers);
        bool movesAround = modifiers is KeyModifiers.None or KeyModifiers.Shift && key is Key.Tab or Key.Up or Key.Down or Key.Left or Key.Right or Key.Home or Key.End or Key.PageUp or Key.PageDown;
        bool isWindowsOwn = modifiers.HasFlag(KeyModifiers.Meta) || (modifiers.HasFlag(KeyModifiers.Alt) && key is Key.F4 or Key.Tab or Key.Space);
        if (movesAround || isWindowsOwn)
        {
            Main.Note.Show(movesAround ? $"{KeyText.Format(keys)} moves through lists. Try other keys" : "Windows uses those keys. Try others");
            return true;
        }

        var before = _services.Shortcuts.Remember();
        bool clears = key == Key.Back && modifiers == KeyModifiers.None;
        var loser = _services.Shortcuts.Set(row.Action, clears ? null : keys);
        StopListening();
        ShowShortcuts();
        if (AllShortcuts.FirstOrDefault(r => r.Action == loser) is { } other)
            Main.Note.Show($"{row.Keys} was used by \"{other.Name}\", which has no shortcut now", undo: () => { before(); ShowShortcuts(); });
        return true;
    }

    partial void OnSectionChanged(string value) => StopListening();

    partial void OnOutputChanged(OutputDevice? value)
    {
        if (value is null || value.Id == _services.Settings.OutputDevice) return; // the list was only refreshed
        _services.Settings.OutputDevice = value.Id;
        _services.Audio.UseDevice(value.Id);
    }
}
