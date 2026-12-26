using System.Globalization;
using System.Text;
using XylemUI.Text;

namespace XylemUI.Platform.Windows.Tests;

// What DirectWriteFontProvider remembers of DirectWrite's picks (design §4.5, "選んだフォントの記憶", Issue #1968).
[Collection(UiThreadGroup.Name)]
public sealed class FontPicksTests(UiThreadFixture ui)
{
    private static readonly TextLanguage Japanese = TextLanguage.FromTag("ja");

    private static readonly TextLanguage[] Languages =
    [
        TextLanguage.FromTag("en"),
        Japanese,
        TextLanguage.FromTag("zh-Hans"),
        TextLanguage.FromTag("ko"),
        TextLanguage.FromTag("ar"),
    ];

    // Characters whose neighbours could matter: the scripts with marks and conjuncts, the joiners, the selectors, and the parts of
    // an emoji, next to plain ones.
    private static readonly int[][] Pools =
    [
        [.. Enumerable.Range(0x21, 94)],
        [' ', 0xA0, 0x3000, '\t', '\n', '\r', 0xAD],
        [0x2013, 0x2014, 0x2018, 0x2019, 0x201C, 0x201D, 0x2026, 0xB7, 0xD7, 0x2022, 0x3001, 0x3002, 0x300C, 0xFF08, 0x30FB, 0x30FC],
        [.. Enumerable.Range(0x3041, 80), .. Enumerable.Range(0x30A1, 80), 0x3099, 0x309A],
        [.. Enumerable.Range(0xFF66, 0x3A)],
        [.. Enumerable.Range(0, 400).Select(static i => 0x4E00 + (i * 51)), 0x20000, 0x20BB7, 0xE0100],
        [.. Enumerable.Range(0, 100).Select(static i => 0xAC00 + (i * 100))],
        [.. Enumerable.Range(0x1100, 0x100)],
        [.. Enumerable.Range(0x3B1, 24), .. Enumerable.Range(0x410, 60), .. Enumerable.Range(0x300, 40)],
        [.. Enumerable.Range(0x620, 0x40)],
        [.. Enumerable.Range(0x5B0, 0x3B)],
        [.. Enumerable.Range(0x900, 0x80)],
        [.. Enumerable.Range(0xE01, 0x3A), .. Enumerable.Range(0xE40, 0x1C)],
        [.. Enumerable.Range(0xF40, 0x80), .. Enumerable.Range(0x1000, 0x50)],
        [0x200B, 0x200C, 0x200D, 0x200E, 0xFE0E, 0xFE0F, 0x20E3, 0x301],
        [0x2190, 0x2713, 0x2605, 0x2660, 0xA9, 0x2122, 0x2460, 0x2764, 0x261D, 0x1F600, 0x1F468, 0x1F4C5, 0x1F3FB, 0x1F1EF, 0x1F1F5],
        [0xE000, 0xE700, 0x378, 0xD800, 0xDC00],
    ];

    /// <summary>
    /// A text gets the same fonts from a provider that remembers DirectWrite's picks as from one that asks each time, whatever texts
    /// were asked about before.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Two providers over the system fonts, one of which remembers nothing. A family, and random texts from a fixed seed: 2 to 16
    ///   characters in pieces of 1 to 4 from one pool (scripts with and without marks, joiners, selectors, emoji, controls,
    ///   private and unassigned characters, halves of surrogate pairs), and each third text any assigned characters.
    ///
    /// Steps:
    /// - Split 3,000 texts with each provider, in turn in English, Japanese, Simplified Chinese, Korean, and Arabic.
    ///
    /// Expected:
    /// - The runs of each text have the same places, scales, and font files in both.
    /// </remarks>
    /// <param name="family">The family asked for; empty for the UI font.</param>
    [Theory]
    [InlineData("")]
    [InlineData("Segoe UI Variable")]
    [InlineData("Yu Gothic UI")]
    [InlineData("Consolas")]
    [InlineData("Arial")]
    public void RandomTexts_GetTheFontsDirectWritePicks(string family) =>
        ui.Invoke(() =>
        {
            using var remembers = new DirectWriteFontProvider();
            using var asks = new DirectWriteFontProvider { RemembersPicks = false };
            FontRequest request = FontRequest.Default with { Family = family.Length == 0 ? null : family };
            int[] any = [.. Enumerable.Range(0x20, 0x20000 - 0x20).Where(IsAssigned)];
            var random = new Random(1968);
            var runs = new List<FontRun>();
            var expected = new List<FontRun>();
            for (int n = 0; n < 3_000; n++)
            {
                string text = RandomText(random, n % 3 == 0 ? [any] : Pools);
                TextLanguage language = Languages[n % Languages.Length];
                FontFallback.Split(remembers, text, language, request, runs);
                FontFallback.Split(asks, text, language, request, expected);
                Assert.True(
                    Files(expected).SequenceEqual(Files(runs)),
                    $"text {n} in {language}: {Escaped(text)}\n  asked:      {string.Join(' ', Files(expected))}\n  remembered: {string.Join(' ', Files(runs))}"
                );
            }

            Assert.True(remembers.FallbackCalls < asks.FallbackCalls);
        });

    /// <summary>
    /// DirectWrite is asked once about a character in a language and a request, and once about a sequence with a mark; another text
    /// of the same characters asks nothing.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The provider, with "Hello 予定 e\u0301x" split once in Japanese.
    ///
    /// Steps:
    /// - Split the same text, then "定予 oleH e\u0301H" in Japanese; then the first text in Simplified Chinese, and in Japanese in bold.
    ///
    /// Expected:
    /// - No call to DirectWrite for the first two, and at least one for each of the others.
    /// </remarks>
    [Fact]
    public void CharactersSeenBefore_AreNotAskedAgain() =>
        ui.Invoke(() =>
        {
            using var provider = new DirectWriteFontProvider();
            var runs = new List<FontRun>();
            const string text = "Hello 予定 e\u0301x";
            FontFallback.Split(provider, text, Japanese, FontRequest.Default, runs);

            long calls = provider.FallbackCalls;
            FontFallback.Split(provider, text, Japanese, FontRequest.Default, runs);
            FontFallback.Split(provider, "定予 oleH e\u0301H", Japanese, FontRequest.Default, runs);
            Assert.Equal(calls, provider.FallbackCalls);

            FontFallback.Split(provider, text, TextLanguage.FromTag("zh-Hans"), FontRequest.Default, runs);
            Assert.True(provider.FallbackCalls > calls);

            calls = provider.FallbackCalls;
            FontFallback.Split(provider, text, Japanese, FontRequest.Default with { Weight = FontWeight.Bold }, runs);
            Assert.True(provider.FallbackCalls > calls);
        });

    /// <summary>
    /// The memory holds at most its limit of pages and of sequences: one more forgets everything and starts again.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An empty memory, and an answer of one character with no font.
    ///
    /// Steps:
    /// - Add the character U+4E00 for as many families as there are pages, then for one family more. In another memory, add as many
    ///   sequences of a Han character and U+0301 as it holds, then one more.
    ///
    /// Expected:
    /// - The first memory holds the limit of pages, and then one page: the last family's character is known, the first's is not.
    ///   The other holds the limit of sequences, and then one, the last.
    /// </remarks>
    [Fact]
    public void Limit_ForgetsEverything()
    {
        var match = new FontMatch(null, 1, 1);
        var picks = new FontPicks();
        for (int i = 0; i < FontPicks.MostPages; i++)
        {
            picks.Add("一", 0, Japanese, InFamily(i), match);
        }

        Assert.Equal(FontPicks.MostPages, picks.Pages);
        Assert.True(picks.TryFind("一", 0, Japanese, InFamily(0), out _));
        picks.Add("一", 0, Japanese, InFamily(FontPicks.MostPages), match);
        Assert.Equal(1, picks.Pages);
        Assert.False(picks.TryFind("一", 0, Japanese, InFamily(0), out _));
        Assert.True(picks.TryFind("一", 0, Japanese, InFamily(FontPicks.MostPages), out _));

        picks = new FontPicks();
        for (int i = 0; i <= FontPicks.MostSequences; i++)
        {
            Assert.Equal(i, picks.Sequences);
            picks.Add($"{(char)(0x4E00 + i)}\u0301", 0, Japanese, FontRequest.Default, match with { Length = 2 });
        }

        Assert.Equal(1, picks.Sequences);
        Assert.False(picks.TryFind("一\u0301", 0, Japanese, FontRequest.Default, out _));
        Assert.True(picks.TryFind($"{(char)(0x4E00 + FontPicks.MostSequences)}\u0301", 0, Japanese, FontRequest.Default, out _));

        static FontRequest InFamily(int i) => FontRequest.Default with { Family = i.ToString(CultureInfo.InvariantCulture) };
    }

    private static bool IsAssigned(int character) =>
        Rune.IsValid(character)
        && Rune.GetUnicodeCategory(new Rune(character)) is not (UnicodeCategory.OtherNotAssigned or UnicodeCategory.PrivateUse);

    private static string RandomText(Random random, int[][] pools)
    {
        var text = new StringBuilder();
        int length = random.Next(2, 17);
        while (length > 0)
        {
            int[] pool = pools[random.Next(pools.Length)];
            for (int piece = random.Next(1, 5); piece > 0 && length > 0; piece--, length--)
            {
                int character = pool[random.Next(pool.Length)];
                _ = character is >= 0xD800 and <= 0xDFFF ? text.Append((char)character) : text.Append(char.ConvertFromUtf32(character));
            }
        }

        return text.ToString();
    }

    private static IEnumerable<string> Files(List<FontRun> runs) =>
        runs.Select(static run =>
            $"{run.Start}+{run.Length}:{run.Font.FamilyName}/{Path.GetFileName(run.Font.FilePath)}#{run.Font.FaceIndex}x{run.Scale}"
        );

    private static string Escaped(string text) => string.Concat(text.Select(static c => $"\\u{(int)c:X4}"));
}
