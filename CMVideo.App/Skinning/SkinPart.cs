using System.Text.Json;
using Avalonia.Controls;
using CommunityToolkit.Mvvm.ComponentModel;

namespace CMVideo.App.Skinning;

/// <summary>
/// One part of the app that has its own skins, such as the library or the player. Parts know
/// nothing about each other, which is what lets any library skin be combined with any player skin.
/// </summary>
public sealed partial class SkinPart : ObservableObject
{
    private readonly string _defaultName;
    private readonly IReadOnlyList<string> _folders;

    [ObservableProperty] private IReadOnlyList<Skin> _skins = [];
    [ObservableProperty] private Skin? _current;

    public SkinPart(string name, string defaultName, IEnumerable<string> skinFolders)
    {
        (Name, _defaultName) = (name, defaultName);
        _folders = skinFolders.Select(f => Path.Combine(f, name)).ToList();
        Skins = FindSkins();
    }

    public string Name { get; }

    /// <summary>Put this in the Resources of the control that shows the part. Replaced as a whole, so views update once.</summary>
    public ResourceDictionary Resources { get; } = new();

    public void Select(string? name) => Current = Find(name) ?? Find(_defaultName) ?? Skins.FirstOrDefault();

    /// <summary>Reads the skin files again, for example after one was edited.</summary>
    public void Reload()
    {
        string? name = Current?.Name;
        var found = FindSkins();
        if (found.All(s => s.Name != name)) return; // half-typed file: keep the look until it is valid again
        Skins = found;
        Select(name);
    }

    partial void OnCurrentChanged(Skin? value)
    {
        if (value is null) return;
        var look = value.ToDictionary(Find(_defaultName) ?? value);
        if (Resources.MergedDictionaries.Count == 0) Resources.MergedDictionaries.Add(look);
        else Resources.MergedDictionaries[0] = look;
    }

    private Skin? Find(string? name) => Skins.FirstOrDefault(s => s.Name == name);

    private List<Skin> FindSkins()
    {
        var found = new List<Skin>();
        foreach (string file in _folders.Where(Directory.Exists).SelectMany(f => Directory.EnumerateFiles(f, "*.json", SearchOption.AllDirectories)))
        {
            try { found.Add(Skin.Load(file)); }
            catch (Exception e) when (e is JsonException or FormatException or IOException or InvalidOperationException or KeyNotFoundException or IndexOutOfRangeException)
            {
                System.Diagnostics.Debug.WriteLine($"Skipping skin {file}: {e.Message}");
            }
        }
        // A user's skin replaces a built-in one of the same name: their folder comes last.
        return found.GroupBy(s => s.Name).Select(g => g.Last()).OrderBy(s => s.Name).ToList();
    }
}
