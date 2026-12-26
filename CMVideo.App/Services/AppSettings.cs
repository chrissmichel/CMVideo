using System.Text.Json;
using System.Text.Json.Serialization;
using CMVideo.App.Skinning;
using CMVideo.Core.Library;

namespace CMVideo.App.Services;

/// <summary>The corner in screen pixels, and the size in the units of the window.</summary>
public sealed record MiniPlace(int X, int Y, double Width, double Height);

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

    /// <summary>Folders inside those that should stay out of sight.</summary>
    public List<string> HiddenFolders { get; set; } = [];

    /// <summary>Leaves samples and sound effects out of the library.</summary>
    public bool HideShortSounds { get; set; } = true;

    [JsonConverter(typeof(JsonStringEnumConverter<AlbumSort>))]
    public AlbumSort AlbumSort { get; set; }
    public string AlbumLayout { get; set; } = "List";

    /// <summary>Only the shortcuts the user changed, by action. Empty text means no keys. See Shortcuts.</summary>
    public Dictionary<string, string> Shortcuts { get; set; } = [];
    public bool InkMenus { get; set; }

    /// <summary>Where the mini player was last. Null until it has been moved or resized.</summary>
    public MiniPlace? Mini { get; set; }
    public bool MiniOnTop { get; set; } = true;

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
