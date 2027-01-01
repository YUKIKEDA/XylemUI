using System.Text;
using XylemUI.Text.Unicode;

namespace XylemUI.Text.Tests;

// The runs of texts whose printable ASCII is taken many characters at a time (design §4.4.1, "Very long lines", roadmap row AX10).
public sealed class TextRunsAsciiTests
{
    private static readonly string[] Others =
    [
        "\u0301",
        "\u200D",
        "\uFE0F",
        "\u3042",
        "\u30AB\u30AD",
        "\u05D0",
        "\u0E01\u0E33",
        "\U0001F468\u200D\U0001F469",
        "\U0001F1EF\U0001F1F5",
        "\uD83D",
        "\uDC68",
        "\u0600",
        "\u2019",
        "\u00A0",
        "\u2028",
        "\uFF3F",
        "\r\n",
        "\r",
    ];

    /// <summary>
    /// The runs of a text are those of the rules of clusters and words, taken one by one.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - 2,000 random texts of up to 20 lines and about 700 characters a line. A line is made of pieces: words, runs of spaces,
    ///   any ASCII character, marks between letters or digits, 300 letters, and, in two texts of three, combining marks, joiners,
    ///   kana, Hebrew, Thai, emoji, flags, lone surrogates, a prepended mark, and CRLF.
    ///
    /// Steps:
    /// - Build the runs of each text, and make the runs by asking Graphemes and Words for every boundary.
    ///
    /// Expected:
    /// - The same number of runs, each with the same place, value, character lengths, character places, and word starts, and the same
    ///   mark that the line goes on in the next.
    /// </remarks>
    [Fact]
    public void Runs_AreThoseOfTheRules()
    {
        var random = new Random(2291);
        for (int i = 0; i < 2_000; i++)
        {
            string text = string.Concat(Enumerable.Range(0, random.Next(1, 20)).Select(_ => Line(random, ascii: i % 3 == 0) + "\n"));
            if (random.Next(2) == 0)
            {
                text = text[..^1];
            }

            if (text.Length == 0)
            {
                continue;
            }

            int[] starts = [0, .. Enumerable.Range(1, text.Length - 1).Where(at => text[at - 1] == '\n')];
            var built = new TextRuns();
            built.Build(text, starts, words: true);

            Assert.Equal(Expected(text, starts), Enumerable.Range(0, built.Count).Select(run => Shown(built, run)));
        }
    }

    private static string Line(Random random, bool ascii)
    {
        var line = new StringBuilder();
        for (int pieces = random.Next(0, 60); pieces > 0; pieces--)
        {
            _ = random.Next(ascii ? 12 : 14) switch
            {
                < 4 => line.Append("abcXYZ019_"[random.Next(10)], random.Next(1, 9)),
                < 6 => line.Append(' ', random.Next(1, 4)),
                < 9 => line.Append((char)random.Next(0, 128)).Replace("\n", string.Empty),
                < 11 => line.Append("a5"[random.Next(2)]).Append(":.,;'\"_"[random.Next(7)]).Append("a5_"[random.Next(3)]),
                11 => line.Append('m', random.Next(20) == 0 ? 300 : 3),
                _ => line.Append(Others[random.Next(Others.Length)]),
            };
        }

        return line.Replace("\n", string.Empty).ToString();
    }

    private static string Shown(TextRuns runs, int index)
    {
        TextRuns.Run run = runs[index];
        return string.Join(
            '|',
            run.Start,
            run.End,
            Convert.ToHexString(runs.Value(run)),
            string.Join(',', runs.CharacterLengths(run).ToArray()),
            string.Join(',', Enumerable.Range(0, run.CharacterCount).Select(character => runs.OffsetOf(index, character))),
            string.Join(',', runs.WordStarts(run).ToArray()),
            run.ContinuesOnNext
        );
    }

    private static List<string> Expected(string text, int[] starts)
    {
        var words = new HashSet<int>();
        for (int at = 0; at < text.Length; )
        {
            int next = Words.NextBoundary(text, at);
            if (!Words.IsSpaceOrPunctuation(text.AsSpan(at, next - at)))
            {
                _ = words.Add(at);
            }

            at = next;
        }

        var runs = new List<string>();
        for (int line = 0; line < starts.Length; line++)
        {
            int end = line + 1 < starts.Length ? starts[line + 1] : text.Length;
            int runStart = starts[line];
            var characters = new List<int>();
            for (int at = runStart; at < end; at = Math.Min(Graphemes.NextBoundary(text, at), end))
            {
                if (characters.Count == TextRuns.MaxCharacters)
                {
                    Add(at, goesOn: true);
                }

                characters.Add(at);
            }

            Add(end, goesOn: false);

            void Add(int to, bool goesOn)
            {
                IEnumerable<int> ends = characters.Skip(1).Append(to);
                runs.Add(
                    string.Join(
                        '|',
                        runStart,
                        to,
                        Convert.ToHexString(Encoding.UTF8.GetBytes(text[runStart..to])),
                        string.Join(',', characters.Zip(ends, (from, until) => Encoding.UTF8.GetByteCount(text.AsSpan(from, until - from)))),
                        string.Join(',', characters),
                        string.Join(',', characters.Index().Where(character => words.Contains(character.Item)).Select(character => character.Index)),
                        goesOn
                    )
                );
                runStart = to;
                characters.Clear();
            }
        }

        if (text[^1] == '\n')
        {
            runs.Add($"{text.Length}|{text.Length}|||||False");
        }

        return runs;
    }
}
