using System.Globalization;
using System.Runtime.CompilerServices;
using XylemUI.Text.Interop;
using XylemUI.Text.LineBreak;
using XylemUI.Text.Unicode;

namespace XylemUI.Text.Tests;

// The split of a text by script (design §4.1, step D; UAX #24): HarfBuzz shapes a run by the rules of one script.
public sealed class ScriptRunsTests
{
    private const string Hindi = "\u0939\u093F\u0928\u094D\u0926\u0940";

    /// <summary>
    /// A text is cut where its script changes, and a character with no script of its own goes with the text the rules say.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - None.
    ///
    /// Steps:
    /// - Split each text into its script runs.
    ///
    /// Expected:
    /// - Latin, Cyrillic, and Devanagari are a run each; the spaces, digits, and marks after a letter are in its run.
    /// - What a paragraph starts with is in the run of its first script.
    /// - A closing bracket is in the run of its opening one, with the text after it; a bracket nothing opened is in the run before.
    /// - Kanji and kana are one run, kana's; kanji alone are Han's. Katakana and its length mark are kana's.
    /// - An accent on a letter does not end the run, and neither does a vowel sign of another script on it, which is in the letter's
    ///   cluster.
    /// - A text with no script is one run of none.
    /// </remarks>
    /// <param name="text">The text.</param>
    /// <param name="expected">The runs, each its script and its text.</param>
    [Theory]
    [InlineData("abc", "Latn:abc")]
    [InlineData("ab 1, \u0434\u0434 2", "Latn:ab 1, |Cyrl:\u0434\u0434 2")]
    [InlineData("Hi \u0939\u093F.", "Latn:Hi |Deva:\u0939\u093F.")]
    [InlineData("1. \u201C\u0434\u201D", "Cyrl:1. \u201C\u0434\u201D")]
    [InlineData("ab (\u0434) \u0434", "Latn:ab (|Cyrl:\u0434|Latn:) |Cyrl:\u0434")]
    [InlineData("(a \u0434) 1", "Latn:(a |Cyrl:\u0434|Latn:) 1")]
    [InlineData("a \u300C\u0434[\u0434]\u300D", "Latn:a \u300C|Cyrl:\u0434[\u0434]|Latn:\u300D")]
    [InlineData("a \u0434) 1", "Latn:a |Cyrl:\u0434) 1")]
    [InlineData(
        "\u65E5\u672C\u8A9E\u306E\u30C6\u30AD\u30B9\u30C8\u30FC\u3001UI",
        "Hira:\u65E5\u672C\u8A9E\u306E\u30C6\u30AD\u30B9\u30C8\u30FC\u3001|Latn:UI"
    )]
    [InlineData("\u4E2D\u6587\u3002", "Hani:\u4E2D\u6587\u3002")]
    [InlineData("a\u0301b", "Latn:a\u0301b")]
    [InlineData("a\u093Fb", "Latn:a\u093Fb")]
    [InlineData("12 (3)\u2026", "0:12 (3)\u2026")]
    public void Runs_AreCutWhereTheScriptChanges(string text, string expected) => Assert.Equal(expected, Describe(text, 0, text.Length, 0));

    /// <summary>
    /// A run keeps the script and the embedding level it is given, which share four bytes, and is no larger than its other fields.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The scripts of all code points, as HarfBuzz tells them, and 0.
    ///
    /// Steps:
    /// - Give a run each script and a level, in both orders, and give it no script again.
    ///
    /// Expected:
    /// - The run has the script and the level given last; without the script it has the level alone.
    /// - A run is 24 bytes: the font's reference and four values of 4 bytes (design §3.2).
    /// </remarks>
    [Fact]
    public void Run_KeepsItsScriptAndItsLevel_In24Bytes()
    {
        var scripts = new HashSet<uint> { 0 };
        for (uint codePoint = 0; codePoint <= 0x10FFFF; codePoint++)
        {
            _ = scripts.Add(HarfBuzz.UnicodeScript(HarfBuzz.UnicodeFuncsGetDefault(), codePoint));
        }

        Assert.True(scripts.Count > 100);
        foreach (uint script in scripts)
        {
            foreach (byte level in (byte[])[0, 1, 0x7F, 0x80, 0x81, 0xFF])
            {
                FontRun scriptFirst = new FontRun(null!, 1, 2, 1) { Script = script } with { Bidi = level };
                FontRun levelFirst = new FontRun(null!, 1, 2, 1) { Bidi = level } with { Script = script };
                Assert.Equal((script, level), (scriptFirst.Script, scriptFirst.Bidi));
                Assert.Equal(scriptFirst, levelFirst);
                Assert.Equal((0u, level), ((scriptFirst with { Script = 0 }).Script, (scriptFirst with { Script = 0 }).Bidi));
            }
        }

        Assert.Equal(24, Unsafe.SizeOf<FontRun>());
    }

    /// <summary>
    /// A part of a paragraph goes on in the script before it, and one with no script of its own reads the paragraph's.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - None.
    ///
    /// Steps:
    /// - Split parts of texts, with the script of the text before them.
    ///
    /// Expected:
    /// - The space at a part's start inside a paragraph is in a run of the script before it.
    /// - A part at a paragraph's start with no script takes the first script after the part; the line feed ends the search, and the
    ///   script before is taken then.
    /// </remarks>
    [Fact]
    public void Runs_OfAPart_ReadTheTextAroundIt()
    {
        Assert.Equal("Cyrl: |Latn:b", Describe("\u0434 b", 1, 3, Tag("Cyrl")));
        Assert.Equal("Latn:12 ", Describe("12 ab", 0, 3, Tag("Cyrl")));
        Assert.Equal("Cyrl:12", Describe("12\nab", 0, 2, Tag("Cyrl")));
    }

    /// <summary>
    /// Brackets opened deeper than the splitter keeps go with the text before them, and the ones it keeps still close.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - None.
    ///
    /// Steps:
    /// - Split "a", 40 "(", a Cyrillic letter, and 40 ")".
    ///
    /// Expected:
    /// - Latin up to the Cyrillic letter, the letter, and Latin again from the first ")".
    /// </remarks>
    [Fact]
    public void Runs_BracketsDeeperThanTheLimit_StillClose()
    {
        string open = new('(', 40);
        string close = new(')', 40);
        Assert.Equal($"Latn:a{open}|Cyrl:\u0434|Latn:{close}", Describe($"a{open}\u0434{close}", 0, 82, 0));
    }

    /// <summary>
    /// Devanagari after Latin in one font is shaped by its own rules: the vowel sign goes before its consonant, and the consonants
    /// join.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A font with Latin and Devanagari (Fonts/README.md), which draws the whole text.
    ///
    /// Steps:
    /// - Split "Hi हिन्दी" into font runs, shape it, and lay it out on one line.
    ///
    /// Expected:
    /// - The Hindi word is five glyphs: a form of the sign I (glyph 2, or 13 to 22, which the font's pres feature puts for it), then ha
    ///   6, the half na 8 (the font's half feature: 5 and 7), da 4, and the sign II 3. Shaped by Latin's rules it is the six glyphs
    ///   of its characters in their order: 6 2 5 7 4 3.
    /// - They are the glyphs the word has alone.
    /// </remarks>
    [Fact]
    public void Shape_DevanagariAfterLatin_IsShapedByItsOwnRules()
    {
        using var font = new Font(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fonts", "XylemUITestDevanagari.ttf")));
        uint[] mixed = GlyphsOf(font, "Hi " + Hindi);
        uint[] alone = GlyphsOf(font, Hindi);

        Assert.Equal(alone, mixed[3..]);
        Assert.True(alone[0] is 2 or (>= 13 and <= 22), $"The first glyph is {alone[0]}.");
        Assert.Equal<uint>([6, 8, 4, 3], alone[1..]);
    }

    private static uint[] GlyphsOf(Font font, string text)
    {
        using var shaper = new TextShaper();
        var runs = new List<FontRun>();
        FontFallback.Split(new OneFont(font), text, TestFont.Japanese, FontRequest.Default, runs);
        var shaped = new ShapingResult();
        RunStyle[] styles = [.. runs.Select(_ => new RunStyle(16, TestFont.Japanese, 0, null))];
        shaped.Shape(text, runs.ToArray(), styles, shaper, new LineBreaker());
        var lines = new LineBreakResult();
        shaped.Wrap(float.PositiveInfinity, shaper, lines);
        var layout = new LineLayoutResult();
        shaped.Lay(lines, shaper, layout);
        return layout.Glyphs.ToArray().Select(g => g.GlyphId).ToArray();
    }

    private static string Describe(string text, int start, int end, uint before)
    {
        var parts = new List<string>();
        var runs = new ScriptRuns(text, start, end, before);
        int from = start;
        while (runs.MoveNext())
        {
            parts.Add($"{Name(runs.Script)}:{text[from..runs.End]}");
            from = runs.End;
        }

        return string.Join('|', parts);
    }

    private static uint Tag(string tag) => ((uint)tag[0] << 24) | ((uint)tag[1] << 16) | ((uint)tag[2] << 8) | tag[3];

    private static string Name(uint script) =>
        script == 0
            ? "0"
            : string.Create(
                CultureInfo.InvariantCulture,
                $"{(char)(script >> 24)}{(char)((script >> 16) & 0xFF)}{(char)((script >> 8) & 0xFF)}{(char)(script & 0xFF)}"
            );

    private sealed class OneFont(Font font) : IFontProvider
    {
        // Its font never changes.
        public event Action? FontsChanged
        {
            add { }
            remove { }
        }

        public FontMatch ResolveFont(ReadOnlySpan<char> text, int start, TextLanguage language, in FontRequest request) =>
            new(font, text.Length - start, 1);

        public IReadOnlyList<FontFamilyName> FontFamilies(TextLanguage language) => [];
    }
}
