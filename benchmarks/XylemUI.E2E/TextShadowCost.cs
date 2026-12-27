using System.Diagnostics;
using System.Numerics;
using XylemUI.Platform.Windows;
using XylemUI.Rendering.D3D11;
using XylemUI.Text;

namespace XylemUI.E2E;

// The cost of the shadows of text (row T14, design §4.8), and of text without them. No window opens: the hardware's device draws into a
// texture of 1,280 x 800. The text is 40 lines of 74 glyphs of Japanese at 14 px in Yu Gothic UI, written with DrawText each frame.
//
// - text: the lines alone. curves: 1,000 lines drawn as shapes, which the writer reaches late. Both are the same on a build without
//   shadows ("--plain" leaves the other forms out).
// - blur4, blur16: a shadow under all of them, offset by (1, 2), with a blur radius of 4 (images at full size) or 16 (shrunk).
// - blur16_lines: the shadow of each line before the line, so that the kind of command changes 80 times.
// - sweep: a shadow whose blur radius takes another step of the key each frame, from 1 to 40 and back. The 44 steps are in the atlas
//   after the warm frames, so these images are found, not made.
// - moving: the same with a glyph size of its own in each frame, a ten-thousandth of a pixel more than the last, so that every image is
//   new, as in the first run of an animated blur, and the atlas evicts. The step whose median write is the longest is reported apart.
//
// The forms alternate every 60 frames in one process; the two frames after each change and the warm frames are left out. For each: the
// time to write the display list and make the new images, the renderer's draw, the GPU time (timestamp queries), the bytes, and the draws.
internal static class TextShadowCost
{
    private const int Lines = 40;
    private const int LineLength = 74;
    private const int Block = 60;
    private const int Rounds = 10;
    private const int Warm = 360;
    private const float Size = 14;
    private const string Sentence = "朝の駅前では、店の人が看板を出し、通りを掃いていた。雨が上がったので、傘を畳んで川沿いの道を歩くことにした。";

    private static readonly string[] Forms = ["text", "curves", "blur4", "blur16", "blur16_lines", "sweep", "moving"];
    private static readonly Color Black = Color.FromRgb(0x000000);
    private static readonly Color Shade = Color.FromRgb(0x3060C0);

    public static int Run(bool plain)
    {
        UiThread.Initialize();
        using var report = new Report("text-shadow-cost");
        using var atlas = new GlyphAtlas(static () => new DirectWriteGlyphRasterizer());
        using var shaper = new TextShaper();
        TextLanguage japanese = TextLanguage.FromTag("ja");
        using Font font = Font.FromFile(@"C:\Windows\Fonts\YuGothM.ttc", 1);
        string text = string.Concat(Enumerable.Repeat(Sentence, 64));
        ShapedGlyph[][] lines =
        [
            .. Enumerable.Range(0, Lines).Select(i => shaper.Shape(font, text.AsSpan(i * LineLength, LineLength), japanese).ToArray()),
        ];
        using D3D11Renderer renderer = D3D11Renderer.CreateOffscreen(1280, 800, useWarp: false);
        renderer.StartMeasuringFrames();
        var list = new DisplayList();
        int forms = plain ? 2 : Forms.Length;
        List<double>[] write = [.. Forms.Select(_ => new List<double>())];
        List<double>[] draw = [.. Forms.Select(_ => new List<double>())];
        List<double>[] gpu = [.. Forms.Select(_ => new List<double>())];
        long[] bytes = new long[forms];
        int[] draws = new int[forms];
        var steps = new SortedDictionary<int, List<double>>();
        int pages = 0;
        int frame = 0;
        for (int block = 0; block < Rounds * forms; block++)
        {
            int form = block % forms;
            for (int i = 0; i < Block; i++, frame++)
            {
                long before = GC.GetAllocatedBytesForCurrentThread();
                long start = Stopwatch.GetTimestamp();
                atlas.BeginFrame();
                Write(list, form, lines, font, atlas, frame);
                list.ResolveGlyphs(atlas);
                long written = Stopwatch.GetTimestamp();
                renderer.Draw(list, Color.FromRgb(0xFFFFFF), atlas);
                long drawn = Stopwatch.GetTimestamp();
                long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
                pages = Math.Max(pages, atlas.GetPageCount(GlyphCoverage.Gray));

                // A pixel read waits for the GPU; then the frame's queries are ready.
                _ = renderer.ReadPixel(0, 0);
                double milliseconds = 0;
                while (renderer.TryReadGpuMilliseconds(out double read))
                {
                    milliseconds = read;
                }

                if (frame < Warm || i < 2)
                {
                    continue;
                }

                write[form].Add(Stopwatch.GetElapsedTime(start, written).TotalMicroseconds);
                if (form == 6)
                {
                    int step = Step(frame);
                    if (!steps.TryGetValue(step, out List<double>? ofStep))
                    {
                        steps[step] = ofStep = [];
                    }

                    ofStep.Add(write[form][^1]);
                }

                draw[form].Add(Stopwatch.GetElapsedTime(written, drawn).TotalMicroseconds);
                gpu[form].Add(milliseconds * 1000);
                bytes[form] += allocated;
                draws[form] = renderer.LastDrawCount;
            }
        }

        for (int form = 0; form < forms; form++)
        {
            report.Series(Forms[form] + "_write_us", write[form]);
            report.Series(Forms[form] + "_draw_us", draw[form]);
            report.Series(Forms[form] + "_gpu_us", gpu[form]);
            report.Number(Forms[form] + "_bytes", bytes[form]);
            report.Number(Forms[form] + "_draws", draws[form]);
        }

        if (steps.Count > 0)
        {
            foreach (List<double> ofStep in steps.Values)
            {
                ofStep.Sort();
            }

            (int worst, List<double> times) = steps.MaxBy(static s => s.Value[s.Value.Count / 2]);
            report.Number("moving_worst_radius", 2 * GlyphBlur.SigmaOf(worst));
            report.Number("moving_worst_write_us_p50", times[times.Count / 2]);
            report.Number("moving_worst_n", times.Count);
        }

        report.Number("gray_pages", pages);
        report.Number("evictions", atlas.EvictionCount);
        report.Number("refused", atlas.RefusedCount);
        return 0;
    }

    private static void Write(DisplayList list, int form, ShapedGlyph[][] lines, Font font, GlyphAtlas atlas, int frame)
    {
        list.Reset();
        if (form == 1)
        {
            for (int i = 0; i < 1000; i++)
            {
                list.DrawLine(i, 10, i + 200, 700, new Stroke(new Paint(Black), 1));
            }

            return;
        }

        if (form is 2 or 3 or 5 or 6)
        {
            float radius = form switch
            {
                2 => 4,
                3 => 16,
                _ => 2 * GlyphBlur.SigmaOf(Step(frame)),
            };
            for (int i = 0; i < lines.Length; i++)
            {
                Shadow(list, lines, i, font, atlas, radius, form == 6 ? Size + (frame * 0.0001f) : Size);
            }
        }

        for (int i = 0; i < lines.Length; i++)
        {
            if (form == 4)
            {
                Shadow(list, lines, i, font, atlas, 16, Size);
            }

            _ = list.DrawText(lines[i], font, Size, atlas, 20, Baseline(i), Black);
        }
    }

    // The steps of the key from a radius of 1 to one of 40 and back: 8 to 16 below a standard deviation of 1, and to 51 above it.
    private static int Step(int frame)
    {
        int phase = frame % 86;
        return 8 + (phase < 43 ? phase : 86 - phase);
    }

    private static void Shadow(DisplayList list, ShapedGlyph[][] lines, int line, Font font, GlyphAtlas atlas, float radius, float size) =>
        list.DrawTextShadow(lines[line], font, size, atlas, 20, Baseline(line), new Vector2(1, 2), radius, Shade);

    private static float Baseline(int line) => 24 + (line * 19.5f);
}
