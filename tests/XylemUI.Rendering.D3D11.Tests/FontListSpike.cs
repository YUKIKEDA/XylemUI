using System.Diagnostics;
using XylemUI.Platform.Windows;
using XylemUI.Text;

namespace XylemUI.Rendering.D3D11.Tests;

// Spike for row B2b (Issue #1595), not for merge: the cost of a font list that draws each family's name in its own font. The
// families come from the provider's system collection (WWS). A virtualized list of rows 32 high in a view 640 high is scrolled a
// row a frame to its end on WARP, in a hidden window: a row is split by the fallback (which opens the family's font), shaped,
// and drawn once when it comes into view, and kept while it stays, as a list keeps its rows. The figures go to the test's output
// and to font-spike.txt beside the test binary.
[Collection(UiThreadGroup.Name)]
[Trait("Category", "Gpu")]
public sealed class FontListSpike(UiThreadFixture ui)
{
    private const float RowHeight = 32;
    private const int ViewRows = 20;
    private const float NameSize = 16;
    private static readonly TextLanguage English = TextLanguage.FromTag("en");

    [Fact]
    public void ScrollToTheEnd_EachNameInItsOwnFont()
    {
        var output = new List<string>();
        ui.Invoke(() =>
        {
            using var process = Process.GetCurrentProcess();
            process.Refresh();
            long privateBefore = process.PrivateMemorySize64;
            long workingBefore = process.WorkingSet64;

            long start = Stopwatch.GetTimestamp();
            using var provider = new DirectWriteFontProvider();
            double createMs = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            start = Stopwatch.GetTimestamp();
            string[] names = provider.SpikeFamilyNames("ja-jp");
            double enumerateMs = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            start = Stopwatch.GetTimestamp();
            string[] again = provider.SpikeFamilyNames("ja-jp");
            double enumerateAgainMs = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            output.Add(
                $"families {names.Length} (same again: {again.Length}); provider created {createMs:0.00} ms; enumerated {enumerateMs:0.00} ms, again {enumerateAgainMs:0.00} ms"
            );

            using var window = new Win32Window("font spike", 400, (int)(RowHeight * ViewRows));
            (int width, int height) = window.ClientSize;
            using var renderer = D3D11Renderer.Create(window.Handle, width, height, useWarp: true);
            using var shaper = new TextShaper();
            using var rasterizer = new DirectWriteGlyphRasterizer();
            var atlas = new GlyphAtlas(rasterizer);
            var rows = new Dictionary<int, (FontRun Run, ShapedGlyph[] Glyphs)[]>();
            var runs = new List<FontRun>();
            var newRowFrames = new List<(double Split, double Shape, double Raster, double Draw)>();
            long searchTicks = 0;

            int frames = names.Length - ViewRows + 1;
            for (int first = 0; first < frames; first++)
            {
                long splitTicks = 0;
                long shapeTicks = 0;
                int made = 0;
                long searchBefore = provider.SpikeSearchTicks;

                // The rows in view; a row out of view is let go, as a virtualized list does.
                for (int key = first - 1; key >= 0 && rows.Remove(key); key--) { }

                for (int i = first; i < Math.Min(names.Length, first + ViewRows); i++)
                {
                    if (rows.ContainsKey(i))
                    {
                        continue;
                    }

                    made++;
                    long t = Stopwatch.GetTimestamp();
                    FontFallback.Split(
                        provider,
                        names[i],
                        English,
                        new FontRequest(names[i], FontWeight.Normal, FontSlant.Normal, FontStretch.Normal),
                        runs
                    );
                    splitTicks += Stopwatch.GetTimestamp() - t;
                    t = Stopwatch.GetTimestamp();
                    var row = new (FontRun, ShapedGlyph[])[runs.Count];
                    for (int r = 0; r < runs.Count; r++)
                    {
                        FontRun run = runs[r];
                        row[r] = (run, shaper.Shape(run.Font, names[i].AsSpan(run.Start, run.Length), English).ToArray());
                    }

                    shapeTicks += Stopwatch.GetTimestamp() - t;
                    rows.Add(i, row);
                }

                long rasterStart = Stopwatch.GetTimestamp();
                atlas.BeginFrame();
                var list = new DisplayList();
                foreach ((int index, (FontRun Run, ShapedGlyph[] Glyphs)[] row) in rows)
                {
                    float x = 8;
                    float baseline = ((index - first) * RowHeight) + 22;
                    foreach ((FontRun run, ShapedGlyph[] glyphs) in row)
                    {
                        x += list.DrawText(glyphs, run.Font, NameSize * run.Scale, atlas, x, baseline, Color.FromRgb(0x202020));
                    }
                }

                list.ResolveGlyphs(atlas);
                long rasterTicks = Stopwatch.GetTimestamp() - rasterStart;
                long drawStart = Stopwatch.GetTimestamp();
                renderer.Draw(list, Color.FromRgb(0xF0F0F0), atlas);
                renderer.Present();
                long drawTicks = Stopwatch.GetTimestamp() - drawStart;
                searchTicks += provider.SpikeSearchTicks - searchBefore;
                if (first > 0 && made == 1)
                {
                    newRowFrames.Add((Ms(splitTicks), Ms(shapeTicks), Ms(rasterTicks), Ms(drawTicks)));
                }
                else if (first == 0)
                {
                    output.Add(
                        $"first page ({made} rows): split {Ms(splitTicks):0.00} ms, shape {Ms(shapeTicks):0.00} ms, list and raster {Ms(rasterTicks):0.00} ms, draw {Ms(drawTicks):0.00} ms"
                    );
                }
            }

            process.Refresh();
            output.Add(
                $"fonts kept {provider.SpikeFontsKept}; private bytes +{(process.PrivateMemorySize64 - privateBefore) / 1048576.0:0.0} MB, working set +{(process.WorkingSet64 - workingBefore) / 1048576.0:0.0} MB, managed {GC.GetTotalMemory(false) / 1048576.0:0.0} MB"
            );
            output.Add(
                $"open {Ms(provider.SpikeOpenTicks):0.00} ms in all; search of the kept fonts {Ms(provider.SpikeSearchTicks):0.00} ms in all ({Ms(searchTicks):0.00} ms in the scroll)"
            );
            output.Add(Summary("frames with one new row", newRowFrames));
            int last = newRowFrames.Count / 4;
            output.Add(Summary("the last quarter of them", newRowFrames.GetRange(newRowFrames.Count - last, last)));
            double perRow = newRowFrames.Average(f => f.Split + f.Shape);
            output.Add(
                $"a page jump that makes {ViewRows} rows at once: about {perRow * ViewRows:0.00} ms of split and shape; 10 a frame (GTK's step) about {perRow * 10:0.00} ms"
            );
        });

        foreach (string line in output)
        {
            TestContext.Current.TestOutputHelper?.WriteLine(line);
        }

        File.WriteAllLines(Path.Combine(AppContext.BaseDirectory, "font-spike.txt"), output);
    }

    private static double Ms(long ticks) => ticks * 1000.0 / Stopwatch.Frequency;

    private static string Summary(string name, List<(double Split, double Shape, double Raster, double Draw)> frames)
    {
        static string Of(IEnumerable<double> values)
        {
            double[] sorted = [.. values.Order()];
            return $"median {sorted[sorted.Length / 2]:0.000}, p95 {sorted[(int)(sorted.Length * 0.95)]:0.000}, max {sorted[^1]:0.000}";
        }

        return $"{name} ({frames.Count}): split (open + search) {Of(frames.Select(f => f.Split))} ms; shape {Of(frames.Select(f => f.Shape))} ms; list and raster {Of(frames.Select(f => f.Raster))} ms; draw {Of(frames.Select(f => f.Draw))} ms";
    }
}
