using System.Text.Json;
using Avalonia;
using Avalonia.Threading;

namespace CMVideo.App.Skinning;

/// <summary>
/// Finds skins, applies one, and applies it again whenever its file is saved, so a skin can be
/// edited while the app is running. Built-in skins sit beside the app; the user's own go in
/// the Skins folder of the app's data folder.
/// </summary>
public sealed class SkinManager : IDisposable
{
    public const string DefaultSkin = "Aero";
    private readonly string[] _folders;
    private readonly List<FileSystemWatcher> _watchers = [];

    public SkinManager(params string[] folders)
    {
        _folders = folders;
        Skins = FindSkins();
        foreach (string folder in folders.Where(Directory.Exists))
        {
            var watcher = new FileSystemWatcher(folder, "skin.json") { IncludeSubdirectories = true, EnableRaisingEvents = true };
            watcher.Changed += (_, e) => Dispatcher.UIThread.Post(() => ReloadIfCurrent(e.FullPath));
            _watchers.Add(watcher);
        }
    }

    public IReadOnlyList<Skin> Skins { get; private set; }
    public Skin? Current { get; private set; }

    public void Apply(string name)
    {
        var fallback = Skins.FirstOrDefault(s => s.Name == DefaultSkin) ?? Skins.FirstOrDefault();
        var skin = Skins.FirstOrDefault(s => s.Name == name) ?? fallback;
        if (skin is null || Application.Current is not { } app) return;

        foreach (var source in new[] { fallback!, skin }.Distinct())
        {
            foreach (var (key, brush) in source.Brushes) app.Resources[key] = brush;
            foreach (var (key, corner) in source.Corners) app.Resources[key] = corner;
            if (source.Font is { } font) app.Resources["SkinFont"] = font;
        }
        Current = skin;
    }

    private void ReloadIfCurrent(string path)
    {
        if (Current is null || !string.Equals(path, Current.FilePath, StringComparison.OrdinalIgnoreCase)) return;
        string name = Current.Name;
        Skins = FindSkins();
        if (Skins.Any(s => s.Name == name)) Apply(name); // a half-typed file is ignored until it is valid
    }

    private List<Skin> FindSkins()
    {
        var found = new List<Skin>();
        foreach (string file in _folders.Where(Directory.Exists).SelectMany(f => Directory.EnumerateFiles(f, "skin.json", SearchOption.AllDirectories)))
        {
            try { found.Add(Skin.Load(file)); }
            catch (Exception e) when (e is JsonException or FormatException or IOException or InvalidOperationException or KeyNotFoundException or IndexOutOfRangeException)
            {
                System.Diagnostics.Debug.WriteLine($"Skipping skin {file}: {e.Message}");
            }
        }
        return found.OrderBy(s => s.Name).ToList();
    }

    public void Dispose() => _watchers.ForEach(w => w.Dispose());
}
