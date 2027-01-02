using XylemUI.RecordTextSwitches.Primitives;
using XylemUI.Text;
using static XylemUI.Elements;

namespace XylemUI.Primitives;

/// <summary>
/// How a document's view draws its blocks (design §13.1, "見た目の口"), which the app or the theme gives through
/// <see cref="DocumentViewOptions.Look"/>.
/// </summary>
public sealed record DocumentLook
{
    private static readonly SpanStyle Bold = new(Font: FontRequest.Default with { Weight = FontWeight.Bold });

    private static readonly SpanStyle Underlined = new(Decoration: new TextDecoration(DecorationLines.Underline));

    /// <summary>
    /// Gets the look with no colors, sizes, or fonts of its own: headings and header cells bold, no gaps, code in the text's font,
    /// quotes with no frame, and rules as empty boxes. The marks of the runs are drawn over any look.
    /// </summary>
    public static DocumentLook Plain { get; } = new();

    /// <summary>
    /// Gets the space between two blocks, and between two blocks in a list's item or a quote.
    /// </summary>
    public float BlockGap { get; init; }

    /// <summary>
    /// Gets the style of a heading's text by its level, from 1 to 6.
    /// </summary>
    public Func<int, SpanStyle> Heading { get; init; } = static _ => Bold;

    /// <summary>
    /// Gets the style of a run of code, which the strong and emphasized marks lay over.
    /// </summary>
    public SpanStyle Code { get; init; }

    /// <summary>
    /// Gets the style of a block of code's text.
    /// </summary>
    public SpanStyle CodeBlock { get; init; }

    /// <summary>
    /// Gets what draws a quote around its blocks' column; the plain look gives the column itself.
    /// </summary>
    public Func<Element, Element> Quote { get; init; } = static blocks => blocks;

    /// <summary>
    /// Gets what draws a rule; the plain look gives an empty box.
    /// </summary>
    public Func<Element> Rule { get; init; } = static () => Box();

    /// <summary>
    /// Gets the space between the cells of a table, across and down.
    /// </summary>
    public float CellGap { get; init; }

    /// <summary>
    /// Gets the style of a table's header cells.
    /// </summary>
    public SpanStyle HeaderCell { get; init; } = Bold;

    /// <summary>
    /// Gets the style of a link's text; the plain look underlines it and keeps the color of the text around it.
    /// </summary>
    public SpanStyle Link { get; init; } = Underlined;

    /// <summary>
    /// Gets the ring around a link that has the focus from the keys, drawn around each piece of a line the link is on (design §13.1,
    /// "文書の表示", "フォーカスの輪"); <see langword="null"/>, the plain look's, draws it in the link's text color, 2 wide.
    /// </summary>
    public InnerRing? LinkFocus { get; init; }

    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "DocumentLook";
        }

        var text = RecordText.Begin("DocumentLook");
        return RecordText.End(text, PrintMembers(text));
    }
}
