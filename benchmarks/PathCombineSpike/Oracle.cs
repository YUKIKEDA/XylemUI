namespace R15;

// The exact shares of a raster that a combination of two shapes covers, without the combiner's arrangement: each curve is cut into many
// lines, the plane into bands between every two heights at which a line ends or two cross, and in a band the lines are in one order.
public static class Oracle
{
    record struct Line(double X0, double Y0, double X1, double Y1, int Wind, bool Second)
    {
        public readonly double At(double y) => X0 + ((X1 - X0) * ((y - Y0) / (Y1 - Y0)));
    }

    static void Add(List<Line> to, Shape s, bool second, int steps)
    {
        foreach (Curve c in s.Curves)
        {
            int n = c.Degree == 1 ? 1 : steps;
            Pt p = c.A;
            for (int i = 1; i <= n; i++)
            {
                Pt q = i == n ? c.End : c.At((double)i / n);
                if (p.Y < q.Y) to.Add(new Line(p.X, p.Y, q.X, q.Y, 1, second));
                else if (p.Y > q.Y) to.Add(new Line(q.X, q.Y, p.X, p.Y, -1, second));
                p = q;
            }
        }
    }

    public static double[] Combined(Shape a, Shape b, Op op, Pt low, double pixel, int size, int steps)
    {
        List<Line> lines = [];
        Add(lines, a, false, steps); Add(lines, b, true, steps);
        List<double> ys = [];
        foreach (Line l in lines) { ys.Add(l.Y0); ys.Add(l.Y1); }
        lines.Sort((p, q) => p.Y0.CompareTo(q.Y0));
        for (int i = 0; i < lines.Count; i++)
            for (int j = i + 1; j < lines.Count && lines[j].Y0 < lines[i].Y1; j++)
            {
                Line p = lines[i], q = lines[j];
                double y0 = Math.Max(p.Y0, q.Y0), y1 = Math.Min(p.Y1, q.Y1);
                if (y1 <= y0) continue;
                double d0 = p.At(y0) - q.At(y0), d1 = p.At(y1) - q.At(y1);
                if (d0 * d1 < 0) ys.Add(y0 + ((y1 - y0) * (d0 / (d0 - d1))));
            }
        ys.Sort();
        var area = new double[size * (size + 2)];
        List<(double Mid, Line Line)> row = [];
        for (int k = 0; k + 1 < ys.Count; k++)
        {
            double y0 = ys[k], y1 = ys[k + 1];
            if (!(y1 > y0)) continue;
            double mid = (y0 + y1) / 2;
            row.Clear();
            foreach (Line l in lines) { if (l.Y0 > mid) break; if (l.Y1 > mid) row.Add((l.At(mid), l)); }
            row.Sort((p, q) => p.Mid.CompareTo(q.Mid));
            int wa = 0, wb = 0;
            bool inside = false;
            foreach ((_, Line l) in row)
            {
                if (l.Second) wb += l.Wind; else wa += l.Wind;
                bool p = a.EvenOdd ? (wa & 1) != 0 : wa != 0, q = b.EvenOdd ? (wb & 1) != 0 : wb != 0;
                bool now = op switch { Op.Union => p || q, Op.Intersect => p && q, Op.Difference => p && !q, _ => p != q };
                if (now != inside) Accumulate(area, size, (l.At(y0) - low.X) / pixel, (y0 - low.Y) / pixel, (l.At(y1) - low.X) / pixel, (y1 - low.Y) / pixel, now ? 1 : -1);
                inside = now;
            }
        }
        return Sum(area, size);
    }

    // The signed shares of one shape whose contours do not overlap: one that is covered twice, or the wrong way around, shows.
    public static double[] Signed(Shape s, Pt low, double pixel, int size, int steps)
    {
        List<Line> lines = [];
        Add(lines, s, false, steps);
        var area = new double[size * (size + 2)];
        foreach (Line l in lines) Accumulate(area, size, (l.X0 - low.X) / pixel, (l.Y0 - low.Y) / pixel, (l.X1 - low.X) / pixel, (l.Y1 - low.Y) / pixel, -l.Wind);
        return Sum(area, size);
    }

    // Everything right of a line that goes up by y1 - y0 rows, as differences along each row.
    static void Accumulate(double[] area, int size, double x0, double y0, double x1, double y1, double sign)
    {
        if (!(y1 > y0)) return;
        double slope = (x1 - x0) / (y1 - y0);
        for (int y = Math.Max((int)Math.Floor(y0), 0); y < size && y < y1; y++)
        {
            double a = Math.Max(y0, y), b = Math.Min(y1, y + 1);
            if (b <= a) continue;
            double p = x0 + ((a - y0) * slope), q = x0 + ((b - y0) * slope), h = (b - a) * sign;
            (double l, double r) = p < q ? (p, q) : (q, p);
            int first = (int)Math.Floor(l), last = (int)Math.Floor(r);
            double before = 0;
            for (int x = first; x <= last; x++)
            {
                // The mean over the line of how much of the pixel is right of it, and of all the pixels up to this one.
                double covered = h * Mean(l, r, x + 1);
                Put(y, x, covered - before);
                before = covered;
            }
            Put(y, last + 1, h - before);
        }
        void Put(int y, int x, double v) { if (x <= size) area[(y * (size + 2)) + Math.Max(x, 0)] += v; }
    }

    // The mean of clamp(edge - x, 0, 1) for x over [l, r].
    static double Mean(double l, double r, double edge)
    {
        if (r - l < 1e-12) return Math.Clamp(edge - l, 0, 1);
        return (G(edge - l) - G(edge - r)) / (r - l);
        static double G(double t) => t <= 0 ? 0 : t <= 1 ? t * t / 2 : t - 0.5;
    }

    static double[] Sum(double[] area, int size)
    {
        var to = new double[size * size];
        for (int y = 0; y < size; y++) { double s = 0; for (int x = 0; x < size; x++) { s += area[(y * (size + 2)) + x]; to[(y * size) + x] = s; } }
        return to;
    }
}
