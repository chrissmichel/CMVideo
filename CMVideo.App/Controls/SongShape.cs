using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using CMVideo.App.Visuals;

namespace CMVideo.App.Controls;

/// <summary>A small picture of a song in a list: its loudness, as wide as the song is long beside the others.</summary>
public sealed class SongShape : Control
{
    public static readonly StyledProperty<double[]?> HeightsProperty = AvaloniaProperty.Register<SongShape, double[]?>(nameof(Heights));
    public static readonly StyledProperty<double> ShareProperty = AvaloniaProperty.Register<SongShape, double>(nameof(Share), 1);
    public static readonly StyledProperty<IBrush?> FillProperty = AvaloniaProperty.Register<SongShape, IBrush?>(nameof(Fill));

    static SongShape() => AffectsRender<SongShape>(HeightsProperty, ShareProperty, FillProperty);

    public double[]? Heights { get => GetValue(HeightsProperty); set => SetValue(HeightsProperty, value); }

    /// <summary>The width to use, from 0 to 1.</summary>
    public double Share { get => GetValue(ShareProperty); set => SetValue(ShareProperty, value); }
    public IBrush? Fill { get => GetValue(FillProperty); set => SetValue(FillProperty, value); }

    public override void Render(DrawingContext context)
    {
        if (Heights is { Length: > 1 } heights) context.DrawGeometry(Fill, null, Hills.Ridge(heights, new Size(Bounds.Width * Share, Bounds.Height)));
    }
}
