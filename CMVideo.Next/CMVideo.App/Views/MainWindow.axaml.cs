using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using CMVideo.App.Motion;
using CMVideo.App.ViewModels;

namespace CMVideo.App.Views;

public sealed partial class MainWindow : Window
{
    private const double FlightTime = 450, PageFade = 180;
    private readonly Tween _flight;
    private Rect _flightFrom, _flightTo;
    private Control? _landing, _openedFrom;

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
        AddHandler(KeyDownEvent, OnShortcut, RoutingStrategies.Tunnel);
        AddHandler(PointerWheelChangedEvent, OnWheel, RoutingStrategies.Tunnel);
    }

    private MainViewModel? Main => DataContext as MainViewModel;

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (Main is not { } main) return;
        PlayerBar.UseSkins(main.Skins.Player);
        main.Appearance.Window = this;
        main.PropertyChanged += OnMainChanged;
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
        bool typing = e.Source is TextBox;
        switch (e.Key)
        {
            case Key.F11: ToggleFullScreen(); break;
            case Key.Escape when WindowState == WindowState.FullScreen: ToggleFullScreen(); break;
            case Key.Escape when main.IsAlbum: CloseAlbum(); break;
            case Key.Escape when SearchBox.IsFocused: main.SearchText = ""; Pages.Focus(); break;
            case Key.F when e.KeyModifiers == KeyModifiers.Control && !main.IsAlbum: SearchBox.Focus(); SearchBox.SelectAll(); break;
            case Key.M when e.KeyModifiers == KeyModifiers.Control: main.Player.ToggleMuteCommand.Execute(null); break;
            case Key.Escape when main.IsSettings: main.ToggleSettingsCommand.Execute(null); break;
            case Key.OemComma when e.KeyModifiers.HasFlag(KeyModifiers.Control): main.ToggleSettingsCommand.Execute(null); break;
            case Key.OemPlus or Key.Add when e.KeyModifiers.HasFlag(KeyModifiers.Control): main.ZoomBy(1); break;
            case Key.OemMinus or Key.Subtract when e.KeyModifiers.HasFlag(KeyModifiers.Control): main.ZoomBy(-1); break;
            case Key.D0 or Key.NumPad0 when e.KeyModifiers.HasFlag(KeyModifiers.Control): main.ResetZoomCommand.Execute(null); break;
            case Key.Space when !typing && main.IsAlbum: main.AlbumPage.PlayPauseCommand.Execute(null); break;
            case Key.Space when !typing: main.Player.PlayPauseCommand.Execute(null); break;
            case Key.Right when e.KeyModifiers == KeyModifiers.Control && !typing: main.Player.NextCommand.Execute(null); break;
            case Key.Left when e.KeyModifiers == KeyModifiers.Control && !typing: main.Player.PreviousCommand.Execute(null); break;
            default: return;
        }
        e.Handled = true;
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
            await main.AddFolderAsync(path);
    }
}
