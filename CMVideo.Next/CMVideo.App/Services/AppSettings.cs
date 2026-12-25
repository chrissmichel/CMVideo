using System.Text.Json;
using CMVideo.App.Skinning;

namespace CMVideo.App.Services;

/// <summary>Everything the app remembers between runs, kept in settings.json.</summary>
public sealed class AppSettings
{
    /// <summary>The library's skin.</summary>
    public string Skin { get; set; } = "Album";

    /// <summary>The player's skin. Null until the user picks one: then the library skin suggests it.</summary>
    public string? PlayerSkin { get; set; }

    public double Zoom { get; set; } = 1;
    public string Background { get; set; } = "Landscape";
    public double Volume { get; set; } = 0.7;
    public string StartPage { get; set; } = "Music";
    public bool LookUpArtists { get; set; } = true;
    public bool LookUpLyrics { get; set; } = true;
    public bool PreviousRestartsSong { get; set; } = true;

    /// <summary>Windows' id of the sound device, or null for the default one.</summary>
    public string? OutputDevice { get; set; }

    // How the live colors behave. See Appearance.
    public bool UseOneColor { get; set; }
    public string OneColor { get; set; } = "Stone";
    public bool Dark { get; set; }
    public bool FullColorWhileBrowsing { get; set; }
    public bool Calm { get; set; }
    public AlbumColor? LastColor { get; set; }

    /// <summary>Which default look this file has seen. Raise LatestLook to give everyone a new default, once.</summary>
    public int Look { get; set; }
    private const int LatestLook = 1;

    /// <summary>The folders to scan. Null until the user changes them: then it is Music and Videos.</summary>
    public List<string>? Folders { get; set; }

    public static AppSettings Load(string path)
    {
        var settings = Read(path);
        if (settings.Look < LatestLook)
        {
            var fresh = new AppSettings();
            (settings.Skin, settings.PlayerSkin, settings.Background, settings.Look) = (fresh.Skin, fresh.PlayerSkin, fresh.Background, LatestLook);
        }
        return settings;
    }

    private static AppSettings Read(string path)
    {
        try
        {
            if (File.Exists(path))
                return JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(path)) ?? new AppSettings();
        }
        catch (Exception e) when (e is JsonException or IOException)
        {
            System.Diagnostics.Debug.WriteLine($"Settings could not be read, using defaults: {e.Message}");
        }
        return new AppSettings();
    }

    public void Save(string path)
    {
        // Write beside the old file and swap, so a crash can't leave half a file.
        string temp = path + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
        File.Move(temp, path, overwrite: true);
    }
}
