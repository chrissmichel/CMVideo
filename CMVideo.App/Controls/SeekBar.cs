using Avalonia;
using Avalonia.Media;

namespace CMVideo.App.Controls;

/// <summary>A plain slider: a line with a round handle.</summary>
public sealed class SeekBar : DragBar
{
    public static readonly StyledProperty<double> ThicknessProperty = AvaloniaProperty.Register<SeekBar, double>(nameof(Thickness), 5);
    public static readonly StyledProperty<IBrush?> TrackProperty = AvaloniaProperty.Register<SeekBar, IBrush?>(nameof(Track));
    public static readonly StyledProperty<IBrush?> FillProperty = AvaloniaProperty.Register<SeekBar, IBrush?>(nameof(Fill));
    public static readonly StyledProperty<IBrush?> ThumbProperty = AvaloniaProperty.Register<SeekBar, IBrush?>(nameof(Thumb));
    public static readonly StyledProperty<IBrush?> OutlineProperty = AvaloniaProperty.Register<SeekBar, IBrush?>(nameof(Outline));
    private const double Radius = 6;

    static SeekBar() => AffectsRender<SeekBar>(ThicknessProperty, TrackProperty, FillProperty, ThumbProperty, OutlineProperty);

    public double Thickness { get => GetValue(ThicknessProperty); set => SetValue(ThicknessProperty, value); }
    public IBrush? Track { get => GetValue(TrackProperty); set => SetValue(TrackProperty, value); }
    public IBrush? Fill { get => GetValue(FillProperty); set => SetValue(FillProperty, value); }
    public IBrush? Thumb { get => GetValue(ThumbProperty); set => SetValue(ThumbProperty, value); }
    public IBrush? Outline { get => GetValue(OutlineProperty); set => SetValue(OutlineProperty, value); }

    protected override double Inset => Radius;
    protected override Point NumberPlace(double fraction) => base.NumberPlace(fraction).WithY(Bounds.Height / 2 - Radius - 6);

    public override void Render(DrawingContext context)
    {
        var bounds = new Rect(Bounds.Size);
        context.FillRectangle(Brushes.Transparent, bounds); // makes the whole height clickable
        double middle = bounds.Height / 2, radius = Thickness / 2, fraction = Fraction;
        var track = new Rect(0, middle - radius, bounds.Width, Thickness);
        double handle = Radius + (bounds.Width - 2 * Radius) * fraction;
        DrawAroundLoop(context, () =>
        {
            context.DrawRectangle(Track, new Pen(Outline, 0.5), track, radius, radius);
            if (fraction > 0) context.DrawRectangle(Fill, null, track.WithWidth(handle), radius, radius);
        });
        DrawMarks(context, _ => middle - 9, middle + 9);
        if (IsEnabled && (Thickness > 4 || IsPointerOver || IsDragging))
            context.DrawEllipse(Thumb, new Pen(Outline), new Point(handle, middle), Radius, Radius);
    }
}
