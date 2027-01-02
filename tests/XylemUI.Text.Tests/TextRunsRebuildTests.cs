namespace XylemUI.Text.Tests;

// The runs of an edited text (row P02g2, design §4.4.1, "The shape P02g2 adds"): an edit builds the runs of the paragraphs it can reach
// and keeps the others, and the result is, to the last bit, what a build of the whole text gives. The fonts are two, so that an edit
// moves the ends of the font runs around it, and the digits after a capital are in the capital's font, so that an edit changes the font
// of characters after it.
[Collection(UiThreadGroup.Name)]
public sealed class TextRunsRebuildTests(UiThreadFixture ui) : IDisposable
{
    private static readonly string[] Pieces =
    [
        "a",
        "the ",
        "quick, ",
        "BOX",
        "Q",
        "12",
        "7 ",
        " ",
        "\n",
        "\r\n",
        "\r",
        "\u2028",
        "e\u0301",
        "\u0301",
        "\u0434\u0430 ",
        "\u306E\u30C6",
        "\u05D0\u05D1 ",
        "\u05D2",
        "\u0628\u0661",
        "\U0001F468\u200D\U0001F469\u200D\U0001F467",
        "\uD83D",
        "\uDC68",
    ];

    private readonly Font _font = TestFont.Open();
    private readonly Font _capitals = new(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fonts", "XylemUITestApp-Bold.ttf")));

    public void Dispose()
    {
        _font.Dispose();
        _capitals.Dispose();
    }

    /// <summary>
    /// After each of many random edits, the runs kept and built again are those of a build of the whole text.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A text 120 px wide, which wraps, of 30 paragraphs of random pieces: Latin letters of two fonts, digits, spaces, Cyrillic, kana,
    ///   Hebrew, Arabic, combining marks, a family emoji, CRLF, CR, a line separator, and a lone surrogate.
    ///
    /// Steps:
    /// - 300 edits, from a random generator with the seed given: insert a piece; delete a range of up to 6 UTF-16 units, which also cuts
    ///   an emoji or a CRLF in half; paste three paragraphs over a range; paste 300 letters; undo to an earlier text; delete across
    ///   paragraphs; replace the whole text; and add or take away a last line feed.
    /// - After each, build the runs by the edit, and those of a new builder from the whole leaf.
    ///
    /// Expected:
    /// - After each edit: the same number of runs, each with the same place, value, lengths, word starts, positions, widths, box, top,
    ///   and hash; the same run and character for places in the text and back.
    /// - Over all edits, the runs made or written again one by one are fewer than those of whole builds.
    /// </remarks>
    /// <param name="seed">The seed of the random generator.</param>
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public void RandomEdits_GiveTheRunsOfAWholeBuild(int seed)
    {
        ITestOutputHelper? output = TestContext.Current.TestOutputHelper;
        ui.Invoke(() =>
        {
            var random = new Random(seed);
            string text = string.Concat(Enumerable.Range(0, 30).Select(_ => Paragraph(random)));
            using var scene = new TextScene(new TwoFonts(_font, _capitals));
            Signal<string> shown = Signal.Create(text);
            Element node = default;
            scene.Mount(() => node = Elements.Text(() => shown.Get()).Width(120));
            TextLeaf leaf = scene.Leaf(node);
            AccessibilityTextRuns runs = New();
            runs.Build(leaf, null, default);
            var earlier = new List<string> { text };
            int whole = 0;
            int before = runs.Builder.Touched;

            for (int step = 0; step < 300; step++)
            {
                string was = text;
                text = Edit(random, text, earlier);
                earlier.Add(text);
                shown.Set(text);
                scene.Draw();
                Assert.Equal(text, leaf.Text.ToString());
                if (runs.Differs(leaf, null, default))
                {
                    runs.Build(leaf, null, default);
                }

                var expected = new TextRuns();
                expected.Build(leaf, words: true);
                AssertSame(expected, runs.Builder, text, $"seed {seed}, step {step}, from {Escaped(was)} to {Escaped(text)}");
                whole += expected.Count;
            }

            int touched = runs.Builder.Touched - before;
            output?.WriteLine($"{touched} runs touched; {whole} in whole builds");
            Assert.InRange(touched, 1, whole - 1);
        });
    }

    /// <summary>
    /// An edit after the last line feed, and one that changes a font run's script but not its length, give the runs of a whole build.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A text 120 px wide in one font, as given; the runs built.
    ///
    /// Steps:
    /// - Change the text to the second one, and build the runs by the edit.
    ///
    /// Expected:
    /// - The runs of a build of the whole text; as many built as given.
    /// </remarks>
    /// <param name="was">The first text.</param>
    /// <param name="text">The second text.</param>
    /// <param name="built">The number of runs built.</param>
    [Theory]
    [InlineData("a\nb", "a\n", 2)]
    [InlineData("a\n\n", "a\n", 2)]
    [InlineData("z\na\n", "z\na\nb", 2)]
    [InlineData("a\r\nb", "a\r\n", 2)]
    [InlineData("a\r\n", "a\r", 2)]
    [InlineData("z\na\u2028b", "z\na\u2028", 2)]
    [InlineData("z\na\u2028", "z\na\u2028b", 2)]
    [InlineData("1\n2\n3\n4", "1\na\n3\n4", 3)]
    [InlineData("1\nb\n3\n4", "1\na\n3\n4", 1)]
    public void AnEdit_GivesTheRunsOfAWholeBuild(string was, string text, int built) =>
        ui.Invoke(() =>
        {
            using var scene = new TextScene(_font);
            Signal<string> shown = Signal.Create(was);
            Element node = default;
            scene.Mount(() => node = Elements.Text(() => shown.Get()).Width(120));
            TextLeaf leaf = scene.Leaf(node);
            AccessibilityTextRuns runs = New();
            runs.Build(leaf, null, default);

            shown.Set(text);
            scene.Draw();
            runs.Build(leaf, null, default);

            var expected = new TextRuns();
            expected.Build(leaf, words: true);
            AssertSame(expected, runs.Builder, text, Escaped(text));
            Assert.Equal(built, runs.Builder.Added);
        });

    /// <summary>
    /// The empty run after a last hard line break is on the empty line that the layout has there: the caret's box is below the text.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - "a" and a hard line break as given, 120 px wide.
    ///
    /// Steps:
    /// - Build the runs.
    ///
    /// Expected:
    /// - Two runs; the second is empty, at the left, with no width, as high as the first, and starts at the first one's bottom.
    /// </remarks>
    /// <param name="lineBreak">The hard line break.</param>
    [Theory]
    [InlineData("\n")]
    [InlineData("\r\n")]
    [InlineData("\r")]
    [InlineData("\u2028")]
    public void TheEmptyRun_IsOnTheEmptyLine(string lineBreak) =>
        ui.Invoke(() =>
        {
            using var scene = new TextScene(_font);
            Element node = default;
            scene.Mount(() => node = Elements.Text("a" + lineBreak).Width(120));
            var runs = new TextRuns();

            runs.Build(scene.Leaf(node), words: true);

            Assert.Equal(2, runs.Count);
            Rect first = runs[0].Bounds;
            Assert.True(first.Height > 0);
            Assert.Equal(0, runs[1].CharacterCount);
            Assert.Equal(new Rect(first.X, first.Y + first.Height, 0, first.Height), runs[1].Bounds);
        });

    /// <summary>
    /// An edit that gives a paragraph another script builds the runs of the paragraphs that take theirs from it too: their digits can
    /// take other forms.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The text "1\n2\n3\n4", which has no character of a script, in one font.
    ///
    /// Steps:
    /// - Insert "a" after "2"; then "b" after the "a".
    ///
    /// Expected:
    /// - The first edit builds three runs: the paragraph of the "a" is Latin now, and the two after it, which have no script of
    ///   their own, take that of the text before them. The second builds the run it is in alone.
    /// </remarks>
    [Fact]
    public void AnotherScript_BuildsTheParagraphsThatTakeIt() =>
        ui.Invoke(() =>
        {
            using var scene = new TextScene(_font);
            Signal<string> shown = Signal.Create("1\n2\n3\n4");
            Element node = default;
            scene.Mount(() => node = Elements.Text(() => shown.Get()).Width(120));
            TextLeaf leaf = scene.Leaf(node);
            AccessibilityTextRuns runs = New();
            runs.Build(leaf, null, default);

            shown.Set("1\n2a\n3\n4");
            scene.Draw();
            runs.Build(leaf, null, default);
            int first = runs.Builder.Added;
            shown.Set("1\n2ab\n3\n4");
            scene.Draw();
            runs.Build(leaf, null, default);

            Assert.Equal((3, 1, 1), (first, runs.Builder.First, runs.Builder.Added));
        });

    /// <summary>
    /// Edits that replace as many characters as the text has pack the runs' buffers in place: the runs stay those of a whole build, and
    /// nothing is allocated.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A text of 60 paragraphs of 100 letters, 120 px wide; the runs built, and 200 edits made before the bytes are counted.
    ///
    /// Steps:
    /// - 200 edits, each of the last letter of another paragraph, going back and forth through the text; build the runs after each.
    ///
    /// Expected:
    /// - An edit packed the buffers: it touched as many runs as the text has. After each such edit the runs are those of a build of the
    ///   whole text. The builds allocate 0 bytes.
    /// </remarks>
    [Fact]
    public void Edits_PackTheBuffersInPlace() =>
        ui.Invoke(() =>
        {
            const int Paragraphs = 60;
            const int Length = 101;
            char[] letters = string.Concat(Enumerable.Repeat(new string('m', Length - 1) + "\n", Paragraphs)).ToCharArray();
            using var scene = new TextScene(_font);
            Signal<string> shown = Signal.Create(new string(letters));
            Element node = default;
            scene.Mount(() => node = Elements.Text(() => shown.Get()).Width(120));
            TextLeaf leaf = scene.Leaf(node);
            AccessibilityTextRuns runs = New();
            runs.Build(leaf, null, default);

            int step = 0;
            int touched = 0;
            int packed = 0;
            bool isPacked = false;
            string text = string.Empty;
            for (int i = 0; i < 200; i++)
            {
                Edit();
                runs.Build(leaf, null, default);
            }

            // What is not measured comes before each build: the check of the one before, and the next edit.
            int builds = PerformanceAssert.DoesNotAllocate(
                200,
                _ =>
                {
                    CheckPacked();
                    Edit();
                },
                _ =>
                {
                    runs.Build(leaf, null, default);
                    isPacked = runs.Builder.Touched - touched >= runs.Builder.Count;
                    packed += isPacked ? 1 : 0;
                }
            );
            CheckPacked();

            Assert.InRange(packed, 1, builds - 1);

            void Edit()
            {
                int paragraph = (step++ * 37) % Paragraphs;
                int at = (paragraph * Length) + Length - 2;
                letters[at] = letters[at] == 'm' ? 'n' : 'm';
                text = new string(letters);
                shown.Set(text);
                scene.Draw();
                touched = runs.Builder.Touched;
            }

            void CheckPacked()
            {
                if (isPacked)
                {
                    var expected = new TextRuns();
                    expected.Build(leaf, words: true);
                    AssertSame(expected, runs.Builder, text, $"step {step}");
                }
            }
        });

    private static string Escaped(string text) =>
        text.Length > 400 ? $"{text.Length} characters" : string.Concat(text.Select(c => c is > ' ' and < '\x7F' ? c.ToString() : $"\\u{(int)c:X4}"));

    private static AccessibilityTextRuns New() => new(new AccessibilityNode(new AccessibilityNodeId(1), default));

    private static string Paragraph(Random random) =>
        string.Concat(Enumerable.Range(0, random.Next(0, 12)).Select(_ => Pieces[random.Next(Pieces.Length)])) + "\n";

    private static string Edit(Random random, string text, List<string> earlier)
    {
        int at = random.Next(text.Length + 1);
        switch (random.Next(20))
        {
            case 0:
                return earlier[^Math.Min(earlier.Count, random.Next(1, 6))];
            case 1:
                return text[..at] + Paragraph(random) + Paragraph(random) + Paragraph(random) + text[Math.Min(text.Length, at + random.Next(5))..];
            case 2:
                return text[..at] + new string('m', 300) + text[at..];
            case 3:
                return text.Length > 600 ? text.Remove(at / 2, Math.Min(400, text.Length - (at / 2))) : text;
            case 4:
                return text.EndsWith('\n') ? text[..^1] : text + "\n";
            case 5 when random.Next(8) == 0:
                return string.Concat(Enumerable.Range(0, random.Next(0, 30)).Select(_ => Paragraph(random)));
            case < 11:
                return text.Remove(at, Math.Min(random.Next(1, 7), text.Length - at));
            default:
                return text.Insert(at, Pieces[random.Next(Pieces.Length)]);
        }
    }

    private static void AssertSame(TextRuns expected, TextRuns runs, string text, string when)
    {
        Assert.True(expected.Count == runs.Count, $"{when}: {expected.Count} runs, but {runs.Count}.");
        for (int i = 0; i < expected.Count; i++)
        {
            TextRuns.Run a = expected[i];
            TextRuns.Run b = runs[i];
            Assert.Equal((when, i, a.Start, a.End, a.ContinuesOnNext, a.RightToLeft), (when, i, b.Start, b.End, b.ContinuesOnNext, b.RightToLeft));
            Assert.Equal((when, i, a.Bounds, a.Top, a.Hash), (when, i, b.Bounds, b.Top, b.Hash));
            Assert.True(expected.Value(a).SequenceEqual(runs.Value(b)), $"{when}, run {i}: the value.");
            Assert.True(expected.CharacterLengths(a).SequenceEqual(runs.CharacterLengths(b)), $"{when}, run {i}: the lengths.");
            Assert.True(expected.WordStarts(a).SequenceEqual(runs.WordStarts(b)), $"{when}, run {i}: the word starts.");
            Assert.True(expected.CharacterPositions(a).SequenceEqual(runs.CharacterPositions(b)), $"{when}, run {i}: the positions.");
            Assert.True(expected.CharacterWidths(a).SequenceEqual(runs.CharacterWidths(b)), $"{when}, run {i}: the widths.");
        }

        for (int offset = 0; offset <= text.Length; offset += 7)
        {
            (int run, int character) = expected.Locate(offset);
            Assert.True((run, character) == runs.Locate(offset), $"{when}: the place {offset}.");
            Assert.True(expected.OffsetOf(run, character) == runs.OffsetOf(run, character), $"{when}: the place {offset} back.");
        }
    }

    // Capitals are in the second font, and so are the digits and spaces after them, as the OS's fallback keeps common characters in the
    // font before them; the other characters are in the first. Only the text after the start is read.
    private sealed class TwoFonts(Font font, Font capitals) : IFontProvider
    {
        // Its fonts never change.
        public event Action? FontsChanged
        {
            add { }
            remove { }
        }

        public FontMatch ResolveFont(ReadOnlySpan<char> text, int start, TextLanguage language, in FontRequest request)
        {
            bool capital = char.IsAsciiLetterUpper(text[start]);
            int end = start + 1;
            while (end < text.Length && (char.IsAsciiLetterUpper(text[end]) || (capital && text[end] <= '9')) == capital)
            {
                end++;
            }

            return new FontMatch(capital ? capitals : font, end - start, 1);
        }

        public IReadOnlyList<FontFamilyName> FontFamilies(TextLanguage language) => [];
    }
}
