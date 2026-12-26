using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Threading;
using CMVideo.App.Motion;
using CMVideo.App.Services;
using CMVideo.App.ViewModels;

namespace CMVideo.App.Views;

/// <summary>
/// The mini player. It takes the place of the main window, which waits unseen. Any part that isn't
/// a control moves the window, and it remembers where it was.
/// </summary>
public sealed partial class MiniWindow : Window
{
    private const double StripBelow = 200, Edge = 24;
    private readonly Tween _rise;
    private double _shown, _from;
    private bool _wantsControls, _isPlaced;

    public MiniWindow()
    {
        InitializeComponent();
        _rise = new Tween(this, t => Pose(_from + ((_wantsControls ? 1 : 0) - _from) * t));
        Root.SizeChanged += (_, e) =>
        {
            Fit(e.NewSize);
            Remember();
        };
        PositionChanged += (_, _) => Remember();
        Root.PointerEntered += (_, _) => ShowControls(true);
        Root.PointerExited += (_, _) => ShowControls(false);
        Root.PointerPressed += OnPressed;
        AddHandler(KeyDownEvent, OnKey, RoutingStrategies.Tunnel);
        PointerWheelChanged += (_, e) => ChangeVolume(Math.Sign(e.Delta.Y != 0 ? e.Delta.Y : e.Delta.X) * (e.KeyModifiers.HasFlag(KeyModifiers.Shift) ? 0.01 : 0.04));
        Classes.Set("moving", !Motions.IsCalm);
    }

    /// <summary>Closed with Alt+F4 or from the taskbar, rather than by going back.</summary>
    public event Action? Dismissed;

    private MainViewModel? Main => DataContext as MainViewModel;

    /// <summary>Opens where it was last, or in the lower right corner of the screen the app is on.</summary>
    public void Open(Window beside)
    {
        var last = Main?.MiniPlace;
        if (last is not null) (Width, Height) = (Math.Max(MinWidth, last.Width), Math.Max(MinHeight, last.Height));
        WindowStartupLocation = WindowStartupLocation.Manual;
        var spot = last is null ? default : new PixelPoint(last.X, last.Y);
        if (last is null || !Screens.All.Any(s => s.WorkingArea.Contains(spot + new PixelVector(40, 40))))
        {
            var screen = Screens.ScreenFromWindow(beside) ?? Screens.Primary;
            if (screen is not null) spot = screen.WorkingArea.BottomRight - PixelPoint.FromPoint(new Point(Width + Edge, Height + Edge), screen.Scaling);
        }
        Position = spot;
        Show();
        Position = spot;
        _isPlaced = true;
    }

    protected override void OnClosing(WindowClosingEventArgs e)
    {
        base.OnClosing(e);
        if (Main?.IsMini != true || e.CloseReason is WindowCloseReason.ApplicationShutdown or WindowCloseReason.OSShutdown) return;
        e.Cancel = true; // the main window comes back instead, and then closes this one
        Dispatcher.UIThread.Post(() => Dismissed?.Invoke());
    }

    private void Remember()
    {
        if (_isPlaced && Main is { IsMini: true } main) main.MiniPlace = new MiniPlace(Position.X, Position.Y, Width, Height);
    }

    private void Fit(Size size)
    {
        bool isStrip = size.Height < StripBelow;
        (Tall.IsVisible, Strip.IsVisible) = (!isStrip, isStrip);
        StripCover.Width = Math.Min(size.Height, size.Width * 0.3);
        Hills.Height = Math.Clamp(size.Height * 0.23, 60, 220);
    }

    private void OnPressed(object? sender, PointerPressedEventArgs e)
    {
        if (e.Handled || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        if (e.ClickCount == 2) Main?.ToggleMiniCommand.Execute(null);
        else BeginMoveDrag(e);
    }

    private void OnKey(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Tab) ShowControls(true); // the keyboard reaches what the pointer would show
        if (Main is not { } main || main.Shortcuts.Find(e.Key, e.KeyModifiers) is not { } action) return;
        e.Handled = true;
        if (action is KeyAction.VolumeUp or KeyAction.VolumeDown) ChangeVolume(action == KeyAction.VolumeUp ? 0.04 : -0.04);
        else e.Handled = main.DoInPlayer(action);
    }

    private void ChangeVolume(double by)
    {
        if (Main is not { } main || by == 0) return;
        main.Player.ChangeVolume(by);
        main.Note.Show($"Volume {main.Player.Volume:P0}");
    }

    private void ShowControls(bool shows)
    {
        if (shows == _wantsControls) return;
        (_wantsControls, _from) = (shows, _shown);
        Controls.IsVisible = StripBack.IsVisible = true;
        _rise.Start(shows ? 180 : 140, Motions.Out, done: () => Controls.IsVisible = StripBack.IsVisible = _wantsControls);
    }

    private void Pose(double shown)
    {
        _shown = Controls.Opacity = StripBack.Opacity = shown;
        Controls.RenderTransform = shown < 1 && !Motions.IsCalm ? new TranslateTransform(0, 14 * (1 - shown)) : null;
    }
}
