using XylemUI.RecordTextSwitches.Core;

namespace XylemUI;

/// <summary>
/// Which part of a text field's text runs a node of the accessibility tree is (design §4.4.1, "The shape P02g2 adds").
/// </summary>
internal enum TextRunPart : byte
{
    /// <summary>Not a part of text runs.</summary>
    None,

    /// <summary>The container of the runs, AccessKit's <c>GenericContainer</c>, in the box of the field's text leaf.</summary>
    Container,

    /// <summary>A run, AccessKit's <c>TextRun</c>.</summary>
    Run,
}

/// <summary>
/// A selection in a field's text runs, AccessKit's <c>text_selection</c>: each end the id of a run and a character in it.
/// </summary>
/// <param name="Anchor">The run of the selection's anchor.</param>
/// <param name="AnchorCharacter">The anchor's character in its run.</param>
/// <param name="Focus">The run of the selection's focus, the caret.</param>
/// <param name="FocusCharacter">The focus's character in its run.</param>
internal readonly record struct TextRunSelection(AccessibilityNodeId Anchor, int AnchorCharacter, AccessibilityNodeId Focus, int FocusCharacter)
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "TextRunSelection";
        }

        var text = RecordText.Begin("TextRunSelection");
        return RecordText.End(text, PrintMembers(text));
    }
}

/// <summary>
/// The text runs of a text field's node (design §4.4.1, "The shape P02g2 adds"): the container node, the run nodes in the text's
/// order, the runs they show, and the selection. It keeps a copy of the text and the layout's figures the runs were built from, so that
/// a move of the caret alone builds nothing.
/// </summary>
/// <param name="container">The container's node.</param>
internal sealed class AccessibilityTextRuns(AccessibilityNode container)
{
    private char[] _text = [];
    private int _length = -1;
    private float _width;
    private int _lines;
    private TextStyleKey _style;
    private Edges _edges;
    private bool _hidden;
    private int[] _hashes = [];
    private int[] _built = [];

    /// <summary>
    /// Gets the container's node, whose children are the run nodes.
    /// </summary>
    public AccessibilityNode Container { get; } = container;

    /// <summary>
    /// Gets the run nodes, in the text's order: the run node at an index shows the run of <see cref="Builder"/> at that index.
    /// </summary>
    public List<AccessibilityNode> Nodes { get; } = [];

    /// <summary>
    /// Gets the runs.
    /// </summary>
    public TextRuns Builder { get; } = new();

    /// <summary>
    /// Gets or sets the selection, as the field's node gives it.
    /// </summary>
    public TextRunSelection Selection { get; set; }

    /// <summary>
    /// Gets the hashes of the runs built last, which <see cref="NewHashes"/> sized.
    /// </summary>
    public Span<int> Hashes => _built.AsSpan(0, Builder.Count);

    /// <summary>
    /// Returns whether a leaf shows another text or layout than the runs were built from.
    /// </summary>
    /// <param name="leaf">The field's text leaf.</param>
    /// <param name="masked">The bullets that stand for a password field's text; <see langword="null"/> for another field.</param>
    /// <returns><see langword="true"/> when the runs are to be built again.</returns>
    public bool Differs(TextLeaf leaf, string? masked) =>
        _length != (masked?.Length ?? leaf.Length)
        || _hidden != masked is not null
        || _width != leaf.ContentWidth
        || _lines != LinesOf(leaf)
        || _style != leaf.Style
        || _edges != leaf.PaddingBorder
        || !(masked is null ? leaf.Text : masked.AsSpan()).SequenceEqual(_text.AsSpan(0, _length));

    /// <summary>
    /// Keeps what the runs were built from.
    /// </summary>
    /// <param name="leaf">The field's text leaf.</param>
    /// <param name="masked">The bullets that stand for a password field's text; <see langword="null"/> for another field.</param>
    public void Remember(TextLeaf leaf, string? masked)
    {
        ReadOnlySpan<char> text = masked is null ? leaf.Text : masked.AsSpan();
        if (_text.Length < text.Length)
        {
            _text = new char[Math.Max(text.Length, _text.Length * 2)];
        }

        text.CopyTo(_text);
        _length = text.Length;
        _hidden = masked is not null;
        _width = leaf.ContentWidth;
        _lines = LinesOf(leaf);
        _style = leaf.Style;
        _edges = leaf.PaddingBorder;
    }

    /// <summary>
    /// Sizes the hashes of the runs built for a number of runs.
    /// </summary>
    /// <param name="count">The number of runs built.</param>
    public void NewHashes(int count)
    {
        if (_built.Length < count)
        {
            _built = new int[Math.Max(count, _built.Length * 2)];
        }
    }

    /// <summary>
    /// Returns the hash of the run a run node showed before this build.
    /// </summary>
    /// <param name="index">The node's index before the build.</param>
    /// <returns>The hash.</returns>
    public int OldHash(int index) => _hashes[index];

    /// <summary>
    /// Keeps the hashes of the runs built as the ones the nodes show.
    /// </summary>
    public void KeepHashes()
    {
        int count = Builder.Count;
        if (_hashes.Length < count)
        {
            _hashes = new int[Math.Max(count, _hashes.Length * 2)];
        }

        _built.AsSpan(0, count).CopyTo(_hashes);
    }

    /// <summary>
    /// Returns the place in the shown text of a character of a run node.
    /// </summary>
    /// <param name="run">The run node's id.</param>
    /// <param name="character">The character in the run; the run's character count is its end.</param>
    /// <returns>The place, in UTF-16 code units; -1 for an id or a character the runs do not hold.</returns>
    public int OffsetOf(AccessibilityNodeId run, int character)
    {
        for (int i = 0; i < Nodes.Count; i++)
        {
            if (Nodes[i].Id == run)
            {
                return Builder.OffsetOf(i, character);
            }
        }

        return -1;
    }

    private static int LinesOf(TextLeaf leaf) => TextCaret.CommittedLayout(leaf) is { } layout ? layout.Lines.Length : -1;
}
