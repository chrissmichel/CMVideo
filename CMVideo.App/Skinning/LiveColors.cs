using Avalonia.Controls;
using Avalonia.Media;
using CMVideo.App.Motion;

namespace CMVideo.App.Skinning;

/// <summary>
/// The brushes behind "@ground", "@ink" and the other live colors in skins. There is one of each
/// for the whole app. Changing its color repaints whatever uses it, without touching the views.
/// </summary>
public static class LiveColors
{
    private const double FadeTime = 700;
    private static readonly Dictionary<string, SolidColorBrush> Brushes = [];
    private static readonly Tween Fade = new(() => _window, Step);
    private static TopLevel? _window;
    private static IReadOnlyList<Color> _from = [], _to = [];

    /// <summary>The colors being shown, or on their way.</summary>
    public static ColorSet? Current { get; private set; }

    public static IBrush Brush(string name)
    {
        if (!ColorSet.Names.Contains(name)) throw new FormatException($"There is no color named \"@{name}\".");
        if (!Brushes.TryGetValue(name, out var brush))
            Brushes[name] = brush = new SolidColorBrush(Current?.All[ColorSet.Names.ToList().IndexOf(name)] ?? Colors.Gray);
        return brush;
    }

    /// <summary>Changes to these colors, fading when there is a window to see it.</summary>
    public static void MoveTo(ColorSet colors, TopLevel? window)
    {
        if (colors == Current) return;
        bool first = Current is null;
        Current = colors;
        _window = first ? null : window;
        _from = ColorSet.Names.Select(n => ((SolidColorBrush)Brush(n)).Color).ToList();
        _to = colors.All;
        Fade.Start(FadeTime, Motions.Fade);
    }

    private static void Step(double t)
    {
        for (int i = 0; i < _to.Count; i++)
            ((SolidColorBrush)Brush(ColorSet.Names[i])).Color = Mix(_from[i], _to[i], t);
    }

    private static Color Mix(Color a, Color b, double t)
    {
        byte Part(byte x, byte y) => (byte)Math.Round(x + (y - x) * t);
        return Color.FromRgb(Part(a.R, b.R), Part(a.G, b.G), Part(a.B, b.B));
    }
}
