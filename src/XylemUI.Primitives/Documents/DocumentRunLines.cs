using System.Text;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.Primitives;

/// <summary>
/// The whole text of a document as lines of text runs, from the document's blocks and not from the blocks made, so that assistive
/// technology reads all of a long document (PR #2290's prototype for the owner's decision on Issue #1999, "文字だけ全部渡す"). Each
/// top block is a line, each line of a code block too; no character has a place, since the blocks far from the view are not laid out.
/// </summary>
/// <param name="document">The document.</param>
internal sealed class DocumentRunLines(Document document) : ITextRunLines
{
    private const float Height = 20;
    private string _text = string.Empty;
    private int[] _starts = [0];
    private int[] _rows = [0];
    private int _version = -1;

    /// <summary>
    /// Gets or sets the view's node, which scrolls with the lines.
    /// </summary>
    public Element View { get; set; }

    /// <inheritdoc/>
    public ReadOnlySpan<char> Text => _text;

    /// <inheritdoc/>
    public ReadOnlySpan<int> Starts => _starts;

    /// <inheritdoc/>
    public ReadOnlySpan<int> Rows => _rows;

    /// <inheritdoc/>
    public (int Start, int End, int ReplacedEnd)? Step => null;

    /// <inheritdoc/>
    public int Looks => 0;

    /// <inheritdoc/>
    public float LineHeight => Height;

    /// <inheritdoc/>
    public (NodeHandle Node, Rect Box) Place =>
        (View.Node, new Rect(0, 0, View.Tree is { } tree ? tree.Nodes.GetRef(View.Node).Layout.Rect.Width : 0, _rows.Length * Height));

    /// <inheritdoc/>
    public (int First, int Last) Laid => (0, -1);

    /// <inheritdoc/>
    public bool Advance()
    {
        if (_version == document.Version.Get())
        {
            return false;
        }

        _version = document.Version.Get();
        var text = new StringBuilder();
        foreach (Block block in document.Blocks)
        {
            if (text.Length > 0)
            {
                _ = text.Append('\n');
            }

            Write(text, block);
        }

        _text = text.ToString();
        var starts = new List<int> { 0 };
        for (int i = 0; i < _text.Length; i++)
        {
            if (_text[i] == '\n')
            {
                starts.Add(i + 1);
            }
        }

        _starts = [.. starts];
        _rows = [.. Enumerable.Range(0, _starts.Length)];
        return false;
    }

    /// <inheritdoc/>
    public void PlaceCharacters(int line, ReadOnlySpan<int> offsets, int end, Span<float> positions, Span<float> widths) { }

    /// <inheritdoc/>
    public void ScrollTo(int line) { }

    // A block's text, its blocks in it one line each.
    private static void Write(StringBuilder text, Block block)
    {
        switch (block)
        {
            case ParagraphBlock paragraph:
                _ = text.Append(paragraph.Text.Text);
                break;
            case HeadingBlock heading:
                _ = text.Append(heading.Text.Text);
                break;
            case CodeBlock code:
                _ = text.Append(code.Text.TrimEnd('\n'));
                break;
            case QuoteBlock quote:
                WriteAll(text, quote.Blocks);
                break;
            case ListBlock list:
                for (int i = 0; i < list.Items.Count; i++)
                {
                    if (i > 0)
                    {
                        _ = text.Append('\n');
                    }

                    WriteAll(text, list.Items[i].Blocks);
                }

                break;
            default:
                break;
        }
    }

    private static void WriteAll(StringBuilder text, IReadOnlyList<Block> blocks)
    {
        for (int i = 0; i < blocks.Count; i++)
        {
            if (i > 0)
            {
                _ = text.Append('\n');
            }

            Write(text, blocks[i]);
        }
    }
}
