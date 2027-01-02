using System.Runtime.CompilerServices;
using XylemUI.Text.Interop;

namespace XylemUI.Text;

/// <summary>
/// Shapes a run of text with HarfBuzz: one font, one direction, one line (design §4.1, §4.2; the lines are <c>ShapingResult</c>'s).
/// </summary>
/// <remarks>
/// The UTF-16 text goes to HarfBuzz as it is (<c>hb_buffer_add_utf16</c>), without a conversion. The HarfBuzz buffer and the
/// result array are kept and reused, so a steady state allocates nothing. One shaper belongs to one thread.
/// </remarks>
public sealed unsafe class TextShaper : IDisposable
{
    private const uint Halt = ((uint)'h' << 24) | ((uint)'a' << 16) | ((uint)'l' << 8) | 't';
    private const uint Vrtr = ((uint)'v' << 24) | ((uint)'r' << 16) | ((uint)'t' << 8) | 'r';

    // Made by the first Shape, so that a tree with no text runs where HarfBuzz is not built (a headless app on Linux and macOS
    // until rows P04 and P06, design §12.3).
    private nint _buffer;
    private bool _disposed;
    private ShapedGlyph[] _glyphs = new ShapedGlyph[64];
    private VerticalGlyph[] _vertical = [];
    private char[] _scratch = [];
    private HarfBuzz.Feature[] _features = [];
    private int _featureCount;

    // How a part is shaped: the direction of its buffer, and for a sideways part of vertical text, vrtr.
    private enum Part : byte
    {
        LeftToRight,
        RightToLeft,
        TopToBottom,
        Sideways,
    }

    /// <summary>
    /// Shapes <paramref name="text"/> with <paramref name="font"/>.
    /// </summary>
    /// <param name="font">The font.</param>
    /// <param name="text">The text, UTF-16.</param>
    /// <param name="language">
    /// The language of the text, usually the UI's; it picks the font's language forms (<c>locl</c>), such as the Japanese or the
    /// Chinese shape of a Han character.
    /// </param>
    /// <returns>The glyphs in visual order (left to right). The span is valid until the next call.</returns>
    /// <exception cref="ArgumentException"><paramref name="language"/> is the default value.</exception>
    /// <exception cref="ObjectDisposedException">The shaper or the font was disposed.</exception>
    public ReadOnlySpan<ShapedGlyph> Shape(Font font, ReadOnlySpan<char> text, TextLanguage language)
    {
        ArgumentNullException.ThrowIfNull(font);
        if (language.Handle == 0)
        {
            throw new ArgumentException("The language is the default value; use TextLanguage.FromTag.", nameof(language));
        }

        return ShapeRange(font, text, 0, text.Length, language);
    }

    /// <summary>
    /// Returns a work array of this thread of at least <paramref name="length"/> characters, for a copy of a text to shape again
    /// (the line ends of Pass2, design §4.1). It is shared by every text this shaper shapes, so a text leaf does not keep one
    /// (design §3.2, "Text leaves"); its content is valid until the next call.
    /// </summary>
    /// <param name="length">The number of characters the array must hold at least.</param>
    /// <returns>The work array.</returns>
    internal char[] Scratch(int length)
    {
        if (_scratch.Length < length)
        {
            _scratch = new char[Math.Max(length, _scratch.Length * 2)];
        }

        return _scratch;
    }

    /// <summary>
    /// Shapes the part of <paramref name="text"/> from <paramref name="start"/>, with the text before and after it as context
    /// (HarfBuzz's pre- and post-context): the glyphs at its ends take the forms they take inside the whole text. The clusters are
    /// offsets in the whole text. The line breaking shapes the ends of its lines again so (design §4.1, Pass2).
    /// </summary>
    /// <param name="font">The font.</param>
    /// <param name="text">The whole text, UTF-16.</param>
    /// <param name="start">The first code unit to shape.</param>
    /// <param name="length">The number of code units to shape.</param>
    /// <param name="language">The language of the text.</param>
    /// <param name="features">The OpenType features over the whole part (design §4.8); <see langword="null"/> for the font's
    /// defaults.</param>
    /// <param name="script">The script to shape the part in (<see cref="FontRun.Script"/>); 0 for the script of its first character
    /// that has one.</param>
    /// <param name="halt">The code units of <paramref name="text"/> that take the OpenType <c>halt</c> feature, each alone: the
    /// punctuation whose space is trimmed (design §4.14).</param>
    /// <param name="rightToLeft">Whether the part is shaped right to left (design §4.2).</param>
    /// <returns>The glyphs in the order of the text. The span is valid until the next call.</returns>
    /// <exception cref="ArgumentException"><paramref name="language"/> is the default value.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The part is not inside the text.</exception>
    /// <exception cref="ObjectDisposedException">The shaper or the font was disposed.</exception>
    internal ReadOnlySpan<ShapedGlyph> ShapeRange(
        Font font,
        ReadOnlySpan<char> text,
        int start,
        int length,
        TextLanguage language,
        FontFeatures? features = null,
        uint script = 0,
        ReadOnlySpan<int> halt = default,
        bool rightToLeft = false
    )
    {
        // The count is taken first: shaping can replace the kept array with a longer one.
        int count = ShapeGlyphs(font, text, start, length, language, features, script, halt, Direction(rightToLeft), out _);
        return _glyphs.AsSpan(0, count);
    }

    /// <summary>
    /// Shapes the part of <paramref name="text"/> from <paramref name="start"/> as
    /// <see cref="ShapeRange(Font, ReadOnlySpan{char}, int, int, TextLanguage, FontFeatures, uint, ReadOnlySpan{int}, bool)"/> does, and writes for each glyph
    /// whether a line break before its cluster changes how the text around it is shaped (HarfBuzz's
    /// <c>HB_GLYPH_FLAG_UNSAFE_TO_BREAK</c>): a ligature or a kerning pair across it, or the contextual form of a joining script. The
    /// line breaking shapes the text around such a break again (design §4.1, "Shaping and line breaking"); the flag is not part of
    /// <see cref="ShapedGlyph"/>, as neither Flutter, Avalonia, nor GPUI exposes it.
    /// </summary>
    /// <param name="font">The font.</param>
    /// <param name="text">The whole text, UTF-16.</param>
    /// <param name="start">The first code unit to shape.</param>
    /// <param name="length">The number of code units to shape.</param>
    /// <param name="language">The language of the text.</param>
    /// <param name="features">The OpenType features over the whole part (design §4.8); <see langword="null"/> for the font's
    /// defaults.</param>
    /// <param name="script">The script to shape the part in (<see cref="FontRun.Script"/>); 0 for the script of its first character
    /// that has one.</param>
    /// <param name="unsafeToBreak">The caller's flags, one for each glyph; the flag of the glyph at index <c>i</c> of the result goes
    /// to <c>at + i</c>. The array grows, keeping its flags, to the larger of the need and twice its size when it is too short.</param>
    /// <param name="at">The index in <paramref name="unsafeToBreak"/> of the flag of the first glyph.</param>
    /// <param name="halt">The code units of <paramref name="text"/> that take the OpenType <c>halt</c> feature, each alone: the
    /// punctuation whose space is trimmed (design §4.14).</param>
    /// <param name="rightToLeft">Whether the part is shaped right to left (design §4.2).</param>
    /// <returns>The glyphs in the order of the text. The span is valid until the next call.</returns>
    /// <exception cref="ArgumentException"><paramref name="language"/> is the default value.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The part is not inside the text.</exception>
    /// <exception cref="ObjectDisposedException">The shaper or the font was disposed.</exception>
    internal ReadOnlySpan<ShapedGlyph> ShapeRange(
        Font font,
        ReadOnlySpan<char> text,
        int start,
        int length,
        TextLanguage language,
        FontFeatures? features,
        uint script,
        ref bool[] unsafeToBreak,
        int at,
        ReadOnlySpan<int> halt = default,
        bool rightToLeft = false
    )
    {
        int count = ShapeGlyphs(font, text, start, length, language, features, script, halt, Direction(rightToLeft), out HarfBuzz.GlyphInfo* infos);
        if (at + count > unsafeToBreak.Length)
        {
            Array.Resize(ref unsafeToBreak, Math.Max(at + count, unsafeToBreak.Length * 2));
        }

        for (int i = 0; i < count; i++)
        {
            unsafeToBreak[at + i] = (infos[rightToLeft ? count - 1 - i : i].Mask & HarfBuzz.GlyphFlagUnsafeToBreak) != 0;
        }

        return _glyphs.AsSpan(0, count);
    }

    /// <summary>
    /// Shapes the upright part of a vertical text from <paramref name="start"/> top to bottom (design §4.16, "整形"): HarfBuzz's
    /// direction <c>HB_DIRECTION_TTB</c>, which takes the font's <c>vert</c> and <c>vkrn</c> and none of the features of horizontal
    /// text only, and the advances and origins of its <c>vmtx</c> and <c>VORG</c>, or HarfBuzz's values for a font without them
    /// (an advance of the font's ascender less its descender, the glyph in its middle). The text before and after the part is its context, as in
    /// <see cref="ShapeRange(Font, ReadOnlySpan{char}, int, int, TextLanguage, FontFeatures, uint, ReadOnlySpan{int}, bool)"/>.
    /// </summary>
    /// <param name="font">The font.</param>
    /// <param name="text">The whole text, UTF-16.</param>
    /// <param name="start">The first code unit to shape.</param>
    /// <param name="length">The number of code units to shape.</param>
    /// <param name="language">The language of the text.</param>
    /// <param name="features">The OpenType features over the whole part; <see langword="null"/> for the font's defaults.</param>
    /// <param name="script">The script to shape the part in; 0 for the script of its first character that has one.</param>
    /// <returns>The glyphs from top to bottom, in font units. The span is valid until the next call.</returns>
    /// <exception cref="ArgumentException"><paramref name="language"/> is the default value.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The part is not inside the text.</exception>
    /// <exception cref="ObjectDisposedException">The shaper or the font was disposed.</exception>
    internal ReadOnlySpan<VerticalGlyph> ShapeVertical(
        Font font,
        ReadOnlySpan<char> text,
        int start,
        int length,
        TextLanguage language,
        FontFeatures? features = null,
        uint script = 0
    )
    {
        VerticalShapes++;
        int count = ShapeGlyphs(font, text, start, length, language, features, script, default, Part.TopToBottom, out _);
        return _vertical.AsSpan(0, count);
    }

    /// <summary>
    /// Gets the number of parts shaped top to bottom, for the tests of the cost of vertical text (design §4.16, "費用").
    /// </summary>
    internal int VerticalShapes { get; private set; }

    /// <summary>
    /// Gets the features of the last part shaped, as HarfBuzz took them, for the tests of <c>vrtr</c> (design §4.16, "整形").
    /// </summary>
    internal ReadOnlySpan<HarfBuzz.Feature> LastFeatures => _features.AsSpan(0, _featureCount);

    /// <summary>
    /// Shapes the sideways part of a vertical text from <paramref name="start"/> as horizontal text, with the font's <c>vrtr</c>
    /// feature when it has one (design §4.16, "整形"; CSS Writing Modes 4 §5.1.1): the caller turns the glyphs 90 degrees to the
    /// right. The text before and after the part is its context.
    /// </summary>
    /// <param name="font">The font.</param>
    /// <param name="text">The whole text, UTF-16.</param>
    /// <param name="start">The first code unit to shape.</param>
    /// <param name="length">The number of code units to shape.</param>
    /// <param name="language">The language of the text.</param>
    /// <param name="features">The OpenType features over the whole part; <see langword="null"/> for the font's defaults.</param>
    /// <param name="script">The script to shape the part in; 0 for the script of its first character that has one.</param>
    /// <returns>The glyphs in the order of the text, as horizontal text has them. The span is valid until the next call.</returns>
    /// <exception cref="ArgumentException"><paramref name="language"/> is the default value.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The part is not inside the text.</exception>
    /// <exception cref="ObjectDisposedException">The shaper or the font was disposed.</exception>
    internal ReadOnlySpan<ShapedGlyph> ShapeSideways(
        Font font,
        ReadOnlySpan<char> text,
        int start,
        int length,
        TextLanguage language,
        FontFeatures? features = null,
        uint script = 0
    )
    {
        int count = ShapeGlyphs(font, text, start, length, language, features, script, default, Part.Sideways, out _);
        return _glyphs.AsSpan(0, count);
    }

    /// <summary>
    /// Releases the HarfBuzz buffer.
    /// </summary>
    public void Dispose()
    {
        _disposed = true;
        if (_buffer != 0)
        {
            HarfBuzz.BufferDestroy(_buffer);
            _buffer = 0;
        }
    }

    private static Part Direction(bool rightToLeft) => rightToLeft ? Part.RightToLeft : Part.LeftToRight;

    // Shapes the part into the HarfBuzz buffer and copies its glyphs to the kept array of the layout: _vertical for one from top
    // to bottom, _glyphs for the others. Returns their count; `infos` is the buffer's glyph infos, valid until the next call, and
    // null when the part is empty.
    private int ShapeGlyphs(
        Font font,
        ReadOnlySpan<char> text,
        int start,
        int length,
        TextLanguage language,
        FontFeatures? features,
        uint script,
        ReadOnlySpan<int> halt,
        Part layout,
        out HarfBuzz.GlyphInfo* infos
    )
    {
        bool rightToLeft = layout == Part.RightToLeft;
        infos = null;
        ArgumentNullException.ThrowIfNull(font);
        if (language.Handle == 0)
        {
            throw new ArgumentException("The language is the default value; use TextLanguage.FromTag.", nameof(language));
        }

        // HarfBuzz checks neither end against the text: a part outside it would be read past the span.
        ArgumentOutOfRangeException.ThrowIfNegative(start);
        ArgumentOutOfRangeException.ThrowIfNegative(length);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(start, text.Length);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(length, text.Length - start);

        ObjectDisposedException.ThrowIf(_disposed, this);
        nint harfBuzzFont = font.HarfBuzzFont;
        if (length == 0)
        {
            return 0;
        }

        if (_buffer == 0)
        {
            _buffer = HarfBuzz.BufferCreate();
        }

        HarfBuzz.BufferClearContents(_buffer);
        fixed (char* chars = text)
        {
            HarfBuzz.BufferAddUtf16(_buffer, chars, text.Length, (uint)start, length);
        }

        // The language is given, never the process locale's, and so is a font run's script: the guess keeps what is set before it.
        // The direction is that of the run's embedding level (design §4.2).
        HarfBuzz.BufferSetLanguage(_buffer, language.Handle);
        if (script != 0)
        {
            HarfBuzz.BufferSetScript(_buffer, script);
        }

        HarfBuzz.BufferGuessSegmentProperties(_buffer);
        HarfBuzz.BufferSetDirection(
            _buffer,
            layout switch
            {
                Part.RightToLeft => HarfBuzz.DirectionRtl,
                Part.TopToBottom => HarfBuzz.DirectionTtb,
                _ => HarfBuzz.DirectionLtr,
            }
        );
        int featureCount = Features(features is null ? default : features.Features, halt, layout == Part.Sideways);
        _featureCount = featureCount;
        fixed (HarfBuzz.Feature* pinned = _features)
        {
            HarfBuzz.Shape(harfBuzzFont, _buffer, pinned, (uint)featureCount);
        }

        uint glyphCount;
        infos = HarfBuzz.BufferGetGlyphInfos(_buffer, &glyphCount);
        HarfBuzz.GlyphPosition* positions = HarfBuzz.BufferGetGlyphPositions(_buffer, null);
        int count = (int)glyphCount;
        if (layout == Part.TopToBottom)
        {
            CopyVertical(font, infos, positions, count);
            return count;
        }

        if (count > _glyphs.Length)
        {
            Grow(count);
        }

        // A font without glyphs (design §4.5, "開き直す") shapes with HarfBuzz's empty font, which leaves each code point in place of
        // its glyph: every glyph is glyph 0, with no advance.
        if (font.IsEmpty)
        {
            for (int i = 0; i < count; i++)
            {
                _glyphs[i] = new ShapedGlyph(0, (int)infos[i].Cluster, 0, 0, 0);
            }

            return count;
        }

        for (int i = 0; i < count; i++)
        {
            // HarfBuzz gives the glyphs from left to right; those of a right-to-left part are kept in the order of the text, which
            // breaks lines and is turned round again as a line is laid out (design §4.2, "組む流れ").
            _glyphs[rightToLeft ? count - 1 - i : i] = new ShapedGlyph(
                infos[i].Codepoint,
                (int)infos[i].Cluster,
                positions[i].XAdvance,
                positions[i].XOffset,
                positions[i].YOffset
            );
        }

        return count;
    }

    // The features as HarfBuzz takes them, in the kept array: vrtr over every cluster for a sideways part (design §4.16), then each
    // of `features` over every cluster (HB_FEATURE_GLOBAL_START to HB_FEATURE_GLOBAL_END), which a later one overrides, then halt
    // over each code unit of `halt` (design §4.14, "詰める組"). Returns their count.
    private int Features(ReadOnlySpan<FontFeature> features, ReadOnlySpan<int> halt, bool sideways)
    {
        int first = sideways ? 1 : 0;
        int count = first + features.Length + halt.Length;
        if (_features.Length < count)
        {
            _features = new HarfBuzz.Feature[Math.Max(count, _features.Length * 2)];
        }

        if (sideways)
        {
            _features[0] = new HarfBuzz.Feature
            {
                Tag = Vrtr,
                Value = 1,
                Start = 0,
                End = uint.MaxValue,
            };
        }

        for (int i = 0; i < halt.Length; i++)
        {
            _features[first + features.Length + i] = new HarfBuzz.Feature
            {
                Tag = Halt,
                Value = 1,
                Start = (uint)halt[i],
                End = (uint)halt[i] + 1,
            };
        }

        for (int i = 0; i < features.Length; i++)
        {
            _features[first + i] = new HarfBuzz.Feature
            {
                Tag = features[i].Tag,
                Value = features[i].Value,
                Start = 0,
                End = uint.MaxValue,
            };
        }

        return count;
    }

    // The glyphs of a part shaped top to bottom, in _vertical. HarfBuzz's y grows upwards and its advance is negative downwards;
    // the offsets take the glyph from the pen to its horizontal origin (HarfBuzz subtracts the vertical origin). A font without
    // glyphs gives no advance, as horizontal text does.
    private void CopyVertical(Font font, HarfBuzz.GlyphInfo* infos, HarfBuzz.GlyphPosition* positions, int count)
    {
        if (count > _vertical.Length)
        {
            _vertical = new VerticalGlyph[Math.Max(count, Math.Max(64, _vertical.Length * 2))];
        }

        for (int i = 0; i < count; i++)
        {
            _vertical[i] = font.IsEmpty
                ? new VerticalGlyph(0, (int)infos[i].Cluster, 0, 0, 0)
                : new VerticalGlyph(infos[i].Codepoint, (int)infos[i].Cluster, -positions[i].YAdvance, positions[i].XOffset, positions[i].YOffset);
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private void Grow(int needed) => _glyphs = new ShapedGlyph[Math.Max(needed, _glyphs.Length * 2)];
}
