using XylemUI.Text;

namespace XylemUI.Platform.Windows.Tests;

// DirectWrite's font fallback through DirectWriteFontProvider (design §4.5, roadmap row F1), against the fonts of Windows. The
// expected families were read on Windows 11 (ja-JP) and are the ones Windows ships; a test that needs a font the OS lacks
// (a server image without the East Asian fonts) is skipped with the font's name, not passed.
[Collection(UiThreadGroup.Name)]
public sealed class DirectWriteFontProviderTests(UiThreadFixture ui)
{
    private static readonly TextLanguage Japanese = TextLanguage.FromTag("ja");

    /// <summary>
    /// A Han character takes the font of its language when the family asked for has no Han glyphs: the same characters in
    /// Japanese, Simplified Chinese, Traditional Chinese, and Korean get four fonts.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The provider over the system fonts. The text 漢字, asked for in Segoe UI (which has no Han glyphs).
    ///
    /// Steps:
    /// - Resolve the text from 0 with the languages ja, zh-Hans, zh-Hant, and ko.
    ///
    /// Expected:
    /// - Each match covers both characters, in Yu Gothic UI, Microsoft YaHei UI, Microsoft JhengHei UI, and Malgun Gothic.
    /// </remarks>
    [Fact]
    public void HanCharacters_TakeTheFontOfTheirLanguage() =>
        ui.Invoke(() =>
        {
            using var provider = new DirectWriteFontProvider();
            var request = FontRequest.Default with { Family = "Segoe UI" };
            foreach (
                (string tag, string family) in new[]
                {
                    ("ja", "Yu Gothic UI"),
                    ("zh-Hans", "Microsoft YaHei UI"),
                    ("zh-Hant", "Microsoft JhengHei UI"),
                    ("ko", "Malgun Gothic"),
                }
            )
            {
                SkipWithout(family);
                FontMatch match = provider.ResolveFont("漢字", 0, TextLanguage.FromTag(tag), request);
                Assert.Equal((family, 2), (match.Font!.FamilyName, match.Length));
            }
        });

    /// <summary>
    /// Text in the default font, an emoji, and a character no font has split into matches at their edges, with the emoji in
    /// Segoe UI Emoji and the unknown character without a font.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The provider. The text "Ab", 😀 (two UTF-16 characters), U+0378 (unassigned), "c".
    ///
    /// Steps:
    /// - Resolve from 0, then from the end of each match, in Japanese with the default request.
    ///
    /// Expected:
    /// - Four matches: 0 + 2 in the OS's UI font (DefaultFamily), 2 + 2 in Segoe UI Emoji, 4 + 1 without a font, 5 + 1 in the UI
    ///   font. Every scale is 1.
    /// </remarks>
    [Fact]
    public void MixedText_SplitsAtTheEdgesOfEachFont() =>
        ui.Invoke(() =>
        {
            SkipWithout("Segoe UI Emoji");
            using var provider = new DirectWriteFontProvider();
            const string text = "Ab😀\u0378c";
            List<(int Start, int Length, string? Family, float Scale)> matches = Matches(provider, text);

            Assert.Equal(
                [(0, 2, provider.DefaultFamily, 1f), (2, 2, "Segoe UI Emoji", 1f), (4, 1, null, 1f), (5, 1, provider.DefaultFamily, 1f)],
                matches
            );
        });

    /// <summary>
    /// DirectWrite keeps a grapheme cluster in one match (design §4.5: run boundaries never split a cluster; until row T1 the
    /// provider relies on DirectWrite for it).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The provider. Four texts: "a", the family emoji 👨‍👩‍👧 (three emoji joined by two ZWJ, eight UTF-16 characters), "b";
    ///   👍 with the skin tone U+1F3FD (four); "e", the combining acute U+0301, "x"; ❤ with the emoji presentation selector
    ///   U+FE0F.
    ///
    /// Steps:
    /// - Resolve each text from 0 to its end in Japanese with the default request.
    ///
    /// Expected:
    /// - The family emoji is one match of eight characters (from 1), the thumbs-up with its tone one of four, "e" with its
    ///   accent and the "x" one of three, and the heart with its selector one of two.
    /// </remarks>
    [Fact]
    public void GraphemeClusters_StayInOneMatch() =>
        ui.Invoke(() =>
        {
            SkipWithout("Segoe UI Emoji");
            using var provider = new DirectWriteFontProvider();

            Assert.Equal([(0, 1), (1, 8), (9, 1)], Ranges(provider, "a👨\u200D👩\u200D👧b"));
            Assert.Equal([(0, 4)], Ranges(provider, "👍🏽"));
            Assert.Equal([(0, 3)], Ranges(provider, "e\u0301x"));
            Assert.Equal([(0, 2)], Ranges(provider, "❤\uFE0F"));
        });

    /// <summary>
    /// A character drawn as an emoji gets the emoji font, also where another font has it and in the middle of a text, and one drawn
    /// as text keeps the text's font (design §4.5, "The font of an emoji"; Issue #1597).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The provider, with a request without a family and one for Segoe UI.
    ///
    /// Steps:
    /// - Resolve, from 0 to its end in Japanese, "No. 1️⃣ ok"; a person bouncing a ball, male; a pointing hand with a skin tone; a black
    ///   heart suit with U+FE0F; and the same suit with U+FE0E and alone.
    ///
    /// Expected:
    /// - Segoe UI Emoji for the keycap's three characters alone, and for each of the next three as a whole; another font for the
    ///   suit with U+FE0E and alone.
    /// </remarks>
    /// <param name="family">The request's family.</param>
    [Theory]
    [InlineData(null)]
    [InlineData("Segoe UI")]
    public void Emoji_GetsTheEmojiFont(string? family) =>
        ui.Invoke(() =>
        {
            SkipWithout("Segoe UI Emoji");
            using var provider = new DirectWriteFontProvider();
            List<(int Start, int Length)> Emoji(string text) =>
                [
                    .. Matches(provider, text, FontRequest.Default with { Family = family })
                        .Where(static m => m.Family == "Segoe UI Emoji")
                        .Select(static m => (m.Start, m.Length)),
                ];

            Assert.Equal([(4, 3)], Emoji("No. 1\uFE0F\u20E3 ok"));
            Assert.Equal([(0, 5)], Emoji("\u26F9\uFE0F\u200D\u2642\uFE0F"));
            Assert.Equal([(0, 3)], Emoji("\u261D\U0001F3FD"));
            Assert.Equal([(0, 2)], Emoji("\u2665\uFE0F"));
            Assert.Empty(Emoji("\u2665\uFE0E"));
            Assert.Empty(Emoji("\u2665"));
        });

    /// <summary>
    /// A provider that knows the emoji font of Windows answers for an emoji as DirectWrite does, which a provider asks for its first.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A provider that resolved the grinning face, and a new one for each text.
    ///
    /// Steps:
    /// - Resolve the text with both, at a normal weight and at a bold one.
    ///
    /// Expected:
    /// - The same family, length, and scale: also for a text the font has a part of, a face and then a code point with the property that
    ///   no emoji has yet.
    /// </remarks>
    /// <param name="text">The text.</param>
    [Theory]
    [InlineData("\U0001F603")]
    [InlineData("1\uFE0F\u20E3")]
    [InlineData("\U0001F468\u200D\U0001F469\u200D\U0001F467")]
    [InlineData("\U0001F1EF\U0001F1F5")]
    [InlineData("\U0001F3F4\U000E0067\U000E0062\U000E0065\U000E006E\U000E0067\U000E007F")]
    [InlineData("\U0001F603\U0001FAFF\uFE0F")]
    public void Emoji_AfterTheFirst_MatchesAsDirectWriteDoes(string text) =>
        ui.Invoke(() =>
        {
            SkipWithout("Segoe UI Emoji");
            using var provider = new DirectWriteFontProvider();
            _ = provider.ResolveFont("\U0001F600", 0, Japanese, FontRequest.Default);
            foreach (FontWeight weight in new[] { FontWeight.Normal, FontWeight.Bold })
            {
                using var fresh = new DirectWriteFontProvider();
                FontRequest request = FontRequest.Default with { Weight = weight };

                FontMatch expected = fresh.ResolveFont(text, 0, Japanese, request);
                FontMatch match = provider.ResolveFont(text, 0, Japanese, request);

                Assert.Equal((expected.Font?.FamilyName, expected.Length, expected.Scale), (match.Font?.FamilyName, match.Length, match.Scale));
            }
        });

    /// <summary>
    /// A cluster that starts as text and is joined to an emoji by a ZWJ stays one run of one font (design §4.5, "The font of an
    /// emoji"): the person bouncing a ball without the U+FE0F of the first character, as some keyboards write it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The provider.
    ///
    /// Steps:
    /// - Resolve the cluster from 0 to its end; split it, with a letter on each side.
    ///
    /// Expected:
    /// - One match of its four code units; one of the runs has the whole cluster.
    /// </remarks>
    [Fact]
    public void JoinedClusterThatStartsAsText_KeepsOneFont() =>
        ui.Invoke(() =>
        {
            const string cluster = "\u26F9\u200D\u2642\uFE0F";
            using var provider = new DirectWriteFontProvider();
            var runs = new List<FontRun>();

            FontFallback.Split(provider, "a" + cluster + "b", Japanese, FontRequest.Default, runs);

            Assert.Equal([(0, cluster.Length)], Matches(provider, cluster).Select(static m => (m.Start, m.Length)));
            Assert.Contains(runs, static r => r.Start == 1 && r.Length == cluster.Length);
        });

    /// <summary>
    /// A request without a family gets the OS's UI font, the one <see cref="DirectWriteFontProvider.DefaultFamily"/> names.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The provider.
    ///
    /// Steps:
    /// - Resolve "Abc" from 0 with the default request.
    ///
    /// Expected:
    /// - One match of three characters, whose font's family is DefaultFamily, which is not empty.
    /// </remarks>
    [Fact]
    public void DefaultRequest_TakesTheUiFont() =>
        ui.Invoke(() =>
        {
            using var provider = new DirectWriteFontProvider();

            FontMatch match = provider.ResolveFont("Abc", 0, Japanese, FontRequest.Default);

            Assert.NotEmpty(provider.DefaultFamily);
            Assert.Equal((provider.DefaultFamily, 3), (match.Font!.FamilyName, match.Length));
        });

    /// <summary>
    /// The split of a text puts what no font of the OS has into the bundled font, which draws it as its .notdef rectangle.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The provider. The text "A", U+0378, U+0379 (both unassigned), "B".
    ///
    /// Steps:
    /// - Split the text with FontFallback.Split in Japanese with the default request.
    ///
    /// Expected:
    /// - Three runs: 0 + 1 in the UI font, 1 + 2 in the bundled font (the two unknown characters join one run), 3 + 1 in the UI
    ///   font.
    /// </remarks>
    [Fact]
    public void Split_PutsUnknownCharactersInTheBundledFont() =>
        ui.Invoke(() =>
        {
            using var provider = new DirectWriteFontProvider();
            var runs = new List<FontRun>();

            FontFallback.Split(provider, "A\u0378\u0379B", Japanese, FontRequest.Default, runs);

            Assert.Equal(
                [(0, 1, provider.DefaultFamily), (1, 2, "XylemUI Fallback"), (3, 1, provider.DefaultFamily)],
                runs.Select(run => (run.Start, run.Length, run.Font.FamilyName))
            );
        });

    /// <summary>
    /// DirectWrite, given one paragraph at a time as FontFallback.Split gives it, chooses the fonts it chooses in the whole text, also
    /// where the characters at a paragraph's edge take their font from their neighbours (Issue #1714).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The provider. Paragraphs with, at an edge: a combining accent, a variation selector, a ZWJ, a skin tone, an emoji, a digit,
    ///   Hebrew, Arabic, a Han character, an unassigned character, a space, nothing, or a carriage return.
    ///
    /// Steps:
    /// - For each two of them, and for all of them, joined by "\n" and by "\r\n", in Japanese and in Simplified Chinese: split the text
    ///   with FontFallback.Split, and with SplitRange over the whole text, which gives the provider all of it.
    ///
    /// Expected:
    /// - Both give the same runs.
    /// </remarks>
    [Fact]
    public void Split_ByParagraph_GivesTheRunsOfTheWholeText() =>
        ui.Invoke(() =>
        {
            string[] paragraphs =
            [
                "a",
                string.Empty,
                " ",
                "\r",
                "\u0301e",
                "あ\u0301",
                "\uFE0Fx",
                "\u200D👧",
                "👨\u200D",
                "🏽b",
                "👍🏽",
                "👨\u200D👩\u200D👧",
                "1",
                "שלום abc",
                "abc שלום",
                "العربية",
                "漢字",
                "直",
                "\u0378",
            ];
            using var provider = new DirectWriteFontProvider();
            var byParagraph = new List<FontRun>();
            var whole = new List<FontRun>();
            var different = new List<string>();
            void Compare(string text)
            {
                foreach (TextLanguage language in (TextLanguage[])[Japanese, TextLanguage.FromTag("zh-Hans")])
                {
                    whole.Clear();
                    FontFallback.Split(provider, text, language, FontRequest.Default, byParagraph);
                    FontFallback.SplitRange(provider, text, 0, text.Length, language, FontRequest.Default, whole);
                    if (!whole.SequenceEqual(byParagraph))
                    {
                        string Runs(List<FontRun> runs) => string.Join(", ", runs.Select(run => $"{run.Start}+{run.Length} {run.Font.FamilyName}"));
                        string escaped = string.Concat(text.Select(c => c is >= ' ' and <= '~' ? c.ToString() : $"\\u{(int)c:X4}"));
                        different.Add($"{escaped}: by paragraph {Runs(byParagraph)}; whole {Runs(whole)}");
                    }
                }
            }

            foreach (string feed in (string[])["\n", "\r\n"])
            {
                foreach (string first in paragraphs)
                {
                    foreach (string second in paragraphs)
                    {
                        Compare(first + feed + second);
                    }
                }

                Compare(string.Join(feed, paragraphs));
            }

            Assert.Empty(different);
        });

    /// <summary>
    /// A face other than the first of an OS font collection opens (S8a's review): the second face of Yu Gothic's .ttc is another
    /// family than the first.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - C:\Windows\Fonts\YuGothR.ttc, whose faces are Yu Gothic and Yu Gothic UI Semilight (fontTools' TTCollection, name 1).
    ///
    /// Steps:
    /// - Open its bytes as a Font with face 0 and with face 1.
    ///
    /// Expected:
    /// - Face 0 is Yu Gothic; face 1's family starts with "Yu Gothic UI".
    /// </remarks>
    [Fact]
    public void FontCollection_OpensItsSecondFace()
    {
        string path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Fonts), "YuGothR.ttc");
        if (!File.Exists(path))
        {
            Assert.Skip($"{path} is not installed.");
        }

        byte[] data = File.ReadAllBytes(path);
        using var first = new Font(data, 0);
        using var second = new Font(data, 1);

        Assert.Equal("Yu Gothic", first.FamilyName);
        Assert.StartsWith("Yu Gothic UI", second.FamilyName, StringComparison.Ordinal);
    }

    /// <summary>
    /// Resolving a text again whose fonts are open allocates nothing: the fonts, the locale, and the text-analysis source are
    /// kept.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The provider, warmed with ten splits of "Ab日本😀\u0378c" in Japanese into a reused list.
    ///
    /// Steps:
    /// - Split the same text 1,000 more times, measuring the bytes allocated on this thread.
    ///
    /// Expected:
    /// - 0 bytes.
    /// </remarks>
    [Fact]
    public void ResolvingAgain_AllocatesNothing() =>
        ui.Invoke(() =>
        {
            using var provider = new DirectWriteFontProvider();
            var runs = new List<FontRun>(8);
            const string text = "Ab日本😀\u0378c";
            for (int i = 0; i < 10; i++)
            {
                FontFallback.Split(provider, text, Japanese, FontRequest.Default, runs);
            }

            PerformanceAssert.DoesNotAllocate(1_000, _ => FontFallback.Split(provider, text, Japanese, FontRequest.Default, runs));
        });

    /// <summary>
    /// The family list gives each family's English name as its value and its name in the language asked for as its shown name, in
    /// the same order for every language.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The provider over the system fonts, with Meiryo (meiryo.ttc), Microsoft YaHei (msyh.ttc), and Microsoft JhengHei
    ///   (msjh.ttc) installed. Their names carry a region (ja-jp, zh-cn, zh-tw, zh-hk); the tags asked for have none or a script.
    ///
    /// Steps:
    /// - Read the families in Japanese, English, zh-Hans, zh-Hant, and zh-HK.
    ///
    /// Expected:
    /// - Japanese has (Meiryo, メイリオ, not monospaced) and English (Meiryo, Meiryo, not monospaced).
    /// - zh-Hans shows Microsoft YaHei as 微软雅黑; zh-Hant shows it as Microsoft YaHei (its only Chinese name is Simplified), and
    ///   zh-Hant and zh-HK show Microsoft JhengHei as 微軟正黑體.
    /// - Both lists have the same names in the same order, and every shown name in English is its name.
    /// </remarks>
    [Fact]
    public void FontFamilies_GiveTheEnglishNameAndTheLanguagesName() =>
        ui.Invoke(() =>
        {
            SkipWithout("Meiryo");
            SkipWithout("Microsoft YaHei UI");
            SkipWithout("Microsoft JhengHei UI");
            using var provider = new DirectWriteFontProvider();

            IReadOnlyList<FontFamilyName> japanese = provider.FontFamilies(Japanese);
            IReadOnlyList<FontFamilyName> english = provider.FontFamilies(TextLanguage.FromTag("en"));

            Assert.Contains(new FontFamilyName("Meiryo", "メイリオ", false), japanese);
            Assert.Contains(new FontFamilyName("Microsoft YaHei", "微软雅黑", false), provider.FontFamilies(TextLanguage.FromTag("zh-Hans")));
            Assert.Contains(new FontFamilyName("Microsoft YaHei", "Microsoft YaHei", false), provider.FontFamilies(TextLanguage.FromTag("zh-Hant")));
            Assert.Contains(new FontFamilyName("Microsoft JhengHei", "微軟正黑體", false), provider.FontFamilies(TextLanguage.FromTag("zh-Hant")));
            Assert.Contains(new FontFamilyName("Microsoft JhengHei", "微軟正黑體", false), provider.FontFamilies(TextLanguage.FromTag("zh-HK")));
            Assert.Contains(new FontFamilyName("Meiryo", "Meiryo", false), english);
            Assert.Equal(english.Select(family => family.Name), japanese.Select(family => family.Name));
            Assert.All(english, family => Assert.Equal(family.Name, family.DisplayName));
        });

    /// <summary>
    /// The family list names the families whose files the OS keeps, by the family name each file's own name table gives, and
    /// tells the monospaced ones.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The provider over the system fonts; segoeui.ttf, consola.ttf, and cour.ttf in the Windows fonts folder.
    ///
    /// Steps:
    /// - Read the families in English; open each of the three files with <c>Font.FromFile</c> and read its family name.
    ///
    /// Expected:
    /// - The files name Segoe UI, Consolas, and Courier New, and the list has each once: Segoe UI not monospaced, Consolas and
    ///   Courier New monospaced.
    /// </remarks>
    [Fact]
    public void FontFamilies_NameTheFilesFamilies_AndTellTheMonospacedOnes() =>
        ui.Invoke(() =>
        {
            using var provider = new DirectWriteFontProvider();
            IReadOnlyList<FontFamilyName> families = provider.FontFamilies(TextLanguage.FromTag("en"));

            var named = new List<FontFamilyName>();
            foreach ((string file, bool monospace) in new[] { ("segoeui.ttf", false), ("consola.ttf", true), ("cour.ttf", true) })
            {
                using Font font = Font.FromFile(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Fonts), file));
                named.Add(new FontFamilyName(font.FamilyName, font.FamilyName, monospace));
            }

            Assert.Equal(["Segoe UI", "Consolas", "Courier New"], named.Select(family => family.Name));
            Assert.All(named, expected => Assert.Single(families, family => family == expected));
        });

    /// <summary>
    /// A second read of a language's families returns the list of the first, and the list of a language with no names of its own
    /// shows the English names.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The provider over the system fonts.
    ///
    /// Steps:
    /// - Read the families in Japanese twice; read them in Swahili (sw), which no Windows font names.
    ///
    /// Expected:
    /// - The two Japanese reads are the same object; every Swahili family shows its English name.
    /// </remarks>
    [Fact]
    public void FontFamilies_ASecondRead_ReturnsTheFirstList() =>
        ui.Invoke(() =>
        {
            using var provider = new DirectWriteFontProvider();

            Assert.Same(provider.FontFamilies(Japanese), provider.FontFamilies(Japanese));
            Assert.All(provider.FontFamilies(TextLanguage.FromTag("sw")), family => Assert.Equal(family.Name, family.DisplayName));
        });

    /// <summary>
    /// The test font provider tells a monospaced font from a proportional one as DirectWrite does, for a font file and for the
    /// faces of a collection.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The Windows fonts consola.ttf and segoeui.ttf, and the collection msgothic.ttc (faces 0 to 2: MS Gothic, MS UI Gothic, MS
    ///   PGothic); the DirectWrite provider's families in English.
    ///
    /// Steps:
    /// - Make a test font provider with each font and read its families.
    ///
    /// Expected:
    /// - Each list is the font's family alone, and its IsMonospace is the one DirectWrite gives the same family: Consolas and MS
    ///   Gothic monospaced, Segoe UI, MS UI Gothic, and MS PGothic not.
    /// </remarks>
    [Fact]
    public void TestFontProvider_TellsAMonospacedFontAsDirectWriteDoes() =>
        ui.Invoke(() =>
        {
            using var system = new DirectWriteFontProvider();
            IReadOnlyList<FontFamilyName> families = system.FontFamilies(TextLanguage.FromTag("en"));
            string fonts = Environment.GetFolderPath(Environment.SpecialFolder.Fonts);
            var seen = new List<(string Family, bool Monospace)>();
            foreach (
                (string file, int face) in new[]
                {
                    ("consola.ttf", 0),
                    ("segoeui.ttf", 0),
                    ("msgothic.ttc", 0),
                    ("msgothic.ttc", 1),
                    ("msgothic.ttc", 2),
                }
            )
            {
                using Font font = Font.FromFile(Path.Combine(fonts, file), face);
                using var provider = new XylemUI.Testing.TestFontProvider(font);
                FontFamilyName listed = Assert.Single(provider.FontFamilies(TextLanguage.FromTag("en")));
                Assert.Equal(families.Single(family => family.Name == font.FamilyName).IsMonospace, listed.IsMonospace);
                seen.Add((listed.Name, listed.IsMonospace));
            }

            Assert.Equal([("Consolas", true), ("Segoe UI", false), ("MS Gothic", true), ("MS UI Gothic", false), ("MS PGothic", false)], seen);
        });

    private static void SkipWithout(string family)
    {
        if (!Installed(family))
        {
            Assert.Skip($"{family} is not installed.");
        }
    }

    private static bool Installed(string family) =>
        family switch
        {
            "Yu Gothic UI" => File.Exists(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Fonts), "YuGothR.ttc")),
            "Microsoft YaHei UI" => File.Exists(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Fonts), "msyh.ttc")),
            "Microsoft JhengHei UI" => File.Exists(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Fonts), "msjh.ttc")),
            "Malgun Gothic" => File.Exists(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Fonts), "malgun.ttf")),
            "Segoe UI Emoji" => File.Exists(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Fonts), "seguiemj.ttf")),
            "Meiryo" => File.Exists(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Fonts), "meiryo.ttc")),
            _ => true,
        };

    private static List<(int Start, int Length, string? Family, float Scale)> Matches(DirectWriteFontProvider provider, string text) =>
        Matches(provider, text, FontRequest.Default);

    private static List<(int Start, int Length, string? Family, float Scale)> Matches(
        DirectWriteFontProvider provider,
        string text,
        FontRequest request
    )
    {
        var matches = new List<(int, int, string?, float)>();
        for (int start = 0; start < text.Length; )
        {
            FontMatch match = provider.ResolveFont(text, start, Japanese, request);
            matches.Add((start, match.Length, match.Font?.FamilyName, match.Scale));
            start += match.Length;
        }

        return matches;
    }

    private static List<(int Start, int Length)> Ranges(DirectWriteFontProvider provider, string text) =>
        Matches(provider, text).Select(match => (match.Start, match.Length)).ToList();
}
