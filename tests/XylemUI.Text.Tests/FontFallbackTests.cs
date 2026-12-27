using XylemUI.Text.Unicode;

namespace XylemUI.Text.Tests;

// The end of the font fallback (design §4.5, roadmap row F1): the bundled font and the split of a text into font runs. The
// bundled font's glyph ids and advances were read with fontTools (TTFont.getGlyphID, hmtx; src/XylemUI.Text/Fonts/README.md),
// not with HarfBuzz.
public sealed class FontFallbackTests
{
    // HB_SCRIPT_LATIN, the tag Latn.
    private const uint Latin = 0x4C61746E;

    /// <summary>
    /// The bundled font holds printable ASCII, and every other character shapes to its .notdef, 1 em wide.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The bundled font (FontFallback.Bundled).
    ///
    /// Steps:
    /// - Shape "A", " ", "W", U+0378 (unassigned), "€", and "あ", one at a time.
    ///
    /// Expected:
    /// - Glyph 34 with advance 639, glyph 1 with 260, glyph 56 with 930; the other three are glyph 0 (.notdef) with advance 1000,
    ///   the font's units per em. The family is "XylemUI Fallback".
    /// </remarks>
    [Fact]
    public void Bundled_HoldsAsciiAndANotdefOneEmWide()
    {
        Font font = FontFallback.Bundled;
        using var shaper = new TextShaper();

        string[] texts = ["A", " ", "W", "͸", "€", "あ"];
        (uint, int)[] glyphs = texts
            .Select(text => shaper.Shape(font, text, TestFont.Japanese).ToArray().Single())
            .Select(glyph => (glyph.GlyphId, glyph.XAdvance))
            .ToArray();

        Assert.Equal<(uint, int)>([(34, 639), (1, 260), (56, 930), (0, 1000), (0, 1000), (0, 1000)], glyphs);
        Assert.Equal(1000, font.UnitsPerEm);
        Assert.Equal("XylemUI Fallback", font.FamilyName);
    }

    /// <summary>
    /// Threads that ask for the bundled font at once get the same font (Issue #303).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - 16 threads held at a barrier. When this test is the first of the process to ask, the threads race to open the font; when
    ///   another test asked before, they read it.
    ///
    /// Steps:
    /// - Release the threads; each reads FontFallback.Bundled.
    ///
    /// Expected:
    /// - The 16 fonts are one instance, which is not disposed.
    /// </remarks>
    [Fact]
    public void Bundled_AskedByManyThreadsAtOnce_IsOneFont()
    {
        const int Threads = 16;
        var fonts = new Font[Threads];
        using var barrier = new Barrier(Threads);
        var threads = new TestThread[Threads];
        for (int i = 0; i < Threads; i++)
        {
            int index = i;
            threads[i] = TestThread.Start(() =>
            {
                barrier.SignalAndWait();
                fonts[index] = FontFallback.Bundled;
            });
        }

        foreach (TestThread thread in threads)
        {
            thread.Join();
        }

        Assert.All(fonts, font => Assert.Same(fonts[0], font));
        Assert.False(fonts[0].IsDisposed);
    }

    /// <summary>
    /// The split takes each match of the provider in order, joins neighbouring matches of the same font and scale, and puts a
    /// range without a font into the bundled font.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A provider that answers from a script: 2 characters in font A, 1 in A, 2 in A at scale 1.5, 1 without a font, 1 without
    ///   a font, 3 in B. The text is 10 characters long.
    ///
    /// Steps:
    /// - Split the text into a list that holds an old run.
    ///
    /// Expected:
    /// - Four runs: A 0 + 3 at 1, A 3 + 2 at 1.5, the bundled font 5 + 2 at 1, B 7 + 3 at 1. The old run is gone, and the provider
    ///   was asked at 0, 2, 3, 5, 6, and 7.
    /// </remarks>
    [Fact]
    public void Split_JoinsMatchesOfOneFontAndScale()
    {
        using Font a = TestFont.Open();
        using Font b = TestFont.Open();
        var provider = new ScriptedProvider([
            new FontMatch(a, 2, 1),
            new FontMatch(a, 1, 1),
            new FontMatch(a, 2, 1.5f),
            new FontMatch(null, 1, 1),
            new FontMatch(null, 1, 1),
            new FontMatch(b, 3, 1),
        ]);
        var runs = new List<FontRun> { new(b, 9, 9, 9) };

        FontFallback.Split(provider, "0123456789", TestFont.Japanese, FontRequest.Default, runs);

        Assert.Equal(
            [new FontRun(a, 0, 3, 1), new FontRun(a, 3, 2, 1.5f), new FontRun(FontFallback.Bundled, 5, 2, 1), new FontRun(b, 7, 3, 1)],
            runs
        );
        Assert.Equal([0, 2, 3, 5, 6, 7], provider.Starts);
    }

    /// <summary>
    /// A provider that matches no character, or more characters than are left, stops the split instead of looping or reading past
    /// the text.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Two providers: one that answers a length of 0, one that answers 5 for a text of 3.
    ///
    /// Steps:
    /// - Split "abc" with each.
    ///
    /// Expected:
    /// - Both throw InvalidOperationException.
    /// </remarks>
    [Fact]
    public void Split_ProviderOutOfBounds_Throws()
    {
        using Font font = TestFont.Open();
        var runs = new List<FontRun>();

        Assert.Throws<InvalidOperationException>(() =>
            FontFallback.Split(new ScriptedProvider([new FontMatch(font, 0, 1)]), "abc", TestFont.Japanese, FontRequest.Default, runs)
        );
        Assert.Throws<InvalidOperationException>(() =>
            FontFallback.Split(new ScriptedProvider([new FontMatch(font, 5, 1)]), "abc", TestFont.Japanese, FontRequest.Default, runs)
        );
    }

    /// <summary>
    /// A weight's default is the regular weight, and the bounds of CSS's font-weight hold.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - None.
    ///
    /// Steps:
    /// - Read default(FontWeight); make weights of 1, 999, 0, and 1000.
    ///
    /// Expected:
    /// - The default equals FontWeight.Normal (400); 1 and 999 keep their values; 0 and 1000 throw ArgumentOutOfRangeException.
    /// </remarks>
    [Fact]
    public void FontWeight_DefaultIsNormalAndBoundsHold()
    {
        Assert.Equal(FontWeight.Normal, default);
        Assert.Equal(400, default(FontWeight).Value);
        Assert.Equal((1, 999), (new FontWeight(1).Value, new FontWeight(999).Value));
        Assert.Throws<ArgumentOutOfRangeException>(() => new FontWeight(0));
        Assert.Throws<ArgumentOutOfRangeException>(() => new FontWeight(1000));
    }

    // Answers the matches in order, and records where it was asked.
    /// <summary>
    /// A match that ends inside a grapheme cluster is taken on to the cluster's end, so the font of the cluster's base character
    /// draws the whole cluster, and the provider is asked again after it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A provider that answers from a script: 1 character in font A, then 1 in B, then 3 in B. The text is "e" + U+0301 (a
    ///   combining acute) + "x" + the family emoji 👨‍👩‍👧 (8 code units, joined by ZWJ), cut by the script inside both clusters.
    ///
    /// Steps:
    /// - Split the text.
    ///
    /// Expected:
    /// - A 0 + 2 (the e and its accent), B 2 + 9 (x, and the family, which the second match of 3 ends inside), both in Latin, as
    ///   the family has no script of its own. The provider was asked at 0, 2, and 3.
    /// </remarks>
    [Fact]
    public void Split_MatchEndingInsideACluster_TakesTheWholeCluster()
    {
        using Font a = TestFont.Open();
        using Font b = TestFont.Open();
        var provider = new ScriptedProvider([new(a, 1, 1), new(b, 1, 1), new(b, 3, 1)]);
        var runs = new List<FontRun>();

        FontFallback.Split(provider, "e\u0301x👨‍👩‍👧", TestFont.Japanese, FontRequest.Default, runs);

        Assert.Equal([new FontRun(a, 0, 2, 1) { Script = Latin }, new FontRun(b, 2, 9, 1) { Script = Latin }], runs);
        Assert.Equal([0, 2, 3], provider.Starts);
    }

    /// <summary>
    /// A match that ends inside a long cluster takes it on to its end reading the cluster's code points a bounded number of times,
    /// not once for each of them (Issue #1190): the work is counted, not timed.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A provider that answers 1 character in the test font; the text "a" and 10,000 U+0301 (one cluster).
    ///
    /// Steps:
    /// - Split the text, counting the code points the grapheme rules read looking back.
    ///
    /// Expected:
    /// - One run of the whole text; in a debug build, which counts, at most twice the text's length read back (the walk before the
    ///   fix read about 50 million).
    /// </remarks>
    [Fact]
    public void Split_MatchEndingInsideALongCluster_ReadsItBoundedTimes()
    {
        using Font font = TestFont.Open();
        var provider = new ScriptedProvider([new(font, 1, 1)]);
        var runs = new List<FontRun>();
        string text = "a" + new string('\u0301', 10_000);

#if DEBUG
        long before = Graphemes.LookedBack;
#endif
        FontFallback.Split(provider, text, TestFont.Japanese, FontRequest.Default, runs);

        Assert.Equal([new FontRun(font, 0, text.Length, 1) { Script = Latin }], runs);
#if DEBUG
        Assert.InRange(Graphemes.LookedBack - before, 0, 2 * text.Length);
#endif
    }

    /// <summary>
    /// An edit of the paragraph of a long cluster gives the runs of a split of the whole text, and reads the cluster a bounded
    /// number of times: the paragraph split from the edit and the walk to the cluster's end fit together (Issue #1190, PR #1762).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A provider that answers 1 character in the test font for every text; the text "x\n", "a", and 10,000 U+0301, split.
    ///
    /// Steps:
    /// - Split the edit that puts "b" in place of "a" from the runs of the text before it, counting the code points the grapheme
    ///   rules read looking back; split the edited text as a whole.
    ///
    /// Expected:
    /// - The same runs from both splits; in a debug build, at most twice the text's length read back by the edit's split.
    /// </remarks>
    [Fact]
    public void SplitEdited_LongClusterInTheEditedParagraph_EqualsASplitOfTheWhole()
    {
        using Font font = TestFont.Open();
        var provider = new OneCharacterProvider(font);
        string accents = new('\u0301', 10_000);
        string was = "x\na" + accents;
        string text = "x\nb" + accents;
        var known = new List<FontRun>();
        FontFallback.Split(provider, was, TestFont.Japanese, FontRequest.Default, known);
        var runs = new List<FontRun>();
        var whole = new List<FontRun>();

#if DEBUG
        long before = Graphemes.LookedBack;
#endif
        FontFallback.SplitEdited(provider, text, TestFont.Japanese, FontRequest.Default, was, known.ToArray(), runs);
#if DEBUG
        long read = Graphemes.LookedBack - before;
#endif
        FontFallback.Split(provider, text, TestFont.Japanese, FontRequest.Default, whole);

        Assert.Equal(whole, runs);
#if DEBUG
        Assert.InRange(read, 0, 2 * text.Length);
#endif
    }

    /// <summary>
    /// The characters that give directions and show nothing go with the font of the text next to them, so that a value put between them
    /// does not cut the runs of its text (design §4.2, "文言に差し込む名前や数").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A provider that draws ASCII letters and spaces with font A, kana with B at a scale of 0.5, and has no font for the rest.
    ///
    /// Steps:
    /// - Split "a FSI b PDI c", "FSI あ PDI c", "a FSI あ PDI c", and "FSI PDI" (FSI is U+2068, PDI is U+2069).
    ///
    /// Expected:
    /// - One run of A. B for FSI, the kana, and PDI, then A. A for "a" and FSI, B for the kana and PDI, then A. The bundled font, as the
    ///   provider has none for them, where there is no other text.
    /// </remarks>
    [Fact]
    public void Split_MarksOfDirection_TakeTheFontNextToThem()
    {
        using Font a = TestFont.Open();
        using Font b = TestFont.Open();
        var provider = new ByKindProvider(a, b);

        Assert.Equal([(a, 5)], Runs("a\u2068b\u2069c"));
        Assert.Equal([(b, 3), (a, 1)], Runs("\u2068あ\u2069c"));
        Assert.Equal([(a, 2), (b, 2), (a, 1)], Runs("a\u2068あ\u2069c"));
        Assert.Equal([(FontFallback.Bundled, 2)], Runs("\u2068\u2069"));

        List<(Font, int)> Runs(string text)
        {
            var runs = new List<FontRun>();
            FontFallback.Split(provider, text, TestFont.Japanese, FontRequest.Default, runs);
            return [.. runs.Select(static r => (r.Font, r.Length))];
        }
    }

    /// <summary>
    /// An edited text takes the runs of the paragraphs that did not change, moved by the change of length, and asks the provider for
    /// the changed ones alone.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A provider that draws ASCII letters and spaces with font A, kana with B at a scale of 0.5, and has no font for the rest,
    ///   line feeds among them; it records each text it is asked about. The text "aa\nbあ\nいc\ndd" has been split.
    ///
    /// Steps:
    /// - Split the edits: "x" after "b" in the second paragraph; a line feed there; the second paragraph's line feed taken out; "x"
    ///   at the text's start; "x" at its end; the whole text replaced by "".
    ///
    /// Expected:
    /// - The provider sees "bxあ\n" alone; "b\n" and "あ\n"; "bあいc\n", the paragraph the two became; "xaa\n"; "ddx"; nothing.
    ///   Each time the runs are those of a split of the whole text.
    /// </remarks>
    [Fact]
    public void SplitEdited_AsksForTheChangedParagraphsAlone()
    {
        const string was = "aa\nbあ\nいc\ndd";
        (string Text, string[] Seen)[] edits =
        [
            ("aa\nbxあ\nいc\ndd", ["bxあ\n"]),
            ("aa\nb\nあ\nいc\ndd", ["b\n", "あ\n"]),
            ("aa\nbあいc\ndd", ["bあいc\n"]),
            ("xaa\nbあ\nいc\ndd", ["xaa\n"]),
            ("aa\nbあ\nいc\nddx", ["ddx"]),
            (string.Empty, []),
        ];
        using Font a = TestFont.Open();
        using Font b = TestFont.Open();
        var provider = new ByKindProvider(a, b);
        var known = new List<FontRun>();
        FontFallback.Split(provider, was, TestFont.Japanese, FontRequest.Default, known);
        var runs = new List<FontRun>();
        var whole = new List<FontRun>();

        foreach ((string text, string[] seen) in edits)
        {
            provider.Seen.Clear();
            FontFallback.SplitEdited(provider, text, TestFont.Japanese, FontRequest.Default, was, known.ToArray(), runs);
            Assert.Equal(seen, provider.Seen.Distinct());

            FontFallback.Split(provider, text, TestFont.Japanese, FontRequest.Default, whole);
            Assert.Equal(whole, runs);
        }
    }

    /// <summary>
    /// After any edit the runs are those of a split of the whole text, which cover it in order; a range over paragraphs has them too.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The provider above. A text of 60 pieces picked by a seeded generator: letters of two scripts, a digit, brackets, a kanji, kana, an
    ///   emoji, a combining accent, a variation selector, "\n", "\r\n", "\r", and U+2028.
    ///
    /// Steps:
    /// - 2,000 times: replace up to 8 characters at a random place, which may cut a surrogate pair or a "\r\n", by up to 4 pieces.
    ///   Split the edited text from the runs of the text before it, as a whole, and as one range of a text with styles.
    ///
    /// Expected:
    /// - All three give the same runs each time.
    /// </remarks>
    [Fact]
    public void SplitEdited_RandomEdits_EqualASplitOfTheWhole()
    {
        string[] pieces = ["a", "b ", "д", "日", "1", "(", ")", "あ", "い", "😀", "\u0301", "\uFE0F", "\n", "\n", "\r\n", "\r", "\u2028"];
        using Font a = TestFont.Open();
        using Font b = TestFont.Open();
        var provider = new ByKindProvider(a, b);
        var random = new Random(1714);
        string was = string.Concat(Enumerable.Range(0, 60).Select(_ => pieces[random.Next(pieces.Length)]));
        var known = new List<FontRun>();
        FontFallback.Split(provider, was, TestFont.Japanese, FontRequest.Default, known);
        var whole = new List<FontRun>();

        for (int i = 0; i < 2_000; i++)
        {
            int at = random.Next(was.Length + 1);
            int removed = random.Next(Math.Min(8, was.Length - at) + 1);
            string added = string.Concat(Enumerable.Range(0, random.Next(5)).Select(_ => pieces[random.Next(pieces.Length)]));
            string text = was.Remove(at, removed).Insert(at, added);
            var runs = new List<FontRun>();
            FontFallback.SplitEdited(provider, text, TestFont.Japanese, FontRequest.Default, was, known.ToArray(), runs);

            FontFallback.Split(provider, text, TestFont.Japanese, FontRequest.Default, whole);
            Assert.True(whole.SequenceEqual(runs), $"Edit {i}: {removed} characters at {at} replaced by \"{added}\".");
            var range = new List<FontRun>();
            FontFallback.SplitRange(provider, text, 0, text.Length, TestFont.Japanese, FontRequest.Default, range);
            Assert.True(whole.SequenceEqual(range), $"Edit {i}: \"{text}\" as a range.");
            (was, known) = (text, runs);
        }
    }

    // Draws ASCII letters and spaces with one font and kana with another, half as large, and has no font for the rest. Records the
    // texts it is asked about.
    private sealed class ByKindProvider(Font letters, Font kana) : IFontProvider
    {
        public List<string> Seen { get; } = [];

        // Its fonts never change.
        public event Action? FontsChanged
        {
            add { }
            remove { }
        }

        public FontMatch ResolveFont(ReadOnlySpan<char> text, int start, TextLanguage language, in FontRequest request)
        {
            Seen.Add(text.ToString());
            int kind = Kind(text[start]);
            int end = start + 1;
            while (end < text.Length && Kind(text[end]) == kind)
            {
                end++;
            }

            return kind switch
            {
                0 => new FontMatch(letters, end - start, 1),
                1 => new FontMatch(kana, end - start, 0.5f),
                _ => new FontMatch(null, end - start, 1),
            };
        }

        public IReadOnlyList<FontFamilyName> FontFamilies(TextLanguage language) => [];

        private static int Kind(char c) =>
            c is ' ' || char.IsAsciiLetter(c) ? 0
            : c is >= 'ぁ' and <= 'ん' ? 1
            : 2;
    }

    private sealed class OneCharacterProvider(Font font) : IFontProvider
    {
        // Its fonts never change.
        public event Action? FontsChanged
        {
            add { }
            remove { }
        }

        public FontMatch ResolveFont(ReadOnlySpan<char> text, int start, TextLanguage language, in FontRequest request) => new(font, 1, 1);

        public IReadOnlyList<FontFamilyName> FontFamilies(TextLanguage language) => [];
    }

    private sealed class ScriptedProvider(FontMatch[] script) : IFontProvider
    {
        private int _next;

        public List<int> Starts { get; } = [];

        public FontMatch ResolveFont(ReadOnlySpan<char> text, int start, TextLanguage language, in FontRequest request)
        {
            Starts.Add(start);
            return script[_next++];
        }

        public IReadOnlyList<FontFamilyName> FontFamilies(TextLanguage language) => [];

        // Its fonts never change.
        public event Action? FontsChanged
        {
            add { }
            remove { }
        }
    }
}
