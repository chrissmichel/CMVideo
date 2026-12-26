using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Media.Transformation;
using Avalonia.Threading;
using Avalonia.VisualTree;
using CMVideo.App.Motion;
using CMVideo.App.ViewModels;

namespace CMVideo.App.Views;

/// <summary>
/// The queue. While a song is dragged the list itself does not change: the others only step aside
/// to show where it would land. Letting go makes the change, and Escape makes none.
/// </summary>
public sealed partial class QueueView : UserControl
{
    private const double FullWidth = 400, DragDistance = 4, SticksOut = 18, RowHeight = 48, EdgeReach = 40, ScrollStep = 9;
    private readonly Tween _slide;
    private readonly DispatcherTimer _scroller;
    private readonly HashSet<Control> _moved = [];
    private QueueRow? _pressed, _lifted, _landed;
    private Point _pressedAt, _pointer;
    private double _grabbedAt, _shown, _slideFrom;
    private int _target;

    public QueueView()
    {
        InitializeComponent();
        IsVisible = false;
        _slide = new Tween(this, t => Pose(_slideFrom + ((Queue?.IsOpen == true ? 1 : 0) - _slideFrom) * t));
        _scroller = new DispatcherTimer(TimeSpan.FromMilliseconds(16), DispatcherPriority.Input, (_, _) => ScrollAtEdge()) { IsEnabled = false };
        Zoom.Stepped += Fit;
        Fit();
        SongList.AddHandler(PointerPressedEvent, OnPressed, RoutingStrategies.Bubble, handledEventsToo: true);
        SongList.AddHandler(PointerMovedEvent, OnMoved, RoutingStrategies.Bubble, handledEventsToo: true);
        SongList.AddHandler(PointerReleasedEvent, OnReleased, RoutingStrategies.Bubble, handledEventsToo: true);
        SongList.AddHandler(PointerCaptureLostEvent, (_, e) => { if (e.Source == SongList) CancelDrag(); }, RoutingStrategies.Bubble, handledEventsToo: true);
        SongList.ContainerPrepared += (_, _) => { if (_lifted is not null) Dispatcher.UIThread.Post(Arrange, DispatcherPriority.Loaded); };
    }

    /// <summary>Set before opening or closing it from the keyboard: then it is simply there.</summary>
    public bool SkipsMotion { get; set; }

    private QueueViewModel? Queue => DataContext as QueueViewModel;

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (Queue is not { } queue) return;
        queue.PropertyChanged += OnQueueChanged;
        queue.Items.CollectionChanged += (_, _) => CancelDrag(); // another song began meanwhile
    }

    private void OnQueueChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(QueueViewModel.IsOpen)) Slide();
        // After a key moved or removed a song, the keyboard goes on from the one that is selected now.
        if (e.PropertyName == nameof(QueueViewModel.Selected) && SongList.IsKeyboardFocusWithin)
            Dispatcher.UIThread.Post(() => { if (Queue?.Selected is { } row) SongList.ContainerFromItem(row)?.Focus(); }, DispatcherPriority.Loaded);
    }

    private void Slide()
    {
        bool opens = Queue?.IsOpen == true;
        CancelDrag();
        _slideFrom = _shown;
        IsVisible = true;
        _slide.Start(SkipsMotion ? 0 : opens ? 260 : 200, Motions.Travel, done: () => IsVisible = Queue?.IsOpen == true);
        SkipsMotion = false;
    }

    private void Pose(double shown)
    {
        _shown = shown;
        Opacity = Motions.IsCalm ? shown : 1;
        RenderTransform = shown < 1 && !Motions.IsCalm ? new TranslateTransform(Width * (1 - shown), 0) : null;
    }

    /// <summary>Grows with the zoom, but never covers the whole page.</summary>
    private void Fit() => Width = Math.Clamp(FullWidth * Zoom.Current, 300, 620);

    private void Songs_DoubleTapped(object? sender, TappedEventArgs e)
    {
        if (!IsInButton(e.Source) && RowOf(e.Source) is { } row) Queue?.Play(row);
    }

    private static bool IsInButton(object? source) => (source as Visual)?.FindAncestorOfType<Button>(includeSelf: true) is not null;
    private static QueueRow? RowOf(object? source) => (source as Visual)?.FindAncestorOfType<ListBoxItem>(includeSelf: true)?.DataContext as QueueRow;

    private void OnPressed(object? sender, PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(SongList).Properties.IsLeftButtonPressed || IsInButton(e.Source) || RowOf(e.Source) is not { } row) return;
        (_pressed, _pressedAt) = (row, e.GetPosition(Surface));
        _grabbedAt = e.GetPosition(SongList.ContainerFromItem(row)!).Y;
    }

    private void OnMoved(object? sender, PointerEventArgs e)
    {
        if (_pressed is not { } row) return;
        _pointer = e.GetPosition(Surface);
        if (_lifted is null)
        {
            if (Math.Abs(_pointer.Y - _pressedAt.Y) < DragDistance) return;
            e.Pointer.Capture(SongList);
            Lift(row);
        }
        Arrange();
        e.Handled = true;
    }

    private void OnReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (_lifted is { } row && Queue is { } queue)
        {
            var others = queue.Items.Where(i => i != row).ToList();
            int heading = others.FindIndex(i => !i.IsSong), place = others.Take(_target).Count(i => i.IsSong);
            bool asAdded = heading >= 0 ? _target <= heading : queue.HasAdded;
            Drop(() => queue.MoveTo(row, place, asAdded));
            e.Pointer.Capture(null);
            e.Handled = true;
        }
        _pressed = null;
    }

    /// <summary>Lets the song go back to where it was. False when none is being dragged.</summary>
    public bool CancelDrag()
    {
        _pressed = null;
        if (_lifted is not { } row) return false;
        _target = Queue?.Items.IndexOf(row) ?? 0;
        Drop(() => { });
        return true;
    }

    private void Lift(QueueRow row)
    {
        Settle();
        (_lifted, row.IsLifted) = (row, true);
        LiftedSong.Content = row;
        Lifted.Width = Surface.Bounds.Width;
        Lifted.IsVisible = Gap.IsVisible = true;
        Gap.Width = Surface.Bounds.Width;
        SongList.Classes.Add("dragging");
        _scroller.Start();
    }

    /// <summary>The rows on screen besides the one being dragged, and where each would be without it.</summary>
    private IEnumerable<(Control Row, int Index, double Top)> Others(int lifted)
    {
        foreach (var row in SongList.GetRealizedContainers().OrderBy(SongList.IndexFromContainer))
        {
            int index = SongList.IndexFromContainer(row);
            if (index >= 0 && index != lifted) yield return (row, index > lifted ? index - 1 : index, row.Bounds.Y - (index > lifted ? RowHeight : 0));
        }
    }

    /// <summary>Puts the dragged song under the pointer, and opens a gap where it would land.</summary>
    private void Arrange()
    {
        if (_lifted is not { } song || Queue is not { } queue || SongList.ItemsPanelRoot is not { } panel || ListArea.TranslatePoint(default, Surface) is not { } area) return;
        double y = Math.Clamp(_pointer.Y - _grabbedAt, area.Y - RowHeight / 2, area.Y + ListArea.Bounds.Height - RowHeight / 2);
        Lifted.RenderTransform = new TranslateTransform(-SticksOut, y);

        double inPanel = Surface.TranslatePoint(new Point(0, y), panel)?.Y ?? 0;
        int lifted = queue.Items.IndexOf(song);
        var others = Others(lifted).ToList();
        if (others.Count == 0) return;
        int above = others.TakeWhile(o => o.Top + o.Row.Bounds.Height / 2 <= inPanel).Count();
        _target = others[0].Index + above;
        double gap = above < others.Count ? others[above].Top : others[^1].Top + others[^1].Row.Bounds.Height;
        Gap.RenderTransform = new TranslateTransform(0, panel.TranslatePoint(new Point(0, gap), ListArea)?.Y ?? 0);

        foreach (var (row, index, top) in others)
        {
            double by = top + (index >= _target ? RowHeight : 0) - row.Bounds.Y;
            row.RenderTransform = TransformOperations.Parse(FormattableString.Invariant($"translateY({by}px)"));
            _moved.Add(row);
        }
    }

    private void ScrollAtEdge()
    {
        if (SongList.Scroll is not { } scroll || ListArea.TranslatePoint(default, Surface) is not { } area) return;
        double y = _pointer.Y - area.Y, height = ListArea.Bounds.Height;
        double by = y < EdgeReach ? -ScrollStep : y > height - EdgeReach ? ScrollStep : 0;
        double to = Math.Clamp(scroll.Offset.Y + by, 0, Math.Max(0, scroll.Extent.Height - scroll.Viewport.Height));
        if (by == 0 || to == scroll.Offset.Y) return;
        scroll.Offset = scroll.Offset.WithY(to);
        SongList.UpdateLayout();
        Arrange();
    }

    /// <summary>Makes the change at once. Only the copy still has to glide into its place.</summary>
    private void Drop(Action change)
    {
        if (_lifted is not { } row) return;
        _lifted = null; // the change below must not count as an interruption
        _scroller.Stop();
        SongList.Classes.Remove("dragging");
        foreach (var moved in _moved) moved.RenderTransform = null;
        _moved.Clear();
        Gap.IsVisible = false;
        change();
        SongList.UpdateLayout();

        var from = (TranslateTransform)Lifted.RenderTransform!;
        var (x, y) = (from.X, from.Y);
        double to = SongList.ContainerFromItem(row)?.TranslatePoint(default, Surface)?.Y ?? y;
        _landed = row;
        new Tween(this, t => { if (_landed == row) Lifted.RenderTransform = new TranslateTransform(x * (1 - t), y + (to - y) * t); })
            .Start(Motions.IsCalm ? 0 : 160, Motions.Out, done: () => { if (_landed == row) Settle(); });
    }

    /// <summary>Ends the glide of the song dropped last.</summary>
    private void Settle()
    {
        if (_landed is not { } row) return;
        (_landed, row.IsLifted, Lifted.IsVisible, LiftedSong.Content) = (null, false, false, null);
    }
}
