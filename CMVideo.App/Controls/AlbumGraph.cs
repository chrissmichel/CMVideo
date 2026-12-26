using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using CMVideo.App.Motion;
using CMVideo.App.Playback;

namespace CMVideo.App.Controls;

/// <summary>What an AlbumGraph draws: each song's length in seconds, and its heights once they are known.</summary>
public sealed record AlbumShape(IReadOnlyList<(double Seconds, double[]? Heights)> Songs, bool Rises);

/// <summary>A whole album on one line, each song as wide as it is long. The part already played is dark.</summary>
public sealed class AlbumGraph : Control
{
    public static readonly StyledProperty<AlbumShape?> ShapeProperty = AvaloniaProperty.Register<AlbumGraph, AlbumShape?>(nameof(Shape));
    public static readonly StyledProperty<double> PlayedSecondsProperty = AvaloniaProperty.Register<AlbumGraph, double>(nameof(PlayedSeconds));
    public static readonly StyledProperty<IBrush?> QuietProperty = SongGraph.QuietProperty.AddOwner<AlbumGraph>();
    public static readonly StyledProperty<IBrush?> PlayedProperty = SongGraph.PlayedProperty.AddOwner<AlbumGraph>();
    private const double RiseTime = 600, Tallest = 0.92, PointGap = 2.3;

    private readonly Tween _rise;
    private double _risen = 1;
    private Geometry? _outline;
    private Size _outlineSize;

    static AlbumGraph() => AffectsRender<AlbumGraph>(PlayedSecondsProperty, QuietProperty, PlayedProperty);

    public AlbumGraph() => _rise = new Tween(this, t => { _risen = t; InvalidateVisual(); });

    public AlbumShape? Shape { get => GetValue(ShapeProperty); set => SetValue(ShapeProperty, value); }
    public double PlayedSeconds { get => GetValue(PlayedSecondsProperty); set => SetValue(PlayedSecondsProperty, value); }
    public IBrush? Quiet { get => GetValue(QuietProperty); set => SetValue(QuietProperty, value); }
    public IBrush? Played { get => GetValue(PlayedProperty); set => SetValue(PlayedProperty, value); }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property != ShapeProperty) return;
        _outline = null;
        _rise.Stop();
        _risen = 1;
        if (Shape is { Rises: true } && !Motions.IsCalm)
        {
            _risen = 0;
            _rise.Start(RiseTime, Motions.Out);
        }
        InvalidateVisual();
    }

    public override void Render(DrawingContext context)
    {
        var bounds = new Rect(Bounds.Size);
        if (Shape is not { Songs.Count: > 0 } shape || bounds.Width < 2 || bounds.Height < 2) return;
        double total = Math.Max(1, shape.Songs.Sum(s => s.Seconds));
        if (_outline is null || _outlineSize != bounds.Size) (_outline, _outlineSize) = (Outline(shape, total, bounds.Size), bounds.Size);

        double scale = 0.3 + 0.7 * _risen;
        using var fade = context.PushOpacity(_risen);
        using var grow = context.PushTransform(new Matrix(1, 0, 0, scale, 0, bounds.Height * (1 - scale))); // from the ground up
        context.DrawGeometry(Quiet, null, _outline);
        if (PlayedSeconds <= 0) return;
        using (context.PushClip(bounds.WithWidth(bounds.Width * Math.Min(1, PlayedSeconds / total))))
            context.DrawGeometry(Played, null, _outline);
    }

    private static Geometry Outline(AlbumShape shape, double total, Size size)
    {
        var outline = new StreamGeometry();
        using var pen = outline.Open();
        pen.BeginFigure(new Point(0, size.Height), true);
        double start = 0;
        foreach (var (seconds, heights) in shape.Songs)
        {
            double width = seconds / total * size.Width;
            // No finer than the screen: a folder with a thousand short sounds is still one simple line.
            int step = Math.Clamp((int)Math.Ceiling(LoudnessReader.Count * PointGap / Math.Max(1, width)), 1, LoudnessReader.Count);
            for (int i = 0; heights is not null && i < LoudnessReader.Count; i += step)
                pen.LineTo(new Point(start + width * i / LoudnessReader.Count, size.Height * (1 - Tallest * heights.Skip(i).Take(step).Max())));
            start += width;
            pen.LineTo(new Point(start, size.Height)); // touches the ground between songs
        }
        pen.EndFigure(true);
        return outline;
    }
}
