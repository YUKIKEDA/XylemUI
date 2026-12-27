using XylemUI.Text;

namespace XylemUI.Primitives;

/// <summary>
/// Tells how a font picker draws the name of a family (design §13.1, "フォントの選択（FontPicker）", question 19): in its own font when
/// it has the Latin letters, and else in the text's font with a sample of the family after it, as Qt's <c>QFontComboBox</c> does
/// (qtbase 6.10.1, <c>qfontcombobox.cpp</c> lines 196 to 211 and 251 to 264).
/// </summary>
/// <remarks>
/// A provider answers which font renders a text, not which letters a family has, and the name in a font's file is often not the
/// family's ("Franklin Gothic Medium" for Franklin Gothic). So a family has a character when the font found for it is another one
/// than the font found for a family that no machine has, which is the fallback's.
/// </remarks>
/// <param name="fonts">The window's fonts.</param>
/// <param name="changes">The changes of the OS's fonts: the drawings found before a change are found again after it, since a family
/// may have gained or lost its fonts; <see langword="null"/> for fonts that do not change.</param>
internal sealed class FontSamples(IFontProvider fonts, FontChanges? changes = null)
{
    // A name no family has: what a text in it takes is the fallback's font.
    private const string NoFamily = "XylemUI: no such family";

    // The sample of a symbol font: Qt's for QFontDatabase::Symbol (qtbase 6.10.1, qfontdatabase.cpp line 2105).
    private const string SymbolSample = "AaBbzZ";

    // The samples of the writing systems (qfontdatabase.cpp lines 2110 to 2171), the last of Qt's writing systems first: a font has
    // many, and Qt takes the last for one without Latin (qfontcombobox.cpp lines 105 to 139), so that a Japanese font, which has Greek
    // and Cyrillic letters too, shows Japanese. After them, four icons of the private use area, where Windows' icon fonts have
    // theirs, which no writing system of Qt has.
    private static readonly string[] Samples =
    [
        "\u07CA\u07CB\u07CC\u07CD",
        "\u16A0\u16A1\u16A2\u16A3",
        "\u1681\u1682\u1683\u1684",
        "\uAC00\uAC11\uAC1A\uAC2F",
        "\u30B5\u30F3\u30D7\u30EB\u3067\u3059",
        "\u4E2D\u6587\u7BC4\u4F8B",
        "\u4E2D\u6587\u8303\u4F8B",
        "\u1780\u1790\u17B0\u17C0",
        "\u10A0\u10B0\u10C0\u10D0",
        "\u1000\u1001\u1002\u1003",
        "\u0F00\u0F01\u0F02\u0F03",
        "\u0E8D\u0E9D\u0EAD\u0EBD",
        "\u0E02\u0E12\u0E22\u0E32",
        "\u0D90\u0DA0\u0DB0\u0DC0",
        "\u0D05\u0D15\u0D25\u0D35",
        "\u0C85\u0C95\u0CA5\u0CB5",
        "\u0C05\u0C15\u0C25\u0C35",
        "\u0B89\u0B99\u0BA9\u0BB9",
        "\u0B06\u0B16\u0B2B\u0B36",
        "\u0A85\u0A95\u0AA5\u0AB5",
        "\u0A05\u0A15\u0A25\u0A35",
        "\u0986\u0996\u09A6\u09B6",
        "\u0905\u0915\u0925\u0935",
        "\u0784\u0794\u078C\u078D",
        "\u0715\u0725\u0716\u0726",
        "\u0623\u0628\u062C\u062F\u064A\u0629 \u0639\u0631\u0628\u064A\u0629",
        "\u05D0\u05D1\u05D2\u05D3",
        "\u053F\u054F\u056F\u057F",
        "\u0414\u0434\u0436\u044F",
        "\u0393\u03B1\u03A9\u03C9",
        "\uE700\uE701\uE702\uE703",
    ];

    private readonly Dictionary<string, Drawing> _drawings = new(StringComparer.OrdinalIgnoreCase);

    // The families whose sample is still looked for: the sample to try next.
    private readonly Dictionary<string, int> _searches = new(StringComparer.OrdinalIgnoreCase);

    // The number of changes the drawings were found after.
    private int _foundAfter;

    /// <summary>
    /// Returns the samples of the fonts of the window whose root function is running.
    /// </summary>
    /// <returns>The samples.</returns>
    /// <exception cref="InvalidOperationException">No window's root function is running, or the window has no fonts.</exception>
    public static FontSamples OfWindow()
    {
        TextContext text = UiTree.Current?.Text ?? throw new InvalidOperationException("A font picker is in a window with fonts.");
        return new(text.Fonts, text.FontChanges);
    }

    /// <summary>
    /// Returns how the name of a family is drawn; found once for each family.
    /// </summary>
    /// <param name="family">The family's English name.</param>
    /// <returns>Whether the name is drawn in the family's own font, and else the sample drawn in it, or <see langword="null"/> for a
    /// family with none of the samples' characters, such as one the machine does not have.</returns>
    public Drawing Of(string family)
    {
        _ = Search(family, static () => true);
        return _drawings[family];
    }

    /// <summary>
    /// Looks for how the name of a family is drawn, from where the last call for it stopped. A family with no Latin letters is tried
    /// with one sample after another, and each may open the font that renders the sample in its place, so that one family may take
    /// many times as long as another.
    /// </summary>
    /// <param name="family">The family's English name.</param>
    /// <param name="mayGoOn">Asked after each try whether there is time for one more.</param>
    /// <returns>Whether it is found, and <see cref="Of"/> opens no font.</returns>
    public bool Search(string family, Func<bool> mayGoOn)
    {
        if (Has(family))
        {
            return true;
        }

        _ = _searches.TryGetValue(family, out int next);
        Drawing? found;
        while ((found = Try(family, next++)) is null)
        {
            if (!mayGoOn())
            {
                _searches[family] = next;
                return false;
            }
        }

        _ = _searches.Remove(family);
        _drawings.Add(family, found.Value);
        return true;
    }

    /// <summary>
    /// Returns whether it is known how the name of a family is drawn, so that <see cref="Of"/> opens no font.
    /// </summary>
    /// <param name="family">The family's English name.</param>
    /// <returns>Whether <see cref="Of"/> was asked for it since the last change of the fonts.</returns>
    public bool Has(string family)
    {
        ForgetChanged();
        return _drawings.ContainsKey(family);
    }

    // Reads the count without following it: the rows that ask are made again by the list's own change.
    private void ForgetChanged()
    {
        if (changes?.Count is int seen && seen != _foundAfter)
        {
            _drawings.Clear();
            _searches.Clear();
            _foundAfter = seen;
        }
    }

    // One try: first the Latin letters, then each sample; null when the next is to be tried.
    private Drawing? Try(string family, int step)
    {
        if (step == 0)
        {
            return OwnFont("A", family) is not { } latin ? null
                : IsSymbol(latin) ? new Drawing(false, SymbolSample)
                : new Drawing(true, null);
        }

        return step > Samples.Length ? new Drawing(false, null)
            : OwnFont(Samples[step - 1], family) is not null ? new Drawing(false, Samples[step - 1])
            : null;
    }

    // A font with a symbol character map has its pictures at U+F000 to U+F0FF, and shows them for the ASCII letters too (OpenType,
    // "cmap", platform 3, encoding 0): it has the letters' pictures at U+F041, and no punctuation past Latin-1, which a font of text with
    // icons in the private use area has.
    private static bool IsSymbol(Font font) => font.HasGlyph(0xF041) && !font.HasGlyph(0x2013);

    // The family's own font for a text it has every character of, or null when it lacks one, which the fallback renders.
    private Font? OwnFont(string text, string family)
    {
        FontMatch match = Resolve(text, family);
        return
            match.Font is { } font
            && match.Length >= text.Length
            && (font != Resolve(text, NoFamily).Font || font.FamilyName.Equals(family, StringComparison.OrdinalIgnoreCase))
            ? font
            : null;
    }

    private FontMatch Resolve(string text, string family) =>
        fonts.ResolveFont(text, 0, TextLanguage.FromTag("und"), FontRequest.Default with { Family = family });

    /// <summary>
    /// How the name of a family is drawn.
    /// </summary>
    /// <param name="ownFont">Whether the name is drawn in the family's own font.</param>
    /// <param name="sample">The sample drawn in the family's font after a name that is not.</param>
    internal readonly struct Drawing(bool ownFont, string? sample)
    {
        /// <summary>
        /// Gets a value indicating whether the name is drawn in the family's own font.
        /// </summary>
        public bool OwnFont { get; } = ownFont;

        /// <summary>
        /// Gets the sample drawn in the family's font after the name; <see langword="null"/> for none.
        /// </summary>
        public string? Sample { get; } = sample;
    }
}
