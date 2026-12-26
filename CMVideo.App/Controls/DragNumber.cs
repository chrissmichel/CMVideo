using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Media;
using CMVideo.App.Motion;

namespace CMVideo.App.Controls;

/// <summary>
/// The number that pops up over the pointer while something is dragged. It floats above the whole
/// window, stays inside its edges, and its notch keeps pointing at the place being held.
/// </summary>
public sealed class DragNumber : Decorator
{
    private const double Tall = 36, Notch = 7, Sideways = 14, Rise = 8, Edge = 4;
    private readonly TextBlock _text = new() { FontSize = 18, FontWeight = FontWeight.Bold, VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center, FontFeatures = FontFeatureCollection.Parse("tnum") };
    private readonly ScaleTransform _scale = new();
    private readonly TranslateTransform _move = new();
    private readonly Tween _pop;
    private OverlayLayer? _layer;
    private double _from, _to, _now, _pointer;

    public DragNumber()
    {
        IsHitTestVisible = false;
        Height = Tall + Notch;
        Padding = new Thickness(Sideways, 0, Sideways, Notch);
        Child = _text;
        RenderTransform = new TransformGroup { Children = { _scale, _move } };
        _pop = new Tween(this, t => Pose(_from + (_to - _from) * t));
    }

    public bool IsShown { get; private set; }
    public string? Text { get => _text.Text; set => _text.Text = value; }
    public IBrush? Face { get; set; }
    public IBrush? Ink { get => _text.Foreground; set => _text.Foreground = value; }

    public void Show(Control over)
    {
        if (IsShown || OverlayLayer.GetOverlayLayer(over) is not { } layer) return;
        IsShown = true;
        if (_layer is null)
        {
            _layer = layer;
            layer.Children.Add(this);
            Pose(0);
        }
        Pop(1, 200);
    }

    public void Hide()
    {
        if (!IsShown) return;
        IsShown = false;
        Pop(0, 140);
    }

    /// <summary>Stands just above a point of the control being dragged.</summary>
    public void Place(Control over, Point at)
    {
        if (_layer is null || TopLevel.GetTopLevel(over) is not { } window || over.TranslatePoint(at, window) is not { } place) return;
        Measure(Size.Infinity);
        double width = DesiredSize.Width;
        double left = Math.Clamp(place.X - width / 2, Edge, Math.Max(Edge, window.ClientSize.Width - width - Edge));
        _pointer = Math.Clamp(place.X - left, Notch + 2, Math.Max(Notch + 2, width - Notch - 2));
        Canvas.SetLeft(this, left);
        Canvas.SetTop(this, place.Y - Tall - Notch);
        RenderTransformOrigin = new RelativePoint(_pointer, Tall + Notch, RelativeUnit.Absolute); // grows out of the pointer
        InvalidateVisual();
    }

    public override void Render(DrawingContext context)
    {
        context.FillRectangle(Face ?? Brushes.Black, new Rect(0, 0, Bounds.Width, Tall));
        var notch = new StreamGeometry();
        using (var g = notch.Open())
        {
            g.BeginFigure(new Point(_pointer - Notch, Tall - 0.5), true);
            g.LineTo(new Point(_pointer + Notch, Tall - 0.5));
            g.LineTo(new Point(_pointer, Tall + Notch));
            g.EndFigure(true);
        }
        context.DrawGeometry(Face ?? Brushes.Black, null, notch);
    }

    private void Pop(double to, double milliseconds)
    {
        (_from, _to) = (_now, to);
        _pop.Start(milliseconds, Motions.Out, done: () =>
        {
            if (IsShown) return;
            _layer?.Children.Remove(this);
            _layer = null;
        });
    }

    private void Pose(double shown)
    {
        _now = shown;
        Opacity = shown;
        double size = Motions.IsCalm ? 1 : 0.9 + 0.1 * shown;
        _scale.ScaleX = _scale.ScaleY = size;
        _move.Y = Motions.IsCalm ? 0 : Rise * (1 - shown);
    }
}
