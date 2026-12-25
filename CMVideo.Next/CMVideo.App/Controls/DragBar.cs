using System.Windows.Input;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;
using CMVideo.App.Motion;

namespace CMVideo.App.Controls;

public enum DragUnit { None, Time, Percent }

/// <summary>
/// The dragging shared by everything that slides: song position, volume and zoom. While it is held
/// it ignores outside changes, so the playing song can't pull it out of the user's hand, and a
/// number above the pointer says where it is. Each kind of bar only draws itself.
/// </summary>
public abstract class DragBar : Control
{
    public static readonly StyledProperty<double> ValueProperty = AvaloniaProperty.Register<DragBar, double>(nameof(Value));
    public static readonly StyledProperty<double> MaximumProperty = AvaloniaProperty.Register<DragBar, double>(nameof(Maximum), 1);
    public static readonly StyledProperty<DragUnit> UnitProperty = AvaloniaProperty.Register<DragBar, DragUnit>(nameof(Unit));
    public static readonly StyledProperty<string?> NumberTextProperty = AvaloniaProperty.Register<DragBar, string?>(nameof(NumberText));
    public static readonly StyledProperty<IBrush?> NumberFaceProperty = AvaloniaProperty.Register<DragBar, IBrush?>(nameof(NumberFace));
    public static readonly StyledProperty<IBrush?> NumberInkProperty = AvaloniaProperty.Register<DragBar, IBrush?>(nameof(NumberInk));
    public static readonly StyledProperty<ICommand?> DragCommandProperty = AvaloniaProperty.Register<DragBar, ICommand?>(nameof(DragCommand));
    public static readonly StyledProperty<ICommand?> ChosenCommandProperty = AvaloniaProperty.Register<DragBar, ICommand?>(nameof(ChosenCommand));

    public static readonly DirectProperty<DragBar, bool> IsHeldProperty = AvaloniaProperty.RegisterDirect<DragBar, bool>(nameof(IsHeld), b => b.IsHeld);

    private const double DragDistance = 3, GlideTime = 250;
    private static readonly TimeSpan HoldTime = TimeSpan.FromMilliseconds(180);

    private readonly DispatcherTimer _hold;
    private readonly DragNumber _number = new();
    private readonly Tween _glide;
    private double _pressedAt, _glideFrom, _shown;
    private double? _dragValue;
    private bool _isHeld;

    static DragBar() => AffectsRender<DragBar>(MaximumProperty, IsPointerOverProperty, IsEnabledProperty);

    protected DragBar()
    {
        _hold = new DispatcherTimer(DispatcherPriority.Input) { Interval = HoldTime };
        _hold.Tick += (_, _) => ShowNumber();
        _glide = new Tween(this, t =>
        {
            _shown = _glideFrom + (Value - _glideFrom) * t;
            InvalidateVisual();
        });
    }

    public double Value { get => GetValue(ValueProperty); set => SetValue(ValueProperty, value); }
    public double Maximum { get => GetValue(MaximumProperty); set => SetValue(MaximumProperty, value); }

    /// <summary>What the number says while dragging. None shows no number, unless NumberText is set.</summary>
    public DragUnit Unit { get => GetValue(UnitProperty); set => SetValue(UnitProperty, value); }

    /// <summary>Words to show instead, for bars whose value means something else, such as zoom.</summary>
    public string? NumberText { get => GetValue(NumberTextProperty); set => SetValue(NumberTextProperty, value); }
    public IBrush? NumberFace { get => GetValue(NumberFaceProperty); set => SetValue(NumberFaceProperty, value); }
    public IBrush? NumberInk { get => GetValue(NumberInkProperty); set => SetValue(NumberInkProperty, value); }

    /// <summary>Runs with every new value while the handle moves. Suits volume and zoom.</summary>
    public ICommand? DragCommand { get => GetValue(DragCommandProperty); set => SetValue(DragCommandProperty, value); }

    /// <summary>Runs once, when the user lets go. Suits song position, where constant seeking would stutter.</summary>
    public ICommand? ChosenCommand { get => GetValue(ChosenCommandProperty); set => SetValue(ChosenCommandProperty, value); }

    /// <summary>Whether the user is holding it right now.</summary>
    public bool IsHeld { get => _isHeld; private set => SetAndRaise(IsHeldProperty, ref _isHeld, value); }

    /// <summary>The number above the pointer, while there is one.</summary>
    public DragNumber? Number => _number.IsShown ? _number : null;

    protected bool IsDragging => _dragValue is not null;

    /// <summary>What to draw, from 0 to 1: the drag while there is one, otherwise the value.</summary>
    protected double Fraction => Maximum > 0 ? Math.Clamp((_dragValue ?? _shown) / Maximum, 0, 1) : 0;

    /// <summary>The space at each end that can be clicked but means no more than the end itself.</summary>
    protected virtual double Inset => 0;

    /// <summary>The point the number stands above.</summary>
    protected virtual Point NumberPlace => new(Inset + (Bounds.Width - 2 * Inset) * Fraction, -4);

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == NumberTextProperty) UpdateNumber();
        if (change.Property != ValueProperty) return;

        // Playing moves in small steps, which are shown as they come. A jump glides.
        bool jumped = Unit == DragUnit.Time && Math.Abs(Value - _shown) > 1.5 && Value > 0 && !IsDragging && IsEffectivelyVisible && !Motions.IsCalm;
        if (jumped)
        {
            _glideFrom = _shown;
            _glide.Start(GlideTime, Motions.Out);
        }
        else if (!_glide.IsRunning)
        {
            _shown = Value;
            InvalidateVisual();
        }
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (!IsEnabled || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        e.Pointer.Capture(this);
        _pressedAt = e.GetPosition(this).X;
        _glide.Stop();
        _hold.Start();
        Drag(_pressedAt);
        e.Handled = true;
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (!IsDragging) return;
        double x = e.GetPosition(this).X;
        Drag(x);
        if (Math.Abs(x - _pressedAt) > DragDistance) ShowNumber();
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (_dragValue is not { } value) return;
        EndDrag(value); // stay where the user let go until the song has caught up
        e.Pointer.Capture(null);
        ChosenCommand?.Execute(value);
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        if (IsDragging) EndDrag(Value);
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        EndDrag(Value);
    }

    private void Drag(double x)
    {
        _dragValue = Math.Clamp((x - Inset) / Math.Max(1, Bounds.Width - 2 * Inset), 0, 1) * Maximum;
        IsHeld = true;
        DragCommand?.Execute(_dragValue.Value);
        InvalidateVisual();
        UpdateNumber();
    }

    private void EndDrag(double shown)
    {
        _dragValue = null;
        IsHeld = false;
        _shown = shown;
        _hold.Stop();
        _number.Hide();
        InvalidateVisual();
    }

    private void ShowNumber()
    {
        _hold.Stop();
        if (!IsDragging || (Unit == DragUnit.None && NumberText is null)) return;
        (_number.Face, _number.Ink) = (NumberFace, NumberInk);
        _number.Show(this);
        UpdateNumber();
    }

    private void UpdateNumber()
    {
        if (!IsDragging || !_number.IsShown) return;
        double value = _dragValue!.Value;
        _number.Text = NumberText ?? (Unit == DragUnit.Time ? TimeText.Format(value) : $"{Math.Round(100 * value / Math.Max(1e-9, Maximum))}%");
        _number.Place(this, NumberPlace);
    }
}
