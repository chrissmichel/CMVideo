using Avalonia;
using Avalonia.Styling;
using Avalonia.Threading;

namespace CMVideo.App.Skinning;

/// <summary>
/// Holds the skinnable parts and reloads them when a skin file is saved, so skins can be edited
/// while the app is running. To make another part skinnable, add a SkinPart here, a folder of
/// the same name under Skins, and give its Resources to the control that shows it.
/// </summary>
public sealed class SkinManager : IDisposable
{
    private readonly List<FileSystemWatcher> _watchers = [];

    public SkinManager(params string[] skinFolders)
    {
        Library = new SkinPart("Library", "Aero", skinFolders);
        Player = new SkinPart("Player", "Aero Orb", skinFolders);
        Library.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(SkinPart.Current) && Library.Current is { } skin && Application.Current is { } app)
                app.RequestedThemeVariant = skin.IsDark ? ThemeVariant.Dark : ThemeVariant.Light;
        };

        foreach (string folder in skinFolders.Where(Directory.Exists))
        {
            var watcher = new FileSystemWatcher(folder, "*.json") { IncludeSubdirectories = true, EnableRaisingEvents = true };
            watcher.Changed += (_, _) => Dispatcher.UIThread.Post(ReloadAll);
            watcher.Created += (_, _) => Dispatcher.UIThread.Post(ReloadAll);
            watcher.Renamed += (_, _) => Dispatcher.UIThread.Post(ReloadAll); // many editors save this way
            _watchers.Add(watcher);
        }
    }

    /// <summary>Navigation, lists and everything else that is not the player.</summary>
    public SkinPart Library { get; }

    /// <summary>The bar at the bottom.</summary>
    public SkinPart Player { get; }

    private void ReloadAll()
    {
        Library.Reload();
        Player.Reload();
    }

    public void Dispose() => _watchers.ForEach(w => w.Dispose());
}
