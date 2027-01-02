using System.Diagnostics;
using System.Globalization;
using R15;

if (args[0] == "test") return Tests.Run(int.Parse(args[1]), args.Length > 2 ? int.Parse(args[2]) : -1);
return Bench(args[1], int.Parse(args[2]));

static int Bench(string scene, int runs)
{
    (Shape a, Shape b) = scene switch
    {
        "circles" => (Make.Circle(50, 50, 40), Make.Circle(80, 60, 40)),
        "outline-100" => (Make.Outline(100, 1, 0), Make.Outline(100, 2, 30)),
        "outline-1000" => (Make.Outline(1000, 3, 0), Make.Outline(1000, 4, 30)),
        "curves-100" => (Make.Smooth(100, 1, 0), Make.Smooth(100, 2, 30)),
        "curves-1000" => (Make.Smooth(1000, 3, 0), Make.Smooth(1000, 4, 30)),
        _ => throw new ArgumentException(scene),
    };
    var combiner = new Combiner();
    var result = new Shape();
    var all = new List<string>();
    foreach (Op op in new[] { Op.Union, Op.Intersect, Op.Difference, Op.Xor })
    {
        long first = Stopwatch.GetTimestamp();
        combiner.Combine(a, b, op, result);
        double firstUs = Stopwatch.GetElapsedTime(first).TotalMicroseconds;
        for (int i = 0; i < 20; i++) combiner.Combine(a, b, op, result);
        Array.Clear(combiner.Stages);
        var times = new double[runs];
        long bytes = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < runs; i++)
        {
            long start = Stopwatch.GetTimestamp();
            combiner.Combine(a, b, op, result);
            times[i] = Stopwatch.GetElapsedTime(start).TotalMicroseconds;
        }
        bytes = GC.GetAllocatedBytesForCurrentThread() - bytes;
        Array.Sort(times);
        string n = op.ToString().ToLowerInvariant();
        all.Add(string.Create(CultureInfo.InvariantCulture, $"\"{n}_us\":{times[runs / 2]:0.00},\"{n}_us_p95\":{times[runs * 95 / 100]:0.00},\"{n}_stages_us\":[{string.Join(',', combiner.Stages.Select(s => (s * 1e6 / Stopwatch.Frequency / runs).ToString("0.0", CultureInfo.InvariantCulture)))}],\"{n}_first_us\":{firstUs:0.00},\"{n}_bytes\":{(double)bytes / runs:0.##},\"{n}_curves\":{result.Curves.Count},\"{n}_contours\":{result.Starts.Count}"));
    }
    Console.WriteLine($"{{\"scenario\":\"combine\",\"scene\":\"{scene}\",\"chords\":{combiner.Segments},\"crossings\":{combiner.Crossings},\"halvings\":{combiner.Halvings},\"rounds\":{combiner.Rounds},{string.Join(',', all)}}}");
    return 0;
}

static class Make
{
    const double K = 0.5522847498307936;
    public static Shape Circle(double x, double y, double r) { var s = new Shape(); AddCircle(s, x, y, r, 0, true); return s; }

    public static void AddCircle(Shape s, double x, double y, double r, double turn, bool forward)
    {
        double c = Math.Cos(turn), d = Math.Sin(turn);
        Pt At(double u, double v) => new((float)(x + (r * ((u * c) - (v * d)))), (float)(y + (r * ((u * d) + (v * c)))));
        var all = new List<Curve>();
        (double, double)[] p = [(1, 0), (0, 1), (-1, 0), (0, -1), (1, 0)];
        for (int i = 0; i < 4; i++)
        {
            (double a, double b) = p[i]; (double e, double f) = p[i + 1];
            all.Add(Curve.Cubic(At(a, b), At(a + (K * e), b + (K * f)), At(e + (K * a), f + (K * b)), At(e, f)));
        }
        Add(s, all, forward);
    }

    public static void Add(Shape s, List<Curve> curves, bool forward)
    {
        s.Starts.Add(s.Curves.Count);
        if (forward) { s.Curves.AddRange(curves); return; }
        for (int i = curves.Count - 1; i >= 0; i--) { Curve c = curves[i]; s.Curves.Add(c.Degree switch { 1 => Curve.Line(c.B, c.A), 2 => Curve.Quad(c.C, c.B, c.A), _ => Curve.Cubic(c.D, c.C, c.B, c.A) }); }
    }

    static Pt[] Around(int n, int seed, double dx)
    {
        var r = new Random(seed);
        var p = new Pt[n];
        double wave = 0;
        for (int i = 0; i < n; i++)
        {
            double a = Math.Tau * i / n;
            wave = (wave * 0.8) + ((r.NextDouble() - 0.5) * 20);
            double radius = 100 + wave + (15 * Math.Sin(a * 9));
            p[i] = new((float)(150 + dx + (radius * Math.Cos(a))), (float)(150 + (radius * Math.Sin(a))));
        }
        return p;
    }

    public static void Polygon(Shape s, Pt[] p, bool forward = true) => Add(s, [.. p.Select((q, i) => Curve.Line(q, p[(i + 1) % p.Length]))], forward);
    public static Shape Outline(int n, int seed, double dx) { var s = new Shape(); Polygon(s, Around(n, seed, dx)); return s; }

    public static Shape Smooth(int n, int seed, double dx)
    {
        var s = new Shape();
        Pt[] p = Around(n, seed, dx);
        Pt At(int i) => p[(i + n) % n];
        Add(s, [.. p.Select((q, i) => Curve.Cubic(q, q + ((At(i + 1) - At(i - 1)) * (1 / 6.0)), At(i + 1) - ((At(i + 2) - q) * (1 / 6.0)), At(i + 1)))], true);
        return s;
    }
}

static class Tests
{
    public static int Run(int count, int only)
    {
        int failed = 0, dropped = 0, most = 0;
        var worst = new SortedDictionary<string, (double Off, int Seed, int N)>();
        var combiner = new Combiner { Trail = only >= 0 };
        for (int seed = only < 0 ? 0 : only; seed < (only < 0 ? count : only + 1); seed++)
        {
            var random = new Random(seed);
            string kind = (seed % 7) switch { 0 => "grid polygons", 1 => "float polygons", 2 => "circles", 3 => "cubics", 4 => "rectangles that touch", 5 => "the same shape", _ => "near copies" };
            Shape a = Random(random, seed % 7), b = Random(random, seed % 7);
            if (seed % 7 == 5) b = Copy(a, 0, random.Next(2) == 0);
            if (seed % 7 == 6) b = Copy(a, Math.Pow(10, -random.Next(1, 7)), random.Next(2) == 0);
            a.EvenOdd = random.Next(2) == 0; b.EvenOdd = random.Next(2) == 0;
            foreach (Op op in Enum.GetValues<Op>())
            {
                var result = new Shape();
                string? wrong = null;
                double off = 0;
                try
                {
                    // Combined at another size and brought back: the sizes an app uses are not the test's 100.
                    double size = (seed / 7 % 4) switch { 0 => 1, 1 => 0.013, 2 => 170, _ => 1.7e6 };
                    Shape big = Sized(a, size), other = Sized(b, size);
                    combiner.Combine(big, other, op, result);
                    if (only >= 0) combiner.Check();
                    Shape into = (seed & 1) == 0 ? big : other;
                    var apart = new List<Curve>(result.Curves);
                    combiner.Combine(big, other, op, into);
                    if (!apart.SequenceEqual(into.Curves)) wrong = "another result when written into an input";
                    result = Sized(result, 1 / size);
                    dropped += combiner.Dropped; most = Math.Max(most, combiner.Rounds);
                    // The reference cuts the curves itself; where it is off by its own lines, it cuts them finer.
                    double[] want = [], got = [];
                    foreach (int steps in (ReadOnlySpan<int>)[60, 1000])
                    {
                        want = Oracle.Combined(a, b, op, new(-10, -10), 2, 64, steps);
                        got = Oracle.Signed(result, new(-10, -10), 2, 64, steps);
                        off = 0;
                        for (int i = 0; i < want.Length; i++) off = Math.Max(off, Math.Abs(want[i] - got[i]));
                        if (off <= 0.004) break;
                    }
                    if (only >= 0 && off > 0.004)
                    {
                        for (int i = 0; i < want.Length; i++) if (Math.Abs(want[i] - got[i]) > 0.01) { Console.WriteLine($"at {(i % 64 * 2) - 10},{(i / 64 * 2) - 10}: want {want[i]:0.000}, got {got[i]:0.000}"); if (i % 7 == 0) break; }
                        foreach (Shape s in new[] { a, b }) Console.WriteLine($"{(s.EvenOdd ? "odd" : "nonzero")} " + string.Join(" ", s.Curves.Select((q, i) => (s.Starts.Contains(i) ? "| " : "") + $"{q.A.X:0.##},{q.A.Y:0.##}")));
                        Console.WriteLine("result " + string.Join(" ", result.Curves.Select((q, i) => (result.Starts.Contains(i) ? "| " : "") + $"{q.A.X:0.##},{q.A.Y:0.##}")));
                    }
                    if (off > 0.004) wrong ??= $"off by {off:0.0000}";
                    for (int k = 0; k < result.Starts.Count; k++)
                    {
                        int from = result.Starts[k], to = k + 1 < result.Starts.Count ? result.Starts[k + 1] : result.Curves.Count;
                        for (int i = from; i < to; i++) if (result.Curves[i].End != result.Curves[i + 1 < to ? i + 1 : from].A) wrong ??= "an open contour";
                    }
                }
                catch (Exception e) { wrong = e.GetType().Name + ": " + e.Message + " " + e.StackTrace?.Split('\n')[0]; }
                if (!worst.TryGetValue(kind, out var w) || off > w.Off) worst[kind] = (off, seed, (w.N) + 1); else worst[kind] = w with { N = w.N + 1 };
                if (wrong is null) continue;
                if (failed++ < 15) Console.WriteLine($"seed {seed} {kind} {op}: {wrong}; {result.Starts.Count} contours, {result.Curves.Count} curves, rounds {combiner.Rounds}");
            }
        }
        Shape line = new(), around = new(), cut = new();
        Make.Polygon(line, [new(0, 0), new(20000, 3000), new(20000, 3000.5), new(0, 0.5)]);
        Make.AddCircle(around, 10000, 1500, 30000, 0, true);
        combiner.Combine(line, around, Op.Intersect, cut);
        if (cut.Curves.Count != 4) { failed++; Console.WriteLine($"a line of half a pixel in a large circle: {cut.Curves.Count} curves"); }
        foreach (var (k, v) in worst) Console.WriteLine($"{k}: {v.N} cases, worst {v.Off:0.000000} (seed {v.Seed})");
        Console.WriteLine($"failed {failed}, slivers dropped {dropped}, most rounds {most}");
        return failed == 0 ? 0 : 1;
    }

    static Shape Sized(Shape s, double by)
    {
        var to = new Shape { EvenOdd = s.EvenOdd };
        to.Starts.AddRange(s.Starts);
        foreach (Curve c in s.Curves) to.Curves.Add(new Curve(c.Degree, c.A * by, c.B * by, c.C * by, c.D * by));
        return to;
    }

    static Shape Copy(Shape s, double by, bool backwards)
    {
        var to = new Shape();
        Pt d = new(by, by / 3);
        for (int k = 0; k < s.Starts.Count; k++)
        {
            int end = k + 1 < s.Starts.Count ? s.Starts[k + 1] : s.Curves.Count;
            Make.Add(to, [.. s.Curves[s.Starts[k]..end].Select(c => new Curve(c.Degree, c.A + d, c.B + d, c.C + d, c.D + d))], !backwards);
        }
        return to;
    }

    static Shape Random(Random r, int kind)
    {
        var s = new Shape();
        if (kind >= 5) kind = r.Next(4);
        int contours = r.Next(1, 4);
        for (int k = 0; k < contours; k++)
        {
            switch (kind)
            {
                case 0: Make.Polygon(s, [.. Enumerable.Range(0, r.Next(3, 9)).Select(_ => new Pt(r.Next(7) * 15, r.Next(7) * 15))]); break;
                case 1: Make.Polygon(s, [.. Enumerable.Range(0, r.Next(3, 13)).Select(_ => P())]); break;
                case 2: Make.AddCircle(s, r.Next(2, 9) * 10, r.Next(2, 9) * 10, r.Next(1, 5) * 10, r.Next(3) * 0.3, r.Next(2) == 0); break;
                case 3:
                    int n = r.Next(1, 5);
                    Pt start = P(), at = start;
                    List<Curve> all = [];
                    for (int i = 0; i < n; i++)
                    {
                        Pt to = i == n - 1 ? start : P();
                        all.Add(r.Next(3) switch { 0 => Curve.Line(at, to), 1 => Curve.Quad(at, P(), to), _ => Curve.Cubic(at, P(), P(), to) });
                        at = to;
                    }
                    Make.Add(s, all, true);
                    break;
                default:
                    double x = r.Next(5) * 20, y = r.Next(5) * 20, w = r.Next(1, 3) * 20, h = r.Next(1, 3) * 20;
                    Make.Polygon(s, [new(x, y), new(x + w, y), new(x + w, y + h), new(x, y + h)], r.Next(2) == 0);
                    break;
            }
        }
        return s;
        Pt P() => new((float)(r.NextDouble() * 100), (float)(r.NextDouble() * 100));
    }
}
