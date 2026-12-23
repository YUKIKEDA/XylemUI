using System.Diagnostics;
using System.Globalization;
using PathSpike;

// PathSpike check              the reference against points tested one by one
// PathSpike quality [--warp]   each way's frame against the reference
// PathSpike time [frames] [--warp]
CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
bool warp = args.Contains("--warp");
string command = args.Length > 0 ? args[0] : "quality";
int frames = args.Skip(1).Select(a => int.TryParse(a, out int n) ? n : 0).FirstOrDefault(n => n > 0, 300);
string? only = args.FirstOrDefault(a => a.StartsWith("--scene=", StringComparison.Ordinal))?[8..];
if (command == "check")
{
    Reference.Check();
    return;
}

using var gpu = new Gpu(warp);
Console.WriteLine($"{(warp ? "WARP" : "hardware")}, {Scene.Width} x {Scene.Height}");
foreach (Scene scene in Scene.All())
{
    if (only is not null && !scene.Name.StartsWith(only, StringComparison.Ordinal))
    {
        continue;
    }

    Way[] ways = scene.Items[0].IsClip
        ?
        [
            new MaskWay(strips: false),
            new MaskWay(strips: false) { ClipsByLayer = true },
            new MaskWay(strips: true) { ClipsByLayer = true },
            new CellWay(16),
            new CellWay(16) { ClipsByLayer = true },
        ]
        :
        [
            new MaskWay(strips: false),
            new MaskWay(strips: true),
            new MaskWay(strips: true, scanLines: 16),
            new CellWay(),
            new CellWay(16),
            new CellWay(32),
            new CellWay(32, strokes: true),
            new FanWay(),
        ];
    if (command == "time")
    {
        Time(scene, ways);
    }
    else
    {
        Quality(scene, ways);
    }
}

void Quality(Scene scene, Way[] ways)
{
    // A frame past the first, so that what a way keeps is drawn moved, scaled, and changed.
    const int Frame = 7;
    var images = new byte[ways.Length][];
    for (int i = 0; i < ways.Length; i++)
    {
        scene.Update(0);
        ways[i].Build(scene, first: true);
        scene.Update(Frame);
        ways[i].Build(scene, first: false);
        ways[i].Emit(scene);
        _ = gpu.Draw(ways[i], scene);
        images[i] = gpu.Read();
    }

    float[] truth = new Reference().Draw(scene, 64);
    Console.WriteLine();
    Console.WriteLine($"## {scene.Name}");
    for (int i = 0; i < ways.Length; i++)
    {
        var apart = new List<float>();
        for (int p = 0; p < truth.Length; p++)
        {
            float off = MathF.Abs((truth[p] * 255) - images[i][p]);

            // The pixels an edge touches, by the reference or by the way.
            if (off > 0.51f || (truth[p] > 0.001f && truth[p] < 0.999f))
            {
                apart.Add(off);
            }
        }

        apart.Sort();
        float At(double share) => apart.Count == 0 ? 0 : apart[(int)((apart.Count - 1) * share)];
        string longest = ways[i] is CellWay cells ? $"  longest cell {cells.Longest}, lines {cells.Lines.Count}" : "";
        Console.WriteLine($"{ways[i].Name, -16} pixels {apart.Count, 7}  p50 {At(0.5), 6:F2}  p95 {At(0.95), 6:F2}  p99 {At(0.99), 6:F2}  max {At(1), 6:F2}{longest}");
    }
}

void Time(Scene scene, Way[] ways)
{
    // Sorting every line of 10,000 points on the CPU takes a tenth of a second and more: once is enough to know.
    if (scene.Name.EndsWith("10000", StringComparison.Ordinal))
    {
        ways = [.. ways.Where(way => !way.Name.Contains("scan"))];
    }

    int warm = Math.Min(60, frames);
    var points = new double[frames];
    var build = new double[ways.Length][];
    var upload = new double[ways.Length][];
    var onGpu = new double[ways.Length][];
    var wall = new double[ways.Length][];
    var bytes = new long[ways.Length];
    var draws = new int[ways.Length];
    var allocated = new long[ways.Length];
    for (int i = 0; i < ways.Length; i++)
    {
        build[i] = new double[frames];
        upload[i] = new double[frames];
        onGpu[i] = new double[frames];
        wall[i] = new double[frames];
    }

    // The ways take turns within a frame, so that a change of the clocks falls on all of them.
    for (int frame = 0; frame < warm + frames; frame++)
    {
        int at = frame - warm;
        long began = Stopwatch.GetTimestamp();
        scene.Update(frame);
        double made = Stopwatch.GetElapsedTime(began).TotalMicroseconds;
        if (at >= 0)
        {
            points[at] = made;
        }

        for (int turn = 0; turn < ways.Length; turn++)
        {
            int i = (turn + frame) % ways.Length;
            long before = GC.GetAllocatedBytesForCurrentThread();
            began = Stopwatch.GetTimestamp();
            ways[i].Build(scene, frame == 0);
            ways[i].Emit(scene);
            made = Stopwatch.GetElapsedTime(began).TotalMicroseconds;
            Cost cost = gpu.Draw(ways[i], scene);
            if (at < 0)
            {
                continue;
            }

            allocated[i] += GC.GetAllocatedBytesForCurrentThread() - before;
            build[i][at] = made;
            upload[i][at] = cost.Upload;
            onGpu[i][at] = cost.Gpu;
            wall[i][at] = cost.Wall;
            bytes[i] += cost.Bytes;
            draws[i] = cost.Draws;
        }
    }

    Console.WriteLine();
    Console.WriteLine($"## {scene.Name}: points {Of(points)} us, {frames} frames, median / p95 in us");
    for (int i = 0; i < ways.Length; i++)
    {
        Console.WriteLine(
            $"{ways[i].Name, -16} build {Of(build[i])}  send {Of(upload[i])}  gpu {Of(onGpu[i])}  all {Of(wall[i])}  "
                + $"bytes {bytes[i] / frames, 9}  draws {draws[i], 5}  allocated {allocated[i]}"
        );
    }

    static string Of(double[] values)
    {
        Array.Sort(values);
        return $"{values[values.Length / 2], 8:F1} / {values[values.Length * 95 / 100], 8:F1}";
    }
}
