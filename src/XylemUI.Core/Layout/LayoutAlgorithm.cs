using System.Collections.Immutable;
using XylemUI.RecordTextSwitches.Core;

namespace XylemUI;

/// <summary>
/// How a node lays out its children (design §3.2). Created when a style is set, never per frame.
/// </summary>
internal abstract record LayoutAlgorithm
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "LayoutAlgorithm";
        }

        var text = RecordText.Begin(GetType().Name);
        return RecordText.End(text, PrintMembers(text));
    }

    private LayoutAlgorithm() { }

    // The two writes below are virtual, and each container type answers for itself, so that NativeAOT keeps a container's code
    // only when the app makes that container: a type test with a constructor in a shared method made every app that sets a gap or
    // an alignment carry the grid's layout (114,936 bytes in the map of a Counter with Fluent's button; Issue #952).

    /// <summary>
    /// Returns this layout with a gap between its children, this same object when the gap is already that, or
    /// <see langword="null"/> when it has none (a block).
    /// </summary>
    /// <param name="gap">The gap, on both axes.</param>
    /// <returns>The layout with the gap, this object, or <see langword="null"/>.</returns>
    internal virtual LayoutAlgorithm? WithGap(LengthPercentage gap) => null;

    /// <summary>
    /// Returns this layout with the container's alignments replaced where a value is given, this same object when nothing changes,
    /// or <see langword="null"/> when it lacks one of the alignments given (design §2.13, "The alignment of one child, the lines,
    /// and overflow"): a flex container has no <c>justify-items</c>, a block no <c>justify-content</c> or <c>align-items</c>, and
    /// a virtualized list, a viewbox, and a table's row none.
    /// </summary>
    /// <param name="alignment">The new alignments; a <see langword="null"/> field keeps its value.</param>
    /// <returns>The layout with the alignments, this object, or <see langword="null"/>.</returns>
    internal virtual LayoutAlgorithm? WithContainerAlignment(in ContainerAlignment alignment) => null;

    /// <summary>
    /// Returns this layout with its main axis reversed, this same object when it is already reversed, or <see langword="null"/>
    /// when it has no direction (anything but a flex container).
    /// </summary>
    /// <returns>The reversed layout, this object, or <see langword="null"/>.</returns>
    internal virtual LayoutAlgorithm? WithReversedDirection() => null;

    /// <summary>
    /// Stacks the children along the vertical axis (design §3.2: CSS block layout without margin collapsing, floats, or inline
    /// flow).
    /// </summary>
    /// <param name="Props">The block's alignment of its children.</param>
    public sealed record Block(BlockProps Props) : LayoutAlgorithm
    {
        /// <inheritdoc/>
        public override string ToString()
        {
            if (!RecordText.IsEnabled)
            {
                return "Block";
            }

            var text = RecordText.Begin("Block");
            return RecordText.End(text, PrintMembers(text));
        }

        /// <summary>
        /// Gets a block with CSS's initial values.
        /// </summary>
        public static Block Instance { get; } = new(default(BlockProps));

        /// <inheritdoc/>
        internal override LayoutAlgorithm? WithContainerAlignment(in ContainerAlignment alignment)
        {
            if (alignment.JustifyContent is not null || alignment.AlignItems is not null)
            {
                return null;
            }

            BlockProps props = Props with
            {
                JustifyItems = alignment.JustifyItems ?? Props.JustifyItems,
                AlignContent = alignment.AlignContent ?? Props.AlignContent,
            };
            return props == Props ? this : new Block(props);
        }
    }

    /// <summary>
    /// Lays the children out by CSS Flexbox §9 (design §3.2).
    /// </summary>
    /// <param name="Props">The container's flex properties.</param>
    public sealed record Flex(FlexProps Props) : LayoutAlgorithm
    {
        /// <inheritdoc/>
        public override string ToString()
        {
            if (!RecordText.IsEnabled)
            {
                return "Flex";
            }

            var text = RecordText.Begin("Flex");
            return RecordText.End(text, PrintMembers(text));
        }

        /// <summary>
        /// Gets a flex row with CSS's initial values.
        /// </summary>
        public static Flex Row { get; } = new(new FlexProps { Direction = FlexDirection.Row });

        /// <summary>
        /// Gets a flex column with CSS's initial values.
        /// </summary>
        public static Flex Column { get; } = new(new FlexProps { Direction = FlexDirection.Column });

        /// <inheritdoc/>
        internal override LayoutAlgorithm WithGap(LengthPercentage gap) =>
            Props.RowGap.Equals(gap) && Props.ColumnGap.Equals(gap) ? this : new Flex(Props with { RowGap = gap, ColumnGap = gap });

        /// <inheritdoc/>
        internal override LayoutAlgorithm? WithContainerAlignment(in ContainerAlignment alignment)
        {
            if (alignment.JustifyItems is not null)
            {
                return null;
            }

            FlexProps props = Props with
            {
                JustifyContent = alignment.JustifyContent ?? Props.JustifyContent,
                AlignItems = alignment.AlignItems ?? Props.AlignItems,
                AlignContent = alignment.AlignContent ?? Props.AlignContent,
            };
            return props == Props ? this : new Flex(props);
        }

        /// <inheritdoc/>
        internal override LayoutAlgorithm WithReversedDirection() =>
            Props.Direction switch
            {
                FlexDirection.Row => new Flex(Props with { Direction = FlexDirection.RowReverse }),
                FlexDirection.Column => new Flex(Props with { Direction = FlexDirection.ColumnReverse }),
                _ => this,
            };
    }

    /// <summary>
    /// Lays the children out in a grid by CSS Grid (design §3.3, "The shape of P02f", ported from Taffy 0.15.1).
    /// </summary>
    /// <param name="Props">The grid container's properties.</param>
    public sealed record Grid(GridProps Props) : LayoutAlgorithm
    {
        /// <inheritdoc/>
        public override string ToString()
        {
            if (!RecordText.IsEnabled)
            {
                return "Grid";
            }

            var text = RecordText.Begin("Grid");
            return RecordText.End(text, PrintMembers(text));
        }

        /// <inheritdoc/>
        internal override LayoutAlgorithm WithGap(LengthPercentage gap) =>
            Props.RowGap == gap && Props.ColumnGap == gap ? this : new Grid(Props with { RowGap = gap, ColumnGap = gap });

        /// <inheritdoc/>
        internal override LayoutAlgorithm WithContainerAlignment(in ContainerAlignment alignment)
        {
            GridProps props = Props with
            {
                JustifyContent = alignment.JustifyContent ?? Props.JustifyContent,
                AlignItems = alignment.AlignItems ?? Props.AlignItems,
                AlignContent = alignment.AlignContent ?? Props.AlignContent,
                JustifyItems = alignment.JustifyItems ?? Props.JustifyItems,
            };
            return props == Props ? this : new Grid(props);
        }
    }

    /// <summary>
    /// Places the rows a virtualized list made along the axis that scrolls, each at the position its index has among all the items
    /// (design §3.4, "The shape of P02e"): the rows fill the content box across, take their content's length along, and are apart
    /// by the gap.
    /// </summary>
    /// <param name="Props">The list's axis and gap.</param>
    public sealed record Virtual(VirtualProps Props) : LayoutAlgorithm
    {
        /// <inheritdoc/>
        public override string ToString()
        {
            if (!RecordText.IsEnabled)
            {
                return "Virtual";
            }

            var text = RecordText.Begin("Virtual");
            return RecordText.End(text, PrintMembers(text));
        }

        /// <inheritdoc/>
        internal override LayoutAlgorithm WithGap(LengthPercentage gap) =>
            Props.Tiles
                ? throw new ArgumentException(
                    "The box of a grid of tiles takes no gap: TileLayout.MainSpacing and CrossSpacing give its spaces.",
                    nameof(gap)
                )
            : Props.Gap.Equals(gap) ? this
            : new Virtual(Props with { Gap = gap });
    }

    /// <summary>
    /// Places the cells a row of a table made each in its column (design §13.1, "列の仮想化"): the k-th child at the start of column
    /// <see cref="CellsHost.ColumnAt"/>(k) and as wide as the column, all as tall as the row, which is as tall as its tallest cell and
    /// as wide as all the columns. A cell kept outside the columns' range is not laid out (design §3.4, "2 軸の仮想化の残り").
    /// </summary>
    /// <param name="Host">The row's cells and the table's columns.</param>
    public sealed record Cells(CellsHost Host) : LayoutAlgorithm
    {
        /// <inheritdoc/>
        public override string ToString()
        {
            if (!RecordText.IsEnabled)
            {
                return "Cells";
            }

            var text = RecordText.Begin("Cells");
            return RecordText.End(text, PrintMembers(text));
        }
    }

    /// <summary>
    /// Places the items a strip of spans made each at its span (design §3.4, "列をまたぐ項目"): the k-th child at the start of the
    /// item <see cref="SpansHost.IndexAt"/>(k) and as wide as its length, at the top of the content box, its height its own. The
    /// strip is as wide as the items reach and as tall as its tallest item. An item kept outside the range is not laid out (design
    /// §3.4, "2 軸の仮想化の残り").
    /// </summary>
    /// <param name="Host">The strip's items.</param>
    public sealed record Spans(SpansHost Host) : LayoutAlgorithm
    {
        /// <inheritdoc/>
        public override string ToString()
        {
            if (!RecordText.IsEnabled)
            {
                return "Spans";
            }

            var text = RecordText.Begin("Spans");
            return RecordText.End(text, PrintMembers(text));
        }
    }

    /// <summary>
    /// Fits its one child into its content box by a scale (design §13.1, "The container group", Viewbox): the child is laid out
    /// at its max-content size whatever the box's size, centered in the content box, and scaled about its center as the fit asks.
    /// The box sizes as a leaf whose content is the child's size times the scale that fits it into the space given (Avalonia's
    /// <c>Viewbox.MeasureOverride</c>).
    /// </summary>
    /// <param name="Fit">How the child fills the box.</param>
    public sealed record Viewbox(ImageFit Fit) : LayoutAlgorithm
    {
        /// <inheritdoc/>
        public override string ToString()
        {
            if (!RecordText.IsEnabled)
            {
                return "Viewbox";
            }

            var text = RecordText.Begin("Viewbox");
            return RecordText.End(text, PrintMembers(text));
        }
    }
}

/// <summary>
/// The container alignments one write gives (<see cref="LayoutAlgorithm.WithContainerAlignment"/>): each field is the new value,
/// or <see langword="null"/> to keep the one there.
/// </summary>
/// <param name="JustifyContent">The new <c>justify-content</c>.</param>
/// <param name="AlignItems">The new <c>align-items</c>.</param>
/// <param name="AlignContent">The new <c>align-content</c>.</param>
/// <param name="JustifyItems">The new <c>justify-items</c>.</param>
internal readonly record struct ContainerAlignment(
    ContentAlignment? JustifyContent = null,
    ItemAlignment? AlignItems = null,
    ContentAlignment? AlignContent = null,
    ItemAlignment? JustifyItems = null
)
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "ContainerAlignment";
        }

        var text = RecordText.Begin("ContainerAlignment");
        return RecordText.End(text, PrintMembers(text));
    }
}

/// <summary>
/// The properties of a flex container (design §3.2), with CSS's initial values by default.
/// </summary>
internal readonly record struct FlexProps
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "FlexProps";
        }

        var text = RecordText.Begin("FlexProps");
        return RecordText.End(text, PrintMembers(text));
    }

    /// <summary>
    /// Gets the main axis.
    /// </summary>
    public FlexDirection Direction { get; init; }

    /// <summary>
    /// Gets whether the items break into lines.
    /// </summary>
    public FlexWrap Wrap { get; init; }

    /// <summary>
    /// Gets how the free space of a line is distributed along the main axis.
    /// </summary>
    public ContentAlignment JustifyContent { get; init; }

    /// <summary>
    /// Gets where the items go across their line, unless an item's <see cref="LayoutStyle.AlignSelf"/> says otherwise.
    /// </summary>
    public ItemAlignment AlignItems { get; init; }

    /// <summary>
    /// Gets how the lines share the container's cross size.
    /// </summary>
    public ContentAlignment AlignContent { get; init; }

    /// <summary>
    /// Gets the space between columns: between the items of a row, between the lines of a column.
    /// </summary>
    public LengthPercentage ColumnGap { get; init; }

    /// <summary>
    /// Gets the space between rows: between the lines of a row, between the items of a column.
    /// </summary>
    public LengthPercentage RowGap { get; init; }
}

/// <summary>
/// The properties of a grid container (design §3.2 and §3.3), with CSS's initial values by default. A track list is compared by
/// reference: the same array given again is no change.
/// </summary>
internal readonly record struct GridProps
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "GridProps";
        }

        var text = RecordText.Begin("GridProps");
        return RecordText.End(text, PrintMembers(text));
    }

    /// <summary>
    /// Gets the explicit grid's columns (<c>grid-template-columns</c>); empty for none.
    /// </summary>
    public ImmutableArray<GridTrack> Columns { get; init; }

    /// <summary>
    /// Gets the explicit grid's rows (<c>grid-template-rows</c>); empty for none.
    /// </summary>
    public ImmutableArray<GridTrack> Rows { get; init; }

    /// <summary>
    /// Gets the sizes of the columns the implicit grid adds, in turn (<c>grid-auto-columns</c>); empty for <c>auto</c>.
    /// </summary>
    public ImmutableArray<TrackSize> AutoColumns { get; init; }

    /// <summary>
    /// Gets the sizes of the rows the implicit grid adds, in turn (<c>grid-auto-rows</c>); empty for <c>auto</c>.
    /// </summary>
    public ImmutableArray<TrackSize> AutoRows { get; init; }

    /// <summary>
    /// Gets the order in which the auto-placement algorithm fills the cells.
    /// </summary>
    public GridAutoFlow AutoFlow { get; init; }

    /// <summary>
    /// Gets where the items go along the width of their cells, unless an item's <see cref="LayoutStyle.JustifySelf"/> says
    /// otherwise. <c>normal</c> stretches an item without a width.
    /// </summary>
    public ItemAlignment JustifyItems { get; init; }

    /// <summary>
    /// Gets where the items go along the height of their cells, unless an item's <see cref="LayoutStyle.AlignSelf"/> says
    /// otherwise. <c>normal</c> stretches an item without a height or an aspect ratio.
    /// </summary>
    public ItemAlignment AlignItems { get; init; }

    /// <summary>
    /// Gets where the columns go in the content box; <c>normal</c> behaves as <c>stretch</c>, which grows the <c>auto</c> columns.
    /// </summary>
    public ContentAlignment JustifyContent { get; init; }

    /// <summary>
    /// Gets where the rows go in the content box; <c>normal</c> behaves as <c>stretch</c>, which grows the <c>auto</c> rows.
    /// </summary>
    public ContentAlignment AlignContent { get; init; }

    /// <summary>
    /// Gets the space between columns; <see langword="null"/> for <c>normal</c>, which is the parent's gap in an axis that is a
    /// subgrid and 0 otherwise (design §3.3, "The shape of P02f2").
    /// </summary>
    public LengthPercentage? ColumnGap
    {
        get => GapOf(_columnGapKind, _columnGap);
        init => (_columnGapKind, _columnGap) = KindOf(value);
    }

    /// <summary>
    /// Gets the space between rows; <see langword="null"/> for <c>normal</c>, as <see cref="ColumnGap"/>.
    /// </summary>
    public LengthPercentage? RowGap
    {
        get => GapOf(_rowGapKind, _rowGap);
        init => (_rowGapKind, _rowGap) = KindOf(value);
    }

    // The gaps as a value and a kind (0 for normal, 1 for a length, 2 for a percentage), not as LengthPercentage?: those made the
    // struct 72 bytes instead of 64, and every copy of it a call to a copying helper (docs/benchmarks/p02f2.md).
    private readonly float _columnGap;
    private readonly float _rowGap;
    private readonly byte _columnGapKind;
    private readonly byte _rowGapKind;

    /// <summary>
    /// Gets a value indicating whether the columns use the parent grid's tracks (<see cref="Track.Subgrid"/>).
    /// </summary>
    public bool SubgridColumns => IsSubgrid(Columns);

    /// <summary>
    /// Gets a value indicating whether the rows use the parent grid's tracks (<see cref="Track.Subgrid"/>).
    /// </summary>
    public bool SubgridRows => IsSubgrid(Rows);

    /// <summary>
    /// Returns a value indicating whether a track list is a subgrid's.
    /// </summary>
    /// <param name="template">The track list.</param>
    /// <returns><see langword="true"/> if its only entry is <see cref="Track.Subgrid"/>; otherwise, <see langword="false"/>.</returns>
    public static bool IsSubgrid(ImmutableArray<GridTrack> template) => !template.IsDefault && template.Length == 1 && template[0].IsSubgrid;

    private static LengthPercentage? GapOf(byte kind, float value) => kind == 0 ? null : new LengthPercentage(kind == 2, value);

    private static (byte Kind, float Value) KindOf(LengthPercentage? gap) =>
        gap is { } value ? ((byte)(value.IsPercent ? 2 : 1), value.Value) : ((byte)0, 0);
}

/// <summary>
/// Where a grid item goes in one axis: its start and end lines (CSS's <c>grid-column</c> and <c>grid-row</c>), <c>auto</c> by
/// default.
/// </summary>
/// <param name="Start">The start line.</param>
/// <param name="End">The end line.</param>
internal readonly record struct GridPlacement(GridLine Start, GridLine End)
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "GridPlacement";
        }

        var text = RecordText.Begin("GridPlacement");
        return RecordText.End(text, PrintMembers(text));
    }
}

/// <summary>
/// The properties of a block container (design §3.2, CSS Box Alignment §5 and §6), with CSS's initial values by default.
/// </summary>
internal readonly record struct BlockProps
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "BlockProps";
        }

        var text = RecordText.Begin("BlockProps");
        return RecordText.End(text, PrintMembers(text));
    }

    /// <summary>
    /// Gets where the children go along the width, unless a child's <see cref="LayoutStyle.JustifySelf"/> says otherwise.
    /// </summary>
    public ItemAlignment JustifyItems { get; init; }

    /// <summary>
    /// Gets where the children, taken as one, go along the height.
    /// </summary>
    public ContentAlignment AlignContent { get; init; }
}

/// <summary>
/// The properties of a virtualized list's layout (design §3.4, "The shape of P02e").
/// </summary>
internal readonly record struct VirtualProps
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "VirtualProps";
        }

        var text = RecordText.Begin("VirtualProps");
        return RecordText.End(text, PrintMembers(text));
    }

    /// <summary>
    /// Gets a value indicating whether the rows go along the horizontal axis; along the vertical one otherwise.
    /// </summary>
    public bool Horizontal { get; init; }

    /// <summary>
    /// Gets the gap between two rows.
    /// </summary>
    public LengthPercentage Gap { get; init; }

    /// <summary>
    /// Gets a value indicating whether the list lays its items out as tiles (<see cref="VirtualOptions.Tiles"/>), whose box takes no
    /// gap.
    /// </summary>
    public bool Tiles { get; init; }
}
