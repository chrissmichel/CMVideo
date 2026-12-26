using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using CMVideo.App.Motion;
using CMVideo.App.ViewModels;

namespace CMVideo.App.Views;

/// <summary>
/// The words of a song. Timed lines move by themselves, keeping the one being sung near the top.
/// Turning the wheel looks ahead or back; they follow the song again a few seconds later.
/// </summary>
public sealed partial class LyricsPanel : UserControl
{
    private const double GlideTime = 450, DragGlideTime = 120, LineAbove = 44, WheelStep = 88;
    private static readonly TimeSpan BrowsingTime = TimeSpan.FromSeconds(4);

    private readonly Tween _glide;
    private double _from, _to;
    private DateTime _browsedAt;

    public LyricsPanel()
    {
        InitializeComponent();
        _glide = new Tween(this, t => TimedScroll.Offset = new Vector(0, _from + (_to - _from) * t));
        TimedScroll.SizeChanged += (_, _) => Follow(glide: false);
        TimedLines.SizeChanged += (_, _) => Follow(glide: false);
        TimedScroll.AddHandler(PointerWheelChangedEvent, OnWheel, RoutingStrategies.Tunnel);
    }

    private LyricsViewModel? Lyrics => DataContext as LyricsViewModel;

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (Lyrics is not { } lyrics) return;
        lyrics.PropertyChanged += (_, change) =>
        {
            if (change.PropertyName == nameof(lyrics.CurrentLine)) Follow(glide: true);
            if (change.PropertyName == nameof(lyrics.Lines))
            {
                _browsedAt = default;
                PlainScroll.Offset = default;
                Dispatcher.UIThread.Post(() => Follow(glide: false), DispatcherPriority.Loaded); // once the new lines have their place
            }
        };
    }

    private void Follow(bool glide)
    {
        if (Lyrics is not { IsTimed: true } lyrics || DateTime.UtcNow - _browsedAt < BrowsingTime) return;
        var line = TimedLines.ContainerFromIndex(Math.Max(0, lyrics.CurrentLine));
        if (line is null || line.Bounds.Height == 0) return;
        MoveTo(line.Bounds.Y - LineAbove, !glide ? 0 : lyrics.IsBeingDragged ? DragGlideTime : GlideTime);
    }

    private void OnWheel(object? sender, PointerWheelEventArgs e)
    {
        if (e.KeyModifiers.HasFlag(KeyModifiers.Control)) return; // zooms
        _browsedAt = DateTime.UtcNow;
        MoveTo(_to - e.Delta.Y * WheelStep, 200);
        e.Handled = true;
    }

    private void MoveTo(double top, double milliseconds)
    {
        double height = TimedScroll.Bounds.Height;
        (_from, _to) = (TimedScroll.Offset.Y, Math.Clamp(top, 0, Math.Max(0, TimedLines.Bounds.Height - height)));
        _glide.Start(Motions.IsCalm ? 0 : milliseconds, Motions.Out);

        // A line cut through the middle looks like a mistake, so show only whole ones.
        for (int i = 0; i < TimedLines.ItemCount; i++)
            if (TimedLines.ContainerFromIndex(i) is { } line)
                line.Opacity = line.Bounds.Bottom - _to <= height + 1 ? 1 : 0;
    }

    private void Line_Click(object? sender, RoutedEventArgs e)
    {
        _browsedAt = default;
        if (sender is Button { DataContext: LyricRow row }) Lyrics?.JumpTo(row);
    }
}
