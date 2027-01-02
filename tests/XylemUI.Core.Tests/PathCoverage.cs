using System.Numerics;

namespace XylemUI.Tests;

/// <summary>
/// How much of each square of a grid a shape covers, or what is kept of two, computed without <see cref="PathCombiner"/>: the curves are
/// cut into many lines, and the plane into bands between every two heights at which a line ends or two cross. In a band the lines have
/// one order, so what is inside is counted along it.
/// </summary>
/// <param name="low">The corner of the grid with the smallest coordinates.</param>
/// <param name="side">The side of a square.</param>
/// <param name="size">The number of squares across and down.</param>
internal sealed class PathCoverage(Vector2 low, double side, int size)
{
    /// <summary>
    /// Computes the covered shares of what an operation keeps of two shapes.
    /// </summary>
    /// <param name="a">The first shape.</param>
    /// <param name="b">The second shape.</param>
    /// <param name="operation">What is kept.</param>
    /// <param name="linesPerCurve">How many lines a curve is cut into.</param>
    /// <returns>The shares, row by row, each from 0 to 1.</returns>
    public double[] Of(PathGeometry a, PathGeometry b, PathOperation operation, int linesPerCurve)
    {
        List<Line> lines = [.. Lines(a, isSecond: false, linesPerCurve), .. Lines(b, isSecond: true, linesPerCurve)];
        lines.Sort(static (p, q) => p.Y0.CompareTo(q.Y0));
        List<double> heights = Heights(lines);
        var areas = new double[size * (size + 2)];
        var open = new List<Line>();
        var row = new List<(double X, Line Line)>();
        int next = 0;
        for (int i = 0; i + 1 < heights.Count; i++)
        {
            (double y0, double y1) = (heights[i], heights[i + 1]);
            if (!(y1 > y0))
            {
                continue;
            }

            double middle = (y0 + y1) / 2;
            _ = open.RemoveAll(line => line.Y1 <= middle);
            for (; next < lines.Count && lines[next].Y0 <= middle; next++)
            {
                if (lines[next].Y1 > middle)
                {
                    open.Add(lines[next]);
                }
            }

            row.Clear();
            foreach (Line line in open)
            {
                row.Add((line.At(middle), line));
            }

            row.Sort(static (p, q) => p.X.CompareTo(q.X));
            int windingA = 0;
            int windingB = 0;
            bool isInside = false;
            foreach ((_, Line line) in row)
            {
                _ = line.IsSecond ? windingB += line.Winding : windingA += line.Winding;
                bool isInA = a.FillRule == FillRule.EvenOdd ? (windingA & 1) != 0 : windingA != 0;
                bool isInB = b.FillRule == FillRule.EvenOdd ? (windingB & 1) != 0 : windingB != 0;
                bool now = operation switch
                {
                    PathOperation.Union => isInA || isInB,
                    PathOperation.Intersect => isInA && isInB,
                    PathOperation.Difference => isInA && !isInB,
                    _ => isInA != isInB,
                };
                if (now != isInside)
                {
                    Add(areas, new Line(line.At(y0), y0, line.At(y1), y1, 0, false), now ? 1 : -1);
                }

                isInside = now;
            }
        }

        return Sums(areas);
    }

    /// <summary>
    /// Computes the covered shares of a shape, each times how often the shape winds around it clockwise, as it is seen on the screen. A part
    /// that is covered twice shows as 2, and one whose contour goes the other way around as −1.
    /// </summary>
    /// <param name="path">The shape.</param>
    /// <param name="linesPerCurve">How many lines a curve is cut into.</param>
    /// <returns>The shares, row by row.</returns>
    public double[] Windings(PathGeometry path, int linesPerCurve)
    {
        var areas = new double[size * (size + 2)];
        foreach (Line line in Lines(path, isSecond: false, linesPerCurve))
        {
            // Clockwise, the left side of a shape goes up, to smaller y, and what is right of it is inside.
            Add(areas, line, -line.Winding);
        }

        return Sums(areas);
    }

    private static List<double> Heights(List<Line> lines)
    {
        List<double> heights = [.. lines.Select(line => line.Y0), .. lines.Select(line => line.Y1)];
        for (int i = 0; i < lines.Count; i++)
        {
            for (int k = i + 1; k < lines.Count && lines[k].Y0 < lines[i].Y1; k++)
            {
                (Line p, Line q) = (lines[i], lines[k]);
                double y0 = Math.Max(p.Y0, q.Y0);
                double y1 = Math.Min(p.Y1, q.Y1);
                double before = p.At(y0) - q.At(y0);
                double after = p.At(y1) - q.At(y1);
                if (y1 > y0 && before * after < 0)
                {
                    heights.Add(y0 + ((y1 - y0) * (before / (before - after))));
                }
            }
        }

        heights.Sort();
        return heights;
    }

    // The lines of a shape that go up or down, each from its smaller y to its larger one.
    private static IEnumerable<Line> Lines(PathGeometry path, bool isSecond, int linesPerCurve)
    {
        Vector2[] points = path.Points.ToArray();
        int next = 0;
        Vector2 start = default;
        Vector2 at = default;
        foreach (PathVerb verb in path.Verbs.ToArray())
        {
            Vector2 from = at;
            int degree = verb switch
            {
                PathVerb.Quad => 2,
                PathVerb.Cubic => 3,
                _ => 1,
            };
            Vector2[] curve;
            if (verb == PathVerb.Move)
            {
                curve = [from, start];
                at = start = points[next++];
            }
            else if (verb == PathVerb.Close)
            {
                curve = [from, start];
                at = start;
            }
            else
            {
                curve = [from, .. points[next..(next + degree)]];
                next += degree;
                at = curve[^1];
            }

            foreach (Line line in Cut(curve))
            {
                yield return line;
            }
        }

        foreach (Line line in Cut([at, start]))
        {
            yield return line;
        }

        IEnumerable<Line> Cut(Vector2[] curve)
        {
            int count = curve.Length == 2 ? 1 : linesPerCurve;
            (double x0, double y0) = (curve[0].X, curve[0].Y);
            for (int i = 1; i <= count; i++)
            {
                (double x1, double y1) = i == count ? (curve[^1].X, curve[^1].Y) : PointAt(curve, (double)i / count);
                if (y0 < y1)
                {
                    yield return new Line(x0, y0, x1, y1, 1, isSecond);
                }
                else if (y0 > y1)
                {
                    yield return new Line(x1, y1, x0, y0, -1, isSecond);
                }

                (x0, y0) = (x1, y1);
            }
        }
    }

    private static (double X, double Y) PointAt(Vector2[] curve, double t)
    {
        Span<double> x = stackalloc double[4];
        Span<double> y = stackalloc double[4];
        for (int i = 0; i < curve.Length; i++)
        {
            (x[i], y[i]) = (curve[i].X, curve[i].Y);
        }

        for (int left = curve.Length - 1; left > 0; left--)
        {
            for (int i = 0; i < left; i++)
            {
                x[i] += (x[i + 1] - x[i]) * t;
                y[i] += (y[i + 1] - y[i]) * t;
            }
        }

        return (x[0], y[0]);
    }

    // The mean of how much of a square's width is left of its right edge and right of x, for x from left to right.
    private static double Mean(double left, double right, double edge)
    {
        return right - left < 1e-12 ? Math.Clamp(edge - left, 0, 1) : (Integral(edge - left) - Integral(edge - right)) / (right - left);

        static double Integral(double t) =>
            t <= 0 ? 0
            : t <= 1 ? t * t / 2
            : t - 0.5;
    }

    // Adds what is right of a line, as the differences from each square to the next one in its row.
    private void Add(double[] areas, in Line line, double sign)
    {
        double x0 = (line.X0 - low.X) / side;
        double y0 = (line.Y0 - low.Y) / side;
        double x1 = (line.X1 - low.X) / side;
        double y1 = (line.Y1 - low.Y) / side;
        double slope = (x1 - x0) / (y1 - y0);
        for (int y = Math.Max((int)Math.Floor(y0), 0); y < size && y < y1; y++)
        {
            double from = Math.Max(y0, y);
            double to = Math.Min(y1, y + 1);
            if (to <= from)
            {
                continue;
            }

            double p = x0 + ((from - y0) * slope);
            double q = x0 + ((to - y0) * slope);
            (double left, double right) = p < q ? (p, q) : (q, p);
            double height = (to - from) * sign;
            double before = 0;
            int last = (int)Math.Floor(right);
            for (int x = (int)Math.Floor(left); x <= last; x++)
            {
                double covered = height * Mean(left, right, x + 1);
                Put(x, covered - before);
                before = covered;
            }

            Put(last + 1, height - before);

            void Put(int x, double value)
            {
                if (x <= size)
                {
                    areas[(y * (size + 2)) + Math.Max(x, 0)] += value;
                }
            }
        }
    }

    private double[] Sums(double[] areas)
    {
        var shares = new double[size * size];
        for (int y = 0; y < size; y++)
        {
            double sum = 0;
            for (int x = 0; x < size; x++)
            {
                sum += areas[(y * (size + 2)) + x];
                shares[(y * size) + x] = sum;
            }
        }

        return shares;
    }

    private readonly record struct Line(double X0, double Y0, double X1, double Y1, int Winding, bool IsSecond)
    {
        public double At(double y) => X0 + ((X1 - X0) * ((y - Y0) / (Y1 - Y0)));
    }
}
