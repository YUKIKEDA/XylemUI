using System.Runtime.CompilerServices;
using XylemUI.RecordTextSwitches.Core;

namespace XylemUI;

/// <summary>
/// The layout properties of a node (design §3.2), with CSS's meaning and initial values. Sizes are border-box sizes: a fixed
/// size includes the padding and the border.
/// </summary>
internal readonly record struct LayoutStyle
{
    // Pinned is the high bit of the byte that holds Position, and ScrollbarGutterAtStart the next: a bool of its own took the struct
    // over an 8-byte boundary and made every node 8 bytes larger (UiNode 592 to 600 bytes).
    private const int PinnedBit = 0x80;
    private const int GutterAtStartBit = 0x40;
    private const int LineShift = 4;
    private const int LineBits = 0x30;
    private const int HasBorderBit = 0x08;
    private const int RightToLeftBit = 0x04;
    private const int DirectionGivenBit = 0x02;
    private const int DirectionBits = RightToLeftBit | DirectionGivenBit;
    private const int Flags = PinnedBit | GutterAtStartBit | LineBits | HasBorderBit | DirectionBits;

    // Hidden is the low bit of the byte that holds Contain in the next three: the layout tests the byte once for both, where it
    // tested Hidden alone, so that a node with no containment pays no test of its own for it (row L11, Issue #2009).
    private const int HiddenBit = 0x01;
    private const int ContainShift = 1;
    private const int ContainBits = 0x07 << ContainShift;

    private readonly byte _position;
    private readonly byte _display;

    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "LayoutStyle";
        }

        var text = RecordText.Begin("LayoutStyle");
        return RecordText.End(text, PrintMembers(text));
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="LayoutStyle"/> struct with the block algorithm, every length auto, no margin,
    /// and a flex shrink of 1.
    /// </summary>
    public LayoutStyle() { }

    /// <summary>
    /// Gets how the node lays out its children.
    /// </summary>
    public LayoutAlgorithm Algorithm { get; init; } = LayoutAlgorithm.Block.Instance;

    /// <summary>
    /// Gets whether the node takes part in its parent's layout or is placed by its <see cref="Inset"/> against the parent's
    /// padding box (row L2: the parent, not CSS's nearest positioned ancestor).
    /// </summary>
    public Position Position
    {
        get => (Position)(_position & ~Flags);
        init => _position = (byte)((_position & Flags) | (byte)value);
    }

    /// <summary>
    /// Gets a value indicating whether the node lays out its children right to left (row P03b, design §3.5). The tree alone writes it,
    /// from the nearest direction written on the node or above it (<see cref="UiTree.SetDirection"/>): <see cref="UiTree.SetStyle"/>
    /// keeps the node's own and drops the one of the style it is given.
    /// </summary>
    public bool RightToLeft
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => (_position & RightToLeftBit) != 0;
    }

    /// <summary>
    /// Gets the direction written on the node or the nearest node above it that has one; <see langword="null"/> where none has. Until
    /// the locale writes a direction too (row P03b9), what follows the locale by a way of its own (a text leaf, a scroll bar) follows
    /// this one where there is one (design §3.5, "途中の段"). It is set as <see cref="RightToLeft"/> is.
    /// </summary>
    public Direction? GivenDirection
    {
        get =>
            (_position & DirectionGivenBit) == 0 ? null
            : RightToLeft ? Direction.Rtl
            : Direction.Ltr;
        init
        {
            int bits = value switch
            {
                null => 0,
                Direction.Rtl => DirectionBits,
                _ => DirectionGivenBit,
            };
            _position = (byte)((_position & ~DirectionBits) | bits);
        }
    }

    /// <summary>
    /// Gets the distances of the left, top, right, and bottom sides: from the parent's padding box for an absolutely
    /// positioned node, and the shift after the layout for a relatively positioned one. <see cref="LengthPercentageAuto.Auto"/>
    /// on every side by default.
    /// </summary>
    public EdgeInsets<LengthPercentageAuto> Inset { get; init; }

    /// <summary>
    /// Gets the width divided by the height that an automatic size follows from the other axis (CSS's <c>aspect-ratio</c>);
    /// NaN, the default, or a value that is not positive or not finite sets none, and is kept as NaN: an infinite ratio would make a
    /// side infinite through it, and CSS takes a degenerate ratio for <c>auto</c> (Issue #1188).
    /// </summary>
    public float AspectRatio
    {
        get;
        init => field = float.IsFinite(value) && value > 0 ? value : float.NaN;
    } = float.NaN;

    /// <summary>
    /// Gets a value indicating whether the node and its subtree take no part in the layout (CSS's <c>display: none</c>, row
    /// L2): they are not laid out, take no room, and get an empty rectangle. Leaving it out of the algorithm keeps the
    /// algorithm for when the node is shown again.
    /// </summary>
    public bool Hidden
    {
        get => (_display & HiddenBit) != 0;
        init => _display = (byte)(value ? _display | HiddenBit : _display & ~HiddenBit);
    }

    /// <summary>
    /// Gets a value indicating whether an absolutely positioned child of a scroll container stays in place while the content
    /// scrolls (design §13.1, "The scroll group": a scroll bar, a button over a list). Its <see cref="Inset"/> places it against
    /// the container's inner border edge, which holds the scrollbars' room as well as the padding box; it adds nothing to the
    /// range the container scrolls; and it is drawn and hit over the content, with no scroll translation. On a parent that does
    /// not scroll, layout and drawing both ignore it, and the child is an absolutely positioned child like any other.
    /// </summary>
    public bool Pinned
    {
        get => (_position & PinnedBit) != 0;
        init => _position = (byte)(value ? _position | PinnedBit : _position & ~PinnedBit);
    }

    /// <summary>
    /// Gets the CSS containment of the node (design §3.2, "containment"): <see cref="Containment.Size"/> and
    /// <see cref="Containment.InlineSize"/> measure the node as if it had no content on their axes, and
    /// <see cref="Containment.Layout"/> takes its baseline and its overflow out of its ancestors' layout.
    /// </summary>
    public Containment Contain
    {
        get => (Containment)((_display & ContainBits) >> ContainShift);
        init => _display = (byte)((_display & ~ContainBits) | (((int)value << ContainShift) & ContainBits));
    }

    /// <summary>
    /// Gets a value indicating whether the node's width is measured as if it had no content (<see cref="Containment.Size"/> or
    /// <see cref="Containment.InlineSize"/>).
    /// </summary>
    public bool ContainsWidth
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => (_display & ((int)(Containment.Size | Containment.InlineSize) << ContainShift)) != 0;
    }

    /// <summary>
    /// Gets a value indicating whether the node's height is measured as if it had no content (<see cref="Containment.Size"/>).
    /// </summary>
    public bool ContainsHeight
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => (_display & ((int)Containment.Size << ContainShift)) != 0;
    }

    /// <summary>
    /// Gets a value indicating whether the node has layout containment (<see cref="Containment.Layout"/>).
    /// </summary>
    public bool ContainsLayout
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => (_display & ((int)Containment.Layout << ContainShift)) != 0;
    }

    /// <summary>
    /// Gets a value indicating whether the node is <see cref="Hidden"/> or has a kind of <see cref="Contain"/>: one test for both,
    /// which a node with neither passes at the cost <see cref="Hidden"/> alone had.
    /// </summary>
    public bool IsHiddenOrContained
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => _display != 0;
    }

    /// <summary>
    /// Gets a value indicating whether a change inside the node never passes it (design §2.4.1): it has size containment on both
    /// axes and layout containment, so its parent reads nothing of its content.
    /// </summary>
    public bool IsContainedBoundary
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get
        {
            const int both = (int)(Containment.Size | Containment.Layout) << ContainShift;
            return (_display & both) == both;
        }
    }

    /// <summary>
    /// Gets the side of the box that is the thickness of a straight line (row W3, design §6.1.1). <see cref="Width"/> and
    /// <see cref="Height"/> keep the thickness as written; <see cref="WidthAt"/> and <see cref="HeightAt"/> give the one laid out.
    /// </summary>
    public LineAxis Line
    {
        get => (LineAxis)((_position & LineBits) >> LineShift);
        init => _position = (byte)((_position & ~LineBits) | ((int)value << LineShift));
    }

    /// <summary>Gets a value indicating whether <see cref="Line"/> names a side: the layout asks it at every node.</summary>
    public bool IsLine => (_position & LineBits) != 0;

    /// <summary>
    /// Gets the factor the node's height is multiplied by (row L14, design §3.2, Flutter's <c>Align.heightFactor</c>), from 0 to
    /// 1: 1, the default, changes nothing, and 0 gives a height of 0. It does not clip: the children stay where the algorithm
    /// placed them, from the top.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is below 0, above 1, or NaN.</exception>
    public float HeightFactor
    {
        get;
        init
        {
            if (!(value is >= 0 and <= 1))
            {
                throw new ArgumentOutOfRangeException(nameof(value), value, "The height factor is not from 0 to 1.");
            }

            field = value;
        }
    } = 1;

    /// <summary>
    /// Gets the width.
    /// </summary>
    public Length Width { get; init; }

    /// <summary>
    /// Gets the height.
    /// </summary>
    public Length Height { get; init; }

    /// <summary>
    /// Returns the width the layout takes: <see cref="Width"/>, or, for a line whose thickness it is, the whole pixels the line is
    /// drawn with (<see cref="PixelThickness"/>).
    /// </summary>
    /// <param name="scale">The window's scale, from logical to physical pixels.</param>
    /// <returns>The width.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Length WidthAt(float scale) =>
        Line == LineAxis.Width && Width.Kind == LengthKind.Px ? Length.Px(PixelThickness.Snap(Width.Value, scale)) : Width;

    /// <summary>
    /// Returns the height the layout takes, as <see cref="WidthAt"/> does for the width.
    /// </summary>
    /// <param name="scale">The window's scale, from logical to physical pixels.</param>
    /// <returns>The height.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Length HeightAt(float scale) =>
        Line == LineAxis.Height && Height.Kind == LengthKind.Px ? Length.Px(PixelThickness.Snap(Height.Value, scale)) : Height;

    /// <summary>
    /// Gets the smallest width. <see cref="Length.Auto"/> is the automatic minimum size of a flex item (CSS Flexbox §4.5) and 0
    /// elsewhere. A content size or <see cref="Length.Stretch"/> resolves as for <see cref="Width"/>.
    /// </summary>
    public Length MinWidth { get; init; }

    /// <summary>
    /// Gets the smallest height, with the same meaning of <see cref="Length.Auto"/> as <see cref="MinWidth"/>. A content size
    /// counts only on a column's main axis and is auto elsewhere (Chrome).
    /// </summary>
    public Length MinHeight { get; init; }

    /// <summary>
    /// Gets the largest width; <see cref="Length.Auto"/> sets no limit. A content size or <see cref="Length.Stretch"/> resolves
    /// as for <see cref="Width"/>.
    /// </summary>
    public Length MaxWidth { get; init; }

    /// <summary>
    /// Gets the largest height; <see cref="Length.Auto"/> sets no limit. A content size counts as for <see cref="MinHeight"/>.
    /// </summary>
    public Length MaxHeight { get; init; }

    /// <summary>
    /// Gets the space between the border and the children.
    /// </summary>
    public EdgeInsets<LengthPercentage> Padding { get; init; }

    /// <summary>
    /// Gets the width of the border on each side: the space it takes in the layout. Its color and corners are painting (V1).
    /// </summary>
    public EdgeInsets<LengthPercentage> Border
    {
        get;
        init
        {
            field = value;
            _position = (byte)(value != default ? _position | HasBorderBit : _position & ~HasBorderBit);
        }
    }

    /// <summary>
    /// Gets a value indicating whether <see cref="Border"/> was given. The layout asks at every node, several times a pass, and the
    /// eight fields of <see cref="Border"/> cost more to compare than one bit.
    /// </summary>
    public bool HasBorder => (_position & HasBorderBit) != 0;

    /// <summary>
    /// Gets the space around the border box, inside the parent: 0 on every side by default (CSS's initial value), not
    /// <see cref="LengthPercentageAuto.Auto"/>, the default of the side's type.
    /// </summary>
    public EdgeInsets<LengthPercentageAuto> Margin { get; init; } = EdgeInsets.Margin(0);

    /// <summary>
    /// Gets the share of a flex container's free space this node takes when there is room.
    /// </summary>
    public float FlexGrow { get; init; }

    /// <summary>
    /// Gets the share of a flex container's overflow this node gives up, weighted by its basis.
    /// </summary>
    public float FlexShrink { get; init; } = 1;

    /// <summary>
    /// Gets the main size this node starts from in a flex container; <see cref="Length.Auto"/> takes the main-axis size, then
    /// the content.
    /// </summary>
    public Length FlexBasis { get; init; }

    /// <summary>
    /// Gets where the node goes across its flex line, or <see langword="null"/> (CSS's <c>auto</c>) to follow the container's
    /// <see cref="FlexProps.AlignItems"/>.
    /// </summary>
    public ItemAlignment? AlignSelf { get; init; }

    /// <summary>
    /// Gets where the node goes along its block's width, or <see langword="null"/> (CSS's <c>auto</c>) to follow the block's
    /// <see cref="BlockProps.JustifyItems"/>.
    /// </summary>
    public ItemAlignment? JustifySelf { get; init; }

    /// <summary>
    /// Gets the lines between which the node goes in its grid's columns (CSS's <c>grid-column</c>, design §3.3); <c>auto</c> at
    /// both ends by default, which the auto-placement algorithm places.
    /// </summary>
    public GridPlacement GridColumn { get; init; }

    /// <summary>
    /// Gets the lines between which the node goes in its grid's rows (CSS's <c>grid-row</c>, design §3.3).
    /// </summary>
    public GridPlacement GridRow { get; init; }

    /// <summary>
    /// Gets what the node does with content that overflows its width (design §3.4.1, "The scroll container").
    /// </summary>
    public Overflow OverflowX { get; init; }

    /// <summary>
    /// Gets what the node does with content that overflows its height.
    /// </summary>
    public Overflow OverflowY { get; init; }

    /// <summary>
    /// Gets the room a scrollbar takes inside the padding box on an axis whose overflow is <see cref="Overflow.Scroll"/>, in
    /// logical pixels: the width of a vertical one at the end of a row, the height of a horizontal one at the bottom (CSS's
    /// <c>scrollbar-width</c>, Taffy's <c>scrollbar_width</c>). 0 by default: the scrollbars are drawn over the content.
    /// </summary>
    public float ScrollbarWidth { get; init; }

    /// <summary>
    /// Gets a value indicating whether the vertical scrollbar's room (<see cref="ScrollbarGutter"/>'s width) is at the left of the
    /// padding box rather than at the right: the content box starts after it, and the viewport and the scroll range leave it out
    /// at that side (design §13.1, "The side of the bars in right-to-left text", question 18 of the fifth PR of row B10). The
    /// scroll bars of <c>ScrollBars</c> write it from the text's direction where they are made; the horizontal scrollbar's room
    /// stays at the bottom. Taffy keeps the room at the start in a right-to-left box (0.15.1, block.rs lines 505 to 507), and a node
    /// that is <see cref="RightToLeft"/> has it there without this mark (<see cref="HasGutterAtLeft"/>). A container reads it; a text
    /// leaf, which holds no bar, does not. Row P03b9 removes the mark.
    /// </summary>
    public bool ScrollbarGutterAtStart
    {
        get => (_position & GutterAtStartBit) != 0;
        init => _position = (byte)(value ? _position | GutterAtStartBit : _position & ~GutterAtStartBit);
    }

    /// <summary>
    /// Gets a value indicating whether the vertical scrollbar's room is at the left: the node has the mark
    /// (<see cref="ScrollbarGutterAtStart"/>) or is <see cref="RightToLeft"/>. One test for both.
    /// </summary>
    public bool HasGutterAtLeft
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => (_position & (GutterAtStartBit | RightToLeftBit)) != 0;
    }

    /// <summary>
    /// Gets the room the vertical scrollbar takes at the left of the padding box: <see cref="ScrollbarGutter"/>'s width when
    /// <see cref="HasGutterAtLeft"/>, and 0 otherwise.
    /// </summary>
    public float ScrollbarGutterLeft
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => HasGutterAtLeft ? ScrollbarGutter.Width : 0;
    }

    /// <summary>
    /// Gets a value indicating whether the node is a scroll container: its overflow is <see cref="Overflow.Hidden"/> or
    /// <see cref="Overflow.Scroll"/> on an axis (Taffy's <c>is_scroll_container</c>).
    /// </summary>
    public bool IsScrollContainer
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => OverflowX >= Overflow.Hidden || OverflowY >= Overflow.Hidden;
    }

    /// <summary>
    /// Gets a value indicating whether the node clips its children to its padding box on an axis.
    /// </summary>
    public bool ClipsChildren
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => OverflowX != Overflow.Visible || OverflowY != Overflow.Visible;
    }

    /// <summary>
    /// Gets the room the scrollbars take inside the padding box: the width of the vertical one (<see cref="OverflowY"/> is
    /// <see cref="Overflow.Scroll"/>) and the height of the horizontal one (<see cref="OverflowX"/> is
    /// <see cref="Overflow.Scroll"/>), as Taffy's <c>scrollbar_gutter</c> takes them.
    /// </summary>
    public Size ScrollbarGutter
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get
        {
            if (!HasScrollbarGutter)
            {
                return default;
            }

            return new(OverflowY == Overflow.Scroll ? ScrollbarWidth : 0, OverflowX == Overflow.Scroll ? ScrollbarWidth : 0);
        }
    }

    /// <summary>
    /// Gets a value indicating whether a scrollbar takes room (<see cref="ScrollbarGutter"/> is not zero): the layout's algorithms
    /// add nothing for the others, which are nearly all (row V2).
    /// </summary>
    public bool HasScrollbarGutter
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => (OverflowX == Overflow.Scroll || OverflowY == Overflow.Scroll) && ScrollbarWidth > 0;
    }

    /// <summary>
    /// Gets a value indicating whether <see cref="AspectRatio"/> is set.
    /// </summary>
    public bool HasAspectRatio => AspectRatio > 0;

    /// <summary>
    /// Gets a value indicating whether the node takes part in its parent's flow: shown and not absolutely positioned.
    /// </summary>
    public bool IsInFlow => !Hidden && Position != Position.Absolute;

    /// <summary>
    /// Gets a value indicating whether the node's size cannot depend on its content: both sides fixed (design §2.4, the
    /// structural boundary). A parent that reads the node's content still takes the change (design §2.4.1).
    /// </summary>
    public bool IsStructuralBoundary => Width.IsPx && Height.IsPx && !HasSizingKeywordLimit;

    /// <summary>
    /// Gets a value indicating whether the box is <see cref="IsBare"/> and its style holds nothing else that a grid reads of an
    /// item (P02f): no grid lines, no alignment of its own, overflow visible, and in the flow. A grid then places the item
    /// automatically and aligns it as the container aligns its items, without reading its style.
    /// </summary>
    public bool IsPlainGridItem =>
        IsBare
        && GridColumn == default
        && GridRow == default
        && AlignSelf is null
        && JustifySelf is null
        && OverflowX == Overflow.Visible
        && OverflowY == Overflow.Visible
        && Position == Position.Relative
        && !Hidden
        && !IsSubgrid;

    /// <summary>
    /// Gets a value indicating whether the node is a grid with an axis that uses its parent grid's tracks
    /// (<see cref="Track.Subgrid"/>, P02f2).
    /// </summary>
    public bool IsSubgrid => Algorithm is LayoutAlgorithm.Grid { Props: var props } && (props.SubgridColumns || props.SubgridRows);

    /// <summary>
    /// Gets a value indicating whether the box has no size, limit, aspect ratio, margin, padding, or border of its own: every
    /// size and limit auto, and every margin, padding, and border 0 (P02f). Its parent then lays it out from the space it gives
    /// alone.
    /// </summary>
    public bool IsBare =>
        Width.IsAuto
        && Height.IsAuto
        && MinWidth.IsAuto
        && MinHeight.IsAuto
        && MaxWidth.IsAuto
        && MaxHeight.IsAuto
        && !HasAspectRatio
        && Padding == default
        && Border == default
        && Margin == EdgeInsets.Margin(0);

    /// <summary>
    /// Gets a value indicating whether a minimum or a maximum is a sizing keyword (row L3): resolving it measures the node or
    /// reads the space it may stretch into.
    /// </summary>
    public bool HasSizingKeywordLimit =>
        MinWidth.IsSizingKeyword || MinHeight.IsSizingKeyword || MaxWidth.IsSizingKeyword || MaxHeight.IsSizingKeyword;

    /// <summary>
    /// Gets a value indicating whether a length of the node resolves against the width of its parent's content box: a width or
    /// a minimum or maximum width in percent, or a padding, border, or margin in percent (CSS resolves those against the width
    /// on every side).
    /// </summary>
    public bool UsesPercentOfParentWidth =>
        Width.IsPercent
        || MinWidth.IsPercent
        || MaxWidth.IsPercent
        || EdgeInsets.UsesPercent(Padding)
        || EdgeInsets.UsesPercent(Border)
        || EdgeInsets.UsesPercent(Margin);

    /// <summary>
    /// Gets a value indicating whether a length of the node resolves against the height of its parent's content box.
    /// </summary>
    public bool UsesPercentOfParentHeight => Height.IsPercent || MinHeight.IsPercent || MaxHeight.IsPercent;
}
