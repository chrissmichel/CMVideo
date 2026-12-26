using Avalonia;
using Avalonia.Controls;

namespace CMVideo.App.Controls;

/// <summary>Stacks rows and leaves out the ones that don't fit, so that none is cut in half.</summary>
public sealed class WholeRows : Panel
{
    protected override Size MeasureOverride(Size available)
    {
        foreach (var row in Children) row.Measure(available.WithHeight(double.PositiveInfinity));
        var shown = Children.Take(CountFitting(available.Height)).ToList();
        return new Size(shown.Select(r => r.DesiredSize.Width).DefaultIfEmpty().Max(), shown.Sum(r => r.DesiredSize.Height));
    }

    protected override Size ArrangeOverride(Size final)
    {
        int fitting = CountFitting(final.Height);
        double y = 0;
        for (int i = 0; i < Children.Count; i++)
        {
            var row = Children[i];
            row.IsEnabled = i < fitting; // Tab must not reach what can't be seen
            row.Arrange(new Rect(i < fitting ? 0 : -10_000, y, final.Width, row.DesiredSize.Height));
            y += row.DesiredSize.Height;
        }
        return final;
    }

    private int CountFitting(double height)
    {
        double y = 0;
        return Children.TakeWhile(r => (y += r.DesiredSize.Height) <= height + 0.5).Count();
    }
}
