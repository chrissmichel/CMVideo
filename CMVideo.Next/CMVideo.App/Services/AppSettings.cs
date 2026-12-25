using System.Text.Json;

namespace CMVideo.App.Services;

/// <summary>Everything the app remembers between runs, kept in settings.json.</summary>
public sealed class AppSettings
{
    public string Skin { get; set; } = Skinning.SkinManager.DefaultSkin;
    public string Background { get; set; } = "Artwork";
    public double Volume { get; set; } = 0.7;
    public List<string> Folders { get; set; } = [];

    public static AppSettings Load(string path)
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
