using System.Globalization;
using System.Text.Json;
using Avalonia;
using Avalonia.Media;

namespace CMVideo.App.Skinning;

/// <summary>
/// A look for the whole app, read from a skin.json file. A brush is written as:
///   "#336699"                                       one color
///   ["0 #FFFFFF", "1 #C0D0E0"]                      a top-to-bottom gradient
///   { "angle": 120, "stops": ["0 #FFF", "1 #CCC"] } a gradient at an angle (180 = downward)
/// A skin may leave things out; whatever is missing comes from the Aero skin.
/// </summary>
public sealed class Skin
{
    public required string Name { get; init; }
    public string Author { get; init; } = "";
    public required string FilePath { get; init; }
    public Dictionary<string, IBrush> Brushes { get; } = [];
    public Dictionary<string, CornerRadius> Corners { get; } = [];
    public FontFamily? Font { get; private set; }

    public override string ToString() => Name;

    public static Skin Load(string path)
    {
        var options = new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true };
        using var json = JsonDocument.Parse(File.ReadAllText(path), options);
        var root = json.RootElement;
        var skin = new Skin
        {
            FilePath = path,
            Name = root.TryGetProperty("name", out var name) ? name.GetString()! : Path.GetFileName(Path.GetDirectoryName(path)!),
            Author = root.TryGetProperty("author", out var author) ? author.GetString()! : ""
        };
        if (root.TryGetProperty("font", out var font)) skin.Font = new FontFamily(font.GetString()!);
        if (root.TryGetProperty("brushes", out var brushes))
            foreach (var b in brushes.EnumerateObject())
                skin.Brushes[b.Name] = ParseBrush(b.Value);
        if (root.TryGetProperty("corners", out var corners))
            foreach (var c in corners.EnumerateObject())
                skin.Corners[c.Name] = new CornerRadius(c.Value.GetDouble());
        return skin;
    }

    private static IBrush ParseBrush(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.String => new SolidColorBrush(Color.Parse(value.GetString()!)).ToImmutable(),
        JsonValueKind.Array => Gradient(180, value),
        JsonValueKind.Object => Gradient(value.GetProperty("angle").GetDouble(), value.GetProperty("stops")),
        _ => throw new FormatException("A brush must be a color, a list of stops, or an object with angle and stops.")
    };

    private static IBrush Gradient(double angle, JsonElement stops)
    {
        double radians = angle * Math.PI / 180;
        double x = Math.Sin(radians) / 2, y = -Math.Cos(radians) / 2;
        var brush = new LinearGradientBrush
        {
            StartPoint = new RelativePoint(0.5 - x, 0.5 - y, RelativeUnit.Relative),
            EndPoint = new RelativePoint(0.5 + x, 0.5 + y, RelativeUnit.Relative)
        };
        foreach (var stop in stops.EnumerateArray())
        {
            string[] parts = stop.GetString()!.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            brush.GradientStops.Add(new GradientStop(Color.Parse(parts[1]), double.Parse(parts[0], CultureInfo.InvariantCulture)));
        }
        return brush.ToImmutable();
    }
}
