using Avalonia;
using Avalonia.Media;
using CMVideo.App.Motion;
using CMVideo.App.Playback;
using CMVideo.App.Visuals;

namespace CMVideo.App.Controls;

/// <summary>
/// A bar in the shape of the song: high where it is loud. When another song starts, one shape
/// turns into the other. Until a song has been measured, and for videos, it is a low flat band.
/// </summary>
public class SongGraph : DragBar
{
    public static readonly StyledProperty<double[]?> HeightsProperty = AvaloniaProperty.Register<SongGraph, double[]?>(nameof(Heights));
    public static readonly StyledProperty<IBrush?> QuietProperty = AvaloniaProperty.Register<SongGraph, IBrush?>(nameof(Quiet));
    public static readonly StyledProperty<IBrush?> PlayedProperty = AvaloniaProperty.Register<SongGraph, IBrush?>(nameof(Played));
    private const double Flat = 0.08, MorphTime = 500;

    private readonly Tween _morph;
    private double[] _from = Even(), _to = Even();
    private Geometry? _shape;
    private Size _shapeSize;

    static SongGraph() => AffectsRender<SongGraph>(QuietProperty, PlayedProperty);

    public SongGraph() => _morph = new Tween(this, t =>
    {
        for (int i = 0; i < Now.Length; i++) Now[i] = _from[i] + (_to[i] - _from[i]) * t;
        Reshape();
    });

    /// <summary>How loud the song is along the way, from 0 to 1. See Loudness.</summary>
    public double[]? Heights { get => GetValue(HeightsProperty); set => SetValue(HeightsProperty, value); }
    public IBrush? Quiet { get => GetValue(QuietProperty); set => SetValue(QuietProperty, value); }
    public IBrush? Played { get => GetValue(PlayedProperty); set => SetValue(PlayedProperty, value); }

    /// <summary>The heights on screen right now, perhaps halfway between two songs.</summary>
    protected double[] Now { get; } = Even();

    protected override Point NumberPlace(double fraction) => base.NumberPlace(fraction).WithY(-14);

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property != HeightsProperty) return;
        _from = [.. Now];
        _to = Heights ?? Even();
        _morph.Start(Motions.IsCalm || !IsEffectivelyVisible ? 0 : MorphTime, Motions.InOut);
    }

    /// <summary>Called when the heights changed, so shapes made from them can be made again.</summary>
    protected virtual void Reshape()
    {
        _shape = null;
        InvalidateVisual();
    }

    public override void Render(DrawingContext context)
    {
        var bounds = new Rect(Bounds.Size);
        if (bounds.Width < 2 || bounds.Height < 2) return;
        context.FillRectangle(Brushes.Transparent, bounds);
        if (_shape is null || _shapeSize != bounds.Size) (_shape, _shapeSize) = (Hills.Ridge(Now, bounds.Size), bounds.Size);
        DrawAroundLoop(context, () => DrawSong(context, _shape));
        DrawMarks(context, _ => 0, bounds.Height);
    }

    protected void DrawSong(DrawingContext context, Geometry shape)
    {
        context.DrawGeometry(Quiet, null, shape);
        using (context.PushClip(new Rect(0, 0, Bounds.Width * Fraction, Bounds.Height)))
            context.DrawGeometry(Played, null, shape);
    }

    private static double[] Even() => Enumerable.Repeat(Flat, LoudnessReader.Count).ToArray();
}
