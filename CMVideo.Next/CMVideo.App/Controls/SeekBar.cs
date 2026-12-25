using System.Windows.Input;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;

namespace CMVideo.App.Controls;

/// <summary>
/// The slider used for song position and volume. While it is being dragged it ignores outside
/// changes, so the playing song can't pull the handle out of the user's hand.
/// </summary>
public sealed class SeekBar : Control
{
    public static readonly StyledProperty<double> ValueProperty = AvaloniaProperty.Register<SeekBar, double>(nameof(Value));
    public static readonly StyledProperty<double> MaximumProperty = AvaloniaProperty.Register<SeekBar, double>(nameof(Maximum), 1);
    public static readonly StyledProperty<double> ThicknessProperty = AvaloniaProperty.Register<SeekBar, double>(nameof(Thickness), 5);
    public static readonly StyledProperty<IBrush?> TrackProperty = AvaloniaProperty.Register<SeekBar, IBrush?>(nameof(Track));
    public static readonly StyledProperty<IBrush?> FillProperty = AvaloniaProperty.Register<SeekBar, IBrush?>(nameof(Fill));
    public static readonly StyledProperty<IBrush?> ThumbProperty = AvaloniaProperty.Register<SeekBar, IBrush?>(nameof(Thumb));
    public static readonly StyledProperty<IBrush?> OutlineProperty = AvaloniaProperty.Register<SeekBar, IBrush?>(nameof(Outline));

    public static readonly StyledProperty<ICommand?> DragCommandProperty = AvaloniaProperty.Register<SeekBar, ICommand?>(nameof(DragCommand));
    public static readonly StyledProperty<ICommand?> ChosenCommandProperty = AvaloniaProperty.Register<SeekBar, ICommand?>(nameof(ChosenCommand));

    private double? _dragValue;

    static SeekBar() => AffectsRender<SeekBar>(ValueProperty, MaximumProperty, ThicknessProperty, TrackProperty,
        FillProperty, ThumbProperty, OutlineProperty, IsPointerOverProperty, IsEnabledProperty);

    public double Value { get => GetValue(ValueProperty); set => SetValue(ValueProperty, value); }
    public double Maximum { get => GetValue(MaximumProperty); set => SetValue(MaximumProperty, value); }
    public double Thickness { get => GetValue(ThicknessProperty); set => SetValue(ThicknessProperty, value); }
    public IBrush? Track { get => GetValue(TrackProperty); set => SetValue(TrackProperty, value); }
    public IBrush? Fill { get => GetValue(FillProperty); set => SetValue(FillProperty, value); }
    public IBrush? Thumb { get => GetValue(ThumbProperty); set => SetValue(ThumbProperty, value); }
    public IBrush? Outline { get => GetValue(OutlineProperty); set => SetValue(OutlineProperty, value); }

    /// <summary>Runs with every new value while the handle moves. Suits volume and zoom.</summary>
    public ICommand? DragCommand { get => GetValue(DragCommandProperty); set => SetValue(DragCommandProperty, value); }

    /// <summary>Runs once, when the user lets go. Suits song position, where constant seeking would stutter.</summary>
    public ICommand? ChosenCommand { get => GetValue(ChosenCommandProperty); set => SetValue(ChosenCommandProperty, value); }

    public override void Render(DrawingContext context)
    {
        var bounds = new Rect(Bounds.Size);
        context.FillRectangle(Brushes.Transparent, bounds); // makes the whole height clickable
        double middle = bounds.Height / 2, radius = Thickness / 2;
        double fraction = Maximum > 0 ? Math.Clamp((_dragValue ?? Value) / Maximum, 0, 1) : 0;
        var track = new Rect(0, middle - radius, bounds.Width, Thickness);
        context.DrawRectangle(Track, new Pen(Outline, 0.5), track, radius, radius);
        if (fraction > 0)
            context.DrawRectangle(Fill, null, track.WithWidth(Math.Max(Thickness, track.Width * fraction)), radius, radius);

        if (IsEnabled && (Thickness > 4 || IsPointerOver || _dragValue is not null))
        {
            const double r = 6;
            double x = r + (bounds.Width - 2 * r) * fraction;
            context.DrawEllipse(Thumb, new Pen(Outline), new Point(x, middle), r, r);
        }
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (!IsEnabled || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        e.Pointer.Capture(this);
        Drag(e.GetPosition(this).X);
        e.Handled = true;
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (_dragValue is not null) Drag(e.GetPosition(this).X);
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (_dragValue is not { } value) return;
        _dragValue = null;
        e.Pointer.Capture(null);
        ChosenCommand?.Execute(value);
        InvalidateVisual();
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        _dragValue = null;
        InvalidateVisual();
    }

    private void Drag(double x)
    {
        _dragValue = Math.Clamp(x / Math.Max(1, Bounds.Width), 0, 1) * Maximum;
        DragCommand?.Execute(_dragValue.Value);
        InvalidateVisual();
    }
}
