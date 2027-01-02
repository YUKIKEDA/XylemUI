using System.Diagnostics;
using System.Text;
using System.Text.RegularExpressions;
using XylemUI.Primitives;
using XylemUI.Text;

namespace XylemUI.E2E;

// The time of a code field's whole search over 20 MB of text (row CE1b, design §13.1, "本格的なコードエディタ", "時間の上限"), with no
// window, from which the time limit of a search by a regular expression is chosen. The text is 20 × 1024 × 1024 characters of C#-like
// lines of 40 to 100 characters, from a fixed seed, with LF breaks (and with CRLF breaks for the pattern that spans lines). Each case
// runs once unmeasured and then `runs` times; the report gives the milliseconds of a search (the median, least, and most) and the
// number of matches, which is checked to be the same in every run. The cases: the plain word "value" (TextSearch.Find, as the bar
// looks for a text now); the same word as a regular expression; a regular expression with a class and a repeat, `\bva\w+e\b`; one that
// matches much, `\w+`; and one that spans lines over CRLF breaks, `;\r?\n\s*var`.
internal static class RegexFindCost
{
    private const int Length = 20 * 1024 * 1024;

    public static int Run(int runs)
    {
        if (runs <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(runs), runs, "The number of runs must be positive.");
        }

        using var report = new Report("regex-find");
        report.Number("runs", runs);
        report.Number("characters", Length);
        TextBufferSnapshot lf = new TextBuffer(Text("\n")).Snapshot();
        TextBufferSnapshot crlf = new TextBuffer(Text("\r\n")).Snapshot();
        Measure(report, "plain_word", runs, () => TextSearch.Find(lf, "value", matchCase: true, wholeWord: false, room: 0, static () => false).Count);
        Measure(report, "regex_word", runs, () => Regex(lf, "value"));
        Measure(report, "regex_class", runs, () => Regex(lf, @"\bva\w+e\b"));
        Measure(report, "regex_many", runs, () => Regex(lf, @"\w+"));
        Measure(report, "regex_lines_crlf", runs, () => Regex(crlf, @";\r?\n\s*var"));
        return 0;
    }

    private static int Regex(TextBufferSnapshot text, string pattern)
    {
        Regex regex = RegexSearch.Make(pattern, matchCase: true, TimeSpan.FromMinutes(10))!;
        RegexFound found = RegexSearch.Find(text, regex, static () => false, TimeProvider.System);
        return found.Outcome == RegexOutcome.Found ? found.Count : throw new InvalidOperationException($"The search ended as {found.Outcome}.");
    }

    private static void Measure(Report report, string name, int runs, Func<int> search)
    {
        int count = search();
        var times = new double[runs];
        for (int i = 0; i < runs; i++)
        {
            long start = Stopwatch.GetTimestamp();
            int again = search();
            times[i] = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            if (again != count)
            {
                throw new InvalidOperationException($"{name} found {again} matches after {count}.");
            }
        }

        Array.Sort(times);
        report.Number($"{name}_ms_median", times[runs / 2]);
        report.Number($"{name}_ms_min", times[0]);
        report.Number($"{name}_ms_max", times[^1]);
        report.Number($"{name}_matches", count);
    }

    // Lines like C#, of 40 to 100 characters, until the text has Length characters.
    private static string Text(string lineBreak)
    {
        string[] words = ["var", "value", "result", "count", "index", "return", "if", "for", "new", "string", "int", "list", "item"];
        var random = new Random(2494);
        var text = new StringBuilder(Length + 200);
        while (text.Length < Length)
        {
            int end = text.Length + random.Next(40, 101);
            _ = text.Append(' ', 4 * random.Next(4));
            while (text.Length < end)
            {
                _ = text.Append(words[random.Next(words.Length)]).Append(random.Next(3) == 0 ? " = " : " ");
            }

            _ = text.Append(';').Append(lineBreak);
        }

        return text.ToString(0, Length);
    }
}
