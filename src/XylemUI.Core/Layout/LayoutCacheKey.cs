using System.Runtime.CompilerServices;
using XylemUI.RecordTextSwitches.Core;

namespace XylemUI;

/// <summary>
/// Throwaway: moves the layout caches by 32 bytes.
/// </summary>
internal static class CodeBefore
{
    /// <summary>
    /// Takes 32 bytes of code.
    /// </summary>
    /// <param name="a">A number.</param>
    /// <param name="b">Another.</param>
    /// <returns>A number of the two.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    public static int Take(int a, int b) => (a * 1027) + (b * 4099) + 77777;
}

/// <summary>
/// What a cached layout result of a node depends on (design §2.4, §3.2): the input as far as it matters, and the versions of
/// the node's style, children, and descendants' layout.
/// </summary>
/// <param name="Known">The known sizes.</param>
/// <param name="KnownWidthIsDefinite">Whether the known width is definite; <see langword="true"/> when the width is not known.</param>
/// <param name="KnownHeightIsDefinite">The same, for the height.</param>
/// <param name="KnownHeightIsContentSize">
/// Whether the known height came from the node's own content; <see langword="false"/> when the height is not known. Next to the
/// other flags, in their padding, so that the key and the measurement cache keep their sizes.
/// </param>
/// <param name="Parent">The parent size, on the axes where the node's own style uses a percentage of it; NaN elsewhere.</param>
/// <param name="Available">The available space, on the axes whose size is not known; a fixed value elsewhere.</param>
/// <param name="SizingMode">Whether the node's size styles applied.</param>
/// <param name="LayoutStyleVersion">The node's <see cref="NodeVersions.LayoutStyle"/>.</param>
/// <param name="ChildStructureVersion">The node's <see cref="NodeVersions.Children"/>.</param>
/// <param name="DescendantLayoutVersion">The node's <see cref="NodeVersions.DescendantLayout"/>.</param>
internal readonly record struct LayoutCacheKey(
    OptionalSize Known,
    bool KnownWidthIsDefinite,
    bool KnownHeightIsDefinite,
    bool KnownHeightIsContentSize,
    OptionalSize Parent,
    AvailableSize Available,
    SizingMode SizingMode,
    ulong LayoutStyleVersion,
    ulong ChildStructureVersion,
    ulong DescendantLayoutVersion
)
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "LayoutCacheKey";
        }

        var text = RecordText.Begin("LayoutCacheKey");
        return RecordText.End(text, PrintMembers(text));
    }

    // Whether the node's algorithm can read the space of an axis whose size is known but not definite: a container's can (a flex
    // container reads whether its cross space is definite, Issue #1171); a leaf's cannot, as its known size replaces the space
    // (LayoutEngine.Leaf.cs, OrDefinite). The test is Compute's: a text, or a node with no child that is not a virtualized list.
    // Keyed by the space, a leaf would keep one entry for each space its known size is measured in, and fill its four (PR #1766).
    private static bool ReadsKnownSpace(in UiNode node) =>
        node.Text is null && (!node.FirstChild.IsNone || node.Layout.Style.Algorithm is LayoutAlgorithm.Virtual);

    /// <summary>
    /// Gets or sets a value indicating whether every node is taken to read the height (<see cref="HeightReads.Yes"/>), so that every
    /// key is exact: the tests compare the keys without the height with the exact ones on the same trees. It is read only when a
    /// node's flag is found, not by each key. Set it before the tree's first layout.
    /// </summary>
    internal static bool EveryNodeReadsHeightForTests { get; set; }

    /// <summary>
    /// Returns the key of a measuring run's <paramref name="input"/> for <paramref name="node"/>. A run that asks for one axis of a
    /// node whose width reads no height input (<see cref="HeightReads"/>) is keyed as the same run without its height input, and
    /// a min-content available height as a max-content one, so that the runs of one width at many heights share one entry. A result is stored under this key; a lookup tries
    /// this key first where the node is known to read no height, and otherwise the exact key first and this one after a miss
    /// (<see cref="Lookup"/>).
    /// </summary>
    /// <param name="tree">The tree that holds <paramref name="node"/>.</param>
    /// <param name="handle">The node's handle.</param>
    /// <param name="node">The node the input is for.</param>
    /// <param name="input">The layout input.</param>
    /// <returns>The key of <paramref name="input"/> for <paramref name="node"/>.</returns>
    public static LayoutCacheKey Of(UiTree tree, NodeHandle handle, in UiNode node, in LayoutInput input)
    {
        if (input.Axis != RequestedAxis.Both)
        {
            // The node's flag is read only where its key would lose something: most width-only runs ask with no height already.
            if (Drops(in node, in input))
            {
                if (ReadsNoHeight(tree, handle, in node))
                {
                    LayoutInput same = Equivalent(in node, in input);
                    return Of(in node, in same);
                }
            }
            else if (node.Layout.HeightReads == HeightReads.UnknownWasNo)
            {
                // A node that read no height before may keep an entry under the key of this input that held for another height:
                // finding its flag drops it if the node reads the height now.
                _ = Find(tree, handle);
            }
        }

        return Of(in node, in input);
    }

    /// <summary>
    /// Returns the key a lookup of <paramref name="input"/> tries first. A node known to read no height, asked for one axis with a
    /// height input its key drops, gets the key without the height, the one its results are stored under: the exact key would miss.
    /// Any other node gets the exact key, and <paramref name="exact"/> tells the lookup to try the key without the height after a
    /// miss (<see cref="TryWithoutHeight"/>); the flag is read only there, so that a lookup that hits pays nothing for it. A node
    /// that read no height before its last change finds its flag first, which drops the entries kept under keys without the height
    /// if it reads the height now: an exact key could match one of them.
    /// </summary>
    /// <param name="tree">The tree that holds <paramref name="node"/>.</param>
    /// <param name="handle">The node's handle.</param>
    /// <param name="node">The node the input is for.</param>
    /// <param name="input">The layout input.</param>
    /// <param name="exact">Whether the key is the exact key.</param>
    /// <returns>The key to try first.</returns>
    public static LayoutCacheKey Lookup(UiTree tree, NodeHandle handle, in UiNode node, in LayoutInput input, out bool exact)
    {
        switch (node.Layout.HeightReads)
        {
            case HeightReads.No when input.Axis != RequestedAxis.Both && Drops(in node, in input):
                exact = false;
                LayoutInput same = Equivalent(in node, in input);
                return Of(in node, in same);
            case HeightReads.UnknownWasNo:
                _ = Find(tree, handle);
                break;
        }

        exact = true;
        return Of(in node, in input);
    }

    /// <summary>
    /// Replaces <paramref name="key"/> with the key of <paramref name="input"/> without its height, when it differs from the exact
    /// key and the node reads no height (<see cref="Of(UiTree, NodeHandle, in UiNode, in LayoutInput)"/>).
    /// </summary>
    /// <param name="tree">The tree that holds <paramref name="node"/>.</param>
    /// <param name="handle">The node's handle.</param>
    /// <param name="node">The node the input is for.</param>
    /// <param name="input">The layout input.</param>
    /// <param name="key">The exact key; the key without the height when the method returns <see langword="true"/>.</param>
    /// <returns>Whether there is a key without the height to try.</returns>
    public static bool TryWithoutHeight(UiTree tree, NodeHandle handle, in UiNode node, in LayoutInput input, ref LayoutCacheKey key)
    {
        if (input.Axis == RequestedAxis.Both || !Drops(in node, in input) || !ReadsNoHeight(tree, handle, in node))
        {
            return false;
        }

        LayoutInput same = Equivalent(in node, in input);
        key = Of(in node, in same);
        return true;
    }

    // Whether the key of a one-axis input without its height differs from its exact key (Equivalent).
    private static bool Drops(in UiNode node, in LayoutInput input)
    {
        OptionalSize known = input.KnownDimensions;
        return input.Axis == RequestedAxis.Horizontal && float.IsNaN(known.Width) && ReadsKnownSpace(in node)
            ? !float.IsNaN(known.Height)
                || input.Available.Height.Kind != AvailableSpaceKind.MaxContent
                || (node.Layout.UsesPercentOfParentHeight && !float.IsNaN(input.ParentSize.Height))
            : float.IsNaN(known.Height) && input.Available.Height.Kind == AvailableSpaceKind.MinContent;
    }

    // The input that answers the same as input for a node whose width reads no height input: a width-only run of a container
    // with no known width does not read the height inputs, and no run tells a min-content available height from a max-content
    // one.
    private static LayoutInput Equivalent(in UiNode node, in LayoutInput input)
    {
        OptionalSize known = input.KnownDimensions;
        AvailableSize available = input.Available;
        OptionalSize parent = input.ParentSize;
        bool heightDefinite = input.KnownHeightIsDefinite;
        bool heightContent = input.KnownHeightIsContentSize;
        if (input.Axis == RequestedAxis.Horizontal && float.IsNaN(known.Width) && ReadsKnownSpace(in node))
        {
            known = new OptionalSize(known.Width, float.NaN);
            available = new AvailableSize(available.Width, AvailableSpace.MaxContent);
            parent = new OptionalSize(parent.Width, float.NaN);
            heightDefinite = false;
            heightContent = false;
        }
        else if (float.IsNaN(known.Height) && available.Height.Kind == AvailableSpaceKind.MinContent)
        {
            available = new AvailableSize(available.Width, AvailableSpace.MaxContent);
        }

        return new LayoutInput(known, input.KnownWidthIsDefinite, heightDefinite, parent, available, input.SizingMode, input.Axis, heightContent);
    }

    // Whether the node and its subtree read no height input for a width (LayoutState.HeightReads), found once after each change
    // from the children's values: a node that knows its value is not visited again.
    private static bool ReadsNoHeight(UiTree tree, NodeHandle handle, in UiNode node) =>
        node.Layout.HeightReads switch
        {
            HeightReads.No => true,
            HeightReads.Yes => false,
            _ => Find(tree, handle) == HeightReads.No,
        };

    private static HeightReads Find(UiTree tree, NodeHandle handle)
    {
        ref UiNode node = ref tree.Nodes.GetRef(handle);
        HeightReads reads = ReadsHeightItself(in node) ? HeightReads.Yes : HeightReads.No;
        for (NodeHandle child = node.FirstChild; reads == HeightReads.No && !child.IsNone; )
        {
            ref UiNode c = ref tree.Nodes.GetRef(child);
            reads = c.Layout.HeightReads is HeightReads.No or HeightReads.Yes ? c.Layout.HeightReads : Find(tree, child);
            child = c.NextSibling;
        }

        // A node that read no height before keeps measurements under keys without one, which hold no more.
        if (reads == HeightReads.Yes && node.Layout.HeightReads == HeightReads.UnknownWasNo)
        {
            tree.MeasuresOf(handle).Clear();
        }

        node.Layout.HeightReads = reads;
        return reads;
    }

    // What in a node's own style or content can turn a height input into a width: an aspect ratio; a leaf measured by a function
    // that gives no content widths, which may read anything it is given, or whose widths once depended on the height; an algorithm
    // that sizes rows and columns together (a grid, cells, a subgrid), places its children by the height (a virtualized list, a
    // column that wraps, or one that hides the children that do not fit), or scales its content into its box (a viewbox).
    private static bool ReadsHeightItself(in UiNode node)
    {
        if (EveryNodeReadsHeightForTests)
        {
            return true;
        }

        ref readonly LayoutStyle style = ref node.Layout.Style;
        if (style.HasAspectRatio || node.Layout.IsSubgrid)
        {
            return true;
        }

        if (node.Text is not null)
        {
            return false;
        }

        if (node.Layout.Measure is not null)
        {
            return node.Layout.IntrinsicWidths is null || node.Layout.WidthsReadHeight;
        }

        // A wrapping column breaks its lines at its height, and a column that hides the children that do not fit
        // (UiTree.SetOverflowRow) hides them by its height: either's width follows its height.
        return style.Algorithm switch
        {
            LayoutAlgorithm.Block => false,
            LayoutAlgorithm.Flex flex => (flex.Props.Wrap != FlexWrap.NoWrap || node.IsOverflowRow)
                && flex.Props.Direction is FlexDirection.Column or FlexDirection.ColumnReverse,
            _ => true,
        };
    }

    /// <summary>
    /// Forgets <see cref="LayoutState.HeightReads"/> of a node and its ancestors, after a change of the node's style, children, or
    /// content widths. An ancestor that does not know its value already has ancestors that do not either.
    /// </summary>
    /// <param name="tree">The tree that holds <paramref name="handle"/>.</param>
    /// <param name="handle">The node that changed.</param>
    public static void ForgetHeightReads(UiTree tree, NodeHandle handle)
    {
        while (!handle.IsNone)
        {
            ref UiNode n = ref tree.Nodes.GetRef(handle);
            switch (n.Layout.HeightReads)
            {
                case HeightReads.No:
                    n.Layout.HeightReads = HeightReads.UnknownWasNo;
                    break;
                case HeightReads.Yes:
                    n.Layout.HeightReads = HeightReads.Unknown;
                    break;
                default:
                    return;
            }

            handle = n.Parent;
        }
    }

    /// <summary>
    /// Notes that a leaf's content widths depend on the height: its width reads the height from now on, and so do its ancestors'.
    /// </summary>
    /// <param name="tree">The tree that holds <paramref name="handle"/>.</param>
    /// <param name="handle">The leaf.</param>
    public static void NoteWidthsReadHeight(UiTree tree, NodeHandle handle)
    {
        ref UiNode node = ref tree.Nodes.GetRef(handle);
        if (!node.Layout.WidthsReadHeight)
        {
            node.Layout.WidthsReadHeight = true;
            ForgetHeightReads(tree, handle);
        }
    }

    /// <summary>
    /// Returns the key of <paramref name="input"/> for <paramref name="node"/> with every input that can change the result: the
    /// key of a layout run, which <see cref="MatchesInput"/> compares with. The available space of an axis whose size is
    /// known and definite does not change the result (Taffy keys the same way), and neither does the parent size on an axis where
    /// the node uses no percentage of it (design §3.2). A container's known size that is not definite keeps the space: a flex
    /// container reads whether its cross space is definite then (Issue #1171). A leaf's does not, as the leaf does not read it.
    /// </summary>
    /// <param name="node">The node the input is for.</param>
    /// <param name="input">The layout input.</param>
    /// <returns>The key of <paramref name="input"/> for <paramref name="node"/>.</returns>
    public static LayoutCacheKey Of(in UiNode node, in LayoutInput input)
    {
        OptionalSize known = input.KnownDimensions;
        bool knownWidth = !float.IsNaN(known.Width);
        bool knownHeight = !float.IsNaN(known.Height);
        bool container = ReadsKnownSpace(in node);
        bool spaceWidth = !knownWidth || (container && !input.KnownWidthIsDefinite);
        bool spaceHeight = !knownHeight || (container && !input.KnownHeightIsDefinite);
        return new(
            known,
            !knownWidth || input.KnownWidthIsDefinite,
            !knownHeight || input.KnownHeightIsDefinite,
            knownHeight && input.KnownHeightIsContentSize,
            new OptionalSize(
                node.Layout.UsesPercentOfParentWidth ? input.ParentSize.Width : float.NaN,
                node.Layout.UsesPercentOfParentHeight ? input.ParentSize.Height : float.NaN
            ),
            new AvailableSize(spaceWidth ? input.Available.Width : default, spaceHeight ? input.Available.Height : default),
            input.SizingMode,
            node.Versions.LayoutStyle,
            node.Versions.Children,
            node.Versions.DescendantLayout
        );
    }

    /// <summary>
    /// Returns a value indicating whether both keys stand for the same input and versions. Field by field, NaN equal to NaN:
    /// the compiler's comparison went through a comparer per field and cost about 200 ns a hit in a scan of the measurement
    /// cache (row L1a's layout scenario).
    /// </summary>
    /// <param name="other">The key to compare with.</param>
    /// <returns><see langword="true"/> if the keys are equal; otherwise, <see langword="false"/>.</returns>
    public bool Equals(LayoutCacheKey other) => Matches(in other);

    /// <summary>
    /// Returns the same as <see cref="Equals(LayoutCacheKey)"/> without copying the other key.
    /// </summary>
    /// <param name="other">The key to compare with.</param>
    /// <returns><see langword="true"/> if the keys are equal; otherwise, <see langword="false"/>.</returns>
    public bool Matches(in LayoutCacheKey other) =>
        DescendantLayoutVersion == other.DescendantLayoutVersion
        && LayoutStyleVersion == other.LayoutStyleVersion
        && ChildStructureVersion == other.ChildStructureVersion
        && Same(Known.Width, other.Known.Width)
        && Same(Known.Height, other.Known.Height)
        && Available.Width.Kind == other.Available.Width.Kind
        && Available.Height.Kind == other.Available.Height.Kind
        && Available.Width.Value == other.Available.Width.Value
        && Available.Height.Value == other.Available.Height.Value
        && Same(Parent.Width, other.Parent.Width)
        && Same(Parent.Height, other.Parent.Height)
        && KnownWidthIsDefinite == other.KnownWidthIsDefinite
        && KnownHeightIsDefinite == other.KnownHeightIsDefinite
        && KnownHeightIsContentSize == other.KnownHeightIsContentSize
        && SizingMode == other.SizingMode;

    /// <summary>
    /// Returns the same as <see cref="Matches"/> with the key of <paramref name="input"/> for <paramref name="node"/>, without
    /// making that key: a parent asks it of every clean child it lays out again (row L4).
    /// </summary>
    /// <param name="node">The node the input is for.</param>
    /// <param name="input">The layout input.</param>
    /// <returns><see langword="true"/> if this key equals the key of <paramref name="input"/>; otherwise, <see langword="false"/>.</returns>
    public bool MatchesInput(in UiNode node, in LayoutInput input)
    {
        OptionalSize known = input.KnownDimensions;
        bool knownWidth = !float.IsNaN(known.Width);
        bool knownHeight = !float.IsNaN(known.Height);
        return DescendantLayoutVersion == node.Versions.DescendantLayout
            && LayoutStyleVersion == node.Versions.LayoutStyle
            && ChildStructureVersion == node.Versions.Children
            && Same(Known.Width, known.Width)
            && Same(Known.Height, known.Height)
            && (
                (knownWidth && (input.KnownWidthIsDefinite || !ReadsKnownSpace(in node)))
                || (Available.Width.Kind == input.Available.Width.Kind && Available.Width.Value == input.Available.Width.Value)
            )
            && (
                (knownHeight && (input.KnownHeightIsDefinite || !ReadsKnownSpace(in node)))
                || (Available.Height.Kind == input.Available.Height.Kind && Available.Height.Value == input.Available.Height.Value)
            )
            && (!node.Layout.UsesPercentOfParentWidth || Same(Parent.Width, input.ParentSize.Width))
            && (!node.Layout.UsesPercentOfParentHeight || Same(Parent.Height, input.ParentSize.Height))
            && KnownWidthIsDefinite == (!knownWidth || input.KnownWidthIsDefinite)
            && KnownHeightIsDefinite == (!knownHeight || input.KnownHeightIsDefinite)
            && KnownHeightIsContentSize == (knownHeight && input.KnownHeightIsContentSize)
            && SizingMode == input.SizingMode;
    }

    /// <inheritdoc />
    /// <remarks>
    /// Written by hand with <see cref="Equals(LayoutCacheKey)"/>, which replaces the compiler's comparison for its cost; the
    /// caches compare keys and never hash them.
    /// </remarks>
    public override int GetHashCode() => HashCode.Combine(Known, Available, Parent, DescendantLayoutVersion, LayoutStyleVersion);

    private static bool Same(float a, float b) => a == b || (float.IsNaN(a) && float.IsNaN(b));
}

/// <summary>
/// The results of the measuring runs of a node (design §3.2): <see cref="Capacity"/> entries, the one not used for longest
/// overwritten first (Taffy's cache of measurements).
/// </summary>
internal struct MeasureCache
{
    /// <summary>
    /// The number of entries: 9 in L1a; 4 since a leaf's min-content and max-content widths come from its content widths
    /// (row L4: the same runs, 360 bytes a node instead of 760; with 2, a width change took three times as long).
    /// </summary>
    public const int Capacity = 4;

    /// <summary>
    /// The results of the node's base-size step as a flex item, in its container's last measuring run (row L4). A container is
    /// measured and laid out with different inputs in one pass, so each kind of run keeps its own. They sit here, apart from
    /// the node: on the node they made it 656 bytes instead of 528, and a width change 11 to 14 % slower.
    /// </summary>
    public FlexBaseMemo MeasureBase;

    /// <summary>
    /// The same, in its container's last layout run.
    /// </summary>
    public FlexBaseMemo LayoutBase;

    /// <summary>
    /// What the node's container placed it with in its last layout run, when the node is absolutely positioned (row L7). Such a
    /// node is no flex item, but this does not share the space of <see cref="MeasureBase"/> and <see cref="LayoutBase"/>: the
    /// content-change step restores each of those apart when its <c>Valid</c> is false, which over this memo's bytes could bring
    /// back half of an old one. Apart, the cache is 568 bytes a node instead of 512, and the scenes of rows L1a, L1b, and L2
    /// overlapped main in rounds ordered main, L7, L7, main (<c>docs/benchmarks/l7-layout.md</c>).
    /// </summary>
    public LayoutEngine.AbsoluteMemo Absolute;

    /// <summary>
    /// The node's style lengths in pixels, resolved when the style is set, where <see cref="LayoutState.HasBox"/>: the flex
    /// items and the leaves' content widths read them instead of resolving the style each time (row L4). They come from the
    /// style, not from a run, so <see cref="Clear"/> keeps them. They sit here, next to the base sizes a container reads in the
    /// same step, apart from the node: on the node, with the fields of row L2, the node was 576 bytes instead of 528 and the
    /// relayout after one change of row L1a's scene about 4 % slower.
    /// </summary>
    public ResolvedBox Box;

    /// <summary>
    /// A leaf's right and bottom edges of its scrollable overflow in its last committed layout, from its padding box's corner, when
    /// its content is larger than its content box (<see cref="LayoutState.ContentOverflows"/>): its content from the measure
    /// function or its text (Taffy main's leaf.rs, design §3.4.1). A scroll container's range reads them through the leaves under
    /// it. They sit here, apart from the node: on it, with every container's edges collected in the layout, they made the node 584
    /// bytes and a width change of row L1a's scene 20 to 35 % slower (row V2).
    /// </summary>
    public float ContentRight;

    /// <summary>
    /// The bottom edge (<see cref="ContentRight"/>).
    /// </summary>
    public float ContentBottom;

    private Entries _entries;
    private ushort _recentlyUsed;
    private byte _next;
    private byte _count;

    // The content widths of a leaf (row L4), as Chromium keeps them: one answer for every height unless they depend on it, and
    // then the answer for the last height asked.
    private IntrinsicWidths _anyHeight;
    private IntrinsicWidths _atHeight;
    private float _height;
    private bool _hasAnyHeight;
    private bool _hasAtHeight;

    // After the flags, in the struct's padding: as a field before the entries it made the cache 464 bytes a node instead of 456,
    // and the first layout of row L1a's scene (S6b's meaning) 7 % slower whichever build ran first in a round; here it is level
    // with L4 in rounds ordered L4, L5, L5, L4 (docs/benchmarks/l5-layout.md).
    private uint _evictedGeneration;

    /// <summary>
    /// Gets or sets the parent's <see cref="LayoutState.CacheGeneration"/> when an entry or the content widths for one height were
    /// overwritten; 0 when none was. While it matches, a value the parent read may be gone, so a change of content cannot be
    /// compared with it and goes on to the parent (design §2.4.1, row L5).
    /// </summary>
    public uint EvictedGeneration
    {
        readonly get => _evictedGeneration;
        set => _evictedGeneration = value;
    }

    /// <summary>
    /// Returns the content widths kept for a content height of <paramref name="knownHeight"/> (NaN when it is not decided).
    /// </summary>
    /// <param name="knownHeight">The content height, or NaN.</param>
    /// <param name="widths">The kept widths, or <see langword="default"/> when none serve <paramref name="knownHeight"/>.</param>
    /// <returns><see langword="true"/> if widths were kept for <paramref name="knownHeight"/>; otherwise, <see langword="false"/>.</returns>
    public readonly bool TryGetIntrinsicWidths(float knownHeight, out IntrinsicWidths widths)
    {
        if (_hasAnyHeight && (!_anyHeight.DependsOnHeight || float.IsNaN(knownHeight)))
        {
            widths = _anyHeight;
            return true;
        }

        if (_hasAtHeight && !float.IsNaN(knownHeight) && _height == knownHeight)
        {
            widths = _atHeight;
            return true;
        }

        widths = default;
        return false;
    }

    /// <summary>
    /// Keeps the content widths returned for <paramref name="knownHeight"/>.
    /// </summary>
    /// <param name="knownHeight">The content height the widths were measured at, or NaN.</param>
    /// <param name="widths">The widths to keep.</param>
    /// <returns><see langword="true"/> if they replace the widths kept for another height; otherwise, <see langword="false"/>.</returns>
    public bool StoreIntrinsicWidths(float knownHeight, IntrinsicWidths widths)
    {
        if (float.IsNaN(knownHeight) || !widths.DependsOnHeight)
        {
            _anyHeight = widths;
            _hasAnyHeight = true;
            return false;
        }

        bool overwrites = _hasAtHeight && _height != knownHeight;
        _atHeight = widths;
        _height = knownHeight;
        _hasAtHeight = true;
        return overwrites;
    }

    /// <summary>
    /// Returns the content widths kept for every height, if any.
    /// </summary>
    /// <param name="widths">The kept widths; meaningless when the method returns <see langword="false"/>.</param>
    /// <returns><see langword="true"/> if widths for every height are kept; otherwise, <see langword="false"/>.</returns>
    public readonly bool TryGetAnyHeightWidths(out IntrinsicWidths widths)
    {
        widths = _anyHeight;
        return _hasAnyHeight;
    }

    /// <summary>
    /// Returns the content widths kept for one height, and that height, if any.
    /// </summary>
    /// <param name="knownHeight">The height the widths were kept for; meaningless when the method returns <see langword="false"/>.</param>
    /// <param name="widths">The kept widths; meaningless when the method returns <see langword="false"/>.</param>
    /// <returns><see langword="true"/> if widths for one height are kept; otherwise, <see langword="false"/>.</returns>
    public readonly bool TryGetAtHeightWidths(out float knownHeight, out IntrinsicWidths widths)
    {
        knownHeight = _height;
        widths = _atHeight;
        return _hasAtHeight;
    }

    /// <summary>
    /// Gets the number of entries.
    /// </summary>
    public readonly int Count => _count;

    /// <summary>
    /// Returns the entry at <paramref name="index"/>, below <see cref="Count"/>.
    /// </summary>
    /// <param name="index">The entry's index, from 0 to below <see cref="Count"/>.</param>
    /// <param name="key">The entry's key.</param>
    /// <param name="axis">The axes the entry was measured for.</param>
    /// <param name="size">The entry's size.</param>
    /// <param name="baseline">The entry's first baseline, or NaN when the node had none.</param>
    public readonly void GetEntry(int index, out LayoutCacheKey key, out RequestedAxis axis, out Size size, out float baseline)
    {
        ref readonly Entry entry = ref _entries[index];
        key = entry.Key;
        axis = entry.Axis;
        size = entry.Size;
        baseline = entry.Baseline;
    }

    /// <summary>
    /// Returns the size cached for <paramref name="key"/>. An entry measured for both axes serves either; one measured for one
    /// axis serves only that axis, since its other axis means nothing.
    /// </summary>
    /// <param name="key">The key of the measuring run's input.</param>
    /// <param name="axis">The axes the run asks for.</param>
    /// <param name="size">The cached size, or <see langword="default"/> when no entry serves the request.</param>
    /// <param name="baseline">The cached first baseline from the top of the border box, NaN when the node had none or no entry
    /// serves the request.</param>
    /// <returns><see langword="true"/> if an entry serves the request; otherwise, <see langword="false"/>.</returns>
    public bool TryGet(in LayoutCacheKey key, RequestedAxis axis, out Size size, out float baseline)
    {
        for (int i = 0; i < _count; i++)
        {
            ref Entry entry = ref _entries[i];
            if ((entry.Axis == RequestedAxis.Both || entry.Axis == axis) && entry.Key.Matches(in key))
            {
                _recentlyUsed |= (ushort)(1 << i);
                size = entry.Size;
                baseline = entry.Baseline;
                return true;
            }
        }

        size = default;
        baseline = float.NaN;
        return false;
    }

    /// <summary>
    /// Keeps the size of a measuring run.
    /// </summary>
    /// <param name="key">The key of the run's input.</param>
    /// <param name="axis">The axes the run measured.</param>
    /// <param name="size">The measured size.</param>
    /// <param name="baseline">The measured first baseline from the top of the border box, or NaN when the node has none: a real
    /// baseline is finite, so NaN needs no flag, and reading it is one comparison.</param>
    /// <returns><see langword="true"/> if it replaces the entry of another input; otherwise, <see langword="false"/>.</returns>
    public bool Store(in LayoutCacheKey key, RequestedAxis axis, Size size, float baseline)
    {
        for (int i = 0; i < _count; i++)
        {
            ref Entry existing = ref _entries[i];
            if (existing.Axis == axis && existing.Key.Matches(in key))
            {
                existing.Size = size;
                existing.Baseline = baseline;
                _recentlyUsed |= (ushort)(1 << i);
                return false;
            }
        }

        int index;
        bool overwrites = _count == Capacity;
        if (!overwrites)
        {
            index = _count++;
        }
        else
        {
            // The clock of Taffy's cache: skip, and clear, the entries used since the hand last passed them.
            while ((_recentlyUsed & (1 << _next)) != 0)
            {
                _recentlyUsed &= (ushort)~(1 << _next);
                _next = (byte)((_next + 1) % Capacity);
            }

            index = _next;
            _next = (byte)((_next + 1) % Capacity);
        }

        _entries[index] = new Entry
        {
            Key = key,
            Axis = axis,
            Size = size,
            Baseline = baseline,
        };
        _recentlyUsed |= (ushort)(1 << index);
        return overwrites;
    }

    /// <summary>
    /// Drops every entry and the content widths.
    /// </summary>
    public void Clear()
    {
        _count = 0;
        _next = 0;
        _recentlyUsed = 0;
        _hasAnyHeight = false;
        _hasAtHeight = false;
        _evictedGeneration = 0;
        MeasureBase = default;
        LayoutBase = default;
        Absolute = default;
    }

    /// <summary>
    /// Gives every entry the node's current descendant version: a layout run moved the children, and a measurement does not
    /// depend on where they were placed (a change of content inside drops the cache instead).
    /// </summary>
    /// <param name="descendantLayoutVersion">The node's current <see cref="NodeVersions.DescendantLayout"/>.</param>
    public void Restamp(ulong descendantLayoutVersion)
    {
        for (int i = 0; i < _count; i++)
        {
            ref Entry entry = ref _entries[i];
            entry.Key = entry.Key with { DescendantLayoutVersion = descendantLayoutVersion };
        }
    }

    // The baseline fills the 4 bytes the entry's alignment of 8 left after the size: an entry is 80 bytes with or without it, and the
    // cache 576 bytes a node (Issue #1161, MeasureCacheLayoutTests).
    private struct Entry
    {
        public LayoutCacheKey Key;
        public RequestedAxis Axis;
        public Size Size;
        public float Baseline;
    }

    [InlineArray(Capacity)]
    private struct Entries
    {
        private Entry _first;
    }
}

/// <summary>
/// Throwaway: keeps what follows the layout caches where it was.
/// </summary>
internal static class CodeAfter
{
    /// <summary>
    /// Takes 32 bytes of code.
    /// </summary>
    /// <param name="a">A number.</param>
    /// <param name="b">Another.</param>
    /// <returns>A number of the two.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    public static int Take(int a, int b) => (a * 2051) + (b * 8209) + 99999;
}
