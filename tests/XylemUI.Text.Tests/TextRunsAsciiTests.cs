using System.Text;
using XylemUI.Text.Unicode;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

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

    /// <summary>
    /// The places, the widths, and the box of each run of a line are to the last bit those taken character by character.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - 1,000 random lines as above, and for each a random width of every character, 0 for one in eight, and a random line start.
    ///
    /// Steps:
    /// - Build the runs of each line and place them; take the same places one by one from the run's left, or from its
    ///   right when it runs right to left.
    ///
    /// Expected:
    /// - The line is asked for the characters' places from its start, in order, and for its end.
    /// - The same bits in every place and width, and in the left and the width of every run's box.
    /// </remarks>
    [Fact]
    public void Places_AreThoseTakenOneByOne()
    {
        var random = new Random(2296);
        for (int i = 0; i < 1_000; i++)
        {
            string before = new('n', random.Next(0, 20));
            string text = before + "\n" + Line(random, ascii: i % 3 == 0) + "\n";
            int start = before.Length + 1;
            var runs = new TextRuns();
            runs.Build(text, [0, start], [0, 1], 0, text.Length, 0, 20);
            int first = Enumerable.Range(0, runs.Count).First(run => runs[run].Start == start);
            var lines = new RandomLines(random);

            Assert.True(runs.PlaceLine(first, lines, 1, out int next));

            Assert.Equal(text.Length - start, lines.End);
            bool turned = Enumerable.Range(first, next - first).Any(run => runs[run].RightToLeft);
            int at = 0;
            for (int index = first; index < next; index++)
            {
                TextRuns.Run run = runs[index];
                int[] own = [.. Enumerable.Range(at, run.CharacterCount)];
                float left = turned ? own.Min(c => lines.Positions[c]) : lines.Positions[at];
                float right = turned ? own.Max(c => lines.Positions[c] + lines.Widths[c]) : lines.Positions[own[^1]] + lines.Widths[own[^1]];
                for (int character = 0; character < run.CharacterCount; character++, at++)
                {
                    Assert.Equal(runs.OffsetOf(index, character) - start, lines.Offsets[at]);
                    float place = lines.Positions[at] - left;
                    AssertBits(run.RightToLeft ? right - left - place - lines.Widths[at] : place, runs.CharacterPositions(run)[character]);
                    AssertBits(lines.Widths[at], runs.CharacterWidths(run)[character]);
                }

                AssertBits(left, run.Bounds.X);
                AssertBits(right - left, run.Bounds.Width);
            }

            Assert.Equal(lines.Offsets.Length, at);
        }
    }

    private static void AssertBits(float expected, float actual) =>
        Assert.Equal(BitConverter.SingleToUInt32Bits(expected), BitConverter.SingleToUInt32Bits(actual));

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

        // A text that ends with any line break has an empty line after it.
        if (text[^1] is '\n' or '\r' or '\v' or '\f' or '\u0085' or '\u2028' or '\u2029')
        {
            runs.Add($"{text.Length}|{text.Length}|||||False");
        }

        return runs;
    }

    // A line whose characters have random widths, each reaching to the next; what it was asked for and what it gave.
    private sealed class RandomLines(Random random) : ITextRunLines
    {
        public int[] Offsets { get; private set; } = [];

        public float[] Positions { get; private set; } = [];

        public float[] Widths { get; private set; } = [];

        public int End { get; private set; }

        public ReadOnlySpan<char> Text => throw new NotSupportedException();

        public ReadOnlySpan<int> Starts => throw new NotSupportedException();

        public ReadOnlySpan<int> Rows => throw new NotSupportedException();

        public (int Start, int End, int ReplacedEnd)? Step => throw new NotSupportedException();

        public int Looks => throw new NotSupportedException();

        public float LineHeight => throw new NotSupportedException();

        public (NodeHandle Node, Rect Box) Place => throw new NotSupportedException();

        public (int First, int Last) Laid => throw new NotSupportedException();

        public bool Advance() => throw new NotSupportedException();

        public void ScrollTo(int line) => throw new NotSupportedException();

        public void PlaceCharacters(int line, ReadOnlySpan<int> offsets, int end, Span<float> positions, Span<float> widths)
        {
            Assert.Equal(1, line);
            float x = random.NextSingle() * 50;
            for (int i = 0; i < offsets.Length; i++)
            {
                positions[i] = x;
                x += random.Next(8) == 0 ? 0 : random.NextSingle() * 20;
                widths[i] = x - positions[i];
            }

            (Offsets, Positions, Widths, End) = (offsets.ToArray(), positions.ToArray(), widths.ToArray(), end);
        }
    }
}
