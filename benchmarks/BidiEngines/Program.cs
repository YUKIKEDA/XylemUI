using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using BidiEngines;
#if ALL
using XylemUI.Text.Bidi;
#endif

Console.OutputEncoding = Encoding.UTF8;
#if ALL
Engine[] engines = [new OwnEngine(), new SheenEngine(), new IcuEngine()];
string[] names = ["own", "sheenbidi", "icu"];
switch (args[0])
{
    case "conformance":
        for (int i = 0; i < engines.Length; i++)
        {
            Conformance.Classes(names[i], engines[i], Path.Combine(args[1], "BidiTest.txt"));
            Conformance.Characters(names[i], engines[i], Path.Combine(args[1], "BidiCharacterTest.txt"));
        }

        Conformance.Compare(engines, names, int.Parse(args[2], CultureInfo.InvariantCulture));
        return 0;
    case "time":
        Times.Measure(engines, names);
        return 0;
    default:
        return 1;
}
#else
string text = args.Length > 0 ? args[0] : "abc";
#if OWN
Engine engine = new OwnEngine();
#elif SHEEN
Engine engine = new SheenEngine();
#elif ICU
Engine engine = new IcuEngine();
#endif
#if OWN || SHEEN || ICU
int count = engine.Run(text, -1);
for (int i = 0; i < count; i++)
{
    Console.WriteLine($"{engine.Runs[i].Start} {engine.Runs[i].Length} {engine.Runs[i].Level}");
}
#else
Console.WriteLine($"{text.Length} {text.Length} {text.Length}");
#endif
return 0;
#endif

#if ALL
internal static class Conformance
{
    private static readonly Dictionary<string, char> Samples = new()
    {
        ["L"] = 'a',
        ["R"] = '\u05D0',
        ["AL"] = '\u0627',
        ["EN"] = '1',
        ["ES"] = '+',
        ["ET"] = '%',
        ["AN"] = '\u0661',
        ["CS"] = ',',
        ["B"] = '\u2029',
        ["S"] = '\t',
        ["WS"] = ' ',
        ["ON"] = '!',
        ["NSM"] = '\u0300',
        ["BN"] = '\u00AD',
        ["LRE"] = '\u202A',
        ["LRO"] = '\u202D',
        ["RLE"] = '\u202B',
        ["RLO"] = '\u202E',
        ["PDF"] = '\u202C',
        ["LRI"] = '\u2066',
        ["RLI"] = '\u2067',
        ["FSI"] = '\u2068',
        ["PDI"] = '\u2069',
    };

    public static void Classes(string name, Engine engine, string path)
    {
        string[] levels = [];
        string[] order = [];
        int rows = 0;
        int cases = 0;
        int failed = 0;
        foreach (string raw in File.ReadLines(path))
        {
            string line = raw.Split('#')[0].Trim();
            if (line.StartsWith("@Levels:", StringComparison.Ordinal))
            {
                levels = line[8..].Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            }
            else if (line.StartsWith("@Reorder:", StringComparison.Ordinal))
            {
                order = line[9..].Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            }
            else if (line.Length > 0)
            {
                string[] fields = line.Split(';', StringSplitOptions.TrimEntries);
                string text = string.Concat(fields[0].Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Select(c => Samples[c]));
                int bits = int.Parse(fields[1], NumberStyles.HexNumber, CultureInfo.InvariantCulture);
                rows++;
                bool right = true;
                for (int bit = 0; bit < 3; bit++)
                {
                    if ((bits & (1 << bit)) != 0)
                    {
                        cases++;
                        right &= Check(engine, text, bit - 1, levels, order, null);
                    }
                }

                failed += Failure(name, right, failed, raw);
            }
        }

        Console.WriteLine($"{name} BidiTest: {rows} rows, {cases} cases, {failed} rows failed");
    }

    public static void Characters(string name, Engine engine, string path)
    {
        int rows = 0;
        int failed = 0;
        foreach (string line in File.ReadLines(path))
        {
            string[] fields = line.Split(';');
            if (line.StartsWith('#') || fields.Length < 5)
            {
                continue;
            }

            var text = new StringBuilder();
            var starts = new List<int>();
            foreach (string c in fields[0].Split(' ', StringSplitOptions.RemoveEmptyEntries))
            {
                starts.Add(text.Length);
                text.Append(char.ConvertFromUtf32(int.Parse(c, NumberStyles.HexNumber, CultureInfo.InvariantCulture)));
            }

            rows++;
            int level = fields[1] switch
            {
                "0" => 0,
                "1" => 1,
                _ => -1,
            };
            bool right = Check(
                engine,
                text.ToString(),
                level,
                fields[3].Split(' ', StringSplitOptions.RemoveEmptyEntries),
                fields[4].Split(' ', StringSplitOptions.RemoveEmptyEntries),
                starts
            );
            failed += Failure(name, right, failed, line);
        }

        Console.WriteLine($"{name} BidiCharacterTest: {rows} rows, {failed} rows failed");
    }

    // Random texts of every class, brackets and pairs of surrogates among them, longer and deeper than the files': where the
    // engines give different runs.
    public static void Compare(Engine[] engines, string[] names, int count)
    {
        string[] pool =
        [
            "a",
            "\u05D0",
            "\u0627",
            "1",
            "+",
            "%",
            "\u0661",
            ",",
            "\t",
            " ",
            "!",
            "\u0300",
            "\u00AD",
            "\u202A",
            "\u202D",
            "\u202B",
            "\u202E",
            "\u202C",
            "\u2066",
            "\u2067",
            "\u2068",
            "\u2069",
            "(",
            ")",
            "[",
            "]",
            "\u2329",
            "\u3009",
            "\u3008",
            "\u232A",
            "\U0001D7CE",
            "\U00010800",
            "\U0001E900",
            "\U0001F600",
            "\U000E0100",
            "\U00010E60",
        ];
        var random = new Random(1);
        int[] differ = new int[engines.Length];
        int[] turned = new int[engines.Length];
        int[] plain = new int[engines.Length];
        for (int n = 0; n < count; n++)
        {
            var text = new StringBuilder();
            int length = 1 + random.Next(n % 10 == 0 ? 400 : 40);

            // Some texts lean to a few of the pool, so that nesting passes the limits of 125 levels and 63 brackets.
            int lean = random.Next(4);
            for (int i = 0; i < length; i++)
            {
                text.Append(
                    lean == 0 ? pool[13 + random.Next(17)]
                    : lean == 1 && random.Next(3) > 0 ? pool[22 + random.Next(4)]
                    : pool[random.Next(pool.Length)]
                );
            }

            string s = text.ToString();
            int level = random.Next(3) - 1;
            string first = Describe(engines[0], s, level, false);
            string directions = Describe(engines[0], s, level, true);
            for (int e = 1; e < engines.Length; e++)
            {
                bool only = engines[e].DirectionOnly;
                if (Describe(engines[e], s, level, true) != directions)
                {
                    turned[e]++;
                    if (!s.AsSpan().ContainsAnyInRange('\u202A', '\u202E') && !s.Contains('\u00AD', StringComparison.Ordinal))
                    {
                        plain[e]++;
                        Console.WriteLine(
                            $"plain, {names[e]}, level {level}: {string.Join(' ', s.Select(c => ((int)c).ToString("X4", CultureInfo.InvariantCulture)))}"
                        );
                        Console.WriteLine($"plain  own {first}");
                        Console.WriteLine($"plain  {names[e]} {Describe(engines[e], s, level, only)}");
                    }
                }

                if (Describe(engines[e], s, level, only) != (only ? directions : first) && differ[e]++ < 3)
                {
                    Console.WriteLine(
                        $"{names[e]} differs, level {level}: {string.Join(' ', s.Select(c => ((int)c).ToString("X4", CultureInfo.InvariantCulture)))}"
                    );
                    Console.WriteLine($"  own {first}");
                    Console.WriteLine($"  {names[e]} {Describe(engines[e], s, level, only)}");
                }
            }
        }

        Console.WriteLine($"random: {count} texts; differ from own: sheenbidi {differ[1]}, icu {differ[2]}; in direction or order: sheenbidi {turned[1]}, icu {turned[2]}; of those with nothing rule X9 takes out: sheenbidi {plain[1]}, icu {plain[2]}");
    }

    private static int Failure(string name, bool right, int failed, string row)
    {
        if (!right && failed < 5)
        {
            Console.WriteLine($"  {name} failed: {row}");
        }

        return right ? 0 : 1;
    }

    // The levels (or their directions) and the order of the characters rule X9 does not take out: what it does with those is left to an
    // implementation.
    private static string Describe(Engine engine, string text, int level, bool directions)
    {
        int count = engine.Run(text, level);
        var result = new StringBuilder();
        for (int r = 0; r < count; r++)
        {
            (int start, int length, int own) = engine.Runs[r];
            for (int i = 0; i < length; i++)
            {
                int at = (own & 1) == 0 ? start + i : start + length - 1 - i;
                if (text[at] is not ('\u00AD' or (>= '\u202A' and <= '\u202E')))
                {
                    result.Append(CultureInfo.InvariantCulture, $"{at}:{(directions ? own & 1 : own)} ");
                }
            }
        }

        return result.ToString();
    }

    private static bool Check(Engine engine, string text, int level, string[] levels, string[] order, List<int>? starts)
    {
        int count = engine.Run(text, level);
        int[] own = new int[text.Length];
        Array.Fill(own, -1);
        var seen = new List<int>();
        for (int r = 0; r < count; r++)
        {
            (int start, int length, int runLevel) = engine.Runs[r];
            for (int i = 0; i < length; i++)
            {
                own[start + i] = runLevel;
                seen.Add((runLevel & 1) == 0 ? start + i : start + length - 1 - i);
            }
        }

        for (int i = 0; i < levels.Length; i++)
        {
            if (levels[i] == "x")
            {
                continue;
            }

            int given = own[starts is null ? i : starts[i]];
            int right = int.Parse(levels[i], CultureInfo.InvariantCulture);
            if (engine.DirectionOnly ? given < 0 || (given & 1) != (right & 1) : given != right)
            {
                return false;
            }
        }

        int next = 0;
        foreach (int unit in seen)
        {
            int index = starts is null ? unit : starts.IndexOf(unit);
            if (index < 0 || levels[index] == "x")
            {
                continue;
            }

            if (next == order.Length || index != int.Parse(order[next], CultureInfo.InvariantCulture))
            {
                return false;
            }

            next++;
        }

        return next == order.Length;
    }
}

internal static partial class Times
{
    private const int Rounds = 15;

    private static readonly (string Name, string Text)[] Texts =
    [
        ("english", "The quick brown fox jumps over the lazy dog (twice), 12 times a day. "),
        ("japanese", "日本語の文章は、左から右へ書きます（横書きの時）。12 回くり返します。"),
        ("arabic", "النص العربي يكتب من اليمين إلى اليسار، والأرقام من اليسار إلى اليمين. "),
        ("mixed", "رسالة جديدة من XylemUI (الإصدار 2.0): 15 ملفا في C:\\data, تم الحفظ. "),
        ("nested", "\u2067שלום \u2066abc (\u2068مرحبا [12,5%] \u2069x) \u2069עולם\u2069 {(a)[ב]} "),
    ];

    private static long _sink;

    public static void Measure(Engine[] engines, string[] names)
    {
        foreach ((string textName, string sentence) in Texts)
        {
            foreach (int length in new[] { 20, 200, 10_000 })
            {
                string text = string.Concat(Enumerable.Repeat(sentence, (length / sentence.Length) + 1))[..length];
                var samples = new List<double>[engines.Length + 1];
                for (int e = 0; e <= engines.Length; e++)
                {
                    samples[e] = [];
                }

                for (int round = 0; round < Rounds; round++)
                {
                    for (int e = 0; e <= engines.Length; e++)
                    {
                        int at = round % 2 == 0 ? e : engines.Length - e;
                        samples[at].Add(at == engines.Length ? Time(null, text) : Time(engines[at], text));
                    }
                }

                for (int e = 0; e <= engines.Length; e++)
                {
                    Engine? engine = e == engines.Length ? null : engines[e];
                    (long managed, long native) = Allocations(engine, text);
                    samples[e].Sort();
                    Console.WriteLine(
                        string.Create(
                            CultureInfo.InvariantCulture,
                            $"{{\"text\":\"{textName}\",\"length\":{length},\"engine\":\"{(engine is null ? "check" : names[e])}\",\"ns_char_p50\":{samples[e][Rounds / 2]:F3},\"ns_char_min\":{samples[e][0]:F3},\"ns_char_max\":{samples[e][^1]:F3},\"gc_bytes_100\":{managed},\"mallocs_100\":{native}}}"
                        )
                    );
                }
            }
        }
    }

    private static double Time(Engine? engine, string text)
    {
        // At least 5 ms a sample.
        long repeats = 1;
        while (true)
        {
            long start = Stopwatch.GetTimestamp();
            for (long i = 0; i < repeats; i++)
            {
                _sink += Once(engine, text);
            }

            double ns = Stopwatch.GetElapsedTime(start).TotalNanoseconds;
            if (ns >= 5_000_000)
            {
                return ns / repeats / text.Length;
            }

            repeats *= 2;
        }
    }

    private static int Once(Engine? engine, string text) => engine is null ? (BidiParagraph.CanTurn(text) ? 1 : 0) : engine.Run(text, -1);

    private static (long Managed, long Native) Allocations(Engine? engine, string text)
    {
        long native = Taken();
        long managed = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 100; i++)
        {
            _sink += Once(engine, text);
        }

        return (GC.GetAllocatedBytesForCurrentThread() - managed, Taken() - native);
    }

    [LibraryImport("icubidi", EntryPoint = "counted_taken")]
    private static partial long Taken();
}
#endif
