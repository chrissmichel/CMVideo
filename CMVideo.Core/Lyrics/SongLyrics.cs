using System.Globalization;
using System.Text.RegularExpressions;

namespace CMVideo.Core.Lyrics;

/// <summary>One line of a song. Time is when it is sung, or null when nobody noted it.</summary>
public sealed record LyricLine(string Text, TimeSpan? Time);

/// <summary>A song's words, with the place they came from.</summary>
public sealed partial record SongLyrics(IReadOnlyList<LyricLine> Lines, string Source)
{
    public bool IsTimed { get; } = Lines.Any(l => l.Time is not null);

    /// <summary>
    /// Reads plain text, or the common .lrc format, where each line starts with times such as
    /// [01:23.45]. A line that is sung several times may carry several. Null when there are no words.
    /// </summary>
    public static SongLyrics? Parse(string? text, string source)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        var lines = text.ReplaceLineEndings("\n").Split('\n').Select(l => l.Trim()).ToList();

        var timed = new List<LyricLine>();
        var shift = TimeSpan.Zero;
        foreach (string line in lines)
        {
            if (Offset().Match(line) is { Success: true } offset)
                shift = TimeSpan.FromMilliseconds(int.Parse(offset.Groups[1].Value, CultureInfo.InvariantCulture)); // positive means earlier
            var times = Times().Match(line);
            if (!times.Success) continue;
            string words = InnerTime().Replace(line[times.Length..], "").Trim();
            foreach (Capture time in times.Groups["time"].Captures)
                timed.Add(new LyricLine(words, ParseTime(time.Value)));
        }

        if (timed.Count == 0)
        {
            var plain = lines.Where(l => !Tag().IsMatch(l)).SkipWhile(l => l.Length == 0).Reverse().SkipWhile(l => l.Length == 0).Reverse().ToList();
            return plain.Count == 0 ? null : new SongLyrics(plain.Select(l => new LyricLine(l, null)).ToList(), source);
        }
        if (timed.All(l => l.Text.Length == 0)) return null;
        return new SongLyrics(timed.Select(l => l with { Time = Later(l.Time!.Value - shift) }).OrderBy(l => l.Time).ToList(), source);
    }

    /// <summary>The line being sung at this moment, or -1 before the first one.</summary>
    public int LineAt(TimeSpan position)
    {
        int current = -1;
        for (int i = 0; i < Lines.Count && Lines[i].Time <= position; i++)
            if (Lines[i].Text.Length > 0) current = i; // during a pause, stay on the line before it
        return current;
    }

    private static TimeSpan Later(TimeSpan time) => time < TimeSpan.Zero ? TimeSpan.Zero : time;

    private static TimeSpan ParseTime(string time)
    {
        string[] parts = time.Split(':');
        return TimeSpan.FromSeconds(int.Parse(parts[0], CultureInfo.InvariantCulture) * 60 + double.Parse(parts[1], CultureInfo.InvariantCulture));
    }

    [GeneratedRegex(@"^(?:\s*\[(?<time>\d{1,3}:\d{1,2}(?:\.\d{1,3})?)\])+")]
    private static partial Regex Times();
    [GeneratedRegex(@"<\d{1,3}:\d{1,2}(?:\.\d{1,3})?>")]
    private static partial Regex InnerTime(); // some files time every word
    [GeneratedRegex(@"^\[offset:\s*([+-]?\d{1,7})\s*\]$", RegexOptions.IgnoreCase)]
    private static partial Regex Offset();
    [GeneratedRegex(@"^\[[a-z#]+:.*\]$", RegexOptions.IgnoreCase)]
    private static partial Regex Tag(); // [ar:...], [ti:...] and the like
}
