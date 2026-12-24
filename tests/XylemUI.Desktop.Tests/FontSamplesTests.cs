using XylemUI.Platform.Windows;
using XylemUI.Primitives;
using XylemUI.Testing;
using XylemUI.Testing.XUnit;
using XylemUI.Text;

namespace XylemUI.Desktop.Tests;

// How a font picker draws a family's name (row B2b, design §13.1, "フォントの選択（FontPicker）", question 19), with the fonts of this
// Windows: what DirectWrite answers for a symbol font, an icon font, and a family that is not installed is what is checked.
public sealed class FontSamplesTests
{
    /// <summary>
    /// A family with Latin letters draws its own name; a symbol font shows the letters in its pictures, an icon font its icons, and a
    /// font of one script that script; and a family the machine does not have shows its name alone.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - DirectWrite's fonts. A family not installed is passed over; Segoe UI, Wingdings, and one more are there.
    ///
    /// Steps:
    /// - Read how each family's name is drawn.
    ///
    /// Expected:
    /// - Segoe UI, which is also the fallback's font, Consolas, Meiryo and Yu Gothic, which have Japanese as well as Latin, Segoe UI Symbol, Segoe UI Emoji, and Sitka Text, whose font file
    ///   names another family: their own font, no sample.
    /// - Symbol, Webdings, and Wingdings: "AaBbzZ". Segoe MDL2 Assets and Segoe Fluent Icons: U+E700 to U+E703.
    /// - "No Such Font": not its own font, no sample.
    /// </remarks>
    [UiFact]
    public void Of_EachKindOfFamily_IsItsOwnFontOrASample()
    {
        using var fonts = new DirectWriteFontProvider();
        HashSet<string> installed = [.. fonts.FontFamilies(TextLanguage.FromTag("en")).Select(family => family.Name)];
        var samples = new FontSamples(fonts);
        const string icons = "\uE700\uE701\uE702\uE703";
        (string Family, bool OwnFont, string? Sample)[] expected =
        [
            ("Segoe UI", true, null),
            ("Consolas", true, null),
            ("Meiryo", true, null),
            ("Yu Gothic", true, null),
            ("Segoe UI Symbol", true, null),
            ("Segoe UI Emoji", true, null),
            ("Sitka Text", true, null),
            ("Symbol", false, "AaBbzZ"),
            ("Webdings", false, "AaBbzZ"),
            ("Wingdings", false, "AaBbzZ"),
            ("Segoe MDL2 Assets", false, icons),
            ("Segoe Fluent Icons", false, icons),
        ];
        (string Family, bool OwnFont, string? Sample)[] here = [.. expected.Where(row => installed.Contains(row.Family))];
        FontSamples.Drawing none = samples.Of("No Such Font");

        Assert.Contains(here, row => row.Family == "Segoe UI");
        Assert.Contains(here, row => row.Family == "Wingdings");
        Assert.All(here, row =>
            Assert.Equal((row.Family, row.OwnFont, row.Sample), (row.Family, samples.Of(row.Family).OwnFont, samples.Of(row.Family).Sample))
        );
        Assert.Equal((false, null), (none.OwnFont, none.Sample));
    }

    /// <summary>
    /// A family of several scripts shows one: its own name when Latin is among them, and else the sample of the last of Qt's writing
    /// systems whose every character it has.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Fonts that give one family's font for a set of characters, and the fallback's for the others.
    ///
    /// Steps:
    /// - Read how the family's name is drawn, for each set.
    ///
    /// Expected:
    /// - Latin and Japanese: its own font. Greek, Cyrillic, and Japanese: the Japanese sample. Simplified Chinese, which lacks a
    ///   character of the Traditional sample: the Simplified one. Greek alone: the Greek one. Half of the Greek sample: none.
    /// </remarks>
    /// <param name="has">The characters the family has.</param>
    /// <param name="ownFont">Whether the name is in the family's font.</param>
    /// <param name="sample">The sample.</param>
    [UiTheory]
    [InlineData("A\u30B5\u30F3\u30D7\u30EB\u3067\u3059", true, null)]
    [InlineData(
        "\u0393\u03B1\u03A9\u03C9\u0414\u0434\u0436\u044F\u30B5\u30F3\u30D7\u30EB\u3067\u3059",
        false,
        "\u30B5\u30F3\u30D7\u30EB\u3067\u3059"
    )]
    [InlineData("\u4E2D\u6587\u8303\u4F8B", false, "\u4E2D\u6587\u8303\u4F8B")]
    [InlineData("\u0393\u03B1\u03A9\u03C9", false, "\u0393\u03B1\u03A9\u03C9")]
    [InlineData("\u0393\u03B1", false, null)]
    public void Of_AFamilyOfSeveralScripts_ShowsOne(string has, bool ownFont, string? sample)
    {
        using var fonts = new ScriptFonts(has);

        FontSamples.Drawing drawing = new FontSamples(fonts).Of(ScriptFonts.Family);

        Assert.Equal((ownFont, sample), (drawing.OwnFont, drawing.Sample));
    }

    /// <summary>
    /// After the OS's fonts change, a family's drawing is found again: a family that lost its Latin letters shows a sample.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A family whose font renders Latin letters and Greek ones, in a window's text tools that follow its changes.
    ///
    /// Steps:
    /// - Read its drawing; let the font render only Greek and read it again; raise the change and read it again.
    ///
    /// Expected:
    /// - Its own font, no sample; the same before the change; after it, not its own font and the Greek sample.
    /// </remarks>
    [UiFact]
    public void Of_AfterTheFontsChange_FindsTheDrawingAgain()
    {
        using var fonts = new ScriptFonts("A\u0393\u03B1\u03A9\u03C9");
        using var text = new TextContext(fonts);
        var samples = new FontSamples(fonts, text.FontChanges);
        FontSamples.Drawing first = samples.Of(ScriptFonts.Family);

        fonts.Has = "\u0393\u03B1\u03A9\u03C9";
        FontSamples.Drawing kept = samples.Of(ScriptFonts.Family);
        fonts.RaiseFontsChanged();
        FontSamples.Drawing found = samples.Of(ScriptFonts.Family);

        Assert.Equal((true, null), (first.OwnFont, first.Sample));
        Assert.Equal((true, null), (kept.OwnFont, kept.Sample));
        Assert.Equal((false, "\u0393\u03B1\u03A9\u03C9"), (found.OwnFont, found.Sample));
    }

    // Fonts with one family, whose font renders the characters given; another font renders all other text.
    private sealed class ScriptFonts(string has) : IFontProvider, IDisposable
    {
        public const string Family = "Scripts";

        public event Action? FontsChanged;

        // The characters the family's font renders, which a test changes as the OS's fonts change.
        public string Has { get; set; } = has;

        public void RaiseFontsChanged() => FontsChanged?.Invoke();

        private readonly TestFontProvider _own = new();
        private readonly TestFontProvider _fallback = new();

        // Its fonts never change.
        public event Action? FontsChanged
        {
            add { }
            remove { }
        }

        public FontMatch ResolveFont(ReadOnlySpan<char> text, int start, TextLanguage language, in FontRequest request)
        {
            bool named = request.Family == Family;
            bool own = named && Has.Contains(text[start]);
            int end = start + 1;
            while (end < text.Length && (named && Has.Contains(text[end])) == own)
            {
                end++;
            }

            FontMatch match = (own ? _own : _fallback).ResolveFont(text, start, language, request);
            return new FontMatch(match.Font, end - start, 1);
        }

        public IReadOnlyList<FontFamilyName> FontFamilies(TextLanguage language) => [new(Family, Family, false)];

        public void Dispose()
        {
            _own.Dispose();
            _fallback.Dispose();
        }
    }
}
