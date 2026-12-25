using System.Text;
using XylemUI.Text;

namespace XylemUI.Primitives;

/// <summary>
/// Which emoji the fonts draw (design §13.1, "絵文字の選択", "描けない絵文字"): a picker lists no others, as the country flags, which
/// Windows' emoji font shows as two letters. An emoji is drawn when the font of its first character has every glyph of it
/// and joins its parts. The answer for the whole list is made once for the process, and again when the provider or the app's fonts change.
/// </summary>
internal static class EmojiFonts
{
    private const int VariationSelector = 0xFE0F;
    private const int Joiner = 0x200D;

    private static readonly bool[] Answers = new bool[EmojiTable.Count];
    private static IFontProvider? _fonts;
    private static int _generation;
    private static int _known;

    /// <summary>
    /// Returns whether each emoji of <see cref="EmojiTable"/> is drawn, with no skin tone, for as many as are known: the check of the
    /// whole list takes longer than a frame has, so a picker asks for the ones it shows first, and for more in the UI thread's turns
    /// after.
    /// </summary>
    /// <param name="context">The tree's text tools, or <see langword="null"/> for a tree that lays out no text.</param>
    /// <param name="language">The language of the text.</param>
    /// <param name="atLeast">The number of emoji to know at least, from the list's start.</param>
    /// <returns>The answers known, from the list's start, which the caller does not change.</returns>
    public static ReadOnlySpan<bool> Drawn(TextContext? context, TextLanguage language, int atLeast)
    {
        IFontProvider? fonts = context?.Fonts;
        if (!ReferenceEquals(_fonts, fonts) || _generation != AppFontSet.Generation)
        {
            (_known, _fonts, _generation) = (0, fonts, AppFontSet.Generation);
        }

        for (int end = Math.Min(atLeast, Answers.Length); _known < end; _known++)
        {
            Answers[_known] = IsDrawn(context, EmojiTable.SequenceOf(_known), language);
        }

        return Answers.AsSpan(0, _known);
    }

    /// <summary>
    /// Returns whether one emoji is drawn.
    /// </summary>
    /// <param name="context">The tree's text tools, or <see langword="null"/> for a tree that lays out no text.</param>
    /// <param name="emoji">The emoji's sequence.</param>
    /// <param name="language">The language of the text.</param>
    /// <returns>Whether it is.</returns>
    public static bool IsDrawn(TextContext? context, ReadOnlySpan<char> emoji, TextLanguage language)
    {
        if (context is null || context.Fonts is IStandInFonts)
        {
            return true;
        }

        // The renderer draws the whole emoji with the font of its first character (FontFallback.Split), however far the match goes.
        Font font = FontFallback.ResolveWithFallback(context.Fonts, emoji, 0, language, FontRequest.Default).Font!;
        return !ReferenceEquals(font, FontFallback.Bundled) && IsDrawnWith(context.Shaper, font, emoji, language);
    }

    // An emoji is drawn when no glyph is missing and its parts are joined. A joined emoji may be several glyphs, as Windows' font
    // lays a family out of its people; but none of them is then the glyph of a part on its own, with a width of its own. Windows' font
    // draws a country's flag as such glyphs, its two letters, and a font without the flag of England the black flag alone.
    private static bool IsDrawnWith(TextShaper shaper, Font font, ReadOnlySpan<char> emoji, TextLanguage language)
    {
        ReadOnlySpan<ShapedGlyph> glyphs = shaper.Shape(font, emoji, language);
        foreach (ShapedGlyph glyph in glyphs)
        {
            if (glyph.GlyphId == 0)
            {
                return false;
            }
        }

        int parts = 0;
        bool alone = false;
        foreach (Rune part in emoji.EnumerateRunes())
        {
            if (part.Value is VariationSelector or Joiner)
            {
                continue;
            }

            parts++;
            if (alone || !font.TryGetGlyph(part.Value, out uint own))
            {
                continue;
            }

            foreach (ShapedGlyph glyph in glyphs)
            {
                alone |= glyph.GlyphId == own && glyph.XAdvance > 0;
            }
        }

        return parts == 1 || !alone;
    }
}
