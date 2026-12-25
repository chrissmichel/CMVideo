using CMVideo.App.Playback;
using CMVideo.App.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace CMVideo.App.ViewModels;

public sealed record Shortcut(string Keys, string Action);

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

    public SettingsViewModel(AppServices services, MainViewModel main)
    {
        (_services, Main) = (services, main);
        ShowFolders();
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
        new("F11", "Full screen"),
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

    public bool PreviousRestartsSong
    {
        get => _services.Settings.PreviousRestartsSong;
        set => _services.Settings.PreviousRestartsSong = value;
    }

    /// <summary>Headphones and speakers come and go, so look each time the page opens.</summary>
    public async Task RefreshAsync()
    {
        ShowFolders();
        var found = await Task.Run(OutputDevice.FindAll);
        string? chosen = _services.Settings.OutputDevice;
        if (chosen is not null && found.All(d => d.Id != chosen)) found = [.. found, new OutputDevice(chosen, "Not connected (using the Windows default)")];
        Outputs = found;
        Output = found.First(d => d.Id == chosen);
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
