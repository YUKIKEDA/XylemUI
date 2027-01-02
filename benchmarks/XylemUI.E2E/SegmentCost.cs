using System.Diagnostics;
using System.Text;
using XylemUI.Platform.Windows;
using XylemUI.Text;
using XylemUI.Text.LineBreak;
using XylemUI.Text.Unicode;

namespace XylemUI.E2E;

// The cost of the grapheme clusters (UAX #29) and the line break opportunities (UAX #14) of a screen of text, 40 lines of 80
// characters (row T1, design §4.1): Japanese, English, and English with emoji, per character. And the split of the screen into
// font runs with the fonts of Windows, which checks each run's end against the grapheme clusters (PR #285's review). And the
// screen shaped once at 16 px, wrapped at 640 px (Pass1), laid out (Pass2), and wrapped again at 480 px (row T1b). The text "lines"
// is the English one with a tab in each sentence and a line feed after it, whose glyphs the shaping and the layout give the space
// (Issue #2079), and "tabs" is the same screen with its tabs taken to stops 64 px apart, four times the size (Issue #2097);
// *_shape_bytes and *_lay_bytes are the managed bytes of 20 calls after the timed ones, counted apart from the timing, whose
// median allocates.
internal static class SegmentCost
{
    private const int ScreenCharacters = 40 * 80;

    private static readonly (string Name, string Sentence)[] Texts =
    [
        (
            "japanese",
            "吾輩は猫である。名前はまだ無い。どこで生れたかとんと見当がつかぬ。何でも薄暗いじめじめした所でニャーニャー泣いていた事だけは記憶している。"
        ),
        ("english", "The quick brown fox jumps over the lazy dog, and then (quite suddenly) runs off into the woods at 9:45 p.m. "),
        ("lines", "The quick brown fox jumps over the lazy dog,\tand then (quite suddenly) runs off into the woods at 9:45 p.m.\n"),
        ("mixed", "XylemUI は C# と .NET 10 で書く GUI の枠組みです（Windows 11 で動きます）。NativeAOT の exe を 1 つ配ります。"),
        ("emoji", "Party time 🎉 with friends 👨‍👩‍👧 and flags 🇯🇵🇫🇷 — thumbs up 👍🏽 and hearts ❤️ for everyone! "),
    ];

    public static int Run()
    {
        using var report = new Report("segment");
        var breaker = new LineBreaker();
        using var provider = new DirectWriteFontProvider();
        var runs = new List<FontRun>();
        TextLanguage japanese = TextLanguage.FromTag("ja");
        foreach ((string name, string sentence) in Texts)
        {
            string text = Screen(sentence);
            report.Number($"{name}_line_break_ns_per_char_p50", Median(() => TimeLineBreaks(breaker, text)));
            report.Number($"{name}_grapheme_ns_per_char_p50", Median(() => TimeGraphemes(text)));
            report.Number($"{name}_split_us_p50", Median(() => TimeSplit(provider, text, japanese, runs)));
            report.Number($"{name}_runs", runs.Count);
            Wrapping(report, name, text, runs, japanese, 0);
        }

        string tabs = Screen(Texts[2].Sentence);
        report.Number("tabs_split_us_p50", Median(() => TimeSplit(provider, tabs, japanese, runs)));
        Wrapping(report, "tabs", tabs, runs, japanese, 4 * 16);

        EmojiRuns(report, provider, runs, japanese);
        return 0;
    }

    // The cost of shaping by the number of font runs (PR #293's review): screens of the same English text with one emoji in
    // every 64th, 16th, 4th, and every word, each emoji a run of its own between two runs of text. The split and the shaping
    // are timed apart, so the part of the runs in each shows.
    private static void EmojiRuns(Report report, DirectWriteFontProvider provider, List<FontRun> runs, TextLanguage language)
    {
        using var shaper = new TextShaper();
        var breaker = new LineBreaker();
        var shaped = new ShapingResult();
        foreach (int every in new[] { 0, 64, 16, 4, 1 })
        {
            var words = new StringBuilder();
            for (int word = 1; words.Length < ScreenCharacters; word++)
            {
                _ = words.Append(every > 0 && word % every == 0 ? "fox 🎉 " : "fox ");
            }

            string text = words.ToString();
            double split = Median(() => TimeSplit(provider, text, language, runs));
            FontRun[] fontRuns = [.. runs];
            RunStyle[] styles = Styles(fontRuns, language);
            double shape = Median(() => Time(() => shaped.Shape(text, fontRuns, styles, shaper, breaker)));
            report.Number($"emoji_every_{every}_runs", fontRuns.Length);
            report.Number($"emoji_every_{every}_split_us_p50", split);
            report.Number($"emoji_every_{every}_shape_us_p50", shape);
        }
    }

    private static string Screen(string sentence)
    {
        var text = new StringBuilder(ScreenCharacters + sentence.Length);
        while (text.Length < ScreenCharacters)
        {
            _ = text.Append(sentence);
        }

        return text.ToString();
    }

    private static double TimeLineBreaks(LineBreaker breaker, string text)
    {
        int found = 0;
        long start = Stopwatch.GetTimestamp();
        for (int i = 0; i < 100; i++)
        {
            found += breaker.Find(text).Length;
        }

        double ns = Stopwatch.GetElapsedTime(start).TotalNanoseconds / (100.0 * text.Length);
        return found > 0 ? ns : -1;
    }

    private static void Wrapping(Report report, string name, string text, List<FontRun> runs, TextLanguage language, float tabInterval)
    {
        using var shaper = new TextShaper();
        var breaker = new LineBreaker();
        var shaped = new ShapingResult();
        var lines = new LineBreakResult();
        var laid = new LineLayoutResult();
        FontRun[] fontRuns = [.. runs];
        RunStyle[] styles = Styles(fontRuns, language);
        report.Number(
            $"{name}_shape_us_p50",
            Median(() => Time(() => shaped.Shape(text, fontRuns, styles, shaper, breaker, tabInterval: tabInterval)))
        );
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 20; i++)
        {
            shaped.Shape(text, fontRuns, styles, shaper, breaker, tabInterval: tabInterval);
        }

        long shapeBytes = GC.GetAllocatedBytesForCurrentThread() - before;
        report.Number($"{name}_shape_bytes", shapeBytes);
        report.Number($"{name}_wrap_us_p50", Median(() => Time(() => shaped.Wrap(640, shaper, lines))));
        report.Number($"{name}_lines", lines.Lines.Length);
        report.Number($"{name}_lay_us_p50", Median(() => Time(() => shaped.Lay(lines, shaper, laid))));
        before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 20; i++)
        {
            shaped.Lay(lines, shaper, laid);
        }

        long layBytes = GC.GetAllocatedBytesForCurrentThread() - before;
        report.Number($"{name}_lay_bytes", layBytes);
        report.Number($"{name}_rewrap_us_p50", Median(() => Time(() => shaped.Wrap(480, shaper, lines))));
    }

    // One style for each run: the text's size and language, as a text leaf with no ranges shapes it.
    private static RunStyle[] Styles(FontRun[] runs, TextLanguage language) => [.. runs.Select(_ => new RunStyle(16, language, 0, null))];

    private static double Time(Action action)
    {
        long start = Stopwatch.GetTimestamp();
        for (int i = 0; i < 20; i++)
        {
            action();
        }

        return Stopwatch.GetElapsedTime(start).TotalMicroseconds / 20;
    }

    private static double TimeSplit(DirectWriteFontProvider provider, string text, TextLanguage language, List<FontRun> runs)
    {
        long start = Stopwatch.GetTimestamp();
        for (int i = 0; i < 20; i++)
        {
            FontFallback.Split(provider, text, language, FontRequest.Default, runs);
        }

        return Stopwatch.GetElapsedTime(start).TotalMicroseconds / 20;
    }

    private static double TimeGraphemes(string text)
    {
        int clusters = 0;
        long start = Stopwatch.GetTimestamp();
        for (int i = 0; i < 100; i++)
        {
            for (int position = 0; position < text.Length; clusters++)
            {
                position = Graphemes.NextBoundary(text, position);
            }
        }

        double ns = Stopwatch.GetElapsedTime(start).TotalNanoseconds / (100.0 * text.Length);
        return clusters > 0 ? ns : -1;
    }

    private static double Median(Func<double> sample)
    {
        _ = sample();
        var values = new List<double>();
        for (int i = 0; i < 21; i++)
        {
            values.Add(sample());
        }

        values.Sort();
        return values[10];
    }
}
