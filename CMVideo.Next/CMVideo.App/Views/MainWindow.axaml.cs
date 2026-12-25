using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using CMVideo.App.Motion;
using CMVideo.App.Services;
using CMVideo.App.ViewModels;

namespace CMVideo.App.Views;

public sealed partial class MainWindow : Window
{
    private const double FlightTime = 450, PageFade = 180;
    private readonly Tween _flight;
    private Rect _flightFrom, _flightTo;
    private Control? _landing, _openedFrom;
    private readonly Tween _note;
    private double _noteShown, _noteFrom;

    public MainWindow()
    {
        InitializeComponent();
        TopBar.PointerPressed += (_, e) => MoveWindow(e);
        TopBar.SizeChanged += (_, _) => FitSearch();
        _flight = new Tween(this, t =>
        {
            Canvas.SetLeft(Flyer, _flightFrom.X + (_flightTo.X - _flightFrom.X) * t);
            Canvas.SetTop(Flyer, _flightFrom.Y + (_flightTo.Y - _flightFrom.Y) * t);
            Flyer.Width = _flightFrom.Width + (_flightTo.Width - _flightFrom.Width) * t;
            Flyer.Height = _flightFrom.Height + (_flightTo.Height - _flightFrom.Height) * t;
        });
        _note = new Tween(this, t => PoseNote(_noteFrom + ((Main?.Note.IsShown == true ? 1 : 0) - _noteFrom) * t));
        Menus = new Menus(this);
        AddHandler(KeyDownEvent, OnShortcut, RoutingStrategies.Tunnel);
        AddHandler(PointerWheelChangedEvent, OnWheel, RoutingStrategies.Tunnel);
    }

    public Menus Menus { get; }

    private MainViewModel? Main => DataContext as MainViewModel;

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (Main is not { } main) return;
        PlayerBar.UseSkins(main.Skins.Player);
        main.Appearance.Window = this;
        main.PropertyChanged += OnMainChanged;
        main.Note.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(NoteViewModel.IsShown)) MoveNote(main.Note.IsShown); };
        DragDrop.SetAllowDrop(this, true);
        DragDrop.AddDragOverHandler(this, OnDragOver);
        DragDrop.AddDragLeaveHandler(this, (_, _) => main.Note.Hide());
        DragDrop.AddDropHandler(this, OnDrop);
        main.Appearance.PropertyChanged += (_, _) => ShowMotion();
        ShowMotion();
    }

    /// <summary>Tells the styles whether things may move.</summary>
    private void ShowMotion() => Classes.Set("moving", !Motions.IsCalm);

    private void OnMainChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(MainViewModel.Page) || Main is not { } main) return;
        if (main.IsAlbum) return; // has its own entrance
        if (Pages.Children.FirstOrDefault(p => p.IsVisible) is { } page) Motions.Show(page, PageFade);
    }

    /// <summary>The note comes up from the player and goes back the same way.</summary>
    private void MoveNote(bool shows)
    {
        _noteFrom = _noteShown;
        NoteBlock.IsVisible = true;
        _note.Start(shows ? 200 : 140, Motions.Out, done: () => NoteBlock.IsVisible = shows);
    }

    private void PoseNote(double shown)
    {
        _noteShown = NoteBlock.Opacity = shown;
        NoteBlock.RenderTransform = shown < 1 && !Motions.IsCalm ? new Avalonia.Media.TranslateTransform(0, 10 * (1 - shown)) : null;
    }

    private static IReadOnlyList<string> PathsIn(DragEventArgs e) => e.DataTransfer.TryGetFiles()?.Select(f => f.TryGetLocalPath()).OfType<string>().ToList() ?? [];

    private void OnDragOver(object? sender, DragEventArgs e)
    {
        var paths = PathsIn(e);
        e.DragEffects = paths.Count > 0 ? DragDropEffects.Copy : DragDropEffects.None;
        if (paths.Count > 0) Main?.Note.Show(paths.All(Directory.Exists) ? "Drop to add to your library" : "Drop to play", lasts: true);
    }

    private async void OnDrop(object? sender, DragEventArgs e)
    {
        Main?.Note.Hide();
        if (PathsIn(e) is { Count: > 0 } paths && Main is { } main) await main.OpenAsync(paths);
    }

    /// <summary>Goes to the lyrics of the song that is playing.</summary>
    public void ShowLyrics()
    {
        if (Main is not { } main) return;
        if (main.IsAlbum) CloseAlbum();
        main.NowPlaying.SongLook ??= NowPlayingViewModel.Landscape; // visualizations have no lyrics
        main.Page = ViewModels.Page.NowPlaying;
        SongPage.ShowLyrics();
    }

    /// <summary>Opens an album, its cover flying from the library if it can be seen there.</summary>
    public async Task OpenAlbumAsync(AlbumRow album)
    {
        if (LibraryPage.FindCover(album) is { } cover)
        {
            await OpenAlbumAsync(album, cover);
            return;
        }
        if (Main is not { } main) return;
        await main.OpenAlbumCommand.ExecuteAsync(album);
        _openedFrom = null;
        AlbumPage.Enter();
    }

    /// <summary>Starts moving the window, or maximizes it on a double click.</summary>
    public void MoveWindow(PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        if (e.ClickCount == 2) ToggleMaximized();
        else BeginMoveDrag(e);
    }

    /// <summary>Keeps the search in the middle, and gives way to the tabs in a narrow window.</summary>
    private void FitSearch()
    {
        const double besideIt = 280;
        SearchBox.Width = Math.Clamp(TopBar.Bounds.Width - 2 * besideIt, 160, 440);
        ScanNote.Opacity = TopBar.Bounds.Width > 1080 ? 1 : 0; // no room for it otherwise
    }

    /// <summary>Opens an album, its cover flying from where it was clicked. Null means the one that is playing.</summary>
    public async Task OpenAlbumAsync(AlbumRow? album, Control cover)
    {
        if (Main is not { } main) return;
        var from = PlaceOf(cover);
        if (album is null) await main.OpenPlayingAlbumCommand.ExecuteAsync(null);
        else await main.OpenAlbumCommand.ExecuteAsync(album);
        if (!main.IsAlbum) return;
        _openedFrom = cover;
        AlbumPage.Enter();
        Fly(from, AlbumPage.Hero, main);
    }

    /// <summary>Returns to the page the album was opened from, the cover flying back to its place.</summary>
    public void CloseAlbum()
    {
        if (Main is not { IsAlbum: true } main) return;
        var from = PlaceOf(AlbumPage.Hero);
        var album = main.AlbumPage.Album;
        var picture = main.AlbumPage.Cover;
        main.CloseAlbumCommand.Execute(null);
        // Lists reuse their rows, so look the cover up again instead of trusting the control that was clicked.
        var home = main.IsMusic && album is not null ? LibraryPage.FindCover(album) ?? _openedFrom : _openedFrom;
        if (home is not null) Fly(from, home, main, picture);
        main.AlbumPage.Close();
    }

    private Rect? PlaceOf(Control control) =>
        control.IsEffectivelyVisible && control.TranslatePoint(default, this) is { } at ? new Rect(at, control.Bounds.Size) : null;

    private void Fly(Rect? from, Control to, MainViewModel main, Avalonia.Media.IImage? picture = null)
    {
        Land();
        UpdateLayout();
        picture ??= main.AlbumPage.Cover;
        if (Motions.IsCalm || picture is null || from is not { } start || PlaceOf(to) is not { } end || !end.Intersects(new Rect(Bounds.Size))) return;
        (_flightFrom, _flightTo, _landing) = (start, end, to);
        to.Opacity = 0; // the flying cover is the only one there is
        Flyer.Source = picture;
        (Flyer.Width, Flyer.Height) = (start.Width, start.Height);
        Canvas.SetLeft(Flyer, start.X);
        Canvas.SetTop(Flyer, start.Y);
        Flyer.IsVisible = true;
        _flight.Start(FlightTime, Motions.Travel, done: Land);
    }

    private void Land()
    {
        _flight.Stop();
        if (_landing is { } cover) cover.Opacity = 1;
        _landing = null;
        Flyer.IsVisible = false;
        Flyer.Source = null;
    }

    private void OnWheel(object? sender, PointerWheelEventArgs e)
    {
        if (!e.KeyModifiers.HasFlag(KeyModifiers.Control) || Main is not { } main) return;
        main.ZoomBy(e.Delta.Y);
        e.Handled = true;
    }

    /// <summary>Fills the screen with the current page and hides everything around it.</summary>
    public void ToggleFullScreen()
    {
        bool full = WindowState != WindowState.FullScreen;
        WindowState = full ? WindowState.FullScreen : WindowState.Normal;
        TopBar.IsVisible = PlayerBar.IsVisible = WindowButtons.IsVisible = !full;
    }

    private void OnShortcut(object? sender, KeyEventArgs e)
    {
        if (Main is not { } main) return;
        e.Handled = main.Settings.Press(e.Key, e.KeyModifiers) || (Menus.IsOpen ? Menus.Press(e) : e.Key == Key.Escape ? GoBack(main) : DoShortcut(main, e));
    }

    private bool GoBack(MainViewModel main)
    {
        if (WindowState == WindowState.FullScreen) ToggleFullScreen();
        else if (main.IsAlbum) CloseAlbum();
        else if (SearchBox.IsFocused)
        {
            main.SearchText = "";
            Pages.Focus();
        }
        else if (main.IsSettings) main.ToggleSettingsCommand.Execute(null);
        else return false;
        return true;
    }

    private bool DoShortcut(MainViewModel main, KeyEventArgs e)
    {
        if (main.Shortcuts.Find(e.Key, e.KeyModifiers) is not { } action) return false;
        if (e.Source is TextBox && !Shortcuts.WorksWhileTyping(e.Key, e.KeyModifiers)) return false;
        if (e.Key == Key.Enter && e.KeyModifiers == KeyModifiers.None && e.Source is not ListBoxItem) return false; // Enter presses buttons
        switch (action)
        {
            case KeyAction.PlayPause when main.IsAlbum: main.AlbumPage.PlayPauseCommand.Execute(null); break;
            case KeyAction.PlayPause: main.Player.PlayPauseCommand.Execute(null); break;
            case KeyAction.NextSong: main.Player.NextCommand.Execute(null); break;
            case KeyAction.PreviousSong: main.Player.PreviousCommand.Execute(null); break;
            case KeyAction.LoopPart when main.Player.HasMedia: main.Player.Loop.PressCommand.Execute(null); break;
            case KeyAction.VolumeUp: ChangeVolume(0.04); break;
            case KeyAction.VolumeDown: ChangeVolume(-0.04); break;
            case KeyAction.Mute: main.Player.ToggleMuteCommand.Execute(null); break;
            case KeyAction.Search when main.IsAlbum: return false; // the search box is not on that page
            case KeyAction.Search: SearchBox.Focus(); SearchBox.SelectAll(); break;
            case KeyAction.OpenFile: _ = PickFilesAsync(); break;
            case KeyAction.AddFolder: _ = PickFolderAsync(); break;
            case KeyAction.Rescan: _ = main.RescanAsync(); break;
            case KeyAction.FullScreen: ToggleFullScreen(); break;
            case KeyAction.Settings: main.ToggleSettingsCommand.Execute(null); break;
            case KeyAction.ZoomIn: main.ZoomBy(1); break;
            case KeyAction.ZoomOut: main.ZoomBy(-1); break;
            case KeyAction.ResetZoom: main.ResetZoomCommand.Execute(null); break;
            default: return Menus.Do(action); // everything that is done to a song, an album or a folder
        }
        return true;
    }

    private void ToggleMaximized() =>
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;

    private void Minimize_Click(object? sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;
    private void Maximize_Click(object? sender, RoutedEventArgs e) => ToggleMaximized();
    private void Close_Click(object? sender, RoutedEventArgs e) => Close();

    /// <summary>Asks for a folder and adds it to the library.</summary>
    public async Task PickFolderAsync()
    {
        var picked = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = "Choose a folder of music or videos" });
        if (picked.Count > 0 && picked[0].TryGetLocalPath() is { } path && Main is { } main)
            await main.AddFoldersAsync([path]);
    }

    /// <summary>Asks for files and plays them, without adding them to the library.</summary>
    private async Task PickFilesAsync()
    {
        var picked = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions { Title = "Choose music or a video to play", AllowMultiple = true });
        if (picked.Select(f => f.TryGetLocalPath()).OfType<string>().ToList() is { Count: > 0 } paths && Main is { } main) await main.OpenAsync(paths);
    }

    private void ChangeVolume(double by)
    {
        if (Main is not { } main) return;
        main.Player.ChangeVolume(by);
        if (!main.IsAlbum && PlayerBar.IsVisible) PlayerBar.ShowVolume();
        else main.Note.Show($"Volume {main.Player.Volume:P0}"); // there is no player to show it on
    }
}
