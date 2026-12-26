using Avalonia.Media;

namespace CMVideo.App.Skinning;

/// <summary>The few colors the album look is drawn with. Skins refer to them as "@ground", "@ink" and so on.</summary>
public sealed record ColorSet(
    Color Ground, Color Light, Color Quiet, Color Played, Color Ink,
    Color Bar, Color BarInk, Color BarQuiet, Color Number, Color NumberInk, Color Menu, Color MenuLine)
{
    /// <summary>The names skins use, in the order of the colors above.</summary>
    public static readonly IReadOnlyList<string> Names =
        ["ground", "light", "quiet", "played", "ink", "bar", "barInk", "barQuiet", "number", "numberInk", "menu", "menuLine"];

    public IReadOnlyList<Color> All => [Ground, Light, Quiet, Played, Ink, Bar, BarInk, BarQuiet, Number, NumberInk, Menu, MenuLine];
}

/// <summary>
/// The one color an album stands for, from which its bright, soft and dark looks are made.
/// Lightness, Chroma (strength) and Hue are in OKLCH, where equal steps look equal to the eye;
/// that is what keeps text readable on every album without checking each one by hand.
/// </summary>
public sealed record AlbumColor(double Lightness, double Chroma, double Hue, double InkHue, double InkChroma)
{
    /// <summary>The colors offered under "One color".</summary>
    public static readonly IReadOnlyList<(string Name, AlbumColor Color)> Fixed =
    [
        ("Stone", FromDegrees(0.80, 0.012, 90)), ("Moss", FromDegrees(0.76, 0.085, 125)),
        ("Sea", FromDegrees(0.75, 0.085, 215)), ("Rose", FromDegrees(0.77, 0.10, 5)),
    ];

    private double L => Math.Clamp(Lightness, 0.70, 0.84);
    private double C => Math.Min(0.145, Chroma * 1.02);
    private bool HasInkHue => InkChroma > 0.02; // a gray cover should not get a tinted ink
    private double DarkHue => HasInkHue ? InkHue : Hue;

    /// <summary>The album at full strength: Now Playing and album pages.</summary>
    public ColorSet Bright()
    {
        Color ink = Oklch.ToColor(0.215, HasInkHue ? 0.035 : Math.Min(0.035, C * 0.4), DarkHue), ground = Oklch.ToColor(L, C, Hue);
        Color light = Oklch.ToColor(L + 0.065, C * 0.8, Hue), quiet = Oklch.ToColor(L - 0.115, C, Hue);
        return new ColorSet(ground, light, quiet, Oklch.ToColor(L - 0.24, C * 0.95, Hue), ink,
            ink, ground, Oklch.ToColor(0.40, HasInkHue ? 0.05 : Math.Min(0.05, C * 0.5), DarkHue), ink, ground, light, quiet);
    }

    /// <summary>A pale tint for browsing, where the full color would be too much. Menus keep it, to stand out.</summary>
    public ColorSet Soft()
    {
        double c = Math.Min(C, Oklch.StrongestChroma(L, C, Hue));
        return Bright() with
        {
            Ground = Oklch.ToColor(0.955, Math.Min(0.022, c * 0.2), Hue), Light = Oklch.ToColor(0.895, Math.Min(0.05, c * 0.42), Hue),
            Quiet = Oklch.ToColor(0.80, Math.Min(0.095, c * 0.8), Hue), Played = Oklch.ToColor(0.60, c * 0.9, Hue)
        };
    }

    public ColorSet Dark()
    {
        Color bar = Oklch.ToColor(0.205, Math.Min(0.05, C * 0.5), DarkHue), barInk = Oklch.ToColor(0.80, C * 0.9, Hue);
        Color light = Oklch.ToColor(0.35, Math.Min(0.07, C * 0.6), DarkHue), quiet = Oklch.ToColor(0.42, C * 0.6, Hue);
        return new ColorSet(Oklch.ToColor(0.27, Math.Min(0.06, C * 0.6), DarkHue), light, quiet, Oklch.ToColor(0.60, C * 0.9, Hue), Oklch.ToColor(0.90, Math.Min(0.06, C * 0.5), Hue),
            bar, barInk, Oklch.ToColor(0.40, HasInkHue ? 0.05 : Math.Min(0.05, C * 0.5), DarkHue), barInk, bar, light, quiet);
    }

    private static AlbumColor FromDegrees(double lightness, double chroma, double degrees) =>
        new(lightness, chroma, degrees * Math.PI / 180, degrees * Math.PI / 180, 0);
}

/// <summary>Conversion between screen colors and OKLab/OKLCH.</summary>
public static class Oklch
{
    public static (double L, double A, double B) ToLab(byte red, byte green, byte blue)
    {
        double r = Linear(red), g = Linear(green), b = Linear(blue);
        double l = Math.Cbrt(0.4122214708 * r + 0.5363325363 * g + 0.0514459929 * b);
        double m = Math.Cbrt(0.2119034982 * r + 0.6806995451 * g + 0.1073969566 * b);
        double s = Math.Cbrt(0.0883024619 * r + 0.2817188376 * g + 0.6299787005 * b);
        return (0.2104542553 * l + 0.793617785 * m - 0.0040720468 * s,
            1.9779984951 * l - 2.428592205 * m + 0.4505937099 * s,
            0.0259040371 * l + 0.7827717662 * m - 0.808675766 * s);
    }

    /// <summary>The nearest color a screen can show: strength is given up before lightness or hue.</summary>
    public static Color ToColor(double lightness, double chroma, double hue)
    {
        var (r, g, b) = ToLinear(lightness, StrongestChroma(lightness, chroma, hue), hue);
        return Color.FromRgb(Encode(r), Encode(g), Encode(b));
    }

    public static double StrongestChroma(double lightness, double chroma, double hue)
    {
        static bool Fits(double v) => v is >= -1e-4 and <= 1.0001;
        while (chroma >= 0.002)
        {
            var (r, g, b) = ToLinear(lightness, chroma, hue);
            if (Fits(r) && Fits(g) && Fits(b)) break;
            chroma *= 0.96;
        }
        return chroma;
    }

    private static (double R, double G, double B) ToLinear(double lightness, double chroma, double hue)
    {
        double a = chroma * Math.Cos(hue), b = chroma * Math.Sin(hue);
        double l = Math.Pow(lightness + 0.3963377774 * a + 0.2158037573 * b, 3);
        double m = Math.Pow(lightness - 0.1055613458 * a - 0.0638541728 * b, 3);
        double s = Math.Pow(lightness - 0.0894841775 * a - 1.291485548 * b, 3);
        return (4.0767416621 * l - 3.3077115913 * m + 0.2309699292 * s,
            -1.2684380046 * l + 2.6097574011 * m - 0.3413193965 * s,
            -0.0041960863 * l - 0.7034186147 * m + 1.707614701 * s);
    }

    private static double Linear(byte value)
    {
        double v = value / 255.0;
        return v <= 0.04045 ? v / 12.92 : Math.Pow((v + 0.055) / 1.055, 2.4);
    }

    private static byte Encode(double v) =>
        (byte)Math.Round(255 * Math.Clamp(v <= 0.0031308 ? 12.92 * v : 1.055 * Math.Pow(v, 1 / 2.4) - 0.055, 0, 1));
}
