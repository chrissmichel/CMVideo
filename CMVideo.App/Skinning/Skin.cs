using System.Globalization;
using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace CMVideo.App.Skinning;

/// <summary>
/// A look for one part of the app, read from a .json file. A brush is written as:
///   "#336699"                                       one color
///   ["0 #FFFFFF", "1 #C0D0E0"]                      a top-to-bottom gradient
///   { "angle": 120, "stops": ["0 #FFF", "1 #CCC"] } a gradient at an angle (180 = downward)
///   "@ground"                                       a live color, which follows the album (see ColorSet)
/// </summary>
public sealed class Skin
{
    private readonly Dictionary<string, object> _resources = [];

    public required string Name { get; init; }
    public required string FilePath { get; init; }

    /// <summary>Library skins: whether system-drawn details should suit a dark background.</summary>
    public bool IsDark { get; init; }

    /// <summary>Library skins: the player skin to start with, until the user picks one.</summary>
    public string? GoesWith { get; init; }

    /// <summary>Player skins: which arrangement of controls to use. See PlayerBar.</summary>
    public string Layout { get; init; } = "Orb";

    /// <summary>Whether any color follows the album that is playing.</summary>
    public bool IsLive => _resources.Values.Any(v => v is LiveColor);

    /// <summary>Every color, corner and size in the skin, by the name the views use.</summary>
    public IReadOnlyDictionary<string, object> Resources => _resources;

    /// <summary>One entry by name, for the small pictures on the settings page. Null when the skin leaves it out.</summary>
    public IBrush? this[string key] => Resolve(_resources.GetValueOrDefault(key)) as IBrush;

    public override string ToString() => Name;

    /// <summary>Resources for the views. Anything this skin leaves out comes from the fallback.</summary>
    public ResourceDictionary ToDictionary(Skin fallback)
    {
        var result = new ResourceDictionary();
        foreach (var (key, value) in fallback._resources) result[key] = Resolve(value);
        foreach (var (key, value) in _resources) result[key] = Resolve(value);
        return result;
    }

    public static Skin Load(string path)
    {
        var options = new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true };
        using var json = JsonDocument.Parse(File.ReadAllText(path), options);
        var root = json.RootElement;
        string? Text(string key) => root.TryGetProperty(key, out var value) ? value.GetString() : null;

        var skin = new Skin
        {
            FilePath = path,
            Name = Text("name") ?? Path.GetFileNameWithoutExtension(path),
            IsDark = root.TryGetProperty("dark", out var dark) && dark.GetBoolean(),
            GoesWith = Text("goesWith"),
            Layout = Text("layout") ?? "Orb"
        };
        if (Text("font") is { } font) skin._resources["SkinFont"] = new FontFamily(font);
        if (root.TryGetProperty("fontWeight", out var weight)) skin._resources["SkinFontWeight"] = (FontWeight)weight.GetInt32();
        skin.Read(root, "brushes", ParseBrush);
        skin.Read(root, "corners", v => new CornerRadius(v.GetDouble()));
        skin.Read(root, "numbers", v => v.GetDouble());
        return skin;
    }

    private void Read(JsonElement root, string group, Func<JsonElement, object> parse)
    {
        if (!root.TryGetProperty(group, out var items)) return;
        foreach (var item in items.EnumerateObject())
            _resources[item.Name] = parse(item.Value);
    }

    /// <summary>Stands for a live color until the skin is shown: the brushes themselves belong to the window's thread.</summary>
    private sealed record LiveColor(string Name);

    private static object? Resolve(object? value) => value is LiveColor live ? LiveColors.Brush(live.Name) : value;

    private static object ParseBrush(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.String when value.GetString() is ['@', .. var name] =>
            ColorSet.Names.Contains(name) ? new LiveColor(name) : throw new FormatException($"There is no color named \"@{name}\"."),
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
