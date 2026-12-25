using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;

namespace CMVideo.App.Controls;

/// <summary>
/// Lists songs in as many columns as fit, reading downward first, like MusicBee. When the
/// number of columns changes, songs slide to their new places instead of jumping.
/// </summary>
public sealed class TrackColumnsPanel : Panel, INavigableContainer
{
    private const double MinColumnWidth = 270;
    private const double Gap = 40;
    private const int MinRows = 3; // don't spread a short album thinly across the page
    private static readonly TimeSpan SlideTime = TimeSpan.FromMilliseconds(260);

    private readonly Dictionary<Control, Vector> _slides = [];
    private int _columns, _rows;
    private double _columnWidth, _rowHeight;
    private object? _firstItem;
    private TimeSpan? _slideStart;
    private bool _frameRequested;

    public int Columns => _columns;

    protected override Size MeasureOverride(Size available)
    {
        double width = double.IsFinite(available.Width) ? available.Width : MinColumnWidth;
        int fitting = Math.Max(1, (int)((width + Gap) / (MinColumnWidth + Gap)));
        double columnWidth = (width - Gap * (fitting - 1)) / fitting;

        double rowHeight = 0;
        foreach (var child in Children)
        {
            child.Measure(new Size(columnWidth, double.PositiveInfinity));
            rowHeight = Math.Max(rowHeight, child.DesiredSize.Height);
        }

        (_, int rows) = Arrange(fitting);
        return new Size(double.IsFinite(available.Width) ? width : columnWidth, rows * rowHeight);
    }

    protected override Size ArrangeOverride(Size final)
    {
        int fitting = Math.Max(1, (int)((final.Width + Gap) / (MinColumnWidth + Gap)));
        (int columns, int rows) = Arrange(fitting);
        double columnWidth = (final.Width - Gap * (fitting - 1)) / fitting;
        double rowHeight = Children.Count == 0 ? 0 : Children.Max(c => c.DesiredSize.Height);

        // Slide only when the same songs change places, not when this row shows another album.
        object? firstItem = Children.Count > 0 ? Children[0].DataContext : null;
        bool slide = _rows > 0 && rows != _rows && ReferenceEquals(firstItem, _firstItem) && IsEffectivelyVisible;

        for (int i = 0; i < Children.Count; i++)
        {
            var child = Children[i];
            var place = new Point(i / rows * (columnWidth + Gap), i % rows * rowHeight);
            if (slide)
            {
                var before = new Point(i / _rows * (_columnWidth + Gap), i % _rows * _rowHeight);
                _slides[child] = before - place + CurrentOffset(child);
            }
            child.Arrange(new Rect(place, new Size(columnWidth, rowHeight)));
        }

        (_columns, _rows, _columnWidth, _rowHeight, _firstItem) = (columns, rows, columnWidth, rowHeight, firstItem);
        if (slide)
        {
            _slideStart = null;
            ShowSlide(1);
            RequestFrame();
        }
        return final;
    }

    private (int Columns, int Rows) Arrange(int fittingColumns)
    {
        int count = Children.Count;
        if (count == 0) return (1, 1);
        int columns = Math.Clamp((int)Math.Ceiling(count / (double)MinRows), 1, fittingColumns);
        return (columns, (int)Math.Ceiling(count / (double)columns));
    }

    private static Vector CurrentOffset(Control child) =>
        child.RenderTransform is TranslateTransform t ? new Vector(t.X, t.Y) : default;

    private void RequestFrame()
    {
        if (_frameRequested) return;
        if (TopLevel.GetTopLevel(this) is not { } top)
        {
            FinishSlide();
            return;
        }
        _frameRequested = true;
        top.RequestAnimationFrame(now =>
        {
            _frameRequested = false;
            _slideStart ??= now;
            double progress = (now - _slideStart.Value) / SlideTime;
            if (progress >= 1)
            {
                FinishSlide();
                return;
            }
            ShowSlide(Math.Pow(1 - progress, 3)); // quick start, soft landing
            RequestFrame();
        });
    }

    private void ShowSlide(double remaining)
    {
        foreach (var (child, distance) in _slides)
        {
            if (child.RenderTransform is not TranslateTransform move) child.RenderTransform = move = new TranslateTransform();
            (move.X, move.Y) = (distance.X * remaining, distance.Y * remaining);
        }
    }

    private void FinishSlide()
    {
        foreach (var child in _slides.Keys) child.RenderTransform = null;
        _slides.Clear();
    }

    /// <summary>Arrow keys follow what the eye sees: left and right move between columns.</summary>
    public IInputElement? GetControl(NavigationDirection direction, IInputElement? from, bool wrap)
    {
        int index = from is Control c ? Children.IndexOf(c) : -1;
        int target = direction switch
        {
            NavigationDirection.First => 0,
            NavigationDirection.Last => Children.Count - 1,
            NavigationDirection.Up or NavigationDirection.Previous => index - 1,
            NavigationDirection.Down or NavigationDirection.Next => index + 1,
            NavigationDirection.Left => index - _rows,
            NavigationDirection.Right => index + _rows,
            _ => -1
        };
        return target >= 0 && target < Children.Count ? Children[target] : null;
    }
}
