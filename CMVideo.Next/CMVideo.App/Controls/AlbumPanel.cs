using Avalonia;
using Avalonia.Controls;

namespace CMVideo.App.Controls;

/// <summary>
/// Places an album's cover (first child) beside its songs (second child). When space runs short
/// the cover gives way little by little, so the songs stay readable at any zoom.
/// </summary>
public sealed class AlbumPanel : Panel
{
    private const double LargestCover = 200, SmallestCover = 84, Gap = 28, SongsNeed = 330;

    private static double CoverSize(double width) =>
        double.IsFinite(width) ? Math.Clamp(width - Gap - SongsNeed, SmallestCover, LargestCover) : LargestCover;

    protected override Size MeasureOverride(Size available)
    {
        double cover = CoverSize(available.Width);
        Children[0].Measure(new Size(cover, cover));
        Children[1].Measure(new Size(Math.Max(0, available.Width - cover - Gap), double.PositiveInfinity));
        return new Size(cover + Gap + Children[1].DesiredSize.Width, Math.Max(cover, Children[1].DesiredSize.Height));
    }

    protected override Size ArrangeOverride(Size final)
    {
        double cover = CoverSize(final.Width);
        Children[0].Arrange(new Rect(0, 0, cover, cover));
        Children[1].Arrange(new Rect(cover + Gap, 0, Math.Max(0, final.Width - cover - Gap), final.Height));
        return final;
    }
}
