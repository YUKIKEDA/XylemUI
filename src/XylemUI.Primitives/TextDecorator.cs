namespace XylemUI.Primitives;

/// <summary>
/// Computes the decorations of a text field from its committed text (design §13.1, "文字の入力の組", "飾りの口"): the looks of ranges
/// of the text (a mention's color) and text that is only shown (a mask's prompt characters). The field calls it on the UI thread
/// when it writes its text for the layout, after each edit and whenever a signal the decorator read changes; while the input method
/// composes, it passes the text committed before the composition and moves the decorations past the text being composed.
/// </summary>
/// <param name="text">The field's committed text.</param>
/// <param name="ranges">The field's atomic ranges (<see cref="TextEditing.AtomicRanges"/>), in order; empty for a field with none.</param>
/// <param name="writer">What the decorations are written to.</param>
public delegate void TextDecorator(string text, IReadOnlyList<AtomicRange> ranges, ref TextDecorationWriter writer);

/// <summary>
/// What a <see cref="TextDecorator"/> writes a text field's decorations to (design §13.1, "文字の入力の組", "飾りの口"). A range given
/// a look more than once takes the fields of the later look over the earlier one's, as a span inside another does (design §4.8).
/// </summary>
public ref struct TextDecorationWriter
{
    private readonly TextDecorations? _decorations;
    private readonly int _length;

    /// <summary>
    /// Initializes a new instance of the <see cref="TextDecorationWriter"/> struct.
    /// </summary>
    /// <param name="decorations">Where the decorations go.</param>
    /// <param name="length">The length of the text decorated.</param>
    internal TextDecorationWriter(TextDecorations decorations, int length)
    {
        _decorations = decorations;
        _length = length;
    }

    /// <summary>
    /// Gives a range of the text a look (design §4.8's <see cref="SpanStyle"/>). A range of length 0 gives nothing.
    /// </summary>
    /// <param name="start">The range's start, in UTF-16 code units of the text.</param>
    /// <param name="length">The range's length.</param>
    /// <param name="style">The look.</param>
    /// <exception cref="ArgumentOutOfRangeException">The range is not inside the text.</exception>
    /// <exception cref="InvalidOperationException">The writer is not one a field gave.</exception>
    public readonly void Style(int start, int length, in SpanStyle style)
    {
        TextDecorations decorations = Decorations();
        if (start < 0 || length < 0 || start > _length - length)
        {
            throw new ArgumentOutOfRangeException(nameof(start), "The range of a decoration is inside the text.");
        }

        if (length > 0)
        {
            decorations.AddStyle(start, length, in style);
        }
    }

    /// <summary>
    /// Shows text at a position of the field's text that is not part of it: the caret, the selection, the hit test, the input method,
    /// and assistive technology do not see it, and the caret at the position is drawn before it. A selection draws over the ghosts
    /// at its start and inside it, not over the ones at its end, and a copy leaves them out. Empty text shows nothing.
    /// </summary>
    /// <param name="index">The position, from 0 to the text's length, in UTF-16 code units.</param>
    /// <param name="text">The text shown.</param>
    /// <param name="style">Its look.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> is outside the text.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="text"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">The writer is not one a field gave.</exception>
    public readonly void Ghost(int index, string text, in SpanStyle style)
    {
        TextDecorations decorations = Decorations();
        ArgumentNullException.ThrowIfNull(text);
        if (index < 0 || index > _length)
        {
            throw new ArgumentOutOfRangeException(nameof(index), "The position of a ghost text is inside the text or at its end.");
        }

        if (text.Length > 0)
        {
            decorations.AddGhost(index, text, in style);
        }
    }

    private readonly TextDecorations Decorations() =>
        _decorations ?? throw new InvalidOperationException("A decoration writer is one a text field gives its decorator.");
}
