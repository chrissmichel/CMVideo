using Avalonia;
using Avalonia.Controls;

namespace CMVideo.App.Controls;

/// <summary>Makes its content as tall as it is wide.</summary>
public sealed class Square : Decorator
{
    protected override Size MeasureOverride(Size available)
    {
        double side = double.IsFinite(available.Width) ? available.Width : 0;
        Child?.Measure(new Size(side, side));
        return new Size(side, side);
    }

    protected override Size ArrangeOverride(Size final)
    {
        Child?.Arrange(new Rect(final));
        return final;
    }
}
