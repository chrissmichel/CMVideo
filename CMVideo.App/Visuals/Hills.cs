using Avalonia;
using Avalonia.Media;

namespace CMVideo.App.Visuals;

/// <summary>Turns a song's loudness into the outline of hills.</summary>
public static class Hills
{
    /// <summary>A smooth ridge through heights from 0 to 1, closed along the bottom.</summary>
    public static Geometry Ridge(IReadOnlyList<double> heights, Size size)
    {
        double X(int i) => i * size.Width / (heights.Count - 1);
        double Y(double h) => size.Height * (1 - h);
        var shape = new StreamGeometry();
        using var pen = shape.Open();
        pen.BeginFigure(new Point(0, size.Height), true);
        pen.LineTo(new Point(0, Y(heights[0])));
        for (int i = 1; i < heights.Count; i++) // curves meet halfway between the points, which rounds every corner
            pen.QuadraticBezierTo(new Point(X(i - 1), Y(heights[i - 1])), new Point((X(i - 1) + X(i)) / 2, Y((heights[i - 1] + heights[i]) / 2)));
        pen.LineTo(new Point(size.Width, Y(heights[^1])));
        pen.LineTo(new Point(size.Width, size.Height));
        pen.EndFigure(true);
        return shape;
    }

    /// <summary>Averages each height with its neighbors, for hills further away.</summary>
    public static double[] Smooth(IReadOnlyList<double> heights, int reach)
    {
        var result = new double[heights.Count];
        for (int i = 0; i < result.Length; i++)
        {
            int from = Math.Max(0, i - reach), to = Math.Min(result.Length - 1, i + reach);
            for (int j = from; j <= to; j++) result[i] += heights[j];
            result[i] /= to - from + 1;
        }
        return result;
    }

    /// <summary>The height at a place from 0 to 1 along the way, gliding between neighbors.</summary>
    public static double At(IReadOnlyList<double> heights, double place)
    {
        double x = Math.Clamp(place, 0, 1) * (heights.Count - 1);
        int i = Math.Min((int)x, heights.Count - 2);
        return heights[i] + (heights[i + 1] - heights[i]) * (x - i);
    }
}
