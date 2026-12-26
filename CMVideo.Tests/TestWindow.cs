using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;
using Avalonia.VisualTree;
using CMVideo.App.Services;
using CMVideo.App.ViewModels;
using CMVideo.App.Views;
using Microsoft.Data.Sqlite;
using Xunit;

[assembly: AssemblyFixture(typeof(CMVideo.Tests.InterfaceThread))]

namespace CMVideo.Tests;

/// <summary>Starts Avalonia before any test. The first thread to touch it owns it, and that must not be left to chance.</summary>
public sealed class InterfaceThread : IAsyncLifetime
{
    public async ValueTask InitializeAsync() => await TestWindow.StartAsync();
    public ValueTask DisposeAsync() => ValueTask.CompletedTask;
}

/// <summary>
/// Runs the real window off-screen with a small made-up library in a temporary folder, no
/// internet and the volume at zero.
/// </summary>
public sealed class TestWindow : IDisposable
{
    private static readonly Lazy<HeadlessUnitTestSession> Session = new(() => HeadlessUnitTestSession.StartNew(typeof(TestWindow), AvaloniaTestIsolationLevel.PerAssembly));

    // Found by name by the headless session.
    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<App.App>()
        .UseSkia().UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false });

    private readonly string _root = Directory.CreateTempSubdirectory("cmvideo-ui-").FullName;
    private readonly AppServices _services;

    private TestWindow(FakeWebHandler web)
    {
        string music = Directory.CreateDirectory(Path.Combine(_root, "music")).FullName;
        foreach (var (artist, album, genre, year, songs) in new[]
        {
            ("佐井好子", "密航", "Psychedelic Folk", 1976u, new[] { "鏡地獄", "春", "絹之道", "人のいない島", "漂流船" }),
            ("Test Band", "First Light", "Rock", 1999u, new[] { "Opening", "Second Song", "A Rather Long Song Title That Has To Be Shortened Somewhere Along The Way To Fit", "Last" }),
            ("Test Band", "Night Drive", "Electronic", 2004u, new[] { "Neon", "Motorway" }),
        })
        {
            string folder = Directory.CreateDirectory(Path.Combine(music, album)).FullName;
            for (int i = 0; i < songs.Length; i++)
            {
                string path = Path.Combine(folder, $"{i + 1}.wav");
                TestAudio.WriteWav(path, 3);
                using var file = TagLib.File.Create(path);
                (file.Tag.Title, file.Tag.Album, file.Tag.Year, file.Tag.Track) = (songs[i], album, year, (uint)i + 1);
                (file.Tag.Performers, file.Tag.Genres) = ([artist], [genre]);
                file.Save();
            }
        }

        TestAudio.WriteCover(Path.Combine(music, "Night Drive", "cover.png"));

        string data = Path.Combine(_root, "data");
        Directory.CreateDirectory(data);
        new AppSettings { Volume = 0, Folders = [music], HideShortSounds = false }.Save(Path.Combine(data, "settings.json"));
        _services = new AppServices(data, new HttpClient(web), SilentOutput.CreatePlayer());
        Application.Current!.Resources.MergedDictionaries.Add(_services.Skins.Library.Resources);
        Main = new MainViewModel(_services);
        Window = new MainWindow { DataContext = Main, Width = 1280, Height = 800 };
        Window.Show();
    }

    public MainViewModel Main { get; }
    public MainWindow Window { get; }
    public AppServices Services => _services;

    /// <summary>Waits for something that happens in the background, but not forever.</summary>
    public async Task Until(Func<bool> done, string what)
    {
        for (int i = 0; i < 150 && !done(); i++) await Settle(1);
        if (!done()) throw new TimeoutException($"This never happened: {what}");
    }

    internal static Task StartAsync() => Session.Value.Dispatch(() => { }, CancellationToken.None);

    public static Task Run(Func<TestWindow, Task> test, FakeWebHandler? web = null) => Session.Value.Dispatch(async () =>
    {
        using var window = new TestWindow(web ?? new FakeWebHandler());
        await window.Main.LoadAsync();
        await window.Settle();
        await test(window);
        return true;
    }, CancellationToken.None);

    /// <summary>Lets background work finish and draws a few frames.</summary>
    public async Task Settle(int frames = 10)
    {
        for (int i = 0; i < frames; i++)
        {
            await Task.Delay(30);
            Dispatcher.UIThread.RunJobs();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        }
    }

    public void UseSkins(string library, string player)
    {
        _services.Skins.Library.Select(library);
        _services.Skins.Player.Select(player);
    }

    /// <summary>The control with this name on the page being shown.</summary>
    public T Named<T>(string name) where T : Control =>
        Window.GetVisualDescendants().OfType<T>().First(c => c.Name == name && c.IsEffectivelyVisible);

    public Point Middle(Control c) => c.TranslatePoint(new Point(c.Bounds.Width / 2, c.Bounds.Height / 2), Window)!.Value;

    public void Click(Point at, int times = 1)
    {
        for (int i = 0; i < times; i++)
        {
            Window.MouseDown(at, Avalonia.Input.MouseButton.Left);
            Window.MouseUp(at, Avalonia.Input.MouseButton.Left);
        }
    }

    public Point Find(string text)
    {
        var block = Window.GetVisualDescendants().OfType<TextBlock>().First(t => t.Text == text && t.IsEffectivelyVisible);
        return block.TranslatePoint(new Point(5, 5), Window)!.Value;
    }

    /// <summary>Draws the window, which fails when something in it can't be drawn.</summary>
    public void Draw()
    {
        using var frame = Window.CaptureRenderedFrame() ?? throw new InvalidOperationException("Nothing was drawn.");
    }

    public void Dispose()
    {
        Window.Close();
        Application.Current!.Resources.MergedDictionaries.Remove(_services.Skins.Library.Resources);
        _services.Dispose();
        SqliteConnection.ClearAllPools();
        try { Directory.Delete(_root, recursive: true); }
        catch (IOException) { /* a cover may still be loading; the temp folder is cleaned later */ }
    }
}

public sealed class FakeWebHandler : HttpMessageHandler
{
    public Func<string, string?> Reply { get; set; } = _ => null;

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancel)
    {
        string? body = Reply(request.RequestUri!.AbsoluteUri);
        return Task.FromResult(new HttpResponseMessage(body is null ? System.Net.HttpStatusCode.NotFound : System.Net.HttpStatusCode.OK)
            { Content = new StringContent(body ?? "") });
    }
}
