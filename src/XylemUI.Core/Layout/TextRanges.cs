using XylemUI.RecordTextSwitches.Core;
using XylemUI.Text;

namespace XylemUI;

/// <summary>
/// A range of a text leaf with one layout: the fields of its <see cref="SpanStyle"/> that the shaping reads (design §4.8). Its
/// <see langword="null"/> fields take the leaf's <see cref="TextStyle"/>.
/// </summary>
/// <param name="Start">The code unit where the range starts.</param>
/// <param name="Length">The number of code units in the range.</param>
/// <param name="Font">The font, or <see langword="null"/>.</param>
/// <param name="Size">The size in logical pixels per em, or <see langword="null"/>.</param>
/// <param name="Language">The language, or <see langword="null"/>.</param>
/// <param name="LetterSpacing">The logical pixels added to each grapheme cluster's advance, or <see langword="null"/>.</param>
/// <param name="Features">The OpenType features, or <see langword="null"/>.</param>
internal readonly record struct LayoutRun(
    int Start,
    int Length,
    FontRequest? Font,
    float? Size,
    TextLanguage? Language,
    float? LetterSpacing,
    FontFeatures? Features
)
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "LayoutRun";
        }

        var text = RecordText.Begin("LayoutRun");
        return RecordText.End(text, PrintMembers(text));
    }

    /// <summary>
    /// Returns a value indicating whether a style has the same layout as this range: the fields the shaping reads, the features
    /// compared by reference.
    /// </summary>
    /// <param name="style">The style to compare.</param>
    /// <returns><see langword="true"/> when the layout is the same; otherwise <see langword="false"/>.</returns>
    public bool SameLayout(in SpanStyle style) =>
        Font == style.Font
        && Size == style.Size
        && Language == style.Language
        && LetterSpacing == style.LetterSpacing
        && ReferenceEquals(Features, style.Features);
}

/// <summary>
/// A range of a text leaf with one look: the fields of its <see cref="SpanStyle"/> that only the draw stage reads, and its link
/// (design §4.8). <see cref="Link"/> is an index in <see cref="TextRanges.Links"/>, or -1.
/// </summary>
/// <param name="Start">The code unit where the range starts.</param>
/// <param name="Length">The number of code units in the range.</param>
/// <param name="Color">The color of the text, or <see langword="null"/>.</param>
/// <param name="Background">The color behind the text, or <see langword="null"/>.</param>
/// <param name="Decoration">The lines drawn with the text, or <see langword="null"/>.</param>
/// <param name="Shadows">The index of the text's shadows in <see cref="TextRanges.Shadows"/>, or -1. An index and not the shadows, so
/// that a range holds no reference: writing one into the list needs no write barrier of the garbage collector.</param>
/// <param name="Link">The index of the range's link in <see cref="TextRanges.Links"/>, or -1.</param>
internal readonly record struct PaintRun(int Start, int Length, Color? Color, Color? Background, TextDecoration? Decoration, int Shadows, int Link)
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "PaintRun";
        }

        var text = RecordText.Begin("PaintRun");
        return RecordText.End(text, PrintMembers(text));
    }

    /// <summary>
    /// Returns a value indicating whether a style and a link have the same look as this range, so that the range takes them in. The
    /// shadows are left to the caller, which has the list the index points to. A clause of an IME's composition is never taken in:
    /// each clause keeps its range, whose underline is shortened at its ends even next to a clause that looks the same (design §4.7).
    /// </summary>
    /// <param name="style">The style to compare.</param>
    /// <param name="link">The link to compare, or -1.</param>
    /// <returns><see langword="true"/> when the look is the same; otherwise <see langword="false"/>.</returns>
    public bool SameLook(in SpanStyle style, int link) =>
        Decoration is not { Composition: true }
        && Color == style.Color
        && Background == style.Background
        && Decoration == style.Decoration
        && Link == link;
}

/// <summary>
/// A link of a text leaf (design §4.8): what its click, its hover's start, and its hover's end call, the look it takes while a
/// pointer hovers it, and the URI a click opens after its handler, with the launcher read when the link was written ("URI を開くリンク").
/// </summary>
/// <param name="OnClick">The handler a click calls, or <see langword="null"/> for a link that only opens its URI.</param>
/// <param name="OnEnter">The handler the start of a hover calls, or <see langword="null"/>.</param>
/// <param name="OnLeave">The handler the end of a hover calls, or <see langword="null"/>.</param>
/// <param name="Hovered">The look the link's range takes while a pointer hovers it.</param>
/// <param name="Uri">The URI a click opens, or <see langword="null"/> for none.</param>
/// <param name="Launcher">What opens <paramref name="Uri"/>; set when it is.</param>
internal readonly record struct TextLink(
    PointerHandler? OnClick,
    PointerHandler? OnEnter,
    PointerHandler? OnLeave,
    SpanStyle Hovered,
    Uri? Uri = null,
    ILauncher? Launcher = null
)
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "TextLink";
        }

        var text = RecordText.Begin("TextLink");
        return RecordText.End(text, PrintMembers(text));
    }

    /// <summary>
    /// Returns a value indicating whether another link is the same: the same handlers and launcher, compared by reference, the
    /// same hovered style, and a URI of the same text (<see cref="Uri.Equals(object)"/> leaves the fragment out, which a link to
    /// another part of a page differs by).
    /// </summary>
    /// <param name="other">The link to compare.</param>
    /// <returns><see langword="true"/> when the links are the same; otherwise <see langword="false"/>.</returns>
    public bool Same(in TextLink other) =>
        ReferenceEquals(OnClick, other.OnClick)
        && ReferenceEquals(OnEnter, other.OnEnter)
        && ReferenceEquals(OnLeave, other.OnLeave)
        && Hovered == other.Hovered
        && ReferenceEquals(Launcher, other.Launcher)
        && (ReferenceEquals(Uri, other.Uri) || (Uri is not null && other.Uri is not null && Uri.OriginalString == other.Uri.OriginalString));
}

/// <summary>
/// An inline object of a text leaf (design §4.8): the child of the text node that takes the room of its U+FFFC, and where it sits
/// on its line.
/// </summary>
/// <remarks>
/// The handle goes first: it is 16 bytes, aligned to 8, and the position and the alignment then share its last 8 (24 bytes, where
/// the position first made it 32).
/// </remarks>
/// <param name="Child">The child node.</param>
/// <param name="Position">The code unit of its U+FFFC in the text.</param>
/// <param name="Alignment">Where it sits on its line.</param>
internal readonly record struct InlineObject(NodeHandle Child, int Position, PlaceholderAlignment Alignment)
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "InlineObject";
        }

        var text = RecordText.Begin("InlineObject");
        return RecordText.End(text, PrintMembers(text));
    }
}

/// <summary>
/// The room an inline object takes, from the child's last measurement under the text's width (design §4.8): its margin box, and
/// its first baseline from the margin box's top (NaN when it has none). Under a min-content or a max-content width the child is
/// measured under the same, so the text's content widths take the child's.
/// </summary>
/// <param name="Width">The width of the margin box.</param>
/// <param name="Height">The height of the margin box.</param>
/// <param name="Baseline">The distance from the margin box's top to the first baseline, or NaN when there is none.</param>
internal readonly record struct InlineBox(float Width, float Height, float Baseline)
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "InlineBox";
        }

        var text = RecordText.Begin("InlineBox");
        return RecordText.End(text, PrintMembers(text));
    }
}

/// <summary>
/// The ranges of a text leaf (design §4.8): two flat lists that cover its text, the layout's and the look's, its links, and its
/// inline objects. Only a leaf that a writer gave a range or an inline object holds one (<see cref="TextLeaf.Ranges"/>); the arrays
/// are kept and grow only when a write needs more.
/// </summary>
internal sealed class TextRanges
{
    private LayoutRun[] _layout = new LayoutRun[2];
    private PaintRun[] _paint = new PaintRun[2];
    private TextLink[] _links = [];
    private TextShadows[] _shadows = [];
    private InlineObject[] _inlines = [];
    private InlineBox[] _boxes = [];
    private int _layoutCount;
    private int _paintCount;
    private int _linkCount;
    private int _shadowCount;
    private int _inlineCount;

    /// <summary>
    /// Gets the ranges of one layout, in order, covering the text.
    /// </summary>
    public ReadOnlySpan<LayoutRun> Layout => _layout.AsSpan(0, _layoutCount);

    /// <summary>
    /// Gets the ranges of one look, in order, covering the text.
    /// </summary>
    public ReadOnlySpan<PaintRun> Paint => _paint.AsSpan(0, _paintCount);

    /// <summary>
    /// Gets the links the look's ranges point to.
    /// </summary>
    public ReadOnlySpan<TextLink> Links => _links.AsSpan(0, _linkCount);

    /// <summary>
    /// Gets the shadows the look's ranges point to, in the order of the ranges; those of two ranges can be equal.
    /// </summary>
    public ReadOnlySpan<TextShadows> Shadows => _shadows.AsSpan(0, _shadowCount);

    /// <summary>
    /// Gets the inline objects, in the order of the text.
    /// </summary>
    public ReadOnlySpan<InlineObject> Inlines => _inlines.AsSpan(0, _inlineCount);

    /// <summary>
    /// Gets the rooms the inline objects take, by the index of <see cref="Inlines"/>, from their last measurement.
    /// </summary>
    public Span<InlineBox> Boxes => _boxes.AsSpan(0, _inlineCount);

    /// <summary>
    /// Gets a value indicating whether a range, or the hovered style of a link, says which shadows its text has: the draw stage looks at
    /// the ranges for shadows only then.
    /// </summary>
    public bool HasShadows { get; private set; }

    /// <summary>
    /// Gets a value indicating whether a range, or the hovered style of a link, has a background: the draw stage walks a line for them
    /// only then.
    /// </summary>
    public bool HasBackgrounds { get; private set; }

    /// <summary>
    /// Gets a value indicating whether a range, or the hovered style of a link, has a decoration, as <see cref="HasBackgrounds"/>.
    /// </summary>
    public bool HasDecorations { get; private set; }

    /// <summary>
    /// Gets a value indicating whether the text has an inline object.
    /// </summary>
    public bool HasInlines => _inlineCount > 0;

    /// <summary>
    /// Gets or sets the link a pointer is over, whose range takes its hovered look; -1 when none is.
    /// </summary>
    public int HoveredLink { get; set; } = -1;

    /// <summary>
    /// Gets or sets the index of the leaf's hit region in the display list of <see cref="HitBuild"/>, which a leaf with links writes
    /// (design §4.8).
    /// </summary>
    public int HitEntry { get; set; }

    /// <summary>
    /// Gets or sets the build of the display list <see cref="HitEntry"/> belongs to (<see cref="WindowFrames.Builds"/>); 0 for none.
    /// </summary>
    public int HitBuild { get; set; }

    /// <summary>
    /// Gets a value indicating whether the text has a link.
    /// </summary>
    public bool HasLinks => _linkCount > 0;

    /// <summary>
    /// Takes the hovered link and the hit region of the ranges a leaf held before these: a rewrite keeps the pointer's hover until
    /// the next hit test, and the region until the next frame. A hovered link these do not have is dropped.
    /// </summary>
    /// <param name="before">The leaf's ranges before.</param>
    public void TakeStateOf(TextRanges before)
    {
        HoveredLink = before.HoveredLink < _linkCount ? before.HoveredLink : -1;
        HitEntry = before.HitEntry;
        HitBuild = before.HitBuild;

        // The same inline objects keep the rooms they were measured to: the layout stays (TextLeaf.TakeRanges).
        if (Inlines.SequenceEqual(before.Inlines))
        {
            before.Boxes.CopyTo(Boxes);
        }
    }

    /// <summary>
    /// Forgets the ranges, keeping the arrays.
    /// </summary>
    public void Clear()
    {
        _layoutCount = 0;
        _paintCount = 0;
        Array.Clear(_links, 0, _linkCount);
        _linkCount = 0;
        Array.Clear(_shadows, 0, _shadowCount);
        _shadowCount = 0;
        _inlineCount = 0;
        HoveredLink = -1;
        HitBuild = 0;
        HasShadows = false;
        HasBackgrounds = false;
        HasDecorations = false;
    }

    /// <summary>
    /// Adds an inline object, its room not measured yet.
    /// </summary>
    /// <param name="inline">The object.</param>
    public void AddInline(in InlineObject inline)
    {
        if (_inlineCount == _inlines.Length)
        {
            int size = Math.Max(2, _inlineCount * 2);
            Array.Resize(ref _inlines, size);
            Array.Resize(ref _boxes, size);
        }

        _inlines[_inlineCount] = inline;
        _boxes[_inlineCount] = default;
        _inlineCount++;
    }

    /// <summary>
    /// Returns whether a node is one of the inline objects.
    /// </summary>
    /// <param name="child">The node.</param>
    /// <returns><see langword="true"/> when it is.</returns>
    public bool HasInline(NodeHandle child)
    {
        foreach (InlineObject inline in Inlines)
        {
            if (inline.Child == child)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Adds a link and returns its index.
    /// </summary>
    /// <param name="link">The link.</param>
    /// <returns>The index.</returns>
    public int AddLink(in TextLink link)
    {
        if (_linkCount == _links.Length)
        {
            Array.Resize(ref _links, Math.Max(2, _linkCount * 2));
        }

        _links[_linkCount] = link;
        HasShadows |= link.Hovered.Shadows is not null;
        HasBackgrounds |= link.Hovered.Background is not null;
        HasDecorations |= link.Hovered.Decoration is not null;
        return _linkCount++;
    }

    /// <summary>
    /// Adds the next piece of text with its style and link, joining it to the range before it when the layout, or the look, is
    /// the same.
    /// </summary>
    /// <param name="start">Where the piece starts: where the last one ended.</param>
    /// <param name="length">Its length.</param>
    /// <param name="style">Its style, resolved through the ranges around it.</param>
    /// <param name="link">Its link, or -1.</param>
    public void Add(int start, int length, in SpanStyle style, int link)
    {
        if (_layoutCount > 0 && _layout[_layoutCount - 1].SameLayout(style))
        {
            _layout[_layoutCount - 1] = _layout[_layoutCount - 1] with { Length = start + length - _layout[_layoutCount - 1].Start };
        }
        else
        {
            Grow(ref _layout, _layoutCount);
            _layout[_layoutCount++] = new LayoutRun(start, length, style.Font, style.Size, style.Language, style.LetterSpacing, style.Features);
        }

        if (_paintCount > 0 && _paint[_paintCount - 1].SameLook(style, link) && TextShadows.Same(ShadowsOf(_paint[_paintCount - 1]), style.Shadows))
        {
            _paint[_paintCount - 1] = _paint[_paintCount - 1] with { Length = start + length - _paint[_paintCount - 1].Start };
        }
        else
        {
            HasBackgrounds |= style.Background is not null;
            HasDecorations |= style.Decoration is not null;
            Grow(ref _paint, _paintCount);
            _paint[_paintCount++] = new PaintRun(start, length, style.Color, style.Background, style.Decoration, AddShadows(style.Shadows), link);
        }
    }

    /// <summary>
    /// Returns the shadows a range of the look has.
    /// </summary>
    /// <param name="run">The range.</param>
    /// <returns>The shadows, or <see langword="null"/>.</returns>
    public TextShadows? ShadowsOf(in PaintRun run) => run.Shadows < 0 ? null : _shadows[run.Shadows];

    /// <summary>
    /// Returns whether the layout's ranges and the inline objects are the same as another's.
    /// </summary>
    /// <param name="other">The other ranges.</param>
    /// <returns><see langword="true"/> when they are.</returns>
    public bool LayoutEquals(TextRanges other) => Layout.SequenceEqual(other.Layout) && Inlines.SequenceEqual(other.Inlines);

    /// <summary>
    /// Returns whether the look's ranges and the links are the same as another's.
    /// </summary>
    /// <param name="other">The other ranges.</param>
    /// <returns><see langword="true"/> when they are.</returns>
    public bool LookEquals(TextRanges other)
    {
        if (!Paint.SequenceEqual(other.Paint) || !Shadows.SequenceEqual(other.Shadows) || _linkCount != other._linkCount)
        {
            return false;
        }

        for (int i = 0; i < _linkCount; i++)
        {
            if (!_links[i].Same(other._links[i]))
            {
                return false;
            }
        }

        return true;
    }

    private int AddShadows(TextShadows? shadows)
    {
        if (shadows is null)
        {
            return -1;
        }

        if (_shadowCount == _shadows.Length)
        {
            Array.Resize(ref _shadows, Math.Max(2, _shadowCount * 2));
        }

        HasShadows = true;
        _shadows[_shadowCount] = shadows;
        return _shadowCount++;
    }

    private static void Grow<T>(ref T[] array, int count)
    {
        if (count == array.Length)
        {
            Array.Resize(ref array, count * 2);
        }
    }
}

/// <summary>
/// Turns the nested ranges a text writer opens and closes into the flat <see cref="TextRanges"/> of the text it writes (design
/// §4.8), as Flutter's paragraph builder turns its pushed and popped styles into runs. One for the UI thread, as the writer's
/// buffer is (<see cref="TextContext"/>).
/// </summary>
internal sealed class TextRangeWriter
{
    private (SpanStyle Style, int Link)[] _open = new (SpanStyle, int)[4];
    private int _depth;
    private int _boundary;

    /// <summary>
    /// Gets or sets the ranges being written; a leaf that takes them gives its own back here.
    /// </summary>
    public TextRanges Ranges { get; set; } = new();

    /// <summary>
    /// Gets a value indicating whether the write opened a range or wrote an inline object: a text with neither keeps no ranges.
    /// </summary>
    public bool Used { get; private set; }

    /// <summary>
    /// Gets or sets the tree of the text node being written, which its inline objects belong to.
    /// </summary>
    public UiTree? Tree { get; set; }

    /// <summary>
    /// Gets or sets the text node being written, which its inline objects become children of.
    /// </summary>
    public NodeHandle Owner { get; set; }

    /// <summary>
    /// Starts a write.
    /// </summary>
    public void Reset()
    {
        Ranges.Clear();
        Array.Clear(_open, 0, _depth);
        _depth = 0;
        _boundary = 0;
        Used = false;
    }

    /// <summary>
    /// Opens a range at a position, its style over the ranges around it.
    /// </summary>
    /// <param name="at">Where the range starts: what the writer has written.</param>
    /// <param name="style">Its style.</param>
    /// <param name="link">Its link, or -1 to keep the link of the range around it.</param>
    public void Open(int at, in SpanStyle style, int link)
    {
        Close(at, pop: false);
        (SpanStyle Style, int Link) outer = _depth > 0 ? _open[_depth - 1] : (default, -1);
        if (_depth == _open.Length)
        {
            Array.Resize(ref _open, _depth * 2);
        }

        _open[_depth++] = (style.Over(outer.Style), link >= 0 ? link : outer.Link);
        Used = true;
    }

    /// <summary>
    /// Adds an inline object at a position (design §4.8): the child the text node takes as its own, which a component made outside
    /// the write and keeps.
    /// </summary>
    /// <param name="at">The position of its U+FFFC: what the writer has written.</param>
    /// <param name="child">The child.</param>
    /// <param name="alignment">Where it sits on its line.</param>
    /// <exception cref="ArgumentException">The child is not an element of the text node's tree.</exception>
    /// <exception cref="InvalidOperationException">The child was removed, has another parent, or was written already.</exception>
    public void AddInline(int at, Element child, PlaceholderAlignment alignment)
    {
        if (Tree is not { } tree || child.Tree != tree)
        {
            throw new ArgumentException("An inline object is an element of the text node's own tree.", nameof(child));
        }

        NodeHandle node = child.Node;
        if (!tree.Nodes.IsAlive(node))
        {
            throw new InvalidOperationException("An inline object was removed; the scope that made it was disposed.");
        }

        NodeHandle parent = tree.Nodes.GetRef(node).Parent;
        if (node == Owner || (!parent.IsNone && parent != Owner))
        {
            throw new InvalidOperationException("An inline object has a parent of its own; an element sits in one place of the tree.");
        }

        // A walk of the inline objects written so far: I objects cost I² / 2 steps, for the few that a line of text holds (an icon,
        // a badge, a button; tens at most). A text of many would want a set of the nodes written.
        if (Ranges.HasInline(node))
        {
            throw new InvalidOperationException("An inline object was written twice; an element sits in one place of the text.");
        }

        Ranges.AddInline(new InlineObject(node, at, alignment));
        Used = true;
    }

    /// <summary>
    /// Gives the text written since the last range a style, as a range opened and closed around it: for a writer whose ranges lie side
    /// by side, one of which is as cheap as the range itself.
    /// </summary>
    /// <param name="to">Where the range ends: what the writer has written.</param>
    /// <param name="style">Its style.</param>
    /// <exception cref="InvalidOperationException">A range is open.</exception>
    public void Append(int to, in SpanStyle style)
    {
        if (_depth > 0)
        {
            throw new InvalidOperationException("A range that is beside the others is written with no range open.");
        }

        if (to > _boundary)
        {
            Ranges.Add(_boundary, to - _boundary, style, -1);
            _boundary = to;
        }

        Used = true;
    }

    /// <summary>
    /// Closes the innermost range at a position.
    /// </summary>
    /// <param name="at">Where the range ends: what the writer has written.</param>
    /// <exception cref="InvalidOperationException">No range is open.</exception>
    public void Close(int at)
    {
        if (_depth == 0)
        {
            throw new InvalidOperationException("A text writer closed a range that it had not opened.");
        }

        Close(at, pop: true);
    }

    /// <summary>
    /// Ends the write at its length.
    /// </summary>
    /// <param name="length">The length of the text written.</param>
    /// <exception cref="InvalidOperationException">A range is still open: each <c>Style</c> and <c>Link</c> is closed with <c>using</c>.</exception>
    public void Finish(int length)
    {
        if (_depth > 0)
        {
            throw new InvalidOperationException("A text writer ended with a range still open; close each Style and Link with using.");
        }

        if (Used)
        {
            Close(length, pop: false);
        }
    }

    // The text written since the last boundary goes to the ranges with the innermost open range's style; then, for a close, that
    // range ends.
    private void Close(int at, bool pop)
    {
        if (at > _boundary)
        {
            (SpanStyle style, int link) = _depth > 0 ? _open[_depth - 1] : (default(SpanStyle), -1);
            Ranges.Add(_boundary, at - _boundary, style, link);
            _boundary = at;
        }

        if (pop)
        {
            _open[--_depth] = default;
        }
    }
}
