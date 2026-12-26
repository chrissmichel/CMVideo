namespace CMVideo.App.Skinning;

/// <summary>Finds the color a cover is remembered by: common enough to matter, strong enough to notice.</summary>
public static class CoverColor
{
    private const int Groups = 24, Rounds = 8;

    /// <summary>Takes the pixels as blue, green, red and one unused byte each.</summary>
    public static AlbumColor Pick(ReadOnlySpan<byte> pixels)
    {
        var groups = Group(CountColors(pixels));
        double total = groups.Sum(g => g.Count);

        // Very dark and very pale colors make poor backgrounds, so they count for less.
        var main = groups.MaxBy(g => Math.Sqrt(g.Count / total) * (g.Chroma + 0.012) * (g.L is > 0.3 and < 0.93 ? 1 : 0.35))!;
        var darkest = groups.Where(g => g.L < 0.42).MaxBy(g => g.Count);
        return new AlbumColor(main.L, main.Chroma, main.Hue, darkest?.Hue ?? main.Hue, darkest?.Chroma ?? 0);
    }

    private sealed record Spot(double L, double A, double B, double Count)
    {
        public double Chroma => Math.Sqrt(A * A + B * B);
        public double Hue => Math.Atan2(B, A);
        public double DistanceTo(Spot o) => (L - o.L) * (L - o.L) + (A - o.A) * (A - o.A) + (B - o.B) * (B - o.B);
    }

    /// <summary>Counts similar pixels together, which leaves a few hundred colors instead of many thousands.</summary>
    private static List<Spot> CountColors(ReadOnlySpan<byte> pixels)
    {
        var sums = new Dictionary<int, (long R, long G, long B, int Count)>();
        for (int i = 0; i + 3 < pixels.Length; i += 4)
        {
            byte b = pixels[i], g = pixels[i + 1], r = pixels[i + 2];
            int key = r >> 4 << 8 | g >> 4 << 4 | b >> 4;
            var (sr, sg, sb, n) = sums.GetValueOrDefault(key);
            sums[key] = (sr + r, sg + g, sb + b, n + 1);
        }
        return sums.OrderBy(s => s.Key).Select(s =>
        {
            var (r, g, b, n) = s.Value;
            var (l, a, bb) = Oklch.ToLab((byte)(r / n), (byte)(g / n), (byte)(b / n));
            return new Spot(l, a, bb, n);
        }).ToList();
    }

    /// <summary>Gathers the colors around a few centers (k-means). Always gives the same answer for the same picture.</summary>
    private static List<Spot> Group(List<Spot> colors)
    {
        var centers = new List<Spot> { colors.MaxBy(c => c.Count)! };
        while (centers.Count < Math.Min(Groups, colors.Count))
            centers.Add(colors.MaxBy(c => c.Count * centers.Min(c.DistanceTo))!); // common, and unlike the ones so far

        for (int round = 0; round < Rounds; round++)
        {
            centers = colors.GroupBy(c => Enumerable.Range(0, centers.Count).MinBy(i => c.DistanceTo(centers[i]))).Select(g =>
            {
                double n = g.Sum(c => c.Count);
                return new Spot(g.Sum(c => c.L * c.Count) / n, g.Sum(c => c.A * c.Count) / n, g.Sum(c => c.B * c.Count) / n, n);
            }).ToList();
        }
        return centers;
    }
}
