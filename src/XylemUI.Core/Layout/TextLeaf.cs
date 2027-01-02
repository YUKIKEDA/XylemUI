using XylemUI.RecordTextSwitches.Core;
using XylemUI.Text.LineBreak;

namespace XylemUI;

/// <summary>
/// The state of a text leaf (design §3.2, "Text leaves"): its text, its style, and the two caches of its measurement. Only a
/// text leaf has one; <see cref="UiNode.Text"/> is <see langword="null"/> on every other node, so they do not grow by it.
/// </summary>
internal sealed class TextLeaf
{
    // The alignment of the lines in the low two bits, then whether they run right to left, whether the leaf set the alignment
    // itself, and whether it set its language: one byte, in the room the font generation left when it moved to the shaped cache
    // (design §3.2, "Memory").
    private const int AlignmentBits = 0b11;
    private const int RightToLeftBit = 1 << 2;
    private const int OwnAlignmentBit = 1 << 3;
    private const int OwnLanguageBit = 1 << 4;

    // How the text is trimmed in two bits, and whether the leaf set it itself (design §4.13). The most lines and whether the
    // committed lines were trimmed are the line cache's, which every measured leaf has, so that they do not make the leaf larger
    // (design §3.2, "Memory").
    private const int TrimmingShift = 5;
    private const int TrimmingBits = 0b11 << TrimmingShift;
    private const int OwnTrimmingBit = 1 << 7;

    // The spacing of punctuation in the low bits, and whether the leaf set it itself (design §4.14), in the byte after _placement. Above
    // the spacing, the writing mode in two bits (design §4.16), whether the text is code, which runs left to right, whether the paragraphs follow the layout's direction, and
    // whether the leaf set that itself (design §4.2).
    private const int WritingModeShift = 2;
    private const int WritingModeBits = 0b11 << WritingModeShift;
    private const int CodeBit = 1 << 4;
    private const int LayoutOrderBit = 1 << 5;
    private const int OwnReadingOrderBit = 1 << 6;
    private const int OwnSpacingBit = 1 << 7;
    private const int NotSpacingBits = OwnSpacingBit | OwnReadingOrderBit | LayoutOrderBit | CodeBit | WritingModeBits;
    private byte _placement;
    private byte _spacing = (byte)TextSpacing.Default;

    /// <summary>
    /// The <see cref="Overhang"/> or <see cref="LineOverhang"/> of a leaf whose drawing was not measured since it last changed.
    /// </summary>
    public const byte UnknownOverhang = byte.MaxValue;

    /// <summary>
    /// The <see cref="Overhang"/> or <see cref="LineOverhang"/> of a leaf that draws farther out than the byte holds.
    /// </summary>
    public const byte FarOverhang = byte.MaxValue - 1;

    /// <summary>
    /// Initializes a new instance of the <see cref="TextLeaf"/> class, with no text.
    /// </summary>
    /// <param name="style">The style: its key goes to <see cref="Style"/>, its color to <see cref="Color"/>, and its shadows to
    /// <see cref="Shadows"/>.</param>
    public TextLeaf(in TextStyle style)
    {
        Style = TextStyleKey.Of(in style);
        Color = style.Color;
        Shadows = style.Shadows;
    }

    /// <summary>
    /// Gets the text's buffer: <see langword="null"/> until a text is written, then reused and grown only when a text needs more.
    /// </summary>
    public char[]? Buffer { get; private set; }

    /// <summary>
    /// Gets the length of the text, in UTF-16 code units.
    /// </summary>
    public int Length { get; private set; }

    /// <summary>
    /// Gets the text.
    /// </summary>
    public ReadOnlySpan<char> Text => Buffer.AsSpan(0, Length);

    /// <summary>
    /// Gets the key of the style: the one the leaf takes, resolved from its own fields and its ancestors' (design §3.2, "The text
    /// style a container gives"). The layout and the draw stage read it alone; the color is <see cref="Color"/>.
    /// </summary>
    public TextStyleKey Style { get; private set; }

    /// <summary>
    /// Gets or sets the leaves made under the nearest locale provided where the leaf was made, which the leaf is one of;
    /// <see langword="null"/> where none is, and once the leaf is freed. The leaf's lines follow the locale's direction (design §4.12,
    /// "The direction of writing"), and, while <see cref="OwnLanguage"/> is <see langword="false"/>, its text has its language and is
    /// shaped again when it changes (design §4.11, "The default language of text").
    /// </summary>
    public UiTree.LocaleLeaves? LocaleLeaves { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the leaf was given a language of its own, which a change of the locale does not
    /// change.
    /// </summary>
    public bool OwnLanguage
    {
        get => (_placement & OwnLanguageBit) != 0;
        set => _placement = value ? (byte)(_placement | OwnLanguageBit) : (byte)(_placement & ~OwnLanguageBit);
    }

    /// <summary>
    /// Gets the alignment of the lines (design §4.12): the leaf's own or the one its ancestors give
    /// (<see cref="InheritedTextStyle.ResolveAlignment"/>). It is no part of <see cref="Style"/>: the measurement does not read it.
    /// </summary>
    public TextAlignment Alignment => (TextAlignment)(_placement & AlignmentBits);

    /// <summary>
    /// Gets or sets a value indicating whether the leaf set the alignment of its lines itself, which its ancestors then do not change
    /// (design §4.12, "Inheritance"). The other fields it set are in <see cref="UiNode.TextOwnFields"/>.
    /// </summary>
    public bool OwnAlignment
    {
        get => (_placement & OwnAlignmentBit) != 0;
        set => _placement = value ? (byte)(_placement | OwnAlignmentBit) : (byte)(_placement & ~OwnAlignmentBit);
    }

    /// <summary>
    /// Gets a value indicating whether the leaf's lines run right to left (design §4.12, "The direction of writing"): Start and End
    /// change places.
    /// </summary>
    public bool RightToLeft => (_placement & RightToLeftBit) != 0;

    /// <summary>
    /// Gets or sets the width the lines are aligned in, in logical pixels (design §4.12, "The width"): the content box's width the
    /// leaf's last layout committed, or the width of the lines' box a draw function's layout returned. It is kept with the lines, in
    /// <see cref="LineBreakCache.ContentWidth"/>, so that it does not make the leaf larger (design §3.2, "Memory"); 0 before the first layout.
    /// </summary>
    public float ContentWidth
    {
        get => LineBreaks?.ContentWidth ?? 0;
        set => (LineBreaks ??= new LineBreakCache()).ContentWidth = value;
    }

    /// <summary>
    /// Replaces the alignment of the lines and their direction.
    /// </summary>
    /// <param name="alignment">The alignment.</param>
    /// <param name="rightToLeft">Whether the lines run right to left.</param>
    /// <returns><see langword="true"/> when either changed.</returns>
    public bool SetPlacement(TextAlignment alignment, bool rightToLeft)
    {
        rightToLeft &= (_spacing & CodeBit) == 0;
        if (alignment == Alignment && rightToLeft == RightToLeft)
        {
            return false;
        }

        // The direction is that of the paragraphs with no strong character, and so part of what the text is shaped with (design §4.2).
        // The lines stay until the text is shaped again: a draw function sets it between the layout and the drawing.
        if (rightToLeft != RightToLeft)
        {
            Shaped?.Drop();
        }

        _placement = (byte)(
            (_placement & (OwnAlignmentBit | OwnLanguageBit | TrimmingBits | OwnTrimmingBit)) | (int)alignment | (rightToLeft ? RightToLeftBit : 0)
        );
        Overhang = UnknownOverhang;
        return true;
    }

    /// <summary>
    /// Gets where the text is trimmed (design §4.13): the leaf's own or the one its ancestors give
    /// (<see cref="InheritedTextStyle.ResolveTrimming"/>). It is no part of <see cref="Style"/>.
    /// </summary>
    public TextTrimming Trimming => (TextTrimming)((_placement & TrimmingBits) >> TrimmingShift);

    /// <summary>
    /// Gets a value indicating whether the text is shown joined into one line, its hard line breaks spaces (design §4.13).
    /// </summary>
    public bool JoinsLines => Trimming is TextTrimming.Start or TextTrimming.Middle;

    /// <summary>
    /// Gets the most lines a trimmed text shows: 1 or more, with <see cref="Trimming"/>.
    /// </summary>
    public int TrimLines => LineBreaks?.TrimLines ?? 1;

    /// <summary>
    /// Gets or sets a value indicating whether the leaf set its trimming itself, which its ancestors then do not change (design
    /// §4.13, "Inheritance").
    /// </summary>
    public bool OwnTrimming
    {
        get => (_placement & OwnTrimmingBit) != 0;
        set => _placement = value ? (byte)(_placement | OwnTrimmingBit) : (byte)(_placement & ~OwnTrimmingBit);
    }

    /// <summary>
    /// Gets or sets a value indicating whether the lines the last layout committed were trimmed (design §4.13, "Whether it was
    /// trimmed"): the tree counts the leaves that are, and the trimmed states read it.
    /// </summary>
    public bool IsTrimmed
    {
        get => LineBreaks is { IsTrimmed: true };
        set => (LineBreaks ??= new LineBreakCache()).IsTrimmed = value;
    }

    /// <summary>
    /// Replaces how the text is trimmed and the most lines it shows. When either changes, the lines broken by width are dropped and
    /// the text shaped once is kept (design §4.13, "When it changes").
    /// </summary>
    /// <param name="trimming">The trimming.</param>
    /// <param name="lines">The most lines, 1 or more.</param>
    /// <returns><see langword="true"/> when either changed.</returns>
    public bool SetTrimming(TextTrimming trimming, int lines)
    {
        if (trimming == Trimming && lines == TrimLines)
        {
            return false;
        }

        // A text joined into one line is one paragraph to the bidirectional algorithm (design §4.2).
        bool joined = JoinsLines;
        _placement = (byte)((_placement & ~TrimmingBits) | ((int)trimming << TrimmingShift));
        if (joined != JoinsLines && Shaped is { Valid: true, Result.IsBidi: true })
        {
            Shaped.Drop();
        }

        if (lines != TrimLines)
        {
            (LineBreaks ??= new LineBreakCache()).TrimLines = lines;
        }

        LineBreaks?.Drop();
        return true;
    }

    /// <summary>
    /// Gets the spacing of punctuation the text is shaped with (design §4.14).
    /// </summary>
    public TextSpacing Spacing => (TextSpacing)(_spacing & ~NotSpacingBits);

    /// <summary>
    /// Gets or sets a value indicating whether the leaf set its spacing of punctuation itself, which its ancestors do not change.
    /// </summary>
    public bool OwnSpacing
    {
        get => (_spacing & OwnSpacingBit) != 0;
        set => _spacing = value ? (byte)(_spacing | OwnSpacingBit) : (byte)(_spacing & ~OwnSpacingBit);
    }

    /// <summary>
    /// Replaces the spacing of punctuation. When it changes, the text shaped once and the lines are dropped: the spacing is part of
    /// the shaping (design §4.14, "公開の口").
    /// </summary>
    /// <param name="spacing">The spacing.</param>
    /// <returns><see langword="true"/> when it changed.</returns>
    public bool SetSpacing(TextSpacing spacing)
    {
        if (spacing == Spacing)
        {
            return false;
        }

        _spacing = (byte)((_spacing & NotSpacingBits) | (int)spacing);
        DropCaches();
        return true;
    }

    /// <summary>
    /// Gets the direction the lines run and stack in (design §4.16, "行"). In a vertical leaf, every width of the line cache is along
    /// a line, downwards, and every height across the lines.
    /// </summary>
    public WritingMode WritingMode => (WritingMode)((_spacing & WritingModeBits) >> WritingModeShift);

    /// <summary>
    /// Gets a value indicating whether the lines run from top to bottom.
    /// </summary>
    public bool IsVertical => (_spacing & WritingModeBits) != 0;

    /// <summary>
    /// Replaces the writing mode. A change between horizontal and vertical lines drops the text shaped once and the lines, which are
    /// shaped for the one; the two vertical modes stack the same lines from the other side.
    /// </summary>
    /// <param name="mode">The writing mode.</param>
    /// <returns><see langword="true"/> when it changed.</returns>
    public bool SetWritingMode(WritingMode mode)
    {
        if (mode == WritingMode)
        {
            return false;
        }

        bool vertical = IsVertical;
        _spacing = (byte)((_spacing & ~WritingModeBits) | ((int)mode << WritingModeShift));
        if (vertical != IsVertical)
        {
            DropLayout();
        }

        ForgetOverhang();
        return true;
    }

    /// <summary>
    /// Gets what decides the direction of the paragraphs (design §4.2).
    /// </summary>
    public TextReadingOrder ReadingOrder => (_spacing & LayoutOrderBit) != 0 ? TextReadingOrder.Layout : TextReadingOrder.Content;

    /// <summary>
    /// Gets or sets a value indicating whether the leaf set its reading order itself, which its ancestors do not change.
    /// </summary>
    public bool OwnReadingOrder
    {
        get => (_spacing & OwnReadingOrderBit) != 0;
        set => _spacing = value ? (byte)(_spacing | OwnReadingOrderBit) : (byte)(_spacing & ~OwnReadingOrderBit);
    }

    /// <summary>
    /// Replaces the reading order. When it changes, the text shaped once and the lines are dropped: a run's direction is part of the
    /// shaping (design §4.2).
    /// </summary>
    /// <param name="order">The reading order.</param>
    /// <returns><see langword="true"/> when it changed.</returns>
    public bool SetReadingOrder(TextReadingOrder order)
    {
        if (order == ReadingOrder)
        {
            return false;
        }

        _spacing = (byte)(_spacing ^ LayoutOrderBit);
        DropCaches();
        return true;
    }

    /// <summary>
    /// Makes every line run left to right for good, whatever its text and the locale: lines of code keep their indentation and their
    /// comment marks at the left (design §4.2, "コードの行").
    /// </summary>
    public void RunAsCode()
    {
        _spacing |= CodeBit;
        OwnReadingOrder = true;
        _ = SetReadingOrder(TextReadingOrder.Layout);
        _ = SetPlacement(Alignment, rightToLeft: false);
    }

    /// <summary>
    /// Gets a value indicating whether the lines are placed at the content box's left edge (design §4.12): Start left to right, and
    /// End right to left. Only the lines of another alignment keep a caret after their trailing spaces inside the content box.
    /// </summary>
    public bool LeftAligned => Alignment != TextAlignment.Center && (Alignment == TextAlignment.End) == RightToLeft;

    /// <summary>
    /// Returns the left edge of a line, from the content box's left (design §4.12, "The width"): 0 at the left edge, half the room
    /// in the middle, and all the room at the right edge, where the room is <see cref="ContentWidth"/> less the line's width. A line
    /// wider than the box is placed at its start edge.
    /// </summary>
    /// <param name="width">The line's width, its trailing spaces left out (<c>LaidLine.Width</c>).</param>
    /// <returns>The line's left edge.</returns>
    public float LineLeft(float width)
    {
        if (Alignment == TextAlignment.Start && !RightToLeft)
        {
            return 0;
        }

        float room = ContentWidth - width;
        if (room < 0)
        {
            return RightToLeft ? room : 0;
        }

        return Alignment == TextAlignment.Center ? room / 2
            : (Alignment == TextAlignment.End) != RightToLeft ? room
            : 0;
    }

    /// <summary>
    /// Returns where the first glyph of a line starts, from the content box's left: at the line's left edge, or left of it by the
    /// spaces that end a line of a paragraph that runs right to left (design §4.2).
    /// </summary>
    /// <param name="line">The line.</param>
    /// <returns>The first glyph's left.</returns>
    public float FirstPen(in LaidLine line) => LineLeft(line.Width) - line.HangsLeft;

    /// <summary>
    /// Gets or sets the leaf's own color for its text; <see langword="null"/> for the color its ancestors resolve
    /// (<see cref="NodeVisual.Foreground"/>, design §5.0, "Opacity, transforms, and pseudo-states"). It is the color of the
    /// <see cref="TextStyle"/> last written, or the one set after it, whichever came last. It is no part of <see cref="Style"/>: the
    /// layout does not read it.
    /// </summary>
    public Color? Color { get; set; }

    /// <summary>
    /// Gets or sets the leaf's own shadows for its text (design §4.8, row T14); <see langword="null"/> for those its ancestors resolve
    /// (<see cref="NodeVisual.TextShadows"/>). Like <see cref="Color"/>, they are the last written, and no part of <see cref="Style"/>.
    /// They are kept in <see cref="Selection"/>, so that a leaf with neither shadows nor a selection does not grow (design §3.2,
    /// "Memory").
    /// </summary>
    public TextShadows? Shadows
    {
        get => Selection?.Shadows;
        set => KeepShadows(value);
    }

    /// <summary>
    /// Gets or sets the selection the leaf draws (design §4.10, "Drawing"); <see langword="null"/> until the leaf is first
    /// selected or has <see cref="Shadows"/> of its own, with which it may be empty. It is no part of <see cref="Style"/>: the layout does not read it.
    /// </summary>
    public LeafSelection? Selection { get; set; }

    /// <summary>
    /// Gets or sets how far past the leaf's box its text can draw on any side, in whole logical pixels rounded up, or
    /// <see cref="UnknownOverhang"/> or <see cref="FarOverhang"/> (design §5.0, "Lines beside the clip"). The draw stage measures it the
    /// first time the box is outside the clip, and then tells from this byte alone that the text need not be drawn. What the leaf's lines,
    /// ranges, and own shadows draw is in it; shadows that come from an ancestor are not.
    /// </summary>
    public byte Overhang { get; set; } = UnknownOverhang;

    /// <summary>
    /// Gets or sets how far past its own box any line of the leaf can draw on any side, as <see cref="Overhang"/> says it for the leaf:
    /// for the lines of a leaf that is partly in the clip.
    /// </summary>
    public byte LineOverhang { get; set; } = UnknownOverhang;

    /// <summary>
    /// Gets or sets the padding and border widths the leaf's last layout run resolved, in logical pixels: the draw stage places the
    /// lines in the content box, the border box less them, and does not resolve the style again (design §5.0, "The draw stage and
    /// the frame drive"). Only a text leaf keeps them, so that no other node grows by them.
    /// </summary>
    public Edges PaddingBorder { get; set; }

    /// <summary>
    /// Gets or sets the text shaped once (the first cache); <see langword="null"/> until the leaf is first measured.
    /// </summary>
    public ShapedTextCache? Shaped { get; set; }

    /// <summary>
    /// Gets or sets the line breaks by width (the second cache); <see langword="null"/> until the leaf is first measured.
    /// </summary>
    public LineBreakCache? LineBreaks { get; set; }

    /// <summary>
    /// Copies <paramref name="text"/> into the buffer. When it differs from the text there, both caches and the ranges, which
    /// covered the old text, are dropped.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <returns><see langword="true"/> when the text changed.</returns>
    public bool SetContent(ReadOnlySpan<char> text)
    {
        if (text.SequenceEqual(Text))
        {
            return false;
        }

        if (Buffer is null || Buffer.Length < text.Length)
        {
            Buffer = new char[Math.Max(text.Length, (Buffer?.Length ?? 0) * 2)];
        }

        text.CopyTo(Buffer);
        Length = text.Length;
        Ranges = null;
        DropLayout();
        return true;
    }

    /// <summary>
    /// Takes the first <paramref name="length"/> characters of a text writer's buffer as the text when they differ from it (design
    /// §2.13, "TextBuilder"): the leaf keeps the written buffer and gives its old one back, so that neither is copied and the next
    /// write reuses it. Both caches are then dropped. When the text is the same, the written buffer is given back.
    /// </summary>
    /// <param name="written">The buffer the writer wrote.</param>
    /// <param name="length">The characters the writer wrote.</param>
    /// <param name="released">The buffer the leaf does not keep: its old one, or <paramref name="written"/>; <see langword="null"/>
    /// when the leaf had none.</param>
    /// <returns><see langword="true"/> when the text changed.</returns>
    public bool TakeWritten(char[] written, int length, out char[]? released)
    {
        if (written.AsSpan(0, length).SequenceEqual(Text))
        {
            released = written;
            return false;
        }

        released = Buffer;
        Buffer = written;
        Length = length;
        DropLayout();
        return true;
    }

    /// <summary>
    /// Gets the ranges of the text (design §4.8): <see langword="null"/> for a text no writer gave a range.
    /// </summary>
    public TextRanges? Ranges { get; private set; }

    /// <summary>
    /// Takes the ranges a text writer wrote when they differ from the leaf's (design §4.8): the leaf keeps the written ranges and
    /// gives its old ones to the writer, so that neither is copied. When the layout's ranges differ, both caches are dropped; when
    /// only the look's do, the layout stays. A write with ranges after one without allocates the writer's new ranges, and a write
    /// without them after one with drops the leaf's: a builder that adds and removes a style by a condition allocates at each
    /// change. Writes that keep having ranges allocate nothing.
    /// </summary>
    /// <param name="writer">The writer of the ranges, its write finished.</param>
    /// <param name="layout"><see langword="true"/> when the layout's ranges changed.</param>
    /// <returns><see langword="true"/> when the ranges changed.</returns>
    public bool TakeRanges(TextRangeWriter writer, out bool layout)
    {
        if (!writer.Used)
        {
            layout = Ranges is not null;
            if (!layout)
            {
                return false;
            }

            Ranges = null;
        }
        else if (Ranges is null)
        {
            layout = true;
            Ranges = writer.Ranges;
            writer.Ranges = new TextRanges();
        }
        else
        {
            layout = !Ranges.LayoutEquals(writer.Ranges);
            if (!layout && Ranges.LookEquals(writer.Ranges))
            {
                return false;
            }

            writer.Ranges.TakeStateOf(Ranges);
            (Ranges, writer.Ranges) = (writer.Ranges, Ranges);
        }

        // Another decoration or shadow reaches another distance, with no layout.
        ForgetOverhang();

        if (layout)
        {
            DropLayout();
        }

        return true;
    }

    /// <summary>
    /// Replaces the key of the style, and keeps the color. When it differs from the key there (<see cref="TextStyleKey.Same"/>),
    /// both caches are dropped.
    /// </summary>
    /// <param name="style">The key.</param>
    /// <returns><see langword="true"/> when the key changed.</returns>
    public bool SetStyle(TextStyleKey style)
    {
        if (TextStyleKey.Same(in style, Style))
        {
            return false;
        }

        Style = style;
        DropCaches();
        return true;
    }

    // A leaf without shadows and without a selection makes no record for no shadows.
    private void KeepShadows(TextShadows? shadows)
    {
        if (shadows is not null || Selection is not null)
        {
            Selection ??= new LeafSelection();
            Selection.Shadows = shadows;
            ForgetOverhang();
        }
    }

    /// <summary>
    /// Forgets how far the text draws past its box and its lines': what they draw changed.
    /// </summary>
    public void ForgetOverhang()
    {
        Overhang = UnknownOverhang;
        LineOverhang = UnknownOverhang;
    }

    /// <summary>
    /// Replaces the key of the style, the color, and the shadows with those of a whole style (design §3.2, row T15): a
    /// <see langword="null"/> color or shadows take the ancestors' again. When the key differs, both caches are dropped; when only the
    /// color or the shadows do, they stay.
    /// </summary>
    /// <param name="style">The style.</param>
    /// <returns>What changed.</returns>
    public TextStyleChange SetStyle(in TextStyle style)
    {
        TextStyleChange change = TextStyleKey.Compare(Style, Color, Shadows, in style);
        if (change == TextStyleChange.Same)
        {
            return change;
        }

        Color = style.Color;
        Shadows = style.Shadows;
        if (change == TextStyleChange.Layout)
        {
            Style = TextStyleKey.Of(in style);
            DropCaches();
        }

        return change;
    }

    /// <summary>
    /// Gets the fewest lines the leaf's content is high (design §13.1, "Fields that grow with their content"); 0 for a leaf
    /// without line limits, whose content is as high as its lines.
    /// </summary>
    public int MinLines { get; private set; }

    /// <summary>
    /// Gets the most lines the leaf's content is high; 0 for no limit. The lines past it overflow the leaf's box, so that the
    /// scroll container above it scrolls to them.
    /// </summary>
    public int MaxLines { get; private set; }

    /// <summary>
    /// Sets the line limits. When they differ from the leaf's, the first cache is dropped: it keeps the line of the style's font
    /// only for a leaf with limits.
    /// </summary>
    /// <param name="min">The fewest lines; 0 for none.</param>
    /// <param name="max">The most lines; 0 for no limit.</param>
    /// <returns><see langword="true"/> when the limits changed.</returns>
    public bool SetLineLimits(int min, int max)
    {
        if (min == MinLines && max == MaxLines)
        {
            return false;
        }

        MinLines = min;
        MaxLines = max;
        DropLayout();
        return true;
    }

    /// <summary>
    /// Forgets the results of both caches; they keep their arrays for the next measurement. The fonts are asked for again.
    /// </summary>
    public void DropCaches()
    {
        Shaped?.ForgetFonts();
        DropLayout();
    }

    // Forgets the results of both caches for a change that gives no character another font: of the text, its ranges, or the line
    // limits. The font runs of the paragraphs that stay are taken again.
    private void DropLayout()
    {
        Shaped?.Drop();
        LineBreaks?.Drop();
    }
}

/// <summary>
/// The first cache of a text leaf (design §3.2): its text shaped once, with its line break opportunities and content widths.
/// It does not depend on the width.
/// </summary>
internal sealed class ShapedTextCache
{
    /// <summary>
    /// Gets a value indicating whether the results are those of the leaf's text and style.
    /// </summary>
    public bool Valid { get; private set; }

    /// <summary>
    /// Gets or sets the font generation (<see cref="XylemUI.Text.FontGeneration.Current"/>) when the caches were last made: a file
    /// registered since, or a change of the OS's fonts, may give the leaf's family another font (design §4.5, "App fonts" and "OS の
    /// フォントの変化"). It is kept here, not on the leaf, so that it does not make the leaf larger (design §3.2, "Memory").
    /// </summary>
    public int FontGeneration { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the runs of the text shaped last are those that its whole text has in the leaf's style,
    /// from the fonts there are now: the next text takes the runs of the paragraphs it has in common with it
    /// (<see cref="XylemUI.Text.FontFallback.SplitEdited"/>). It is so for an empty text's too, whose result is the text before it.
    /// </summary>
    public bool FontsKnown { get; set; }

    // The result a text is shaped into, kept with its arrays while the text is empty, so that a text typed again reuses them.
    private ShapingResult? _result;
    private bool _empty;

    /// <summary>
    /// Gets the text shaped once; <see langword="null"/> for an empty text, which has no glyphs.
    /// </summary>
    public ShapingResult? Result => _empty ? null : _result;

    /// <summary>
    /// Gets the min-content width.
    /// </summary>
    public float MinWidth { get; private set; }

    /// <summary>
    /// Gets the max-content width.
    /// </summary>
    public float MaxWidth { get; private set; }

    /// <summary>
    /// Gets the line of an empty text: the metrics of the font a space takes in the style. A leaf with line limits
    /// (<see cref="TextLeaf.MinLines"/>) keeps it for any text, as the height of one line.
    /// </summary>
    public LineMetrics EmptyLine { get; private set; }

    /// <summary>
    /// Returns the result to shape a text into, made the first time.
    /// </summary>
    /// <returns><see cref="Result"/>, which later calls return again.</returns>
    public ShapingResult ResultToFill()
    {
        _empty = false;
        return _result ??= new ShapingResult();
    }

    /// <summary>
    /// Records the content widths of a text just shaped into <see cref="Result"/>.
    /// </summary>
    /// <param name="minWidth">The min-content width.</param>
    /// <param name="maxWidth">The max-content width.</param>
    public void Fill(float minWidth, float maxWidth)
    {
        MinWidth = minWidth;
        MaxWidth = maxWidth;
        Valid = true;
    }

    /// <summary>
    /// Records the line of the style's font for a text just shaped, whose leaf has line limits.
    /// </summary>
    /// <param name="line">The metrics of the font a space takes in the style.</param>
    public void FillStyleLine(LineMetrics line) => EmptyLine = line;

    /// <summary>
    /// Records the line of an empty text.
    /// </summary>
    /// <param name="line">The metrics of the font a space takes in the style.</param>
    public void FillEmpty(LineMetrics line)
    {
        // A text emptied after it was shaped had its glyphs drawn again: the last text's result stood as the empty text's (row
        // P02b, the todo field emptied by an add).
        _empty = true;
        EmptyLine = line;
        MinWidth = 0;
        MaxWidth = 0;
        Valid = true;
    }

    /// <summary>
    /// Forgets the results, keeping the arrays.
    /// </summary>
    public void Drop() => Valid = false;

    /// <summary>
    /// Forgets the fonts of the text shaped last: the leaf's font or language changed, or a font was registered.
    /// </summary>
    public void ForgetFonts() => FontsKnown = false;
}

/// <summary>
/// The vertical metrics of a line, in logical pixels: the largest ascent, descent, and line gap of the fonts on it, and the
/// largest size of its ranges.
/// </summary>
/// <param name="Ascent">The distance from the baseline up.</param>
/// <param name="Descent">The distance from the baseline down.</param>
/// <param name="LineGap">The gap the fonts ask for between lines.</param>
/// <param name="Size">The largest size asked for on the line, in logical pixels per em, which a line height multiplies.</param>
internal readonly record struct LineMetrics(float Ascent, float Descent, float LineGap, float Size)
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "LineMetrics";
        }

        var text = RecordText.Begin("LineMetrics");
        return RecordText.End(text, PrintMembers(text));
    }
}

/// <summary>
/// The second cache of a text leaf (design §3.2): the lines of its text at up to four widths. When it is full, a new width takes
/// the oldest entry but the committed one, which the last layout used and drawing reads.
/// </summary>
/// <remarks>
/// The widths, the times of use, and the sizes the lines make are kept here, in the cache's own object, so a hit reads no entry:
/// with the widths in the entries, the lookup alone took 9.8 % of the samples of resizing 10,101 text leaves, the entries of
/// 10,100 leaves being scattered on the heap (row V1a).
/// </remarks>
internal sealed class LineBreakCache
{
    /// <summary>
    /// The number of widths kept.
    /// </summary>
    public const int Capacity = 4;

    // The most lines a trimmed text shows, and in the top bit whether the committed lines were trimmed (design §4.13): the leaf's,
    // kept here so that the leaf does not grow.
    private const int TrimmedBit = 1 << 30;
    private const int TrimLinesBits = TrimmedBit - 1;

    private LineBreakEntry?[] _entries = [];
    private Widths _widths;
    private Stamps _used;
    private Sizes _sizes;
    private long _clock;

    // The count and the committed index, at most Capacity, in a byte each: with WasJustified and the content width the cache stays
    // 136 bytes (design §3.2, "Memory").
    private byte _count;
    private sbyte _committed = -1;

    private int _trim = 1;

    /// <summary>
    /// Gets the number of widths kept.
    /// </summary>
    public int Count
    {
        get => _count;
        private set => _count = (byte)value;
    }

    /// <summary>
    /// Gets the index of the entry the last layout (its commit) used; -1 when none.
    /// </summary>
    public int Committed
    {
        get => _committed;
        private set => _committed = (sbyte)value;
    }

    /// <summary>
    /// Gets or sets a value indicating whether the lines of any entry were ever widened (design §4.12, "Justified text"): only then
    /// can an entry of a leaf that is not justified have a <see cref="LineBreakEntry.JustifiedWidth"/>.
    /// </summary>
    public bool WasJustified { get; set; }

    /// <summary>
    /// Gets or sets the width the committed lines are aligned in (<see cref="TextLeaf.ContentWidth"/>, design §4.12).
    /// </summary>
    public float ContentWidth { get; set; }

    /// <summary>
    /// Gets or sets the most lines the leaf's trimmed text shows (<see cref="TextLeaf.TrimLines"/>): its style, which
    /// <see cref="Drop"/> keeps.
    /// </summary>
    public int TrimLines
    {
        get => _trim & TrimLinesBits;
        set => _trim = (_trim & TrimmedBit) | value;
    }

    /// <summary>
    /// Gets or sets a value indicating whether the committed lines were trimmed (<see cref="TextLeaf.IsTrimmed"/>); it keeps its
    /// value until the next commit.
    /// </summary>
    public bool IsTrimmed
    {
        get => (_trim & TrimmedBit) != 0;
        set => _trim = value ? _trim | TrimmedBit : _trim & ~TrimmedBit;
    }

    /// <summary>
    /// Gets the max-content width of a trimmed text (design §4.13, "The content widths"): the width of the lines it shows with all
    /// the room it wants, the ellipsis's included, which is also the min-content width of a text of one line; NaN until it is measured for the leaf's text and trimming, which
    /// <see cref="Drop"/> forgets.
    /// </summary>
    public float TrimmedWidth { get; private set; } = float.NaN;

    /// <summary>
    /// Records <see cref="TrimmedWidth"/>.
    /// </summary>
    /// <param name="width">The width.</param>
    public void FillTrimmedWidth(float width) => TrimmedWidth = width;

    /// <summary>
    /// Returns a kept entry.
    /// </summary>
    /// <param name="index">The entry's index, below <see cref="Count"/>.</param>
    public LineBreakEntry this[int index] => _entries[index]!;

    /// <summary>
    /// Returns the size and the first baseline the lines of a kept entry make.
    /// </summary>
    /// <param name="index">The entry's index, below <see cref="Count"/>.</param>
    /// <returns>The result recorded by <see cref="SetResult"/>.</returns>
    public MeasureResult ResultOf(int index) => _sizes[index];

    /// <summary>
    /// Records the size and the first baseline the lines of an entry just filled make.
    /// </summary>
    /// <param name="index">The entry's index, below <see cref="Count"/>.</param>
    /// <param name="result">The size and the first baseline.</param>
    public void SetResult(int index, MeasureResult result) => _sizes[index] = result;

    /// <summary>
    /// Returns the entry of a width when it is kept.
    /// </summary>
    /// <param name="width">The width.</param>
    /// <param name="index">The entry's index, or -1 when the width is not kept.</param>
    /// <returns><see langword="true"/> when the width is kept; otherwise <see langword="false"/>.</returns>
    public bool TryGet(float width, out int index)
    {
        for (int i = 0; i < Count; i++)
        {
            if (_widths[i] == width)
            {
                _used[i] = ++_clock;
                index = i;
                return true;
            }
        }

        index = -1;
        return false;
    }

    /// <summary>
    /// Returns an entry to fill for a new width: a new one while there is room, otherwise the oldest but the committed one. It
    /// is made the first time, and reused after.
    /// </summary>
    /// <param name="width">The width.</param>
    /// <param name="index">The entry's index.</param>
    /// <returns>The entry, its width set to <paramref name="width"/>.</returns>
    public LineBreakEntry Take(float width, out int index)
    {
        if (Count < Capacity)
        {
            index = Count++;
            if (_entries.Length < Count)
            {
                Array.Resize(ref _entries, Count);
            }
        }
        else
        {
            index = -1;
            for (int i = 0; i < Count; i++)
            {
                if (i != Committed && (index < 0 || _used[i] < _used[index]))
                {
                    index = i;
                }
            }
        }

        _widths[index] = width;
        _used[index] = ++_clock;
        LineBreakEntry entry = _entries[index] ??= new LineBreakEntry();
        entry.Width = width;
        return entry;
    }

    /// <summary>
    /// Marks the entry the layout committed: it is not overwritten until another one is committed.
    /// </summary>
    /// <param name="index">The entry's index, below <see cref="Count"/>.</param>
    public void Commit(int index) => Committed = index;

    /// <summary>
    /// Forgets every width, keeping the entries' arrays.
    /// </summary>
    public void Drop()
    {
        // The entries stay in _entries to be reused; Count says how many hold a width.
        Count = 0;
        Committed = -1;
        TrimmedWidth = float.NaN;
    }

    [System.Runtime.CompilerServices.InlineArray(Capacity)]
    private struct Widths
    {
        private float _first;
    }

    [System.Runtime.CompilerServices.InlineArray(Capacity)]
    private struct Stamps
    {
        private long _first;
    }

    [System.Runtime.CompilerServices.InlineArray(Capacity)]
    private struct Sizes
    {
        private MeasureResult _first;
    }
}

/// <summary>
/// The lines of a text leaf at one width: the breaks (Pass1) and the lines laid out (Pass2). The size they make is kept in the
/// cache (<see cref="LineBreakCache.ResultOf"/>).
/// </summary>
internal sealed class LineBreakEntry
{
    /// <summary>
    /// Gets or sets the width the lines were broken at: the key.
    /// </summary>
    public float Width { get; set; }

    /// <summary>
    /// Gets or sets the width the laid out lines were widened to fill (design §4.12, "Justified text"); not a number while they are
    /// as they were laid out.
    /// </summary>
    public float JustifiedWidth { get; set; } = float.NaN;

    /// <summary>
    /// Gets the breaks.
    /// </summary>
    public LineBreakResult Lines { get; } = new();

    /// <summary>
    /// Gets the lines laid out.
    /// </summary>
    public LineLayoutResult Layout { get; } = new();

    /// <summary>
    /// Gets or sets what trimming the lines hid (design §4.13): nothing for a leaf that is not trimmed.
    /// </summary>
    public TrimmedText Trim { get; set; }
}
