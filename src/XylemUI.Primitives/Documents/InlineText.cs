using XylemUI.RecordTextSwitches.Primitives;

namespace XylemUI.Primitives;

/// <summary>
/// The text of a block: one string, and the runs that mark ranges of it, flat and apart (design §13.1, "文書の形"). An image is one
/// U+FFFC in the text, with a run of one character that names it.
/// </summary>
public sealed class InlineText
{
    /// <summary>
    /// The character that stands for an image in the text: U+FFFC, the object replacement character.
    /// </summary>
    public const char ImageCharacter = '\uFFFC';

    private readonly InlineRun[] _runs;

    /// <summary>
    /// Initializes a new instance of the <see cref="InlineText"/> class, text with the runs that mark ranges of it.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="runs">The runs, in the order of the text, apart from one another; a range without a run has no marks.</param>
    /// <exception cref="ArgumentException">A run is empty, reaches outside the text, starts before the end of the one before it,
    /// names an image over a range that is not one U+FFFC, or has a style whose size is not finite and above 0 or whose font family
    /// is empty.</exception>
    public InlineText(string text, params ReadOnlySpan<InlineRun> runs)
    {
        ArgumentNullException.ThrowIfNull(text);
        int end = 0;
        foreach (InlineRun run in runs)
        {
            if (run.Length <= 0 || run.Start < end || run.Start > text.Length - run.Length)
            {
                throw new ArgumentException("The runs must be non-empty, inside the text, in its order, and apart.", nameof(runs));
            }

            if (run.Image is not null && (run.Length != 1 || text[run.Start] != ImageCharacter))
            {
                throw new ArgumentException("An image's run must be one U+FFFC.", nameof(runs));
            }

            if (run.Image is { } image && (!IsSize(image.Width) || !IsSize(image.Height)))
            {
                throw new ArgumentException("An image's width and height must be finite and above 0.", nameof(runs));
            }

            if (run.Style is { } style && ((style.Size is { } size && !(float.IsFinite(size) && size > 0)) || style.FontFamily is ""))
            {
                throw new ArgumentException("A run's size must be finite and above 0, and its font family not empty.", nameof(runs));
            }

            end = run.Start + run.Length;
        }

        Text = text;
        _runs = runs.ToArray();
    }

    /// <summary>
    /// Gets the text.
    /// </summary>
    public string Text { get; }

    /// <summary>
    /// Gets the runs, in the order of the text, apart from one another.
    /// </summary>
    public IReadOnlyList<InlineRun> Runs => _runs;

    /// <summary>
    /// Gets a value indicating whether a run of the text is a link.
    /// </summary>
    internal bool HasLinks
    {
        get
        {
            foreach (InlineRun run in _runs)
            {
                if (run.Link is not null)
                {
                    return true;
                }
            }

            return false;
        }
    }

    // Whether an image's width or height is none, or finite and above 0.
    private static bool IsSize(float? value) => value is not { } size || (float.IsFinite(size) && size > 0);
}

/// <summary>
/// A range of a block's text and what marks it.
/// </summary>
/// <param name="Start">The range's start, in UTF-16 units.</param>
/// <param name="Length">The range's length, in UTF-16 units.</param>
/// <param name="Marks">How the range is drawn.</param>
/// <param name="Link">The address the range links to; <see langword="null"/> when it links nowhere.</param>
/// <param name="Image">The image that the range's one U+FFFC stands for; <see langword="null"/> when it is no image.</param>
/// <param name="Style">The range's own color, background, size, and font family, over those of its marks and of the block;
/// <see langword="null"/> when it has none.</param>
public readonly record struct InlineRun(
    int Start,
    int Length,
    InlineMarks Marks,
    string? Link = null,
    InlineImage? Image = null,
    InlineStyle? Style = null
)
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "InlineRun";
        }

        var text = RecordText.Begin("InlineRun");
        return RecordText.End(text, PrintMembers(text));
    }
}

/// <summary>
/// A range's own look, which an editor of rich text sets (design §13.1, "文書の形"); each <see langword="null"/> value takes the look
/// around the range. It is laid over the look of the range's marks and of its block, a code run's included.
/// </summary>
/// <param name="Color">The text's color; <see langword="null"/> for the color around it.</param>
/// <param name="Background">The color behind the text; <see langword="null"/> for none of its own.</param>
/// <param name="Size">The font's size in logical pixels per em, finite and above 0; <see langword="null"/> for the size around it.</param>
/// <param name="FontFamily">The font's family, not empty; <see langword="null"/> for the family around it.</param>
public sealed record InlineStyle(Color? Color = null, Color? Background = null, float? Size = null, string? FontFamily = null)
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "InlineStyle";
        }

        var text = RecordText.Begin("InlineStyle");
        return RecordText.End(text, PrintMembers(text));
    }
}

/// <summary>
/// How a range of text is drawn.
/// </summary>
[Flags]
public enum InlineMarks : byte
{
    /// <summary>As the text around it.</summary>
    None = 0,

    /// <summary>Bold.</summary>
    Strong = 1,

    /// <summary>Italic.</summary>
    Emphasis = 2,

    /// <summary>With a line through it.</summary>
    Strikethrough = 4,

    /// <summary>Code, in the look's style of code.</summary>
    Code = 8,

    /// <summary>With a line under it.</summary>
    Underline = 16,
}

/// <summary>
/// An image in a block's text.
/// </summary>
/// <param name="Source">The image's address, as the source writes it.</param>
/// <param name="Alternative">The text that stands for the image when it does not show, and that a screen reader reads.</param>
/// <param name="Width">The width the source gives the image, in logical pixels, finite and above 0; <see langword="null"/> when it
/// gives none. It is the room the image takes in the text, also before the image has loaded.</param>
/// <param name="Height">The height the source gives the image, in logical pixels, finite and above 0; <see langword="null"/> when it
/// gives none.</param>
public sealed record InlineImage(string Source, string Alternative, float? Width = null, float? Height = null)
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "InlineImage";
        }

        var text = RecordText.Begin("InlineImage");
        return RecordText.End(text, PrintMembers(text));
    }
}

/// <summary>
/// A position in a document: a block that has text, or a cell of a table, and a UTF-16 offset in its text (design §13.1, "文書の形").
/// It stays where it was across edits of the other blocks, since a block keeps its <see cref="BlockId"/>.
/// </summary>
/// <param name="Block">The block.</param>
/// <param name="Offset">The offset in the block's text, in UTF-16 units.</param>
public readonly record struct DocumentPosition(BlockId Block, int Offset)
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "DocumentPosition";
        }

        var text = RecordText.Begin("DocumentPosition");
        return RecordText.End(text, PrintMembers(text));
    }
}
