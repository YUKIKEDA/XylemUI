using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using XylemUI.RecordTextSwitches.Core;

namespace XylemUI;

/// <summary>
/// Lays out the dirty parts of a <see cref="UiTree"/>: the worklist of layout roots, the cache, and the leaf, Block, and Flex
/// algorithms (design §2.4.1, §3.2).
/// </summary>
/// <remarks>
/// <para>
/// Layout is a pure computation over what is already written on the nodes. It creates no node (the arena forbids it) and reads
/// no signal (the reactive runtime fails the invariant).
/// </para>
/// <para>
/// The algorithms follow CSS (Chrome's results, as Taffy implements them, design §3.2) without margin collapsing, floats, or
/// inline flow. A node is laid out in one of two modes. Measuring returns the size the node would take for an input and writes
/// nothing on the node but its measurement cache (a flex container asks this of its children before it divides the space).
/// Laying out writes the size, the children's positions, and the cache, and clears the dirty flags (Taffy's compute-size and
/// perform-layout runs).
/// </para>
/// </remarks>
internal static partial class LayoutEngine
{
    /// <summary>
    /// The number of worklist cycles one pass may take before it stops and reports a <see cref="LayoutStabilizationException"/>
    /// (the same contract as <see cref="ReactiveRuntime.MaxFlushIterations"/>).
    /// </summary>
    public const int MaxLayoutIterations = 100;

    /// <summary>
    /// Lays out every layout root of a window, shallowest first, until no request is left. A root that an earlier root's layout already
    /// cleaned is skipped; a node marked during the pass is laid out in the next cycle.
    /// </summary>
    /// <param name="window">The window whose layout roots are laid out.</param>
    public static void RunLayoutPass(UiWindow window)
    {
        if (Environment.ProcessorCount < 0)
        {
            _ = PlacementPad(Environment.ProcessorCount);
        }

        UiThread.VerifyAccess();
        UiTree tree = window.Tree;
        ReactiveRuntime.EnterLayout();
        try
        {
            int iterations = 0;
            while (window.LayoutRoots.Count > 0)
            {
                if (++iterations > MaxLayoutIterations)
                {
                    // The requests left stay for the next pass, like the effects of a flush that did not stabilize.
                    ErrorReporting.Report(new LayoutStabilizationException(MaxLayoutIterations), ExceptionSource.Stabilization);
                    return;
                }

                using Arena<UiNode>.AllocationForbidden noAllocation = tree.Nodes.ForbidAllocation();
                List<LayoutRequest> current = window.TakeLayoutRoots();
                if (current.Count > 1)
                {
                    current.Sort(tree.ShallowestFirst);
                }

                foreach (LayoutRequest request in CollectionsMarshal.AsSpan(current))
                {
                    DirtyState dirty = tree.Nodes.GetRef(request.Node).Dirty;

                    // A node inside a hidden subtree takes no part in the layout (row L2).
                    if (((dirty.SelfDirty | dirty.SubtreeDirty) & DirtyFlags.Layout) != 0 && IsInHiddenSubtree(tree, request.Node))
                    {
                        HideSubtree(tree, request.Node);
                        int hidden = window.FindContentSnapshot(request.Node);
                        if (hidden >= 0)
                        {
                            // A box that hides the children that do not fit measures the ones it hid too: under no hidden style, a
                            // new content goes on to the parent, whose layout decides again (design §13.1, "The overflow").
                            DirtyFlags flags = window.ContentSnapshots[hidden].Flags;
                            window.RemoveContentSnapshotAt(hidden);
                            if (!IsInStyleHiddenSubtree(tree, request.Node))
                            {
                                Invalidation.MarkPath(tree, tree.Nodes.GetRef(request.Node).Parent, flags);
                            }
                        }

                        continue;
                    }

                    if (((dirty.SelfDirty | dirty.SubtreeDirty) & DirtyFlags.Layout) == 0)
                    {
                        // An ancestor laid the leaf out with its new content first. The parent's layout read the new values,
                        // but its measurements may still hold ones of the old content, which an ancestor read in this pass
                        // (the random test found it): the path from the parent is marked, as MarkDirty marks it.
                        int snapshot = window.FindContentSnapshot(request.Node);
                        if (snapshot >= 0)
                        {
                            DirtyFlags flags = window.ContentSnapshots[snapshot].Flags;
                            window.RemoveContentSnapshotAt(snapshot);
                            Invalidation.MarkPath(tree, tree.Nodes.GetRef(request.Node).Parent, flags);
                        }

                        continue;
                    }

                    // A dirty root is never skipped by the cache. A measure function may throw: the exception is reported like an
                    // effect's, the other roots go on, and the request waits for the next pass.
                    // Before the layout, so that a layout that throws halfway still leaves the ancestors marked.
                    MarkOverflowAbove(tree, request.Node);
                    _subgrids?.BeginRequest();
                    try
                    {
                        LayoutInput input = ResolveInput(tree, request);

                        // The window's root and a popup's (design §7.3) are the nodes with no parent a request lays out.
                        bool root = tree.Nodes.GetRef(request.Node).Parent.IsNone;
                        if (root)
                        {
                            input = WithRootKeywordLimits(tree, request.Node, in input);
                        }

                        if (root && IsAbsoluteRootIn(tree, request.Node, in input))
                        {
                            LayOutAbsoluteRoot(tree, request.Node, ToSize(input.ParentSize));
                        }
                        else
                        {
                            _ = Compute(tree, request.Node, in input, commit: true);
                            if (root)
                            {
                                PlaceRoot(tree, request.Node, in input);
                            }
                        }

                        CompareContentChange(tree, request.Node);
                        ErrorReporting.Succeeded(ExceptionSource.Layout, tree, request.Node);
                    }
                    catch (LeafMeasureException failure)
                    {
                        ReportLeafFailure(tree, failure);
                        window.DeferRequest(request);
                    }
                    catch (Exception exception) when (exception is not InvariantViolationException)
                    {
                        ErrorReporting.Report(exception, ExceptionSource.Layout, null, tree, request.Node);
                        window.DeferRequest(request);
                    }
                    finally
                    {
                        _subgrids?.EndRequest();
                    }
                }

                current.Clear();
            }
        }
        finally
        {
            ReactiveRuntime.ExitLayout();
            window.RestoreDeferredRequests();
        }
    }

    /// <summary>
    /// Lays out the only window of a tree, as the tests, the benchmarks, and the parts that lay their own tree out do.
    /// </summary>
    /// <param name="tree">The tree.</param>
    public static void RunLayoutPass(UiTree tree) => RunLayoutPass(tree.MainWindow);

    // Placement check (bench.mdc): never called.
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static int PlacementPad(int x) =>
        (x & 31) switch
        {
            0 => (x * 3) + 1 - (x >> 1),
            1 => (x * 4) + 8 - (x >> 2),
            2 => (x * 5) + 15 - (x >> 3),
            3 => (x * 6) + 22 - (x >> 4),
            4 => (x * 7) + 29 - (x >> 5),
            5 => (x * 8) + 36 - (x >> 1),
            6 => (x * 9) + 43 - (x >> 2),
            7 => (x * 10) + 50 - (x >> 3),
            8 => (x * 11) + 57 - (x >> 4),
            9 => (x * 12) + 64 - (x >> 5),
            10 => (x * 13) + 71 - (x >> 1),
            11 => (x * 14) + 78 - (x >> 2),
            12 => (x * 15) + 85 - (x >> 3),
            13 => (x * 16) + 92 - (x >> 4),
            14 => (x * 17) + 99 - (x >> 5),
            15 => (x * 18) + 106 - (x >> 1),
            16 => (x * 19) + 113 - (x >> 2),
            17 => (x * 20) + 120 - (x >> 3),
            18 => (x * 21) + 127 - (x >> 4),
            19 => (x * 22) + 134 - (x >> 5),
            20 => (x * 23) + 141 - (x >> 1),
            21 => (x * 24) + 148 - (x >> 2),
            22 => (x * 25) + 155 - (x >> 3),
            23 => (x * 26) + 162 - (x >> 4),
            _ => x,
        };

    // A layout root's subtree changed, and the layout stopped at the root: the remembered overflow of its ancestors is stale up to
    // the first scroll container above it, which gives its parent only its border box and keeps its own mark (design §3.4.1).
    // The parent is marked even when the root is a scroll container: a root can leave its layout with another border box. In the
    // random test of row V3b a scrolling root laid out again with its last input came out 0 high where it had been 12 (that box
    // came from a run its cache had matched to another input), and its parent's range kept the old box when the walk skipped the
    // parent of a root that scrolls. An
    // ancestor already marked stops the walk too: finding a value again always goes down into the children that are no scroll
    // container, so the ancestors of a marked node that is no scroll container are marked as well.
    private static void MarkOverflowAbove(UiTree tree, NodeHandle root)
    {
        NodeHandle ancestor = tree.Nodes.GetRef(root).Parent;
        while (!ancestor.IsNone)
        {
            ref OverflowMemo memo = ref tree.OverflowOf(ancestor);
            if (!memo.Known)
            {
                return;
            }

            memo.Known = false;
            ref UiNode node = ref tree.Nodes.GetRef(ancestor);
            if (node.Layout.Style.IsScrollContainer)
            {
                return;
            }

            ancestor = node.Parent;
        }
    }

    // A leaf's measurement threw. The first failure of a type is reported and recorded on the leaf; the same type again from the
    // same leaf is only counted, until a change of the leaf clears the record (design §2.4.1, the exceptions of a layout). The
    // request is tried again in the next pass either way.
    private static void ReportLeafFailure(UiTree tree, LeafMeasureException failure)
    {
        Exception inner = failure.InnerException!;
        ref UiNode leaf = ref tree.Nodes.GetRef(failure.Node);
        if (leaf.Layout.ReportedFailure == inner.GetType())
        {
            tree.SuppressedLayoutExceptions++;
            return;
        }

        leaf.Layout.ReportedFailure = inner.GetType();
        ErrorReporting.Report(inner, ExceptionSource.Layout);
    }

    /// <summary>
    /// Returns the input of a root laid out in a viewport, as CSS lays out the root element in the initial containing block
    /// (Taffy's in-flow root): the viewport less the root's margins, and for a block root the viewport's width.
    /// </summary>
    /// <param name="tree">The tree, whose scale the thickness of borders and lines is rounded at.</param>
    /// <param name="style">The root's layout style.</param>
    /// <param name="viewport">The space of the viewport.</param>
    /// <returns>The input to lay the root out with.</returns>
    internal static LayoutInput RootInput(UiTree tree, in LayoutStyle style, AvailableSize viewport)
    {
        var parent = new OptionalSize(viewport.Width.ToOption(), viewport.Height.ToOption());
        Edges margin = EdgeInsets.ResolveOrZero(style.Margin, parent.Width);
        var available = new AvailableSize(viewport.Width.Minus(margin.Horizontal).AtLeast(0), viewport.Height.Minus(margin.Vertical).AtLeast(0));
        OptionalSize known = OptionalSize.None;
        if (style.Algorithm is LayoutAlgorithm.Block)
        {
            Size paddingBorder = PaddingBorder(tree, in style, parent.Width).Sum();
            OptionalSize min = MinSize(in style, parent);
            OptionalSize max = MaxSize(in style, parent);
            known = MinMaxDefinite(min, max)
                .Or(StyleSize(tree, in style, parent).Clamp(min, max))
                .Or(new OptionalSize(available.Width.ToOption(), float.NaN))
                .AtLeast(paddingBorder);
        }

        return new LayoutInput(known, true, true, parent, available, SizingMode.InherentSize, RequestedAxis.Both);
    }

    private static LayoutInput ResolveInput(UiTree tree, in LayoutRequest request)
    {
        if (request.Input is { } input)
        {
            return input;
        }

        // IntrinsicSizeChanged and MaterializationChanged: the parent is clean, so the input it gave last time still holds.
        ref UiNode node = ref tree.Nodes.GetRef(request.Node);
        if (!node.Layout.WasLaidOut)
        {
            Invariant.Fail("A layout root that was never laid out has a request without an input.");
        }

        return node.Layout.LastInput;
    }

    // A root's keyword limits clamp the size its input gives it (row L3). RootInput runs outside the layout pass and cannot
    // measure, so the pass resolves them against the viewport.
    private static LayoutInput WithRootKeywordLimits(UiTree tree, NodeHandle root, in LayoutInput input)
    {
        ref readonly LayoutStyle style = ref tree.Nodes.GetRef(root).Layout.Style;
        if (!style.HasSizingKeywordLimit || style.Position == Position.Absolute)
        {
            return input;
        }

        OptionalSize parent = input.ParentSize;
        OptionalSize min = MinSize(in style, parent);
        OptionalSize max = MaxSize(in style, parent);
        OptionalSize styleSize = StyleSize(tree, in style, parent);
        var limits = KeywordLimits.Of(in style);
        var stretch = new Size(input.Available.Width.ToOption(), input.Available.Height.ToOption());
        ResolveKeywordLimits(
            tree,
            root,
            limits,
            styleSize,
            parent,
            stretch,
            heightIsFlexMain: false,
            heightStretched: style.Height.Kind == LengthKind.Stretch,
            ref min,
            ref max
        );
        Size size = LayoutChild(tree, root, in input, commit: false);
        var known = new OptionalSize(Maybe.Clamp(size.Width, min.Width, max.Width), Maybe.Clamp(size.Height, min.Height, max.Height));
        return input with { KnownDimensions = known };
    }

    // The root's margin box sits at the origin of its viewport.
    private static void PlaceRoot(UiTree tree, NodeHandle root, in LayoutInput input)
    {
        ref readonly LayoutStyle style = ref tree.Nodes.GetRef(root).Layout.Style;
        Edges margin = EdgeInsets.ResolveOrZero(style.Margin, input.ParentSize.Width);

        // A relatively positioned root is shifted by its insets, against the viewport (Taffy's compute_root_layout).
        (float dx, float dy) = RelativeOffset(in style, input.ParentSize.Width, input.ParentSize.Height);
        Place(tree, root, margin.Left + dx, margin.Top + dy);
    }

    /// <summary>
    /// Lays out or measures a child. A clean child keeps the result of its last layout run with the same key, for either mode; any
    /// child keeps its measurements with the same key, for measuring, since marking it dirty dropped them. A measuring run reads
    /// the child's content, which the child records (design §2.4.1).
    /// </summary>
    /// <param name="tree">The tree that holds the child.</param>
    /// <param name="handle">The child.</param>
    /// <param name="input">What the parent gives the child.</param>
    /// <param name="commit"><see langword="true"/> to lay the child out; <see langword="false"/> to only measure it.</param>
    /// <returns>The size of the child's border box.</returns>
    internal static Size LayoutChild(UiTree tree, NodeHandle handle, in LayoutInput input, bool commit)
    {
        ref UiNode node = ref tree.Nodes.GetRef(handle);
        if (!commit && !node.Parent.IsNone)
        {
            node.Layout.ContentReadGeneration = tree.Nodes.GetRef(node.Parent).Layout.CacheGeneration;
        }

        // A min-content or max-content width of a leaf comes from its content widths, kept apart from the measurements (row L4).
        // A dirty leaf dropped them when it was marked, so they are computed again from its new content.
        if (
            !commit
            && input.Axis == RequestedAxis.Horizontal
            && (node.Layout.IntrinsicWidths is not null || node.Text is not null)
            && node.FirstChild.IsNone
            && float.IsNaN(input.KnownDimensions.Width)
            && input.Available.Width.Kind is AvailableSpaceKind.MinContent or AvailableSpaceKind.MaxContent
        )
        {
            return new Size(LeafIntrinsicWidth(tree, handle, in input), 0);
        }

        // A dirty node never reads its layout entry, which its next layout run replaces. A subgrid never reads it: its layout
        // depends on its parent's tracks, which its input does not hold (design §3.3, "P02f2 で入れる形"). Its measurements hold
        // within one run of its parent, which drops them whenever the tracks it shares change (RefreshSubgridFrames).
        if (
            !node.Layout.IsSubgrid
            && ((node.Dirty.SelfDirty | node.Dirty.SubtreeDirty) & DirtyFlags.Layout) == 0
            && node.Layout.WasLaidOut
            && node.Layout.CachedKey.MatchesInput(in node, in input)
        )
        {
            return new Size(node.Layout.Rect.Width, node.Layout.Rect.Height);
        }

        // A dirty node reads its measurements too: marking it dropped them, so each one left was measured in this pass (design
        // §3.1, row L15), as Taffy's compute_cached_layout and Flutter's _computeIntrinsics read theirs. Without it, a parent's
        // repeated queries of one key ran again at every level of a new subtree's first layout.
        if (!commit)
        {
            LayoutCacheKey key = LayoutCacheKey.Lookup(tree, handle, in node, in input, out bool exact);
            if (tree.MeasuresOf(handle).TryGet(in key, input.Axis, out Size measured, out _))
            {
                return measured;
            }

            if (
                exact
                && LayoutCacheKey.TryWithoutHeight(tree, handle, in node, in input, ref key)
                && tree.MeasuresOf(handle).TryGet(in key, input.Axis, out measured, out _)
            )
            {
                return measured;
            }

            if (tree.PlacedIn(node.Parent) is { } content && !node.FirstChild.IsNone && !node.Layout.IsSubgrid)
            {
                return MeasureContent(tree, handle, content, in key, in input);
            }
        }

        return Compute(tree, handle, in input, commit);
    }

    // Measures the root of a movable content. A new place asks for more sizes than the measure cache keeps, each time from the first
    // on, so that each took the place of one asked for later and a move to a place of the same size measured the whole content again:
    // the content keeps them all (design §2.7, "移せる中身"). A leaf is left out: its change of content is compared with what its
    // parent read of its measure cache (NoteOverwrite).
    private static Size MeasureContent(UiTree tree, NodeHandle root, MovableContent content, in LayoutCacheKey key, in LayoutInput input)
    {
        if (content.TryGetMeasured(in key, input.Axis, tree.Nodes.GetRef(root).Dirty.Epoch, out Size measured))
        {
            return measured;
        }

        Size size = Compute(tree, root, in input, commit: false);
        content.KeepMeasured(in key, input.Axis, tree.Nodes.GetRef(root).Dirty.Epoch, size);
        return size;
    }

    // The baseline of a measurement whose run was not asked for it: a real baseline is finite, and none is NaN.
    private const float BaselineNotMeasured = float.PositiveInfinity;

    // Measures a child, as LayoutChild does for both axes, and returns the first baseline ReadBaseline would read after a layout
    // with the same input, or NaN when it has none, without laying the child out (Issue #1161): a measuring run of its parent
    // leaves its position and its dirty flags as they were. A clean child laid out with the same input reads its layout; another
    // reads its measure cache, which a run asked for the baseline fills. The child records the read as a measurement's.
    private static Size MeasureBaseline(UiTree tree, NodeHandle handle, in LayoutInput input, out float baseline)
    {
        ref UiNode node = ref tree.Nodes.GetRef(handle);
        if (!node.Parent.IsNone)
        {
            node.Layout.ContentReadGeneration = tree.Nodes.GetRef(node.Parent).Layout.CacheGeneration;
        }

        if (
            !node.Layout.IsSubgrid
            && ((node.Dirty.SelfDirty | node.Dirty.SubtreeDirty) & DirtyFlags.Layout) == 0
            && node.Layout.WasLaidOut
            && node.Layout.CachedKey.MatchesInput(in node, in input)
        )
        {
            Size laid = new(node.Layout.Rect.Width, node.Layout.Rect.Height);
            baseline = ReadBaseline(tree, handle);
            return laid;
        }

        LayoutCacheKey key = LayoutCacheKey.Lookup(tree, handle, in node, in input, out bool exact);
        if (tree.MeasuresOf(handle).TryGet(in key, input.Axis, out Size measured, out baseline) && baseline != BaselineNotMeasured)
        {
            return measured;
        }

        if (
            exact
            && LayoutCacheKey.TryWithoutHeight(tree, handle, in node, in input, ref key)
            && tree.MeasuresOf(handle).TryGet(in key, input.Axis, out measured, out baseline)
            && baseline != BaselineNotMeasured
        )
        {
            return measured;
        }

        Size size = Compute(tree, handle, in input, commit: false, wantsBaseline: true, out baseline);
        if (baseline != BaselineNotMeasured)
        {
            return size;
        }

        // A subgrid, or a grid with a subgrid item, does not find its baseline in a measuring run: it is laid out, as before Issue
        // #1161. Every other algorithm gives one when asked.
        size = LayoutChild(tree, handle, in input, commit: true);
        baseline = ReadBaseline(tree, handle);
        return size;
    }

    // Reads a laid-out child's first baseline, from the top of its border box, or NaN when it has none. The parent's result
    // depends on it as on a measurement, so the child records the read in the same way (design §2.4.1): a change inside a
    // child of fixed size, which no measuring run reads, still reaches the parent. A container's baseline comes from a child of
    // its own and is read here when a parent asks for it (as Flutter's getDistanceToBaseline), so the marks follow the
    // baselines that are read: a container whose baseline no parent reads does not mark its first child.
    // A box that scrolls vertically keeps its baseline inside its border box, and has one at its bottom when its content gives
    // none (Taffy main's child_first_baseline, design §3.4.1).
    private static float ReadBaseline(UiTree tree, NodeHandle handle)
    {
        float baseline = ReadContentBaseline(tree, handle);
        ref readonly LayoutState layout = ref tree.Nodes.GetRef(handle).Layout;
        if (layout.Style.OverflowY >= Overflow.Hidden)
        {
            float height = layout.Rect.Height;
            return Math.Max(Math.Min(Maybe.Or(baseline, height), height), 0);
        }

        return baseline;
    }

    private static float ReadContentBaseline(UiTree tree, NodeHandle handle)
    {
        ref UiNode node = ref tree.Nodes.GetRef(handle);
        node.Layout.ContentReadGeneration = tree.Nodes.GetRef(node.Parent).Layout.CacheGeneration;
        NodeHandle child = node.BaselineChild;
        if (child.IsNone)
        {
            return node.Layout.FirstBaseline;
        }

        // A flex item without a baseline gives one synthesized from its border box; a block goes on to its next child. The refs
        // are taken again after each read (design §2.5).
        if (!node.Layout.BaselineFromFirstChildWithOne)
        {
            float inner = ReadBaseline(tree, child);
            ref readonly LayoutState childLayout = ref tree.Nodes.GetRef(child).Layout;
            return childLayout.Rect.Y - childLayout.RelativeY + Maybe.Or(inner, childLayout.Rect.Height);
        }

        for (; !child.IsNone; child = tree.Nodes.GetRef(child).NextSibling)
        {
            // A child out of the flow gives the block no baseline (CSS 2.1 section 10.8.1).
            if (!tree.Nodes.GetRef(child).Layout.Style.IsInFlow)
            {
                continue;
            }

            float inner = ReadBaseline(tree, child);
            if (!float.IsNaN(inner))
            {
                ref readonly LayoutState childLayout = ref tree.Nodes.GetRef(child).Layout;
                return childLayout.Rect.Y - childLayout.RelativeY + inner;
            }
        }

        return float.NaN;
    }

    // Measures one axis of a child.
    private static float MeasureChild(
        UiTree tree,
        NodeHandle child,
        OptionalSize known,
        OptionalSize parentSize,
        AvailableSize available,
        SizingMode sizingMode,
        bool horizontal
    )
    {
        var input = new LayoutInput(
            known,
            true,
            true,
            parentSize,
            available,
            sizingMode,
            horizontal ? RequestedAxis.Horizontal : RequestedAxis.Vertical
        );
        Size size = LayoutChild(tree, child, in input, commit: false);
        return horizontal ? size.Width : size.Height;
    }

    private static Size Compute(UiTree tree, NodeHandle handle, in LayoutInput input, bool commit) =>
        Compute(tree, handle, in input, commit, wantsBaseline: false, out _);

    // A measuring run that wantsBaseline also finds the first baseline of a container, which it otherwise leaves unmeasured
    // (BaselineNotMeasured): the step costs a flex container the line alignment and a measurement of its baseline item, so only a
    // parent that reads the baseline pays it (Issue #1161). measuredBaseline is what ReadBaseline would read after a layout with
    // the same input: NaN for none.
    // For each node, so the field is read first: AppContext looks the switch's name up at every read.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Size Compute(UiTree tree, NodeHandle handle, in LayoutInput input, bool commit, bool wantsBaseline, out float measuredBaseline) =>
        tree.NodeTimes is { } times && DevToolsSupport.IsSupported
            ? ComputeTimed(times, tree, handle, in input, commit, wantsBaseline, out measuredBaseline)
            : ComputeNow<Uncontained>(tree, handle, in input, commit, wantsBaseline, out measuredBaseline);

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static Size ComputeTimed(
        NodeTimes times,
        UiTree tree,
        NodeHandle handle,
        in LayoutInput input,
        bool commit,
        bool wantsBaseline,
        out float measuredBaseline
    )
    {
        times.Enter(handle);
        try
        {
            return ComputeNow<Uncontained>(tree, handle, in input, commit, wantsBaseline, out measuredBaseline);
        }
        finally
        {
            times.Exit();
        }
    }

    // A node with containment: ComputeNow's code for it, apart from the code every other node runs.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static Size ComputeContainedNow(
        UiTree tree,
        NodeHandle handle,
        in LayoutInput input,
        bool commit,
        bool wantsBaseline,
        out float measuredBaseline
    ) => ComputeNow<Contained>(tree, handle, in input, commit, wantsBaseline, out measuredBaseline);

    /// <summary>
    /// Whether <c>ComputeNow</c> runs the steps of containment: each kind is a struct, so that each has its own code, and a node
    /// without containment runs none of their tests.
    /// </summary>
    private interface IContainmentKind
    {
        /// <summary>
        /// Gets a value indicating whether the node may have containment.
        /// </summary>
        static abstract bool MayContain { get; }
    }

    // A node with no containment, as nearly every node.
    private readonly struct Uncontained : IContainmentKind
    {
        public static bool MayContain => false;
    }

    // A node with size, inline-size, or layout containment.
    private readonly struct Contained : IContainmentKind
    {
        public static bool MayContain => true;
    }

    // Without TKind.MayContain, the node has no containment, and the code for one is left out: a node with some is sent to the other
    // kind by the test of Hidden, which reads containment in the same byte (row L11, Issue #2009).
    private static Size ComputeNow<TKind>(
        UiTree tree,
        NodeHandle handle,
        in LayoutInput input,
        bool commit,
        bool wantsBaseline,
        out float measuredBaseline
    )
        where TKind : struct, IContainmentKind
    {
        measuredBaseline = BaselineNotMeasured;

        // Copy what the algorithm needs; the ref is taken again after the recursion (design §2.5).
        ref UiNode before = ref tree.Nodes.GetRef(handle);
        ulong epochBefore = before.Dirty.Epoch;
        LayoutStyle style = before.Layout.Style;
        MeasureFunc? measure = before.Layout.Measure;
        TextLeaf? text = before.Text;
        NodeHandle firstChild = before.FirstChild;

        // A hidden node takes no room and lays out nothing (row L2).
        if (TKind.MayContain ? style.Hidden : style.IsHiddenOrContained)
        {
            if (!TKind.MayContain && !style.Hidden)
            {
                return ComputeContainedNow(tree, handle, in input, commit, wantsBaseline, out measuredBaseline);
            }

            if (commit)
            {
                HideSubtree(tree, handle);
            }

            measuredBaseline = float.NaN;
            return default;
        }

        // Its boxes or its children's may change: its remembered overflow is found again when a range reads it (design §3.4.1). The
        // commit runs down from a layout root, so the nodes it marks hang together under the root. The mark goes before the
        // children's layouts, so that a measurement that throws below leaves no marked child under an unmarked node. Writing it only
        // when it is set was no faster on a first layout, where every memo starts stale (docs/benchmarks/v3b-scroll-range.md).
        if (commit)
        {
            tree.OverflowOf(handle).Known = false;
        }

        tree.LayoutRunHook?.Invoke(handle);

        // A height factor below 1 on a height that comes from the content (row L14, design §3.2) takes its own method, so that the
        // input it lays the content out with is not in this frame, which every layout run enters.
        float baseline;
        NodeHandle baselineChild;
        Size size =
            style.HeightFactor != 1 && input.Axis != RequestedAxis.Horizontal && HeightFromContent(tree, in style, in input)
                ? ComputeScaled(tree, handle, in style, measure, text, firstChild, in input, commit, wantsBaseline, out baseline, out baselineChild)
            : TKind.MayContain && style.ContainsWidth
                ? ComputeContained(
                    tree,
                    handle,
                    in style,
                    measure,
                    text,
                    firstChild,
                    in input,
                    commit,
                    wantsBaseline,
                    out baseline,
                    out baselineChild
                )
            : Dispatch(tree, handle, in style, measure, text, firstChild, in input, commit, wantsBaseline, out baseline, out baselineChild);

        // Layout containment: the node has no baseline for its parent's alignment (Taffy's suppresses_baseline, design §3.2,
        // "containment"), which then takes it as a box without one.
        if (TKind.MayContain && style.ContainsLayout)
        {
            baseline = baseline == BaselineNotMeasured ? baseline : float.NaN;
            baselineChild = default;
        }

        ref UiNode n = ref tree.Nodes.GetRef(handle);
        if (!commit)
        {
            // A measuring run's baseline is the node's own (a leaf's), the one its algorithm found for wantsBaseline, or
            // BaselineNotMeasured; a box that scrolls vertically keeps it inside its border box, as ReadBaseline does.
            measuredBaseline = baseline;
            if (style.OverflowY >= Overflow.Hidden && measuredBaseline != BaselineNotMeasured && input.Axis != RequestedAxis.Horizontal)
            {
                measuredBaseline = Math.Max(Math.Min(Maybe.Or(measuredBaseline, size.Height), size.Height), 0);
            }

            if (tree.MeasuresOf(handle).Store(LayoutCacheKey.Of(tree, handle, in n, in input), input.Axis, size, measuredBaseline))
            {
                NoteOverwrite(tree, handle);
            }

            return size;
        }

        bool sizeChanged = n.Layout.Rect.Width != size.Width || n.Layout.Rect.Height != size.Height;
        n.Layout.Rect = n.Layout.Rect with { Width = size.Width, Height = size.Height };

        // The widths the node's algorithm placed its content inside: a block resolves them against the containing block's width,
        // or its own when that is not decided; a flex container and a leaf against the parent's width of the input.
        bool block = !firstChild.IsNone && text is null && style.Algorithm is LayoutAlgorithm.Block;
        float basis = block ? Maybe.Or(input.ParentSize.Width, size.Width) : input.ParentSize.Width;
        n.Layout.Border = BorderOf(tree, in style, basis);
        if (n.Text is { } leaf)
        {
            leaf.PaddingBorder = PaddingBorder(tree, in style, basis);

            // The box, the lines, or their place in it may be new.
            leaf.Overhang = TextLeaf.UnknownOverhang;
        }

        n.Layout.LastInput = input;
        n.Layout.WasLaidOut = true;
        n.Layout.FirstBaseline = baseline;
        n.BaselineChild = baselineChild;
        n.Layout.BaselineFromFirstChildWithOne = block;
        n.Layout.CachedComputedBoundary = input.IsExact;

        // Layout containment takes no baseline from the first child either: tested apart from the store above, so that a node without
        // containment stores block as it is and not a value made from it.
        if (TKind.MayContain && style.ContainsLayout)
        {
            n.Layout.BaselineFromFirstChildWithOne = false;
        }

        // Marked again while it was laid out: the flags stay, and its new request runs in the next cycle.
        if (n.Dirty.Epoch == epochBefore)
        {
            n.Dirty.SelfDirty &= ~DirtyFlags.Layout;
            n.Dirty.SubtreeDirty &= ~DirtyFlags.Layout;
        }

        if (sizeChanged)
        {
            OnRectChanged(tree, handle);
        }

        // Written last: OnRectChanged of the children advanced DescendantLayout during the algorithm.
        ref UiNode after = ref tree.Nodes.GetRef(handle);
        after.Layout.CachedKey = LayoutCacheKey.Of(in after, in input);

        // This run moved the children, which advanced DescendantLayout, but a measurement does not depend on where the
        // children were placed: a change of content inside drops the cache. Re-stamp the measurements so they stay valid.
        tree.MeasuresOf(handle).Restamp(after.Versions.DescendantLayout);
        return size;
    }

    // A node whose factor scales the height its content gave: the algorithm lays the content out as if the parent gave no height,
    // within the node's own limits, and the height is set after it (row L14, design §3.2).
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static Size ComputeScaled(
        UiTree tree,
        NodeHandle handle,
        in LayoutStyle style,
        MeasureFunc? measure,
        TextLeaf? text,
        NodeHandle firstChild,
        in LayoutInput input,
        bool commit,
        bool wantsBaseline,
        out float baseline,
        out NodeHandle baselineChild
    )
    {
        LayoutInput unscaled = input with { KnownDimensions = input.KnownDimensions with { Height = float.NaN } };
        Size size = style.ContainsWidth
            ? ComputeContained(tree, handle, in style, measure, text, firstChild, in unscaled, commit, wantsBaseline, out baseline, out baselineChild)
            : Dispatch(tree, handle, in style, measure, text, firstChild, in unscaled, commit, wantsBaseline, out baseline, out baselineChild);

        // The node's own limits and a height the parent gave win over the factor, as Flutter constrains the scaled height
        // (shifted_box.dart, lines 483 to 489).
        return new Size(size.Width, ScaledHeight(tree, in style, in input, size.Height));
    }

    // A node with size containment (CSS Containment 2 §3.1, design §3.2, "containment"): its size on a contained axis is that of a
    // box with no content, the stand-in size of ContainIntrinsicSize where there is one, so that a measuring run reads none of its
    // content. A run that lays it out, or that asks for a baseline the content gives, lays the content out inside that size. With
    // the width alone contained, the height is the content's in the width.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static Size ComputeContained(
        UiTree tree,
        NodeHandle handle,
        in LayoutStyle style,
        MeasureFunc? measure,
        TextLeaf? text,
        NodeHandle firstChild,
        in LayoutInput input,
        bool commit,
        bool wantsBaseline,
        out float baseline,
        out NodeHandle baselineChild
    )
    {
        Size empty = ContainedSize(tree, handle, in style, in input);
        bool height = style.ContainsHeight;
        if (!commit && ((height && !(wantsBaseline && !style.ContainsLayout)) || input.Axis == RequestedAxis.Horizontal))
        {
            baseline = wantsBaseline && input.Axis != RequestedAxis.Horizontal ? float.NaN : BaselineNotMeasured;
            baselineChild = default;
            return height ? empty : new Size(empty.Width, 0);
        }

        LayoutInput inner = ContainedInput(tree, in style, in input, empty.Width, height ? empty.Height : float.NaN);
        Size size = Dispatch(tree, handle, in style, measure, text, firstChild, in inner, commit, wantsBaseline, out baseline, out baselineChild);
        return height ? empty : new Size(empty.Width, size.Height);
    }

    // The border-box size of a node with no content (a leaf's, ComputeLeaf), its content the stand-in size or 0: the size the parent
    // gave, else the node's own size within its limits. A content-height run gives the content's height, the stand-in's.
    private static Size ContainedSize(UiTree tree, NodeHandle handle, in LayoutStyle style, in LayoutInput input)
    {
        OptionalSize intrinsic = tree.ContainIntrinsicSizeOf(handle);
        Size inset = PaddingBorder(tree, in style, input.ParentSize.Width).Sum();
        Size contentInset = style.HasScrollbarGutter
            ? new Size(inset.Width + style.ScrollbarGutter.Width, inset.Height + style.ScrollbarGutter.Height)
            : inset;
        OptionalSize nodeSize =
            input.SizingMode == SizingMode.ContentHeight ? input.KnownDimensions with { Height = float.NaN } : input.KnownDimensions;
        OptionalSize min = OptionalSize.None;
        OptionalSize max = OptionalSize.None;
        if (input.SizingMode == SizingMode.InherentSize)
        {
            nodeSize = nodeSize.Or(StyleSize(tree, in style, input.ParentSize));
            min = MinSize(in style, input.ParentSize);
            max = MaxSizeIgnoringAspectRatio(in style, input.ParentSize);

            // A keyword limit is resolved by the parent, which gives the size within it (ComputeLeaf).
            if (tree.Nodes.GetRef(handle).Layout.HasKeywordLimits)
            {
                OptionalSize given = input.KnownDimensions;
                min = new OptionalSize(float.IsNaN(given.Width) ? min.Width : float.NaN, float.IsNaN(given.Height) ? min.Height : float.NaN);
                max = new OptionalSize(float.IsNaN(given.Width) ? max.Width : float.NaN, float.IsNaN(given.Height) ? max.Height : float.NaN);
            }
        }

        var content = new OptionalSize(Maybe.Or(intrinsic.Width, 0) + contentInset.Width, Maybe.Or(intrinsic.Height, 0) + contentInset.Height);
        OptionalSize size = nodeSize.Or(content).Clamp(min, max);
        if (input.SizingMode == SizingMode.InherentSize && style.HasAspectRatio && float.IsNaN(nodeSize.Height))
        {
            size = size with { Height = Math.Max(size.Height, size.Width / style.AspectRatio) };
        }

        Size empty = ToSize(size.AtLeast(inset));

        // A grid with no items keeps its fixed tracks (CSS Containment 2 §3.1, "as if empty"; Chrome sizes it so): on an axis
        // without a stand-in size, the grid's algorithm measures it with no children.
        if (style.Algorithm is LayoutAlgorithm.Grid grid && (float.IsNaN(intrinsic.Width) || float.IsNaN(intrinsic.Height)))
        {
            Size tracks = ComputeGrid(tree, in style, grid.Props, default, in input, commit: false, wantsBaseline: false, out _, out _);
            empty = new Size(float.IsNaN(intrinsic.Width) ? tracks.Width : empty.Width, float.IsNaN(intrinsic.Height) ? tracks.Height : empty.Height);
        }

        return empty;
    }

    // The input a contained node lays its content out with: the sizes the containment decided, known. A height that came from no
    // style and no parent is the content's stand-in, not a definite basis for the children's percentages (as an absolutely
    // positioned box of automatic height, LayoutInput.KnownHeightIsContentSize).
    private static LayoutInput ContainedInput(UiTree tree, in LayoutStyle style, in LayoutInput input, float width, float height)
    {
        bool widthGiven = !float.IsNaN(input.KnownDimensions.Width);
        bool heightGiven = !float.IsNaN(input.KnownDimensions.Height) && input.SizingMode != SizingMode.ContentHeight;
        bool heightFromStyle = input.SizingMode == SizingMode.InherentSize && !float.IsNaN(StyleSize(tree, in style, input.ParentSize).Height);
        bool heightIsDefinite = heightGiven ? input.KnownHeightIsDefinite : heightFromStyle;
        if (float.IsNaN(height))
        {
            return input with
            {
                KnownDimensions = input.KnownDimensions with { Width = width },
                KnownWidthIsDefinite = !widthGiven || input.KnownWidthIsDefinite,
            };
        }

        return input with
        {
            KnownDimensions = new OptionalSize(width, height),
            KnownWidthIsDefinite = !widthGiven || input.KnownWidthIsDefinite,
            KnownHeightIsDefinite = heightIsDefinite,
            KnownHeightIsContentSize = !heightGiven && !heightFromStyle,
            SizingMode = input.SizingMode == SizingMode.ContentHeight ? SizingMode.ContentSize : input.SizingMode,
        };
    }

    // Runs the node's algorithm. It is inlined in ComputeNow, which every layout run enters: as a call of its own, with its eleven
    // arguments, it held 1 % of the samples of the E2E layout run (Issue #2009).
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Size Dispatch(
        UiTree tree,
        NodeHandle handle,
        in LayoutStyle style,
        MeasureFunc? measure,
        TextLeaf? text,
        NodeHandle firstChild,
        in LayoutInput input,
        bool commit,
        bool wantsBaseline,
        out float baseline,
        out NodeHandle baselineChild
    )
    {
        baseline = float.NaN;
        baselineChild = default;

        // Only a block and a flex container read a content-height run's known height; another node measures its content as
        // a content-size run with no height (SizingMode.ContentHeight). A leaf's content is an anonymous item: in a block or a
        // row its height is the box's known height where there is one, and in a column or a grid the content's, as its automatic
        // minimum or row gives it (Chrome, Issue #1820).
        bool leaf = firstChild.IsNone || text is not null;
        if (input.SizingMode == SizingMode.ContentHeight && (leaf || style.Algorithm is not (LayoutAlgorithm.Block or LayoutAlgorithm.Flex)))
        {
            LayoutInput content = input with
            {
                KnownDimensions = input.KnownDimensions with { Height = float.NaN },
                SizingMode = SizingMode.ContentSize,
            };
            Size measured = Dispatch(
                tree,
                handle,
                in style,
                measure,
                text,
                firstChild,
                in content,
                commit,
                wantsBaseline,
                out baseline,
                out baselineChild
            );
            bool takesBoxHeight =
                leaf
                && (
                    style.Algorithm is LayoutAlgorithm.Block
                    || style.Algorithm is LayoutAlgorithm.Flex { Props.Direction: FlexDirection.Row or FlexDirection.RowReverse }
                );
            return takesBoxHeight ? measured with { Height = Maybe.Or(input.KnownDimensions.Height, measured.Height) } : measured;
        }

        Size size;
        if (style.Algorithm is LayoutAlgorithm.Virtual list && text is null)
        {
            // A virtualized list's box, with its rows or none made yet (design §3.4).
            size = ComputeVirtual(tree, handle, in style, list.Props, firstChild, in input, commit);
        }
        else if (firstChild.IsNone || text is not null || (measure is not null && !HasInFlowChild(tree, firstChild)))
        {
            // A text node's children are its inline objects, which its lines place (design §4.8). A measured node whose children
            // are all out of the flow is a leaf of its measured size, its children placed over its box: an image's loading part
            // while it is decoded again after a loss of the GPU device (design §5.0.2, "画像").
            size = ComputeLeaf(tree, handle, in style, measure, text, in input, commit, wantsBaseline, out baseline);
            if (commit && text is null && !firstChild.IsNone)
            {
                LayOutLeafOutOfFlowChildren(tree, firstChild, in style, size, input.ParentSize.Width);
            }
        }
        else if (style.Algorithm is LayoutAlgorithm.Flex flex)
        {
            size = ComputeFlex(tree, in style, flex.Props, firstChild, in input, commit, wantsBaseline, out baselineChild, out baseline);
        }
        else if (style.Algorithm is LayoutAlgorithm.Grid grid)
        {
            size = ComputeGrid(tree, in style, grid.Props, firstChild, in input, commit, wantsBaseline, out baselineChild, out float gridBaseline);
            baseline = commit ? float.NaN : gridBaseline;
        }
        else if (style.Algorithm is LayoutAlgorithm.Block blockLayout)
        {
            size = ComputeBlock(tree, in style, blockLayout.Props, firstChild, in input, commit, wantsBaseline, out float blockBaseline);
            baselineChild = firstChild;
            baseline = commit ? float.NaN : blockBaseline;
        }
        else if (style.Algorithm is LayoutAlgorithm.Cells cells)
        {
            // A row of a table, its cells in their columns (design §13.1, "列の仮想化").
            size = ComputeCells(tree, in style, cells.Host, firstChild, in input, commit);
        }
        else if (style.Algorithm is LayoutAlgorithm.Spans spans)
        {
            // A strip of spans, its items at their places across (design §3.4, "列をまたぐ項目").
            size = ComputeSpans(tree, in style, spans.Host, firstChild, in input, commit);
        }
        else
        {
            // A box that scales its one child to fit, sized as a leaf of the child's scaled size (design §13.1, Viewbox). Tested
            // last, so that the other algorithms pay no more than the cast the block paid before.
            if (style.Algorithm is not LayoutAlgorithm.Viewbox viewbox)
            {
                Invariant.Fail($"The layout algorithm {style.Algorithm.GetType().Name} has no branch in Compute.");
                return default;
            }

            ImageFit fit = viewbox.Fit;
            size = ComputeLeaf(tree, handle, in style, measure, null, in input, commit, wantsBaseline, out baseline);
            if (commit)
            {
                PlaceViewboxChild(tree, in style, fit, firstChild, size, input.ParentSize.Width);
            }
        }

        return size;
    }

    /// <summary>
    /// Returns the right and bottom edges of a node's scrollable overflow rectangle from its last committed layout, from its padding
    /// box's corner (Taffy main's scrollable_overflow_rect; block.rs 740 to 765 and 871 to 882, flexbox.rs 2629 to 2640 and 2752
    /// to 2763, oof.rs 369, leaf.rs 162 to 173): a leaf's content; a container's children's contributions with the origin, then a
    /// scroll container's end padding, then the absolutely positioned children's. Only the right and bottom edges are found: the
    /// scroll range reads no other (Layout.scroll_width).
    /// </summary>
    /// <remarks>
    /// It walks the committed boxes when a scroll container's range is asked for, down through the children that let their
    /// overflow out (Visible on an axis, no scroll container), as GPUI finds a scroll container's content from its children's
    /// bounds after its layout (div.rs 1985 to 2013). Taffy finds the rectangle of every node in every layout; doing so here, as
    /// the children were placed, made a width change of row L1a's scene 20 to 35 % slower, with no scroll container in it (row
    /// V2, docs/benchmarks/v2-scroll.md).
    /// </remarks>
    /// <param name="tree">The tree.</param>
    /// <param name="handle">The node, laid out.</param>
    /// <returns>The right and bottom edges.</returns>
    internal static (float Right, float Bottom) ScrollableOverflowOf(UiTree tree, NodeHandle handle)
    {
        ref UiNode node = ref tree.Nodes.GetRef(handle);
        NodeHandle child = node.FirstChild;
        if (child.IsNone)
        {
            // A leaf whose content fits adds nothing past its box, which its parent counts. A virtualized list's box with no row
            // made yet wrote its list's end here when it was laid out.
            if (!node.Layout.ContentOverflows)
            {
                return (0, 0);
            }

            ref MeasureCache cache = ref tree.MeasuresOf(handle);
            return (cache.ContentRight, cache.ContentBottom);
        }

        // A subtree the layout did not change keeps the edges found last (design §3.4.1). Only here is the mark cleared.
        ref OverflowMemo memo = ref tree.OverflowOf(handle);
        if (memo.Known)
        {
            return (memo.Right, memo.Bottom);
        }

        (float right, float bottom) = FindScrollableOverflow(tree, handle);
        memo.Right = right;
        memo.Bottom = bottom;
        memo.Known = true;
        return (right, bottom);
    }

    // The edges of a container from its children's contributions, each child's own overflow taken from its memo.
    private static (float Right, float Bottom) FindScrollableOverflow(UiTree tree, NodeHandle handle)
    {
        tree.OverflowFinds++;
        ref UiNode node = ref tree.Nodes.GetRef(handle);
        NodeHandle child = node.FirstChild;
        LayoutStyle style = node.Layout.Style;

        // A virtualized list's content is all its items, most of them not made: the list gives its end (design §3.4). Its layout
        // writes the end to its memo, so the walk comes here only when a row's own layout marked the memo stale; the table of lists is
        // empty in most trees. A check of each node's algorithm in the walk made the range written after a resize of `layout`'s
        // scroll scene about 100 µs longer (10,101 nodes, docs/benchmarks/p02e.md).
        if (tree.VirtualHostOf(handle) is { } host)
        {
            float end = host.ScrollableEnd();
            return host.Horizontal ? (end, 0) : (0, end);
        }

        Edges border = node.Layout.Border;
        bool scrolls = style.IsScrollContainer;

        // The padding resolves against the width the node's algorithm placed its content in, as Compute resolved the border.
        float basis =
            style.Algorithm is LayoutAlgorithm.Block
                ? Maybe.Or(node.Layout.LastInput.ParentSize.Width, node.Layout.Rect.Width)
                : node.Layout.LastInput.ParentSize.Width;
        Edges padding = EdgeInsets.ResolveOrZero(style.Padding, basis);
        float right = 0;
        float bottom = 0;
        float absoluteRight = 0;
        float absoluteBottom = 0;
        while (!child.IsNone)
        {
            ref UiNode c = ref tree.Nodes.GetRef(child);
            NodeHandle next = c.NextSibling;

            // A scroll container's pinned child stays in place while the content scrolls, so it adds nothing to the range (design
            // §13.1); on a box that does not scroll the mark does nothing.
            bool hidden = c.Layout.Style.Hidden || c.OverflowHidden || (scrolls && c.Layout.Style.Pinned);
            bool absolute = c.Layout.Style.Position == Position.Absolute;
            if (!hidden)
            {
                (float r, float b) = OverflowContribution(tree, child, border, scrolls);
                if (absolute)
                {
                    absoluteRight = Math.Max(absoluteRight, r);
                    absoluteBottom = Math.Max(absoluteBottom, b);
                }
                else
                {
                    right = Math.Max(right, r);
                    bottom = Math.Max(bottom, b);
                }
            }

            child = next;
        }

        if (scrolls)
        {
            right += padding.Right;
            bottom += padding.Bottom;
        }

        return (Math.Max(right, absoluteRight), Math.Max(bottom, absoluteBottom));
    }

    // The right and bottom edges a child adds to its parent's scrollable overflow rectangle (Taffy main's
    // compute_scrollable_overflow_contribution): its border box, and its own overflow where it is not clipped; nothing when it is
    // empty, or wholly before a scroll container's origin.
    private static (float Right, float Bottom) OverflowContribution(UiTree tree, NodeHandle child, Edges parentBorder, bool parentScrolls)
    {
        ref UiNode c = ref tree.Nodes.GetRef(child);
        Overflow overflowX = c.Layout.Style.OverflowX;
        Overflow overflowY = c.Layout.Style.OverflowY;
        Rect rect = c.Layout.Rect;
        bool contained = overflowX >= Overflow.Hidden || overflowY >= Overflow.Hidden || c.Layout.Style.ContainsLayout;
        bool outX = !contained && overflowX == Overflow.Visible;
        bool outY = !contained && overflowY == Overflow.Visible;
        float width = rect.Width;
        float height = rect.Height;
        if (outX || outY)
        {
            (float ownRight, float ownBottom) = ScrollableOverflowOf(tree, child);
            width = outX ? Math.Max(width, ownRight) : width;
            height = outY ? Math.Max(height, ownBottom) : height;
        }

        if (width <= 0 || height <= 0)
        {
            return (0, 0);
        }

        float right = rect.X - parentBorder.Left + width;
        float bottom = rect.Y - parentBorder.Top + height;
        return parentScrolls && (right <= 0 || bottom <= 0) ? (0, 0) : (right, bottom);
    }

    // A value the parent read may be among the ones overwritten: a change of the node's content then goes on to the parent
    // without a comparison while the parent keeps its results (design §2.4.1, row L5).
    private static void NoteOverwrite(UiTree tree, NodeHandle handle)
    {
        NodeHandle parent = tree.Nodes.GetRef(handle).Parent;
        if (!parent.IsNone)
        {
            tree.MeasuresOf(handle).EvictedGeneration = tree.Nodes.GetRef(parent).Layout.CacheGeneration;
        }
    }

    private static void Place(UiTree tree, NodeHandle handle, float x, float y)
    {
        ref UiNode node = ref tree.Nodes.GetRef(handle);
        if (node.Layout.Rect.X != x || node.Layout.Rect.Y != y)
        {
            node.Layout.Rect = node.Layout.Rect with { X = x, Y = y };
            OnRectChanged(tree, handle);
        }
    }

    // The node's rectangle changed: advance its version and the descendant version of its ancestors up to the nearest
    // boundary, which stops the change (design §2.4, DescendantLayoutVersion).
    private static void OnRectChanged(UiTree tree, NodeHandle handle)
    {
        if (tree.WindowOf(handle).MadeAccessibility is { IsActive: true } accessibility)
        {
            accessibility.Mark(handle);
        }

        ref UiNode node = ref tree.Nodes.GetRef(handle);
        node.Versions.Layout++;
        NodeHandle ancestor = node.Parent;
        while (!ancestor.IsNone)
        {
            ref UiNode a = ref tree.Nodes.GetRef(ancestor);
            a.Versions.DescendantLayout++;
            if (Invalidation.IsLayoutBoundaryForInvalidation(tree, in a))
            {
                return;
            }

            ancestor = a.Parent;
        }
    }

    /// <summary>
    /// Returns a style's lengths in pixels where it uses no percentage (<see cref="ResolvedBox"/>); none otherwise.
    /// </summary>
    /// <param name="tree">The tree, whose scale gives the borders and the lines whole pixels.</param>
    /// <param name="style">The style to resolve.</param>
    /// <param name="box">The lengths in pixels, or <see langword="default"/> when the method returns <see langword="false"/>.</param>
    /// <returns><see langword="true"/> when the lengths are the same for every parent; otherwise <see langword="false"/>.</returns>
    internal static bool TryResolveBox(UiTree tree, in LayoutStyle style, out ResolvedBox box)
    {
        // With an aspect ratio, the maximum depends on who resolves it: a leaf does not apply the ratio to it (Taffy). A keyword
        // limit is resolved by measuring the node.
        if (style.UsesPercentOfParentWidth || style.UsesPercentOfParentHeight || style.HasAspectRatio || style.HasSizingKeywordLimit)
        {
            box = default;
            return false;
        }

        box = new ResolvedBox(
            StyleSize(tree, in style, OptionalSize.None),
            MinSize(in style, OptionalSize.None),
            MaxSize(in style, OptionalSize.None),
            EdgeInsets.ResolveOrZero(style.Margin, float.NaN),
            PaddingBorder(tree, in style, float.NaN)
        );
        return true;
    }

    // Whether the node's height comes from its content (row L14): its style gives no height of its own, by a length, a percentage of
    // a definite height, or the aspect ratio from its width or from a width the parent gave, as the block and the leaf take it. A
    // stretch height is resolved by the parent, which gives it as a known height, or is auto where there is no space to stretch into.
    private static bool HeightFromContent(UiTree tree, in LayoutStyle style, in LayoutInput input)
    {
        float width = Maybe.Or(input.KnownDimensions.Width, style.WidthAt(tree.MainWindow.Scale).Resolve(input.ParentSize.Width));
        return float.IsNaN(
            WithAspectRatio(new(width, style.HeightAt(tree.MainWindow.Scale).Resolve(input.ParentSize.Height)), style.AspectRatio).Height
        );
    }

    // The height of a node whose factor scales the height its content gave: a height the parent gave as it is, or else the
    // content's height times the factor, within the node's own limits and at least its padding and border, as every box (row L14,
    // design §3.2).
    private static float ScaledHeight(UiTree tree, in LayoutStyle style, in LayoutInput input, float height)
    {
        float given = input.KnownDimensions.Height;
        if (!float.IsNaN(given))
        {
            return given;
        }

        float scaled = Maybe.Clamp(
            height * style.HeightFactor,
            MinSize(in style, input.ParentSize).Height,
            MaxSize(in style, input.ParentSize).Height
        );
        return Math.Max(scaled, PaddingBorder(tree, in style, input.ParentSize.Width).Vertical);
    }

    // The width and the height of the style against the parent's content box.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static OptionalSize StyleSize(UiTree tree, in LayoutStyle style, OptionalSize parent) =>
        style.IsLine
            ? LineSize(tree, in style, parent)
            : WithAspectRatio(new(style.Width.Resolve(parent.Width), style.Height.Resolve(parent.Height)), style.AspectRatio);

    // Apart from StyleSize, which every node runs: few nodes are lines.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static OptionalSize LineSize(UiTree tree, in LayoutStyle style, OptionalSize parent) =>
        WithAspectRatio(
            new(style.WidthAt(tree.MainWindow.Scale).Resolve(parent.Width), style.HeightAt(tree.MainWindow.Scale).Resolve(parent.Height)),
            style.AspectRatio
        );

    // The minimum and the maximum follow the aspect ratio too (Taffy's maybe_apply_aspect_ratio on every resolved size), except
    // the maximum that clamps a stretched item (MaxSizeIgnoringAspectRatio).
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static OptionalSize MinSize(in LayoutStyle style, OptionalSize parent) =>
        WithAspectRatio(new(style.MinWidth.Resolve(parent.Width), style.MinHeight.Resolve(parent.Height)), style.AspectRatio);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static OptionalSize MaxSize(in LayoutStyle style, OptionalSize parent) =>
        WithAspectRatio(MaxSizeIgnoringAspectRatio(in style, parent), style.AspectRatio);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static OptionalSize MaxSizeIgnoringAspectRatio(in LayoutStyle style, OptionalSize parent) =>
        new(style.MaxWidth.Resolve(parent.Width), style.MaxHeight.Resolve(parent.Height));

    // An axis that is not decided follows the other through the aspect ratio, when there is one (CSS's aspect-ratio).
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static OptionalSize WithAspectRatio(OptionalSize size, float ratio)
    {
        if (!(ratio > 0))
        {
            return size;
        }

        bool width = !float.IsNaN(size.Width);
        bool height = !float.IsNaN(size.Height);
        return width && !height ? new OptionalSize(size.Width, size.Width / ratio)
            : height && !width ? new OptionalSize(size.Height * ratio, size.Height)
            : size;
    }

    // Edges with the scrollbars' room added inside them: the vertical scrollbar's at the right, or at the left where the style puts
    // it at the start (LayoutStyle.ScrollbarGutterAtStart, Taffy 0.15.1's block.rs lines 504 to 507 and flexbox.rs lines 530 to
    // 531), and the horizontal one's at the bottom. A style with no room returns the edges as they are: the addition, not inlined
    // there, took 2.5 % of a width change of row L1a's percent scene (row V2).
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Edges WithGutter(Edges edges, in LayoutStyle style)
    {
        if (!style.HasScrollbarGutter)
        {
            return edges;
        }

        Size gutter = style.ScrollbarGutter;
        return style.ScrollbarGutterAtStart
            ? new Edges(edges.Left + gutter.Width, edges.Top, edges.Right, edges.Bottom + gutter.Height)
            : new Edges(edges.Left, edges.Top, edges.Right + gutter.Width, edges.Bottom + gutter.Height);
    }

    // The padding and the border, which CSS resolves against the parent's width on every side.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Edges PaddingBorder(UiTree tree, in LayoutStyle style, float parentWidth) =>
        style.HasBorder
            ? EdgeInsets.ResolveOrZero(style.Padding, parentWidth) + SnappedBorder(tree, in style, parentWidth)
            : EdgeInsets.ResolveOrZero(style.Padding, parentWidth);

    // The border the content is laid out inside: whole physical pixels, as it is drawn (row W3, design §6.1.1). Most nodes have none.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Edges BorderOf(UiTree tree, in LayoutStyle style, float parentWidth) =>
        style.HasBorder ? SnappedBorder(tree, in style, parentWidth) : default;

    // Apart from BorderOf, for the same reason as LineSize.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static Edges SnappedBorder(UiTree tree, in LayoutStyle style, float parentWidth) =>
        PixelThickness.Snap(EdgeInsets.ResolveOrZero(style.Border, parentWidth), tree.MainWindow.Scale);

    // The size an axis has when its minimum is at least its maximum: the minimum wins (CSS).
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static OptionalSize MinMaxDefinite(OptionalSize min, OptionalSize max) =>
        new(
            !float.IsNaN(min.Width) && !float.IsNaN(max.Width) && max.Width <= min.Width ? min.Width : float.NaN,
            !float.IsNaN(min.Height) && !float.IsNaN(max.Height) && max.Height <= min.Height ? min.Height : float.NaN
        );

    // A size keyword of a style resolved against the space it may stretch into (Taffy's resolve_sizing_keyword): the available
    // space to measure the node under, or none for a length that is not a content keyword, or whose space is unknown (NaN).
    // Stretch takes its size from StretchOf without measuring.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static AvailableSpace? MeasureSpaceOf(Length length, float stretch) =>
        length.Kind switch
        {
            LengthKind.MinContent => AvailableSpace.MinContent,
            LengthKind.MaxContent => AvailableSpace.MaxContent,
            LengthKind.FitContent when !float.IsNaN(stretch) => AvailableSpace.Definite(stretch),
            _ => null,
        };

    // The size a stretch length takes: the space it may stretch into, or NaN for another length or an unknown space (Taffy's
    // resolve_sizing_keyword, the exact resolution).
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static float StretchOf(Length length, float stretch) => length.Kind == LengthKind.Stretch ? stretch : float.NaN;

    // The minimum and the maximum that the sizing keywords of a node give it (row L3), in place of the ones its other lengths
    // gave: stretch takes the space the node may stretch into (NaN where unknown), and a content keyword measures the node's
    // content on that axis. In a height it is the content's height (SizingMode.ContentHeight), measured with the node's own height
    // as the basis of the content's percentages and of a single-line row's line: its known height, or the height it is stretched
    // to where its parent stretches it (heightStretched), and none on a column's main axis, where the item's height is the
    // flexed one (heightIsFlexMain). A block leaf's content takes no stretched height, only a known one; a row's takes either
    // (Chrome, Issue #1820). The space a stretch keyword fills is the parent's, stretched or not. A keyword whose space
    // is unknown is the initial value. A resolved limit goes on through the aspect ratio, as
    // MinSize and MaxSize take a fixed one (Chrome: a minimum width of max-content gives the height its ratio). The limits are
    // copied out of the style first: no ref into the arena is held across the measuring runs (design §2.5).
    private static void ResolveKeywordLimits(
        UiTree tree,
        NodeHandle node,
        KeywordLimits limits,
        OptionalSize known,
        OptionalSize parentSize,
        Size stretch,
        bool heightIsFlexMain,
        bool heightStretched,
        ref OptionalSize min,
        ref OptionalSize max
    )
    {
        min = new OptionalSize(
            KeywordLimit(tree, node, limits.MinWidth, true, known, parentSize, stretch, heightIsFlexMain, heightStretched, min.Width),
            KeywordLimit(tree, node, limits.MinHeight, false, known, parentSize, stretch, heightIsFlexMain, heightStretched, min.Height)
        );
        max = new OptionalSize(
            KeywordLimit(tree, node, limits.MaxWidth, true, known, parentSize, stretch, heightIsFlexMain, heightStretched, max.Width),
            KeywordLimit(tree, node, limits.MaxHeight, false, known, parentSize, stretch, heightIsFlexMain, heightStretched, max.Height)
        );
        min = WithAspectRatio(min, limits.AspectRatio);
        max = WithAspectRatio(max, limits.AspectRatio);
    }

    private static float KeywordLimit(
        UiTree tree,
        NodeHandle node,
        Length limit,
        bool horizontal,
        OptionalSize known,
        OptionalSize parentSize,
        Size stretch,
        bool heightIsFlexMain,
        bool heightStretched,
        float other
    )
    {
        if (!limit.IsSizingKeyword)
        {
            return other;
        }

        float axisStretch = horizontal ? stretch.Width : stretch.Height;
        if (limit.Kind == LengthKind.Stretch)
        {
            return axisStretch;
        }

        if (MeasureSpaceOf(limit, axisStretch) is not { } space)
        {
            return float.NaN;
        }

        if (horizontal)
        {
            var widthSpace = new AvailableSize(space, AvailableSpace.MaxContent);
            return MeasureChild(tree, node, known with { Width = float.NaN }, parentSize, widthSpace, SizingMode.ContentSize, horizontal: true);
        }

        float width = Maybe.Or(known.Width, stretch.Width);
        var heightSpace = new AvailableSize(float.IsNaN(width) ? AvailableSpace.MaxContent : AvailableSpace.Definite(width), space);
        ref readonly UiNode n = ref tree.Nodes.GetRef(node);
        bool blockLeaf = (n.FirstChild.IsNone || n.Text is not null) && n.Layout.Style.Algorithm is LayoutAlgorithm.Block;
        float basis = heightIsFlexMain ? float.NaN : Maybe.Or(known.Height, heightStretched && !blockLeaf ? stretch.Height : float.NaN);
        return MeasureChild(tree, node, known with { Height = basis }, parentSize, heightSpace, SizingMode.ContentHeight, horizontal: false);
    }

    // Whether a content keyword (min-content, max-content, fit-content) sets a minimum or a maximum height.
    private static bool HasContentKeywordHeightLimit(KeywordLimits limits) =>
        IsContentKeyword(limits.MinHeight) || IsContentKeyword(limits.MaxHeight);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool IsContentKeyword(Length length) => length.IsSizingKeyword && length.Kind != LengthKind.Stretch;

    // Lays out a child its parent stretches, whose height a content keyword in its minimum or maximum moved from the stretched one:
    // its children's percentages resolve against percentHeight, the stretched height within its fixed limits, and its height is
    // its content's. Blink resolves the percentages before it knows the content (length_utils.cc,
    // ComputeBlockSizeForFragmentInternal: a content keyword in a limit is indefinite until then), and Chrome gives a child of 50%
    // under a stretched 100 and `max-height: min-content` 50, not 25 (Issue #1911). A content-height run does that for a block or
    // a flex container; when the content's height is not the one the limits gave (a fixed limit on the other side won), or for another
    // node, the child is laid out at its height as before. NaN percentHeight lays it out at its height.
    private static Size LayoutWithPercentHeight(UiTree tree, NodeHandle node, in LayoutInput input, float percentHeight)
    {
        if (!float.IsNaN(percentHeight) && percentHeight != input.KnownDimensions.Height && ReadsPercentHeightInContentRun(tree, node))
        {
            LayoutInput content = input with
            {
                KnownDimensions = input.KnownDimensions with { Height = percentHeight },
                KnownHeightIsDefinite = true,
                KnownHeightIsContentSize = false,
                SizingMode = SizingMode.ContentHeight,
            };
            Size size = LayoutChild(tree, node, in content, commit: true);
            if (size.Height == input.KnownDimensions.Height)
            {
                return size;
            }
        }

        return LayoutChild(tree, node, in input, commit: true);
    }

    // A block and a flex container resolve their children's percentages against a content-height run's known height (Dispatch);
    // a leaf and another node do not.
    private static bool ReadsPercentHeightInContentRun(UiTree tree, NodeHandle node)
    {
        ref readonly UiNode n = ref tree.Nodes.GetRef(node);
        if (n.FirstChild.IsNone || n.Text is not null)
        {
            return false;
        }

        return n.Layout.Style.Algorithm is LayoutAlgorithm.Block or LayoutAlgorithm.Flex;
    }

    // The minimum and the maximum of a style, with its aspect ratio, copied out of it to be resolved as sizing keywords
    // (ResolveKeywordLimits).
    private readonly record struct KeywordLimits(Length MinWidth, Length MinHeight, Length MaxWidth, Length MaxHeight, float AspectRatio)
    {
        /// <inheritdoc/>
        public override string ToString()
        {
            if (!RecordText.IsEnabled)
            {
                return "KeywordLimits";
            }

            var text = RecordText.Begin("KeywordLimits");
            return RecordText.End(text, PrintMembers(text));
        }

        public static KeywordLimits Of(in LayoutStyle style) =>
            new(style.MinWidth, style.MinHeight, style.MaxWidth, style.MaxHeight, style.AspectRatio);
    }
}
