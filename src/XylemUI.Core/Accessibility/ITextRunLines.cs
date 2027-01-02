namespace XylemUI;

/// <summary>
/// The lines of a field that lays out the lines it shows alone and so has no text leaf of its whole text (design §13.1, "コードの欄"):
/// what the accessibility tree makes the field's text runs from in place of a leaf (design §4.4.1, "The shape P02g2 adds"). It gives
/// all lines of a short text, and of a long one some lines around those on the screen and around the caret. Lines are counted from the
/// first it gives.
/// </summary>
internal interface ITextRunLines
{
    /// <summary>
    /// Gets the text of the lines given, their line breaks included.
    /// </summary>
    ReadOnlySpan<char> Text { get; }

    /// <summary>
    /// Gets where each line starts in <see cref="Text"/>; an empty last line starts at its end.
    /// </summary>
    ReadOnlySpan<int> Starts { get; }

    /// <summary>
    /// Gets how many line heights each line is below the first: more than its number after a line that stands for lines left out.
    /// </summary>
    ReadOnlySpan<int> Rows { get; }

    /// <summary>
    /// Gets the part of <see cref="Text"/> that the last step wrote and where the part it replaced ended, when the step gave other
    /// lines of the same text; <see langword="null"/> when the text may have changed anywhere. A repeated line is then not taken for
    /// another, so that the runs of the lines that stay keep their nodes.
    /// </summary>
    (int Start, int End, int ReplacedEnd)? Step { get; }

    /// <summary>
    /// Gets a number that changes when the text's style or its fonts do: the characters are then placed again.
    /// </summary>
    int Looks { get; }

    /// <summary>
    /// Gets the height of each line; 0 before the first layout.
    /// </summary>
    float LineHeight { get; }

    /// <summary>
    /// Gets the node that scrolls with the lines, and the box of the lines given from its top left.
    /// </summary>
    (NodeHandle Node, Rect Box) Place { get; }

    /// <summary>
    /// Gets the first and the last line on the screen, whose characters can be placed; the last is before the first when there is none.
    /// </summary>
    (int First, int Last) Laid { get; }

    /// <summary>
    /// Takes one step to the lines to give now: a change of the text first, and then lines left out or added at one place.
    /// </summary>
    /// <returns><see langword="true"/> when another step is to follow, after the runs of this one are built.</returns>
    bool Advance();

    /// <summary>
    /// Writes where characters of a line on the screen start, from the line's left, and how wide they are: each reaches to the next,
    /// but in a line with something right to left.
    /// </summary>
    /// <param name="line">The line.</param>
    /// <param name="offsets">The characters' places from the line's start, in order.</param>
    /// <param name="end">Where the last character ends.</param>
    /// <param name="positions">Where each character's left goes: NaN for one with no glyph in a line with something right to left.</param>
    /// <param name="widths">Where each character's width goes.</param>
    void PlaceCharacters(int line, ReadOnlySpan<int> offsets, int end, Span<float> positions, Span<float> widths);

    /// <summary>
    /// Scrolls to a line, as assistive technology's ScrollIntoView of a part of the text asks.
    /// </summary>
    /// <param name="line">The line.</param>
    void ScrollTo(int line);
}
