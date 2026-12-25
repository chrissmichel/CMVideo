using Avalonia;
using Avalonia.Media;
using CMVideo.App.Visuals;

namespace CMVideo.App.Controls;

/// <summary>
/// The song as a landscape: soft hills far away, its loudness as the hills in front, and a sun that
/// travels between them as the song plays. The whole picture is the seek bar.
/// </summary>
public sealed class Landscape : SongGraph
{
    public static readonly StyledProperty<IBrush?> FarProperty = AvaloniaProperty.Register<Landscape, IBrush?>(nameof(Far));
    public static readonly StyledProperty<IBrush?> SunProperty = AvaloniaProperty.Register<Landscape, IBrush?>(nameof(Sun));

    private double[]? _path;
    private Geometry? _near, _far;
    private Size _size;

    static Landscape() => AffectsRender<Landscape>(FarProperty, SunProperty);

    public IBrush? Far { get => GetValue(FarProperty); set => SetValue(FarProperty, value); }
    public IBrush? Sun { get => GetValue(SunProperty); set => SetValue(SunProperty, value); }

    private double SunRadius => Math.Min(56, Bounds.Height * 0.22);

    /// <summary>The middle of the sun: a little above the hills in front, so that it is always half set.</summary>
    private Point SunPlace(double fraction) => new(Bounds.Width * fraction, Bounds.Height * (1 - Hills.At(SunPath, fraction)));
    private double[] SunPath => _path ??= Hills.Smooth(Now, 5).Select(h => 0.19 + 0.62 * h).ToArray();

    protected override Point NumberPlace(double fraction) => SunPlace(fraction) - new Point(0, SunRadius + 8);

    protected override void Reshape()
    {
        (_path, _near, _far) = (null, null, null);
        base.Reshape();
    }

    public override void Render(DrawingContext context)
    {
        var bounds = new Rect(Bounds.Size);
        if (bounds.Width < 2 || bounds.Height < 2) return;
        if (_near is null || _far is null || _size != bounds.Size)
        {
            _size = bounds.Size;
            _near = Hills.Ridge(Now.Select(h => 0.06 + 0.62 * h).ToArray(), _size);
            _far = Hills.Ridge(Hills.Smooth(Now, 9).Select(h => 0.3 + 0.55 * h).ToArray(), _size);
        }

        context.FillRectangle(Brushes.Transparent, bounds);
        using var inside = context.PushClip(bounds);
        context.DrawGeometry(Far, null, _far);
        if (IsEnabled) context.DrawEllipse(Sun, null, SunPlace(Fraction), SunRadius, SunRadius);
        DrawAroundLoop(context, () => DrawSong(context, _near));
        DrawMarks(context, share => SunPlace(share).Y - SunRadius / 2, bounds.Height);
    }
}
