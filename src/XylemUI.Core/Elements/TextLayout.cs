namespace XylemUI;

/// <summary>
/// Text that a draw function lays out and draws itself (design §3.2, "Text from a draw function"):
/// <see cref="DrawingContext.LayoutText"/> shapes it and breaks it into lines at a width, and <see cref="DrawingContext.DrawText(TextLayout, float, float)"/>
/// draws those lines in the style's color. Keep one per text across frames: it holds the two caches of a text node, so that the same
/// content, style, and width allocate nothing.
/// </summary>
public sealed class TextLayout
{
    /// <summary>
    /// Initializes a new instance of the <see cref="TextLayout"/> class.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="style">The style.</param>
    /// <exception cref="ArgumentOutOfRangeException">The style's size or line height is out of its range.</exception>
    /// <exception cref="ArgumentException">The style's language is the default value.</exception>
    public TextLayout(string text, TextStyle style)
    {
        ArgumentNullException.ThrowIfNull(text);
        TextStyle.Validate(in style, nameof(style));
        Leaf = new TextLeaf(in style);
        _ = Leaf.SetContent(text);
    }

    /// <summary>
    /// Gets the text and its caches.
    /// </summary>
    internal TextLeaf Leaf { get; }

    /// <summary>
    /// Gets or sets a value indicating whether the lines of the current text and style are laid out, which drawing needs.
    /// </summary>
    internal bool Laid { get; set; }

    /// <summary>Gets or sets where the text was drawn last, or <see langword="null"/> before it is drawn.</summary>
    internal PlacedLine? Placed { get; set; }

    /// <summary>
    /// Gets or sets the width <c>DrawingContext.LayoutText</c> last broke the lines at: a change of the fonts since lays the text
    /// out again at it before it is drawn (design §4.5, "フォントを持つ物と、閉じた後も安全な形").
    /// </summary>
    internal float LaidWidth { get; set; }

    /// <summary>
    /// Replaces the text; a text equal to the one there changes nothing. Lay it out again before drawing it.
    /// </summary>
    /// <param name="text">The text.</param>
    public void SetText(ReadOnlySpan<char> text)
    {
        if (Leaf.SetContent(text))
        {
            Laid = false;
        }
    }

    /// <summary>
    /// Sets where each line is placed in the lines' box that <see cref="DrawingContext.LayoutText"/> returns, as wide as the
    /// widest line (design §4.12, "A draw function"): Start and End change places in text that runs right to left. The draw
    /// function places the box itself. The lines need not be laid out again; the default is <see cref="TextAlignment.Start"/>,
    /// left to right.
    /// </summary>
    /// <param name="alignment">The alignment.</param>
    /// <param name="direction">The direction the text runs in.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="alignment"/> is not a value of <see cref="TextAlignment"/>, or
    /// <paramref name="direction"/> is not a value of <see cref="Direction"/>.</exception>
    public void SetAlignment(TextAlignment alignment, Direction direction)
    {
        if ((uint)alignment > (uint)TextAlignment.Justify)
        {
            throw new ArgumentOutOfRangeException(nameof(alignment), alignment, "The alignment is a value of TextAlignment.");
        }

        if ((uint)direction > (uint)Direction.Rtl)
        {
            throw new ArgumentOutOfRangeException(nameof(direction), direction, "The direction is a value of Direction.");
        }

        _ = Leaf.SetPlacement(alignment, direction == Direction.Rtl);
    }

    /// <summary>
    /// Sets what decides the direction each paragraph is read in (design §4.2), as a text node's <c>ReadingOrder</c> does; the
    /// layout's direction is <see cref="SetAlignment"/>'s. The default is <see cref="TextReadingOrder.Content"/>. Lay the text out
    /// again before drawing it when the value is new.
    /// </summary>
    /// <param name="value">What decides the direction.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="value"/> is not a value of <see cref="TextReadingOrder"/>.
    /// </exception>
    public void SetReadingOrder(TextReadingOrder value)
    {
        if ((uint)value > (uint)TextReadingOrder.Layout)
        {
            throw new ArgumentOutOfRangeException(nameof(value), value, "The reading order is a value of TextReadingOrder.");
        }

        if (Leaf.SetReadingOrder(value))
        {
            Laid = false;
        }
    }

    /// <summary>
    /// Sets how the lines that <see cref="DrawingContext.LayoutText"/> lays out are cut with an ellipsis, "…", at the width given there
    /// (design §4.13, "A draw function"), as a text node's are: at most <paramref name="maxLines"/> lines, one line unwrapped. The
    /// direction is <see cref="SetAlignment"/>'s alone. The default is <see cref="TextTrimming.None"/>; a new value is laid out
    /// again at the next <see cref="DrawingContext.LayoutText"/>, from the text shaped once.
    /// </summary>
    /// <param name="trimming">Where the text is cut.</param>
    /// <param name="maxLines">The most lines shown, 1 or more; more than 1 only with <see cref="TextTrimming.End"/> (or
    /// <see cref="TextTrimming.None"/>).</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="trimming"/> is not a value of <see cref="TextTrimming"/>, or
    /// <paramref name="maxLines"/> is less than 1.</exception>
    /// <exception cref="ArgumentException"><paramref name="trimming"/> is <see cref="TextTrimming.Start"/> or
    /// <see cref="TextTrimming.Middle"/>, and <paramref name="maxLines"/> is more than 1.</exception>
    public void SetTrimming(TextTrimming trimming, int maxLines)
    {
        if ((uint)trimming > (uint)TextTrimming.Middle)
        {
            throw new ArgumentOutOfRangeException(nameof(trimming), trimming, "The trimming is a value of TextTrimming.");
        }

        ArgumentOutOfRangeException.ThrowIfLessThan(maxLines, 1);
        if (maxLines > 1 && trimming is TextTrimming.Start or TextTrimming.Middle)
        {
            throw new ArgumentException("A text trimmed at its start or in its middle shows one line.", nameof(maxLines));
        }

        _ = Leaf.SetTrimming(trimming, maxLines);
    }

    /// <summary>
    /// Gets a value indicating whether the lines the last <see cref="DrawingContext.LayoutText"/> laid out were trimmed (design
    /// §4.13): an ellipsis was drawn, or nothing for a width narrower than it.
    /// </summary>
    public bool IsTrimmed => Leaf.IsTrimmed;

    /// <summary>
    /// Replaces the style; a style equal to the one there changes nothing. A style whose font, size, language, or line height
    /// differs is laid out again before it is drawn; one whose color or shadows alone differ keeps its lines and their caches, and is
    /// drawn in the new color with the new shadows.
    /// </summary>
    /// <param name="style">The style.</param>
    /// <exception cref="ArgumentOutOfRangeException">The size or the line height is out of its range.</exception>
    /// <exception cref="ArgumentException">The language is the default value.</exception>
    public void SetStyle(TextStyle style)
    {
        TextStyle.Validate(in style, nameof(style));
        if (Leaf.SetStyle(in style) == TextStyleChange.Layout)
        {
            Laid = false;
        }
    }
}
