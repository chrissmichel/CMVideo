using CMVideo.App.Playback;
using CMVideo.App.Skinning;
using CMVideo.Core.Artists;
using CMVideo.Core.Library;
using CMVideo.Core.Lyrics;

namespace CMVideo.App.Services;

/// <summary>
/// Creates every long-lived object in one place. Tests pass their own folder, web client and player,
/// so they never touch the real library or the internet, and need no sound card.
/// </summary>
public sealed class AppServices : IDisposable
{
    private readonly string _settingsPath;

    public AppServices(string dataFolder, HttpClient? http = null, AudioPlayer? audio = null)
    {
        Audio = audio ?? new AudioPlayer();
        Directory.CreateDirectory(dataFolder);
        _settingsPath = Path.Combine(dataFolder, "settings.json");
        Settings = AppSettings.Load(_settingsPath);
        LastSong = new LastSongFile(Path.Combine(dataFolder, "last-song.json"));
        Shortcuts = new Shortcuts(Settings);
        Database = new AppDatabase(Path.Combine(dataFolder, "library.db"));
        Scanner = new LibraryScanner(Database);
        Covers = new CoverLoader(Path.Combine(dataFolder, "Covers"));
        CoverColors = new CoverColorService(Covers);
        Loudness = new LoudnessService(Database);
        Http = http ?? CreateHttpClient();
        Artists = new ArtistInfoService(Http, Database);
        Lyrics = new LyricsService(Http, Database);

        Audio.UseDevice(Settings.OutputDevice);

        string userSkins = Directory.CreateDirectory(Path.Combine(dataFolder, "Skins")).FullName;
        UserSkinFolder = userSkins;
        foreach (string part in new[] { "Library", "Player" }) Directory.CreateDirectory(Path.Combine(userSkins, part));
        Skins = new SkinManager(Path.Combine(AppContext.BaseDirectory, "Skins"), userSkins);
        Skins.Library.Select(Settings.Skin);
        Skins.Player.Select(Settings.PlayerSkin ?? Skins.Library.Current?.GoesWith);
        Appearance = new Appearance(Settings, Skins.Library);
    }

    public static string FindDataFolder()
    {
        string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        return MoveOldData(Path.Combine(local, "CMVideo.Next"), Path.Combine(local, "CMVideo"));
    }

    /// <summary>The app used to be called CMVideo.Next. Brings its library and settings along, once.</summary>
    /// <returns>The folder to use: the old one if it can't be moved, for example while it is in use.</returns>
    public static string MoveOldData(string old, string folder)
    {
        if (Directory.Exists(folder) || !Directory.Exists(old)) return folder;
        try
        {
            Directory.Move(old, folder);
            return folder;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return old;
        }
    }

    public AppSettings Settings { get; }
    public LastSongFile LastSong { get; }
    public Shortcuts Shortcuts { get; }
    public AppDatabase Database { get; }
    public LibraryScanner Scanner { get; }
    public CoverLoader Covers { get; }
    public CoverColorService CoverColors { get; }
    public LoudnessService Loudness { get; }
    public HttpClient Http { get; }
    public ArtistInfoService Artists { get; }
    public LyricsService Lyrics { get; }
    public SkinManager Skins { get; }
    public Appearance Appearance { get; }
    public string UserSkinFolder { get; }
    public AudioPlayer Audio { get; }
    public VideoPlayer Video { get; } = new();

    /// <summary>The folders to scan: the user's choice, or Music and Videos until they choose.</summary>
    public IReadOnlyList<string> Folders => Settings.Folders
        ?? [Environment.GetFolderPath(Environment.SpecialFolder.MyMusic), Environment.GetFolderPath(Environment.SpecialFolder.MyVideos)];

    /// <summary>Opens a folder in File Explorer, or the folder of a file with the file selected.</summary>
    public Action<string> ShowInExplorer { get; set; } = path => System.Diagnostics.Process.Start("explorer.exe", Directory.Exists(path) ? $"\"{path}\"" : $"/select,\"{path}\"")?.Dispose();

    public void SaveSettings() => Settings.Save(_settingsPath);

    private static HttpClient CreateHttpClient()
    {
        var http = new HttpClient { Timeout = TimeSpan.FromSeconds(20) };
        // MusicBrainz asks apps to identify themselves, ideally with a contact address.
        // Add yours here before sharing the app: "MediaLibraryPlayer/0.1 ( you@example.com )".
        http.DefaultRequestHeaders.UserAgent.ParseAdd("MediaLibraryPlayer/0.1");
        return http;
    }

    public void Dispose()
    {
        Audio.Dispose();
        Video.Dispose();
        Loudness.Dispose();
        Skins.Dispose();
        Http.Dispose();
    }
}
