using System.Globalization;
using System.IO.Compression;
using System.Text;
using XylemUI.Text.Bidi;
using XylemUI.Text.Unicode;

namespace XylemUI.Text.Tests;

// The Unicode Bidirectional Algorithm (UAX #9) of Unicode 18.0.0 (design §4.2). The two conformance files
// come from UCD.zip (tools/UnicodeTableGen). They have 582,553 rows, so each file is one test that names the rows it finds wrong.
public sealed class BidiParagraphTests
{
    // One character of each class, for the rows of BidiTest.txt, which name classes.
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

    /// <summary>
    /// Every row of BidiTest.txt has the levels and the order it gives, at each paragraph level it names.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - BidiTest.txt of Unicode 18.0.0: rows of up to 4 classes and some longer ones, each with the paragraph levels it is run
    ///   at, under the levels and the order those rows have.
    ///
    /// Steps:
    /// - Make a text of one character for each class; resolve it at each paragraph level the row names; take the runs of the whole
    ///   text as one line.
    ///
    /// Expected:
    /// - All 490,846 rows: the levels of the runs are the file's, and so is the order from left to right, where the characters
    ///   that rule X9 takes out ("x") are left aside.
    /// </remarks>
    [Fact]
    public void LineRuns_EveryRowOfTheClassFile_HasItsLevelsAndOrder()
    {
        var paragraph = new BidiParagraph();
        string[] levels = [];
        string[] order = [];
        var wrong = new List<string>();
        int rows = 0;
        foreach (string raw in Lines("BidiTest.txt.gz"))
        {
            string line = raw.Split('#')[0].Trim();
            if (line.StartsWith("@Levels:", StringComparison.Ordinal))
            {
                levels = Words(line[8..]);
            }
            else if (line.StartsWith("@Reorder:", StringComparison.Ordinal))
            {
                order = Words(line[9..]);
            }
            else if (line.Length > 0 && line[0] != '@')
            {
                string[] fields = line.Split(';', StringSplitOptions.TrimEntries);
                string text = string.Concat(Words(fields[0]).Select(c => Samples[c]));
                int bits = int.Parse(fields[1], NumberStyles.HexNumber, CultureInfo.InvariantCulture);
                rows++;
                for (int bit = 0; bit < 3; bit++)
                {
                    if ((bits & (1 << bit)) != 0 && !Matches(paragraph, text, bit - 1, levels, order, [.. Enumerable.Range(0, text.Length)]))
                    {
                        wrong.Add($"{line} at {bit - 1}");
                    }
                }
            }
        }

        Assert.Equal(490_846, rows);
        Assert.True(wrong.Count == 0, $"{wrong.Count} wrong: {string.Join(" | ", wrong.Take(10))}");
    }

    /// <summary>
    /// Every row of BidiCharacterTest.txt has the paragraph level, the levels, and the order it gives.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - BidiCharacterTest.txt of Unicode 18.0.0: rows of code points, brackets and their pairs among them, with a paragraph
    ///   direction (0, 1, or 2 for the first strong character's).
    ///
    /// Steps:
    /// - Resolve each row's text at its paragraph level; take the runs of the whole text as one line.
    ///
    /// Expected:
    /// - All 91,707 rows: the paragraph's level, the levels of the runs, and the order from left to right are the file's.
    /// </remarks>
    [Fact]
    public void LineRuns_EveryRowOfTheCharacterFile_HasItsLevelsAndOrder()
    {
        var paragraph = new BidiParagraph();
        var wrong = new List<string>();
        int rows = 0;
        foreach (string line in Lines("BidiCharacterTest.txt.gz"))
        {
            string[] fields = line.Split(';');
            if (line.StartsWith('#') || fields.Length < 5)
            {
                continue;
            }

            var text = new StringBuilder();
            var starts = new List<int>();
            foreach (string c in Words(fields[0]))
            {
                starts.Add(text.Length);
                text.Append(char.ConvertFromUtf32(int.Parse(c, NumberStyles.HexNumber, CultureInfo.InvariantCulture)));
            }

            rows++;
            int level = fields[1] == "2" ? -1 : int.Parse(fields[1], CultureInfo.InvariantCulture);
            if (
                !Matches(paragraph, text.ToString(), level, Words(fields[3]), Words(fields[4]), starts)
                || paragraph.Level != int.Parse(fields[2], CultureInfo.InvariantCulture)
            )
            {
                wrong.Add(line);
            }
        }

        Assert.Equal(91_707, rows);
        Assert.True(wrong.Count == 0, $"{wrong.Count} wrong: {string.Join(" | ", wrong.Take(10))}");
    }

    /// <summary>
    /// A text is let past the algorithm only when no character of it could be drawn right to left.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Every code point but the surrogates, in a text of 20 letters, so that both the vector part and the rest of the check see
    ///   it: once as the 3rd character, once as the last.
    ///
    /// Steps:
    /// - Ask BidiParagraph.CanTurn; resolve the text at level 0.
    ///
    /// Expected:
    /// - CanTurn is true for each code point whose class is R, AL, AN, RLE, RLO, or RLI; where it is false, the line is drawn in
    ///   the order of the text.
    /// </remarks>
    [Fact]
    public void CanTurn_EachCodePoint_IsNeverFalseForOneThatTurns()
    {
        var paragraph = new BidiParagraph();
        var wrong = new List<string>();
        for (int c = 0; c <= 0x10FFFF; c++)
        {
            if (c is >= 0xD800 and <= 0xDFFF)
            {
                continue;
            }

            string own = char.ConvertFromUtf32(c);
            bool turns =
                (BidiClass)(BidiData.Of(c) & BidiData.ClassMask)
                is BidiClass.R
                    or BidiClass.AL
                    or BidiClass.AN
                    or BidiClass.RLE
                    or BidiClass.RLO
                    or BidiClass.RLI;
            foreach (string text in (string[])[$"ab{own}defghijklmnopqrst", $"abcdefghijklmnopqrs{own}"])
            {
                bool can = BidiParagraph.CanTurn(text);
                if (can)
                {
                    continue;
                }

                paragraph.Resolve(text, 0);
                int next = 0;
                foreach (BidiRun run in paragraph.LineRuns(0, text.Length))
                {
                    next = run.Start == next && (run.Level & 1) == 0 ? run.Start + run.Length : -1;
                }

                if (turns || next != text.Length)
                {
                    wrong.Add($"U+{c:X4}");
                }
            }
        }

        Assert.True(wrong.Count == 0, $"{wrong.Count} wrong: {string.Join(' ', wrong.Take(10))}");
    }

    /// <summary>
    /// The order is made for each line on its own, and the spaces at a line's end go to the paragraph's side.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - "abc אבג דהו ghi": a Hebrew part of two words in a paragraph that runs left to right.
    ///
    /// Steps:
    /// - Resolve it once; take the lines [0, 8), which ends in the space between the two Hebrew words, and [8, 15).
    ///
    /// Expected:
    /// - The first line: "abc " at level 0, the first word at level 1, the space at level 0.
    /// - The second line: the second word at level 1, " ghi" at level 0.
    /// </remarks>
    [Fact]
    public void LineRuns_ALineThatEndsInARightToLeftPart_PutsItsSpaceOnTheParagraphsSide()
    {
        var paragraph = new BidiParagraph();
        paragraph.Resolve("abc \u05D0\u05D1\u05D2 \u05D3\u05D4\u05D5 ghi", 0);

        Assert.Equal([new BidiRun(0, 4, 0), new BidiRun(4, 3, 1), new BidiRun(7, 1, 0)], paragraph.LineRuns(0, 8).ToArray());
        Assert.Equal([new BidiRun(8, 3, 1), new BidiRun(11, 4, 0)], paragraph.LineRuns(8, 15).ToArray());
    }

    /// <summary>
    /// A text that has been resolved once is resolved again with no allocation.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A text of Arabic, Latin, digits, nested isolates, and brackets, resolved and laid out once.
    ///
    /// Steps:
    /// - Resolve it and take its runs 1,000 times.
    ///
    /// Expected:
    /// - 0 bytes allocated.
    /// </remarks>
    [Fact]
    public void Resolve_ASecondTime_AllocatesNothing()
    {
        var paragraph = new BidiParagraph();
        string text = string.Concat(
            Enumerable.Repeat("\u2067\u0645\u0631 \u2066abc (\u2068\u0645 [12,5%] \u2069x) \u2069\u0645\u2069 {(a)[\u05D1]} ", 20)
        );
        paragraph.Resolve(text, 0);
        paragraph.LineRuns(0, text.Length);

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 1000; i++)
        {
            paragraph.Resolve(text, 0);
            paragraph.LineRuns(0, text.Length);
        }

        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
    }

    private static string[] Words(string text) => text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);

    // Whether the text at a paragraph level (-1 for its first strong character's) has the levels and the order of a row. `starts`
    // are the places of its characters.
    private static bool Matches(BidiParagraph paragraph, string text, int level, string[] levels, string[] order, List<int> starts)
    {
        paragraph.Resolve(text, level < 0 ? Math.Max(0, BidiParagraph.FirstStrong(text)) : level);
        int[] actual = new int[text.Length];
        var seen = new List<int>();
        foreach (BidiRun run in paragraph.LineRuns(0, text.Length))
        {
            for (int i = 0; i < run.Length; i++)
            {
                actual[run.Start + i] = run.Level;
                seen.Add((run.Level & 1) == 0 ? run.Start + i : run.Start + run.Length - 1 - i);
            }
        }

        // The places of a surrogate pair's second halves are not a character's; those of "x" are left aside.
        IEnumerable<string> places = seen.Select(place => starts.IndexOf(place))
            .Where(index => index >= 0 && levels[index] != "x")
            .Select(index => index.ToString(CultureInfo.InvariantCulture));
        return Enumerable
                .Range(0, levels.Length)
                .All(i => levels[i] == "x" || actual[starts[i]] == int.Parse(levels[i], CultureInfo.InvariantCulture)) && places.SequenceEqual(order);
    }

    /// <summary>
    /// The values a message leaves without isolates are drawn where they would be with them (design §4.2, "文言に差し込む名前や数"): in a
    /// message written left to right, a value with no character that turns the text, when the message's own text has none either.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Patterns of two values with Latin, kana, no letters, or Hebrew around them, with numbers, signs, and brackets next to the values;
    ///   values of Latin, digits, signs, brackets, Hebrew, Arabic with digits, and nothing.
    ///
    /// Steps:
    /// - Fill each pattern with each pair of values, once with every value between U+2068 and U+2069, and once with those alone that the
    ///   rule isolates; order both, the paragraph's direction by its content and else left to right.
    ///
    /// Expected:
    /// - Both orders show the same characters, the marks left aside. The rule does isolate the numbers of the Hebrew patterns, whose
    ///   order is another without: the range 3-5 in the Hebrew "from {0}-{1}" reads 5-3 with isolates and 3-5 without.
    /// </remarks>
    [Fact]
    public void Order_OfAMessageWithTheIsolatesItNeeds_IsThatWithAll()
    {
        const string hebrew = "\u05E9\u05DC\u05D5\u05DD";
        string[] patterns =
        [
            "Hello {0}, {1}!",
            "{0} ({1})",
            "{0}-{1}",
            "+{0} 7 {1}% 8",
            "{0}: {1}",
            "{0} さんから {1} 件",
            "[{0}] 1/{1}/2 x",
            $"{{0}} {hebrew} {{1}}",
            $"{hebrew} {{0}}-{{1}}",
            $"a {hebrew} {{0}} ({{1}}) 7",
            $"{{0}}, {{1}} - {hebrew}.",
        ];
        string[] values = [string.Empty, "Ann", "3", "1,234.5", "-5", "%", "(", "a) b", "田中", hebrew, $"{hebrew} 12", "\u0633 4-5", $"C {hebrew}"];
        var paragraph = new BidiParagraph();
        var wrong = new List<string>();
        foreach (string pattern in patterns)
        {
            foreach (string first in values)
            {
                foreach (string second in values)
                {
                    string all = string.Format(CultureInfo.InvariantCulture, pattern, Isolated(first), Isolated(second));
                    string needed = string.Format(CultureInfo.InvariantCulture, pattern, IfNeeded(pattern, first), IfNeeded(pattern, second));
                    if (Shown(paragraph, all) != Shown(paragraph, needed))
                    {
                        wrong.Add($"{pattern} | {first} | {second}");
                    }
                }
            }
        }

        Assert.Empty(wrong);
        Assert.NotEqual(Shown(paragraph, $"{hebrew} {Isolated("3")}-{Isolated("5")}"), Shown(paragraph, $"{hebrew} 3-5"));

        static string Isolated(string value) => $"\u2068{value}\u2069";
        static string IfNeeded(string pattern, string value) =>
            BidiParagraph.CanTurn(pattern) || BidiParagraph.CanTurn(value) ? Isolated(value) : value;
    }

    // The characters from left to right as they are drawn, a mirrored bracket as the other one, without the marks of direction.
    private static string Shown(BidiParagraph paragraph, string text)
    {
        paragraph.Resolve(text, Math.Max(0, BidiParagraph.FirstStrong(text)));
        var shown = new StringBuilder();
        foreach (BidiRun run in paragraph.LineRuns(0, text.Length))
        {
            bool turned = (run.Level & 1) != 0;
            for (int i = 0; i < run.Length; i++)
            {
                char c = text[turned ? run.Start + run.Length - 1 - i : run.Start + i];
                if (!BidiParagraph.IsMark(c))
                {
                    _ = shown.Append(
                        turned
                            ? c switch
                            {
                                '(' => ')',
                                ')' => '(',
                                '[' => ']',
                                ']' => '[',
                                _ => c,
                            }
                            : c
                    );
                }
            }
        }

        return shown.ToString();
    }

    private static IEnumerable<string> Lines(string name)
    {
        using FileStream file = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "Unicode", name));
        using var unpacked = new GZipStream(file, CompressionMode.Decompress);
        using var reader = new StreamReader(unpacked);
        while (reader.ReadLine() is { } line)
        {
            yield return line;
        }
    }
}
