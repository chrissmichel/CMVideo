using System;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using CMVideo.Models;

namespace CMVideo.Services
{
    /// <summary>
    /// Loads and saves <see cref="AppSettings"/> as JSON in %AppData%\CMVideo\settings.json.
    /// A corrupt or missing file falls back to defaults instead of failing.
    /// </summary>
    public static class SettingsService
    {
        private static readonly string SettingsPath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "CMVideo", "settings.json");

        private static AppSettings? _current;

        /// <summary>The settings instance shared by the whole app, so saves never clobber each other.</summary>
        public static AppSettings Current => _current ??= Load();

        private static readonly JsonSerializerOptions Options = new()
        {
            WriteIndented = true,
            Converters = { new JsonStringEnumConverter() }
        };

        public static AppSettings Load()
        {
            try
            {
                if (File.Exists(SettingsPath))
                    return JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(SettingsPath), Options) ?? new AppSettings();
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Failed to load settings: {ex.Message}");
            }

            return new AppSettings();
        }

        public static void Save(AppSettings settings)
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(SettingsPath)!);
                File.WriteAllText(SettingsPath, JsonSerializer.Serialize(settings, Options));
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Failed to save settings: {ex.Message}");
            }
        }
    }
}
