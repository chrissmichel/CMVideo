using Avalonia;
using Avalonia.Media;

namespace CMVideo.App.Controls;

/// <summary>The volume as a ramp: low and thin when quiet, tall when loud.</summary>
public sealed class VolumeRamp : DragBar
{
    public static readonly StyledProperty<IBrush?> QuietProperty = SongGraph.QuietProperty.AddOwner<VolumeRamp>();
    public static readonly StyledProperty<IBrush?> PlayedProperty = SongGraph.PlayedProperty.AddOwner<VolumeRamp>();
    private const double RampHeight = 20;

    static VolumeRamp() => AffectsRender<VolumeRamp>(QuietProperty, PlayedProperty);

    public IBrush? Quiet { get => GetValue(QuietProperty); set => SetValue(QuietProperty, value); }
    public IBrush? Played { get => GetValue(PlayedProperty); set => SetValue(PlayedProperty, value); }

    protected override double Inset => 8; // easier to reach both ends
    protected override Point NumberPlace(double fraction) => base.NumberPlace(fraction).WithY(Bounds.Height / 2 - 34);

    public override void Render(DrawingContext context)
    {
        var bounds = new Rect(Bounds.Size);
        context.FillRectangle(Brushes.Transparent, bounds);
        double width = bounds.Width - 2 * Inset, bottom = (bounds.Height + RampHeight) / 2;
        var ramp = new StreamGeometry();
        using (var pen = ramp.Open())
        {
            pen.BeginFigure(new Point(Inset, bottom), true);
            pen.LineTo(new Point(Inset + width, bottom - RampHeight));
            pen.LineTo(new Point(Inset + width, bottom));
            pen.EndFigure(true);
        }
        context.DrawGeometry(Quiet, null, ramp);
        using (context.PushClip(new Rect(Inset, 0, width * Fraction, bounds.Height)))
            context.DrawGeometry(Played, null, ramp);
    }
}
