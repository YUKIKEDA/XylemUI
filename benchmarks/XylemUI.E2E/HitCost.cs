using System.Diagnostics;
using System.Numerics;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.E2E;

// The cost of hit regions (row R4e, design §5.0, "Hit regions and DrawingContext"): writing one, the way fill-rect times a
// rectangle, and testing a point against 1,000, in the worst case where no region holds it and every one is tried. Each is timed
// with the regions outside every scope, with round corners and square ones (row HT1), and inside a rotation and a rounded clip,
// where the test inverts the state's transform.
//
// Last, where the time of a test goes: the 10,000 boxes of the nchittest scene, without its window, and a point of the bar above
// them, which none holds.
//   walk     the entries read from the last to the first, one field of each
//   edges    the walk with the point compared with each entry's four edges, the trial of row TB1 (PR #1077), whose answers on an edge
//            are not the renderer's
//   distance the walk with the rule for a point near an edge, for every entry: the distance to the rectangle, as the renderer takes it
//   product  DisplayList.HitTest
internal static class HitCost
{
    private const int Regions = 1_000;
    private const int Columns = 100;
    private const int Rows = 100;

    public static int Run()
    {
        using var report = new Report("hit-region");
        var list = new DisplayList();
        foreach ((string name, float radius, bool scoped) in new[] { ("plain", 4f, false), ("square", 0f, false), ("in_clip", 4f, true) })
        {
            report.Number($"ns_per_region_{name}_p50", Median(21, () => TimeFrames(list, radius, scoped, 1_000) / (1_000.0 * Regions)));

            // One frame of regions, then the test of a point none holds.
            Write(list, radius, scoped, 0);
            NodeHandle hit = default;
            report.Number($"us_per_test_of_{Regions}_{name}_p50", Median(21, () =>
                {
                    long start = Stopwatch.GetTimestamp();
                    for (int i = 0; i < 100; i++)
                    {
                        hit = list.HitTest(-50 - i, -50);
                    }

                    return Stopwatch.GetElapsedTime(start).TotalMicroseconds / 100;
                }));
            if (hit != default)
            {
                throw new InvalidOperationException("A point outside every region hit one.");
            }
        }

        WriteGrid(list);
        var point = new Vector2(10.5f, 16.5f);
        int found = 0;
        report.Number("us_grid_walk_p50", Median(21, () => TimeTests(() => found += Walk(list.HitEntries))));
        report.Number("us_grid_edges_p50", Median(21, () => TimeTests(() => found += InEdges(list.HitEntries, point))));
        report.Number("us_grid_distance_p50", Median(21, () => TimeTests(() => found += ByDistance(list.HitEntries, point))));
        report.Number("us_grid_product_p50", Median(21, () => TimeTests(() => found += list.HitTest(10, 16) == default ? 0 : 1)));
        if (found != 0)
        {
            throw new InvalidOperationException("A point above every box hit one, or a box is in a scope.");
        }

        return 0;
    }

    // The cost of a move (Issue #1807): 1,000 times a frame, a move by whole pixels is pushed, a rectangle is written in it, and it is
    // popped, at 100 % and at 175 %, where the distance as a float may miss the whole number.
    public static int RunMoves()
    {
        using var report = new Report("push-move");
        var list = new DisplayList();
        foreach (int percent in new[] { 100, 175 })
        {
            float scale = percent / 100f;
            void Frame(int frame)
            {
                list.Reset(scale);
                for (int i = 0; i < Regions; i++)
                {
                    list.PushTransform(Matrix3x2.CreateTranslation(0, -(((frame + i) % 4_000) / scale)));
                    list.FillRect((i * 37) % 780, 50, 16, 16, Color.FromRgb(0xCC3333));
                    list.Pop();
                }
            }

            for (int i = 0; i < 1_000; i++)
            {
                Frame(i);
            }

            report.Number($"ns_per_move_{percent}_p50", Median(21, () =>
                {
                    long start = Stopwatch.GetTimestamp();
                    for (int i = 0; i < 1_000; i++)
                    {
                        Frame(i);
                    }

                    return Stopwatch.GetElapsedTime(start).TotalNanoseconds / (1_000.0 * Regions);
                }));
        }

        return 0;
    }

    // The microseconds of one of 100 tests, each long enough that the call of the delegate does not count.
    private static double TimeTests(Action test)
    {
        long start = Stopwatch.GetTimestamp();
        for (int i = 0; i < 100; i++)
        {
            test();
        }

        return Stopwatch.GetElapsedTime(start).TotalMicroseconds / 100;
    }

    // The entries inside a scope: none, so the loop reads each one and does nothing else.
    private static int Walk(ReadOnlySpan<HitTestEntry> entries)
    {
        int scoped = 0;
        for (int i = entries.Length - 1; i >= 0; i--)
        {
            if (entries[i].State >= 0)
            {
                scoped++;
            }
        }

        return scoped;
    }

    private static int InEdges(ReadOnlySpan<HitTestEntry> entries, Vector2 point)
    {
        for (int i = entries.Length - 1; i >= 0; i--)
        {
            ref readonly HitTestEntry entry = ref entries[i];
            if (entry.State >= 0 || !(point.X < entry.Left || point.X >= entry.Right || point.Y < entry.Top || point.Y >= entry.Bottom))
            {
                return 1;
            }
        }

        return 0;
    }

    private static int ByDistance(ReadOnlySpan<HitTestEntry> entries, Vector2 point)
    {
        for (int i = entries.Length - 1; i >= 0; i--)
        {
            ref readonly HitTestEntry entry = ref entries[i];
            float halfWidth = (entry.Right - entry.Left) * 0.5f;
            float halfHeight = (entry.Bottom - entry.Top) * 0.5f;
            float pastX = MathF.Abs(point.X - (entry.Left + halfWidth)) - halfWidth;
            float pastY = MathF.Abs(point.Y - (entry.Top + halfHeight)) - halfHeight;
            if (entry.State >= 0 || !(MathF.Max(pastX, pastY) > 0))
            {
                return 1;
            }
        }

        return 0;
    }

    // The boxes of the nchittest scene (NcHitTestCost), below its bar.
    private static void WriteGrid(DisplayList list)
    {
        list.Reset(1);
        for (int i = 0; i < Rows * Columns; i++)
        {
            list.HitRegion(new NodeHandle(i + 1, 1), (i % Columns) * 8, 32 + ((i / Columns) * 5), 7, 4, default);
        }
    }

    // The nanoseconds of `frames` frames of regions, after as many unmeasured.
    private static double TimeFrames(DisplayList list, float radius, bool scoped, int frames)
    {
        for (int i = 0; i < frames; i++)
        {
            Write(list, radius, scoped, i);
        }

        long start = Stopwatch.GetTimestamp();
        for (int i = 0; i < frames; i++)
        {
            Write(list, radius, scoped, i);
        }

        return Stopwatch.GetElapsedTime(start).TotalNanoseconds;
    }

    // 1,000 regions of 16 logical pixels with corners of the radius, spread as fill-rect spreads its rectangles.
    private static void Write(DisplayList list, float radius, bool scoped, int frame)
    {
        list.Reset(1.25f);
        if (scoped)
        {
            list.PushTransform(Matrix3x2.CreateRotation(0.1f, new Vector2(400, 300)));
            list.PushClip(0, 0, 800, 600, new CornerRadii(24));
        }

        for (int i = 0; i < Regions; i++)
        {
            float x = ((i * 37) + (frame * 3)) % 780;
            float y = 50 + ((i * 11) % 530);
            list.HitRegion(new NodeHandle(i + 1, 1), x, y, 16, 16, new CornerRadii(radius));
        }

        if (scoped)
        {
            list.Pop();
            list.Pop();
        }
    }

    private static double Median(int samples, Func<double> sample)
    {
        var values = new List<double>(samples);
        for (int s = 0; s < samples; s++)
        {
            values.Add(sample());
        }

        values.Sort();
        return values[samples / 2];
    }
}
