using System.Diagnostics;
using System.Numerics;

namespace XylemUI.E2E;

// The cost of combining two paths (row R15, Issue #1743), with no window and no drawing. Each scene is two shapes:
//
// - circles: two circles of four cubic curves that cross twice.
// - outline-100, outline-1000: two closed outlines of that many lines.
// - curves-100, curves-1000: the same outlines, smooth, of that many cubic curves.
//
// For each of the four operations, with CombineInto into a shape that is used again:
//
// - <operation>_us: one combination, after 20 that grow the arrays.
// - <operation>_first_us: the first combination. Only that of the union is the first of the process.
// - <operation>_bytes: the bytes a combination allocates after those 20.
//
// transform_us is TransformInto of the first shape.
internal static class CombineCost
{
    private const int Warm = 20;

    public static int Run(string scene, int samples)
    {
        (PathGeometry a, PathGeometry b) = scene switch
        {
            "circles" => (Circle(50, 50), Circle(80, 60)),
            "outline-100" => (Outline(100, 1, 0, isSmooth: false), Outline(100, 2, 30, isSmooth: false)),
            "outline-1000" => (Outline(1_000, 3, 0, isSmooth: false), Outline(1_000, 4, 30, isSmooth: false)),
            "curves-100" => (Outline(100, 1, 0, isSmooth: true), Outline(100, 2, 30, isSmooth: true)),
            "curves-1000" => (Outline(1_000, 3, 0, isSmooth: true), Outline(1_000, 4, 30, isSmooth: true)),
            _ => throw new ArgumentException($"There is no scene {scene}.", nameof(scene)),
        };
        using var report = new Report("combine-" + scene);
        var result = new PathGeometry();
        var times = new List<double>(samples);
        foreach (PathOperation operation in Enum.GetValues<PathOperation>())
        {
            string name = operation.ToString().ToLowerInvariant();
            Measure(name, () => a.CombineInto(b, operation, result));
        }

        Matrix3x2 turn = Matrix3x2.CreateRotation(0.3f);
        Measure("transform", () => a.TransformInto(turn, result));
        return 0;

        void Measure(string name, Action run)
        {
            long first = Stopwatch.GetTimestamp();
            run();
            report.Number(name + "_first_us", Stopwatch.GetElapsedTime(first).TotalMicroseconds);
            for (int i = 0; i < Warm; i++)
            {
                run();
            }

            times.Clear();
            long bytes = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < samples; i++)
            {
                long start = Stopwatch.GetTimestamp();
                run();
                times.Add(Stopwatch.GetElapsedTime(start).TotalMicroseconds);
            }

            report.Number(name + "_bytes", (GC.GetAllocatedBytesForCurrentThread() - bytes) / (double)samples);
            report.Series(name + "_us", times);
        }
    }

    private static PathGeometry Circle(float x, float y) => new PathBuilder().ArcAround(x, y, 40, 40, 0, 360).Close().Build();

    // A closed outline around (150, 150) whose radius wanders around 100.
    private static PathGeometry Outline(int count, int seed, float shift, bool isSmooth)
    {
        var random = new Random(seed);
        var points = new Vector2[count];
        double wave = 0;
        for (int i = 0; i < count; i++)
        {
            double angle = Math.Tau * i / count;
            wave = (wave * 0.8) + ((random.NextDouble() - 0.5) * 20);
            double radius = 100 + wave + (15 * Math.Sin(angle * 9));
            points[i] = new Vector2((float)(150 + shift + (radius * Math.Cos(angle))), (float)(150 + (radius * Math.Sin(angle))));
        }

        PathBuilder builder = new PathBuilder().MoveTo(points[0].X, points[0].Y);
        for (int i = 0; i < count; i++)
        {
            Vector2 to = At(i + 1);
            if (isSmooth)
            {
                Vector2 control1 = At(i) + ((to - At(i - 1)) / 6);
                Vector2 control2 = to - ((At(i + 2) - At(i)) / 6);
                _ = builder.CubicTo(control1.X, control1.Y, control2.X, control2.Y, to.X, to.Y);
            }
            else
            {
                _ = builder.LineTo(to.X, to.Y);
            }
        }

        return builder.Close().Build();

        Vector2 At(int i) => points[(i + count) % count];
    }
}
