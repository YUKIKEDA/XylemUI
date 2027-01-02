namespace XylemUI;

/// <summary>
/// The layout part of a node: its style, its last result, and the caches that let a clean node skip the work (design §2.4,
/// §3.2).
/// </summary>
internal struct LayoutState
{
    /// <summary>
    /// The layout style.
    /// </summary>
    public LayoutStyle Style;

    /// <summary>
    /// The style uses a percentage of the parent's width (<see cref="LayoutStyle.UsesPercentOfParentWidth"/>), kept when the
    /// style is set: every cache key reads it.
    /// </summary>
    public bool UsesPercentOfParentWidth;

    /// <summary>
    /// The style uses a percentage of the parent's height (<see cref="LayoutStyle.UsesPercentOfParentHeight"/>).
    /// </summary>
    public bool UsesPercentOfParentHeight;

    /// <summary>
    /// The style uses no percentage, so <see cref="MeasureCache.Box"/> holds its lengths in pixels for every parent (row L4).
    /// </summary>
    public bool HasBox;

    /// <summary>
    /// The style sets an inset (<see cref="LayoutStyle.Inset"/>), kept when the style is set: the final layout of every item
    /// reads it to skip the relative shift of the many that have none (row L2).
    /// </summary>
    public bool HasInset;

    /// <summary>
    /// A minimum or a maximum of the style is a sizing keyword (<see cref="LayoutStyle.HasSizingKeywordLimit"/>, row L3), kept
    /// when the style is set: a container reads it for each child without reading the child's style. Reading the style there,
    /// with a copy of the four limits, made a change in row L2's scene of absolutely positioned children 5.2 % slower than main;
    /// with this flag, 0.7 % (<c>layout-loop absolute change</c>, main and the branch alternated 12 times each).
    /// </summary>
    public bool HasKeywordLimits;

    /// <summary>
    /// The leaf's measure function takes one side from the other, as an image's ratio does, so that a layout gives it the known
    /// size too: the side a block's or a flex line's stretch decided (decided in Issue #2270). Other measure functions, like text,
    /// get none in a layout, Taffy's form (leaf.rs, RunMode::PerformLayout), which the fixtures of text-like measures follow.
    /// </summary>
    public bool MeasuresKnownSize;

    /// <summary>
    /// The style has no size, limit, aspect ratio, margin, padding, or border (<see cref="LayoutStyle.IsBare"/>, P02f), kept when
    /// the style is set: a grid reads it for each item, and then reads no more of the item's style.
    /// </summary>
    public bool IsBare;

    /// <summary>
    /// The style is bare and holds nothing else a grid reads of an item (<see cref="LayoutStyle.IsPlainGridItem"/>, P02f), kept
    /// when the style is set: a grid makes such an item from the flag alone. Reading the style of each item there was 5 % of the
    /// grid scene (<c>layout-loop grid</c>, P02f's second implementation PR).
    /// </summary>
    public bool IsPlainGridItem;

    /// <summary>
    /// The node is a grid with an axis that uses its parent grid's tracks (<see cref="LayoutStyle.IsSubgrid"/>, P02f2), kept when
    /// the style is set. Its results depend on the parent's tracks, not on its input alone: it keeps no layout entry, its
    /// measurements live only while the shared tracks keep their sizes in one run of the parent, and it is never a layout
    /// boundary (design §3.3, "The shape of P02f2").
    /// </summary>
    public bool IsSubgrid;

    /// <summary>
    /// Whether a leaf's content in its last committed layout is larger than its content box, so that its scrollable overflow
    /// (<see cref="MeasureCache.ContentRight"/>) goes past its box (design §3.4.1). A leaf whose content fits writes nothing there:
    /// writing every leaf's edges made the first layout of row L2's scene about 7 % slower (row V2).
    /// </summary>
    public bool ContentOverflows;

    /// <summary>
    /// The side that is the thickness of a line (<see cref="LayoutStyle.Line"/>), kept when the style is set: the draw stage reads it
    /// for each node it draws.
    /// </summary>
    public LineAxis Line;

    /// <summary>
    /// The number of children that are hidden or absolutely positioned (row L2), kept by <see cref="UiTree.AppendChild"/> and
    /// <see cref="UiTree.SetStyle"/>. Where it is 0, the usual case, a container's algorithm reads no child's style to find its
    /// items: reading it cost the relayout after one change of row L1a's scene about 5 % (another part of each child's node).
    /// </summary>
    public int OutOfFlowChildren;

    /// <summary>
    /// The index of the node's <see cref="ContentSnapshot"/> in <see cref="UiWindow.ContentSnapshots"/> plus 1; 0 when it has
    /// none (row L5). Next to the flags, in the struct's padding, so that finding the snapshot takes no search.
    /// </summary>
    public int ContentSnapshotSlot;

    /// <summary>
    /// Measures the content of a leaf; <see langword="null"/> for a leaf without content and for a container.
    /// </summary>
    public MeasureFunc? Measure;

    /// <summary>
    /// Returns the widths of a leaf's content, which answer its min-content and max-content width queries without a measuring
    /// run (row L4); <see langword="null"/> where <see cref="Measure"/> answers them.
    /// </summary>
    public IntrinsicWidthsFunc? IntrinsicWidths;

    /// <summary>
    /// The type of the last exception the leaf's measurement threw and the pass reported; <see langword="null"/> when none. The
    /// same type again is counted, not reported, until a change of the node clears it (design §2.4.1).
    /// </summary>
    public Type? ReportedFailure;

    /// <summary>
    /// The border widths the last layout run resolved, in logical pixels; the draw stage draws the border at them, and does not
    /// resolve the style again, since the layout resolves a percentage against a basis that differs case by case (design §5.0,
    /// "The draw stage and the frame drive").
    /// </summary>
    public Edges Border;

    /// <summary>
    /// The border box of the last layout run, relative to the parent's border box.
    /// </summary>
    public Rect Rect;

    /// <summary>
    /// A leaf's first baseline of the last layout run, from the top of the border box, or NaN when it has none (a parent
    /// synthesizes one from the border box, CSS Flexbox §9.4). A container's comes from <see cref="UiNode.BaselineChild"/>.
    /// </summary>
    public float FirstBaseline;

    /// <summary>
    /// The vertical shift of a relative position that the parent added to the Y of <see cref="Rect"/>. A baseline the parent reads
    /// through this node leaves it out: Chrome aligns by the baseline before the shift (Taffy's
    /// <c>block_container_baseline_ignores_relative_offset</c> and <c>grid_container_baseline_ignores_relative_offset</c>).
    /// </summary>
    public float RelativeY;

    /// <summary>
    /// The node is a block: it takes the baseline of its first child that has one, from <see cref="UiNode.BaselineChild"/>
    /// on. A flex container takes <see cref="UiNode.BaselineChild"/>'s, synthesized from its border box when it has none.
    /// </summary>
    public bool BaselineFromFirstChildWithOne;

    /// <summary>
    /// The parent decided both sides in the last layout run (design §2.4.1, a computed boundary unless the parent read the
    /// content).
    /// </summary>
    public bool CachedComputedBoundary;

    /// <summary>
    /// The input of the last layout run: the source of the constraint when the node is laid out again from the worklist.
    /// </summary>
    public LayoutInput LastInput;

    /// <summary>
    /// The node was laid out at least once, so <see cref="LastInput"/> holds.
    /// </summary>
    public bool WasLaidOut;

    /// <summary>
    /// The key of the last layout run, when <see cref="WasLaidOut"/>. A dirty node does not read it.
    /// </summary>
    public LayoutCacheKey CachedKey;

    /// <summary>
    /// Advanced each time the node's caches are dropped. A child read by this node keeps the generation of the read. It starts
    /// at 1, so that 0 means "never read"; after 2³² drops it would wrap to 0 and a read in that generation would look like
    /// none.
    /// </summary>
    public uint CacheGeneration;

    /// <summary>
    /// The parent's <see cref="CacheGeneration"/> when it last read this node's content (a measuring run or a baseline);
    /// 0 when it never did. While it matches, a cached result of the parent depends on this node's content, so a change inside
    /// goes on to the parent (design §2.4.1).
    /// </summary>
    public uint ContentReadGeneration;

    /// <summary>
    /// Whether a width this node measures can read its height input (Issue #1361): unknown until a key asks, then
    /// <see cref="HeightReads.No"/> or <see cref="HeightReads.Yes"/> for the node and its subtree. A change of style, of children,
    /// or of a leaf's widths sets it back to unknown on the node and its ancestors (LayoutCacheKey.ForgetHeightReads). While a
    /// node knows its value, its descendants know theirs.
    /// </summary>
    public HeightReads HeightReads;

    /// <summary>
    /// Whether the leaf's <see cref="IntrinsicWidths"/> once answered widths that depend on the height: from then on its width
    /// reads the height (<see cref="HeightReads"/>).
    /// </summary>
    public bool WidthsReadHeight;
}

/// <summary>
/// Whether a node's width can read the height input of a measuring run (<see cref="LayoutState.HeightReads"/>).
/// </summary>
internal enum HeightReads : byte
{
    /// <summary>Not known since the last change, nor before it.</summary>
    Unknown,

    /// <summary>Not known since the last change, and <see cref="No"/> before it: the measurements kept under keys without the height
    /// input are dropped if the node now reads the height.</summary>
    UnknownWasNo,

    /// <summary>The node and its subtree read no height input for a width, nor the kind of an indefinite available height.</summary>
    No,

    /// <summary>Something in the node or its subtree may read one.</summary>
    Yes,
}
