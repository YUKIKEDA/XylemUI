using XylemUI.RecordTextSwitches.Core;
using XylemUI.Text;
using XylemUI.Text.LineBreak;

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

    /// <summary>A group of runs under the container, AccessKit's <c>GenericContainer</c>, whose box moves with the lines above it.</summary>
    Group,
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
/// The text runs of a text field's node (design §4.4.1, "The shape P02g2 adds"): the container node, the groups under it in a long
/// text, the run nodes in the text's order, the runs they show, and the selection. It keeps a copy of the text, its fonts, and the
/// layout's figures the runs were built from, so that a move of the caret alone builds nothing, and an edit only the runs of the
/// paragraphs it changed.
/// </summary>
/// <param name="container">The container's node.</param>
internal sealed class AccessibilityTextRuns(AccessibilityNode container)
{
    /// <summary>
    /// The number of runs a group is made with; one that gets more than twice as many is cut. A field has no groups until it has more
    /// than twice as many runs, so that a short one sends no node for them. A line added or taken away above sends a node for each
    /// group below it and not for each line; design §4.4.1 has the times with groups of this size and with none.
    /// </summary>
    public const int GroupSize = 100;

    // The most nodes of runs taken away that are kept for runs added: those of a page of very long lines.
    private const int MostSpares = 2_000;

    // The nodes of runs taken away, for the next runs added: a caret that moves down very long lines takes a line away and adds one.
    private readonly List<AccessibilityNode> _spares = [];
    private char[] _text = [];
    private int _length = -1;
    private FontRun[] _fonts = [];
    private RunStyle[] _styles = [];
    private int _fontCount;
    private int _fontGeneration;
    private float _width;
    private int _lines;
    private TextStyleKey _style;
    private Edges _edges;
    private TextAlignment _alignment;
    private bool _rightToLeft;
    private bool _hidden;
    private Rect _box;
    private int _looks;

    // How far the last line was below the first, in lines: it moves with the number of lines left out between.
    private int _lastRow;

    /// <summary>
    /// Gets the container's node, whose children are the groups, or the runs when there are none.
    /// </summary>
    public AccessibilityNode Container { get; } = container;

    /// <summary>
    /// Gets the run nodes, in the text's order: the run node at an index shows the run of <see cref="Builder"/> at that index.
    /// </summary>
    public List<AccessibilityNode> Nodes { get; } = [];

    /// <summary>
    /// Gets the groups' nodes, in the text's order; empty while the runs are the container's own children. Each has one run or
    /// more, from its <see cref="AccessibilityNode.TextRunIndex"/> to the next group's.
    /// </summary>
    public List<AccessibilityNode> Groups { get; } = [];

    /// <summary>
    /// Gets or sets a value indicating whether a group is as wide as its own runs, and not as the container. The container of a field
    /// that gives lines (<see cref="ITextRunLines"/>) grows with each character of the widest one, which would send every group.
    /// </summary>
    public bool OwnWidths { get; set; }

    /// <summary>
    /// Gets the runs.
    /// </summary>
    public TextRuns Builder { get; } = new();

    /// <summary>
    /// Gets or sets the selection, as the field's node gives it.
    /// </summary>
    public TextRunSelection Selection { get; set; }

    /// <summary>
    /// Keeps the node of a run taken away, for a run added later (<see cref="MakeRun"/>).
    /// </summary>
    /// <param name="run">The node, which the tree holds no more.</param>
    public void Spare(AccessibilityNode run)
    {
        if (_spares.Count < MostSpares)
        {
            _spares.Add(run);
        }
    }

    /// <summary>
    /// Returns a node for a run added: one kept, with nothing of what it held, or a new one.
    /// </summary>
    /// <param name="id">The node's id, which no node had.</param>
    /// <returns>The node.</returns>
    public AccessibilityNode MakeRun(AccessibilityNodeId id)
    {
        if (_spares.Count == 0)
        {
            return new AccessibilityNode(id, Container.Node) { TextPart = TextRunPart.Run };
        }

        AccessibilityNode run = _spares[^1];
        _spares.RemoveAt(_spares.Count - 1);
        run.Renew(id);
        run.TextPart = TextRunPart.Run;
        return run;
    }

    /// <summary>
    /// Returns whether a leaf shows another text or layout than the runs were built from. The fonts are compared only for a leaf with
    /// ranges: only a decoration changes them and leaves the text and the style (design §13.1).
    /// </summary>
    /// <param name="leaf">The field's text leaf.</param>
    /// <param name="masked">The bullets that stand for a password field's text; <see langword="null"/> for another field.</param>
    /// <param name="box">The box of the field's container, which a password field's runs take.</param>
    /// <returns><see langword="true"/> when the runs are to be built again.</returns>
    public bool Differs(TextLeaf leaf, string? masked, Rect box) =>
        _length != (masked?.Length ?? leaf.Length)
        || _lines != LinesOf(leaf)
        || PlacedOtherwise(leaf, masked is not null)
        || (masked is not null && _box != box)
        || !(masked is null ? leaf.Text : masked.AsSpan()).SequenceEqual(_text.AsSpan(0, _length))
        || (leaf.Ranges is not null && masked is null && FontsDiffer(leaf));

    /// <summary>
    /// Builds the runs from a leaf, and keeps what they were built from. When its text or fonts changed and nothing else did, the runs
    /// of the paragraphs that the change can reach are built and the others kept.
    /// </summary>
    /// <param name="leaf">The field's text leaf.</param>
    /// <param name="masked">The bullets that stand for a password field's text; <see langword="null"/> for another field.</param>
    /// <param name="box">The box of the field's container, which a password field's runs take.</param>
    public void Build(TextLeaf leaf, string? masked, Rect box)
    {
        int lines = LinesOf(leaf);
        if (masked is not null)
        {
            Builder.BuildMasked(masked, new Rect(0, 0, box.Width, box.Height));
        }
        else if (_length <= 0 || leaf.Length == 0 || _lines <= 0 || lines <= 0 || PlacedOtherwise(leaf, hidden: false))
        {
            Builder.Build(leaf, words: true);
        }
        else
        {
            (int start, int end) = Reach(leaf);
            Builder.Build(leaf, words: true, start, end, _length - (leaf.Length - end));
        }

        ReadOnlySpan<char> text = masked is null ? leaf.Text : masked.AsSpan();
        Keep(text, ref _text);
        _length = text.Length;
        ShapingResult? shaped = masked is null ? leaf.Shaped?.Result : null;
        ReadOnlySpan<FontRun> fonts = shaped is null ? default : shaped.Runs;
        Keep(fonts, ref _fonts);
        Keep(shaped is null ? default : shaped.Styles, ref _styles);
        _fontCount = fonts.Length;
        _fontGeneration = leaf.Shaped?.FontGeneration ?? 0;
        _hidden = masked is not null;
        _box = box;
        _width = leaf.ContentWidth;
        _lines = lines;
        _style = leaf.Style;
        _edges = leaf.PaddingBorder;
        _alignment = leaf.Alignment;
        _rightToLeft = leaf.RightToLeft;
    }

    /// <summary>
    /// Builds the runs that differ from those built last from a field's lines, and keeps a copy of their text.
    /// </summary>
    /// <param name="lines">The lines, after a step.</param>
    /// <returns>Whether runs were built.</returns>
    public bool Build(ITextRunLines lines)
    {
        ReadOnlySpan<char> text = lines.Text;
        (int start, int end, int replacedEnd) = (0, text.Length, Math.Max(_length, 0));
        if (_length > 0 && !text.IsEmpty && _looks == lines.Looks)
        {
            if (lines.Step is { } step)
            {
                (start, end, replacedEnd) = step;
            }
            else
            {
                ReadOnlySpan<char> was = _text.AsSpan(0, _length);
                int same = text.CommonPrefixLength(was);
                if (same < text.Length || same < _length)
                {
                    (start, end) = Paragraphs(text, was, same, Math.Min(SameAtTheEnd(text, was), Math.Min(text.Length, was.Length) - same));
                    replacedEnd = _length - (text.Length - end);
                }
                else if (_lastRow != lines.Rows[^1])
                {
                    // The text changed among the lines left out alone: no run is made again, and those after them move.
                    (end, replacedEnd) = (0, 0);
                }
                else
                {
                    return false;
                }
            }
        }
        else if (_length == 0 && text.IsEmpty && _looks == lines.Looks)
        {
            return false;
        }

        Builder.Build(text, lines.Starts, lines.Rows, start, end, replacedEnd, lines.LineHeight);
        Keep(text, ref _text);
        _length = text.Length;
        _looks = lines.Looks;
        _lastRow = lines.Rows[^1];
        return true;
    }

    /// <summary>
    /// Returns the index of the group that holds a run.
    /// </summary>
    /// <param name="run">The run's index.</param>
    /// <returns>The group's index in <see cref="Groups"/>: the last that starts at the run or before it.</returns>
    public int GroupOf(int run)
    {
        int low = 0;
        int high = Groups.Count - 1;
        while (low < high)
        {
            int middle = (low + high + 1) / 2;
            if (Groups[middle].TextRunIndex <= run)
            {
                low = middle;
            }
            else
            {
                high = middle - 1;
            }
        }

        return low;
    }

    /// <summary>
    /// Returns the end of a group's runs.
    /// </summary>
    /// <param name="group">The group's index in <see cref="Groups"/>.</param>
    /// <returns>The index after that of its last run.</returns>
    public int EndOf(int group) => group + 1 < Groups.Count ? Groups[group + 1].TextRunIndex : Nodes.Count;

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

    // The part of the leaf's text whose runs can differ from those built last: the paragraphs with a character that changed, and those
    // of a font run that is of another font, style, or script than before. A paragraph ends after a line feed: no character, word, or line goes over one.
    private (int Start, int End) Reach(TextLeaf leaf)
    {
        ReadOnlySpan<char> text = leaf.Text;
        ReadOnlySpan<char> was = _text.AsSpan(0, _length);
        ShapingResult shaped = leaf.Shaped!.Result!;
        ReadOnlySpan<FontRun> fonts = shaped.Runs;
        ReadOnlySpan<RunStyle> styles = shaped.Styles;

        // The characters the same from the start, and from the end, each up to where the fonts are the same too.
        int same = text.CommonPrefixLength(was);
        int rest = SameAtTheEnd(text, was);
        int least = Math.Min(fonts.Length, _fontCount);
        int i = 0;
        while (i < least && fonts[i].Length == _fonts[i].Length && SameFont(fonts, styles, i, i))
        {
            i++;
        }

        if (i < least)
        {
            bool shapedAlike = SameFont(fonts, styles, i, i);
            same = Math.Min(same, fonts[i].Start + (shapedAlike ? Math.Min(fonts[i].Length, _fonts[i].Length) : 0));
        }

        int j = 1;
        while (j <= least && fonts[^j].Length == _fonts[_fontCount - j].Length && SameFont(fonts, styles, fonts.Length - j, _fontCount - j))
        {
            j++;
        }

        if (j <= least)
        {
            FontRun font = fonts[^j];
            FontRun old = _fonts[_fontCount - j];
            bool shapedAlike = SameFont(fonts, styles, fonts.Length - j, _fontCount - j);
            int after = text.Length - font.Start - font.Length;
            rest = Math.Min(rest, after + (shapedAlike ? Math.Min(font.Length, old.Length) : 0));
        }

        return Paragraphs(text, was, same, Math.Min(rest, Math.Min(text.Length, was.Length) - same));
    }

    // The paragraphs around the part of a text between the characters the same as before at its start and at its end.
    private static (int Start, int End) Paragraphs(ReadOnlySpan<char> text, ReadOnlySpan<char> was, int same, int rest)
    {
        int end = text.Length - rest;
        int feed = text[end..].IndexOf('\n');
        int start = text[..same].LastIndexOf('\n') + 1;

        // After a last line feed is only the empty run, which has no character to build from: the part starts a paragraph before it.
        if (start > 0 && (start == text.Length || start == was.Length))
        {
            start = text[..(start - 1)].LastIndexOf('\n') + 1;
        }

        return (start, feed < 0 ? text.Length : end + feed + 1);
    }

    private bool SameFont(ReadOnlySpan<FontRun> fonts, ReadOnlySpan<RunStyle> styles, int index, int was) =>
        ReferenceEquals(fonts[index].Font, _fonts[was].Font)
        && fonts[index].Scale == _fonts[was].Scale
        && fonts[index].Script == _fonts[was].Script
        && fonts[index].Bidi == _fonts[was].Bidi
        && styles[index] == _styles[was];

    private bool FontsDiffer(TextLeaf leaf)
    {
        if (leaf.Shaped?.Result is not { } shaped)
        {
            return _fontCount != 0;
        }

        ReadOnlySpan<FontRun> fonts = shaped.Runs;
        if (fonts.Length != _fontCount)
        {
            return true;
        }

        for (int i = 0; i < fonts.Length; i++)
        {
            if (fonts[i].Length != _fonts[i].Length || !SameFont(fonts, shaped.Styles, i, i))
            {
                return true;
            }
        }

        return false;
    }

    // Whether something other than the text places the glyphs otherwise than in the last build.
    private bool PlacedOtherwise(TextLeaf leaf, bool hidden) =>
        _hidden != hidden
        || _width != leaf.ContentWidth
        || _style != leaf.Style
        || _edges != leaf.PaddingBorder
        || _alignment != leaf.Alignment
        || _rightToLeft != leaf.RightToLeft
        || _fontGeneration != (leaf.Shaped?.FontGeneration ?? 0);

    // The number of characters two texts have the same at their ends, compared a block at a time.
    private static int SameAtTheEnd(ReadOnlySpan<char> text, ReadOnlySpan<char> was)
    {
        const int Block = 64;
        int most = Math.Min(text.Length, was.Length);
        int count = 0;
        while (count + Block <= most && text.Slice(text.Length - count - Block, Block).SequenceEqual(was.Slice(was.Length - count - Block, Block)))
        {
            count += Block;
        }

        while (count < most && text[text.Length - count - 1] == was[was.Length - count - 1])
        {
            count++;
        }

        return count;
    }

    private static void Keep<T>(ReadOnlySpan<T> values, ref T[] kept)
    {
        if (kept.Length < values.Length)
        {
            kept = new T[Math.Max(values.Length, kept.Length * 2)];
        }

        values.CopyTo(kept);
    }

    private static int LinesOf(TextLeaf leaf) => TextCaret.CommittedLayout(leaf) is { } layout ? layout.Lines.Length : -1;
}
