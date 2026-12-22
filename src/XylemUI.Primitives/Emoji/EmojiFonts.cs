using XylemUI.Text;

namespace XylemUI.Primitives;

/// <summary>
/// Which emoji the fonts draw (design §13.1, "絵文字の選択", "描けない絵文字"): a picker lists no others, as the country flags, which
/// Windows' emoji font shows as two letters. An emoji is drawn when the text shaper makes one glyph of it with one of the provider's
/// fonts. The answer for the whole list is made once for the process, and again when the provider or the app's fonts change.
/// </summary>
internal static class EmojiFonts
{
    private static IFontProvider? _fonts;
    private static int _generation;
    private static bool[]? _drawn;

    /// <summary>
    /// Returns whether each emoji of <see cref="EmojiTable"/> is drawn, with no skin tone.
    /// </summary>
    /// <param name="context">The tree's text tools, or <see langword="null"/> for a tree that lays out no text.</param>
    /// <param name="language">The language of the text.</param>
    /// <returns>The answers, which the caller does not change.</returns>
    public static ReadOnlySpan<bool> Drawn(TextContext? context, TextLanguage language)
    {
        IFontProvider? fonts = context?.Fonts;
        if (_drawn is null || !ReferenceEquals(_fonts, fonts) || _generation != AppFontSet.Generation)
        {
            var drawn = new bool[EmojiTable.Count];
            for (int i = 0; i < drawn.Length; i++)
            {
                drawn[i] = IsDrawn(context, EmojiTable.SequenceOf(i), language);
            }

            (_drawn, _fonts, _generation) = (drawn, fonts, AppFontSet.Generation);
        }

        return _drawn;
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

        FontMatch match = FontFallback.ResolveWithFallback(context.Fonts, emoji, 0, language, FontRequest.Default);
        if (match.Length < emoji.Length || ReferenceEquals(match.Font, FontFallback.Bundled))
        {
            return false;
        }

        // A glyph with no width besides the one that shows is a variation selector's, which some fonts keep. More of them is a part
        // the font did not join: the tags of a flag it has not, whose black flag alone would show.
        int selectors = emoji.Count('\uFE0F');
        int shown = 0;
        foreach (ShapedGlyph glyph in context.Shaper.Shape(match.Font!, emoji, language))
        {
            if (glyph.GlyphId == 0)
            {
                return false;
            }

            if (glyph.XAdvance > 0)
            {
                shown++;
            }
            else if (--selectors < 0)
            {
                return false;
            }
        }

        return shown == 1;
    }
}
