using System.ComponentModel;
using System.Windows.Input;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;
using CMVideo.App.Motion;
using CMVideo.App.Playback;

namespace CMVideo.App.Controls;

public enum DragUnit { None, Time, Percent }

/// <summary>
/// The dragging shared by everything that slides: song position, volume and zoom. While it is held
/// it ignores outside changes, so the playing song can't pull it out of the user's hand, and a
/// number above the pointer says where it is. Each kind of bar only draws itself.
/// A bar for the song also shows the part that is looping, whose two marks can be dragged.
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

    public static readonly StyledProperty<SongLoop?> LoopProperty = AvaloniaProperty.Register<DragBar, SongLoop?>(nameof(Loop));
    public static readonly StyledProperty<IBrush?> MarksProperty = AvaloniaProperty.Register<DragBar, IBrush?>(nameof(Marks));

    public static readonly DirectProperty<DragBar, bool> IsHeldProperty = AvaloniaProperty.RegisterDirect<DragBar, bool>(nameof(IsHeld), b => b.IsHeld);

    private enum Mark { None, Start, End }

    private const double DragDistance = 3, GlideTime = 250, MarkReach = 8, MarkWidth = 12, OutsideLoop = 0.35;
    private static readonly Cursor Sideways = new(StandardCursorType.SizeWestEast);
    private static readonly TimeSpan HoldTime = TimeSpan.FromMilliseconds(180), FlashTime = TimeSpan.FromMilliseconds(900);

    private readonly DispatcherTimer _hold, _flash;
    private readonly DragNumber _number = new();
    private readonly Tween _glide;
    private double _pressedAt, _glideFrom, _shown;
    private double? _dragValue, _markValue;
    private Mark _mark; // the one being held
    private SongLoop? _watched;
    private bool _isHeld;

    static DragBar() => AffectsRender<DragBar>(MaximumProperty, LoopProperty, MarksProperty, IsPointerOverProperty, IsEnabledProperty);

    protected DragBar()
    {
        _hold = new DispatcherTimer(DispatcherPriority.Input) { Interval = HoldTime };
        _hold.Tick += (_, _) => ShowNumber();
        _flash = new DispatcherTimer { Interval = FlashTime };
        _flash.Tick += (_, _) => EndFlash();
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

    /// <summary>The part of the song that repeats, when there is one.</summary>
    public SongLoop? Loop { get => GetValue(LoopProperty); set => SetValue(LoopProperty, value); }
    public IBrush? Marks { get => GetValue(MarksProperty); set => SetValue(MarksProperty, value); }

    /// <summary>Whether the user is holding it right now.</summary>
    public bool IsHeld { get => _isHeld; private set => SetAndRaise(IsHeldProperty, ref _isHeld, value); }

    /// <summary>The number above the pointer, while there is one.</summary>
    public DragNumber? Number => _number.IsShown ? _number : null;

    protected bool IsDragging => _dragValue is not null;

    /// <summary>What to draw, from 0 to 1: the drag while there is one, otherwise the value.</summary>
    protected double Fraction => Share(_dragValue ?? _shown);

    /// <summary>The space at each end that can be clicked but means no more than the end itself.</summary>
    protected virtual double Inset => 0;

    /// <summary>The point the number for this part of the bar stands above.</summary>
    protected virtual Point NumberPlace(double fraction) => new(Along(fraction), -4);

    protected double Along(double fraction) => Inset + (Bounds.Width - 2 * Inset) * fraction;

    /// <summary>The value at a place on the bar.</summary>
    public double ValueAt(double x) => Math.Clamp((x - Inset) / Math.Max(1, Bounds.Width - 2 * Inset), 0, 1) * Maximum;

    /// <summary>Shows the number for a moment, for a change that came from the wheel or the keyboard.</summary>
    public void Flash()
    {
        if (IsDragging) return;
        ShowNumber(always: true);
        _flash.Stop();
        _flash.Start();
    }

    private void EndFlash()
    {
        _flash.Stop();
        if (!IsDragging) _number.Hide();
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == NumberTextProperty) UpdateNumber();
        if (change.Property == LoopProperty) Watch(Loop);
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
        e.Handled = true;
        _mark = MarkAt(_pressedAt);
        if (_mark != Mark.None) return; // a click on a mark still seeks, but only when it is let go
        _glide.Stop();
        _hold.Start();
        Drag(_pressedAt);
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        double x = e.GetPosition(this).X;
        if (_mark != Mark.None) DragMark(x);
        else if (!IsDragging && MarkAt(x) != Mark.None) Cursor = Sideways;
        else ClearValue(CursorProperty);
        if (!IsDragging) return;
        Drag(x);
        if (Math.Abs(x - _pressedAt) > DragDistance) ShowNumber();
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (_mark != Mark.None)
        {
            var (mark, moved) = (_mark, _markValue);
            EndMark();
            e.Pointer.Capture(null);
            if (moved is null) ChosenCommand?.Execute(ValueAt(_pressedAt));
            else if (mark == Mark.Start) Loop?.SetStart(moved.Value);
            else Loop?.MoveEnd(moved.Value);
            return;
        }
        if (_dragValue is not { } value) return;
        EndDrag(value); // stay where the user let go until the song has caught up
        e.Pointer.Capture(null);
        ChosenCommand?.Execute(value);
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        EndMark();
        if (IsDragging) EndDrag(Value);
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        EndMark();
        EndDrag(Value);
        Watch(null);
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        Watch(Loop);
    }

    /// <summary>Only while on screen: the loop lives as long as the app, and would keep every old bar alive.</summary>
    private void Watch(SongLoop? loop)
    {
        if (_watched is not null) _watched.PropertyChanged -= OnLoopChanged;
        _watched = loop;
        if (loop is not null) loop.PropertyChanged += OnLoopChanged;
    }

    private void OnLoopChanged(object? sender, PropertyChangedEventArgs e)
    {
        if ((_mark == Mark.Start && Loop?.Start is null) || (_mark == Mark.End && Loop?.End is null)) EndMark(); // another song began
        InvalidateVisual();
    }

    private double? StartShown => _mark == Mark.Start ? _markValue ?? Loop?.Start : Loop?.Start;
    private double? EndShown => _mark == Mark.End ? _markValue ?? Loop?.End : Loop?.End;
    private double Share(double value) => Maximum > 0 ? Math.Clamp(value / Maximum, 0, 1) : 0;

    private Mark MarkAt(double x)
    {
        double Away(double? mark) => mark is { } value ? Math.Abs(Along(Share(value)) - x) : double.MaxValue;
        var (start, end) = (Away(Loop?.Start), Away(Loop?.End));
        return Math.Min(start, end) > MarkReach ? Mark.None : start < end ? Mark.Start : Mark.End;
    }

    private void DragMark(double x)
    {
        if (_markValue is null && Math.Abs(x - _pressedAt) <= DragDistance) return;
        double lowest = _mark == Mark.End ? (Loop?.Start ?? 0) + SongLoop.Shortest : 0;
        double highest = _mark == Mark.Start && Loop?.End is { } end ? end - SongLoop.Shortest : Maximum;
        _markValue = Math.Clamp(ValueAt(x), lowest, Math.Max(lowest, highest));
        InvalidateVisual();
        ShowNumber(always: true);
        UpdateNumber();
    }

    private void EndMark()
    {
        if (_mark == Mark.None) return;
        (_mark, _markValue) = (Mark.None, null);
        _number.Hide();
        InvalidateVisual();
    }

    /// <summary>Draws the song, paler outside the loop and with a gap for each mark, which could not be seen on top of it.</summary>
    protected void DrawAroundLoop(DrawingContext context, Action draw)
    {
        void Part(double from, double to, bool isPale = false)
        {
            if (to <= from) return;
            using (context.PushClip(new Rect(from, 0, to - from, Bounds.Height)))
            using (context.PushOpacity(isPale ? OutsideLoop : 1)) draw();
        }
        double width = Bounds.Width, first = Along(Share(StartShown ?? 0)), last = Along(Share(EndShown ?? 0));
        if (StartShown is null) Part(0, width);
        else if (EndShown is null)
        {
            Part(0, first);
            Part(first + MarkWidth, width);
        }
        else
        {
            Part(0, first, isPale: true);
            Part(first + MarkWidth, last - MarkWidth);
            Part(last, width, isPale: true);
        }
    }

    /// <summary>The two points, as the repeat signs of sheet music: a thick line with two dots on the side that repeats.</summary>
    protected void DrawMarks(DrawingContext context, Func<double, double> top, double bottom)
    {
        foreach (var (mark, side) in new[] { (StartShown, 1), (EndShown, -1) })
        {
            if (mark is not { } value) continue;
            double share = Share(value), x = Along(share), y = top(share);
            context.FillRectangle(Marks ?? Brushes.Black, new Rect(x - (side > 0 ? 0 : 3), y, 3, bottom - y));
            foreach (double dot in new[] { -4.5, 4.5 })
                context.DrawEllipse(Marks, null, new Point(x + side * 7, Math.Min(y + 22, (y + bottom) / 2) + dot), 2, 2);
        }
    }

    private void Drag(double x)
    {
        _dragValue = ValueAt(x);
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
        _flash.Stop();
        _number.Hide();
        InvalidateVisual();
    }

    private void ShowNumber(bool always = false)
    {
        _hold.Stop();
        if ((!IsDragging && !always) || (Unit == DragUnit.None && NumberText is null)) return;
        (_number.Face, _number.Ink) = (NumberFace, NumberInk);
        _number.Show(this);
        UpdateNumber();
    }

    private void UpdateNumber()
    {
        if (!_number.IsShown) return;
        double value = _markValue ?? _dragValue ?? Value;
        _number.Text = NumberText ?? (Unit == DragUnit.Time ? TimeText.Format(value) : $"{Math.Round(100 * value / Math.Max(1e-9, Maximum))}%");
        _number.Place(this, NumberPlace(_markValue is null ? Fraction : Share(value)));
    }
}
