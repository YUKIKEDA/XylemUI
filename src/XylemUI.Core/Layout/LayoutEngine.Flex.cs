using System.Runtime.CompilerServices;

namespace XylemUI;

internal static partial class LayoutEngine
{
    // The items and lines of the flex runs on this thread, each kind as one stack: a container's run takes its spans at the
    // top, and the runs of its items, nested inside, take theirs above. With ArrayPool<T>.Shared, a Return in the steady state
    // allocated now and then on the runners (4,048 bytes in one call, Issue #92); a nested container's array goes past the
    // one array a size that the pool keeps on a thread.
    [ThreadStatic]
    private static ScratchStack<FlexItem>? _itemScratch;

    [ThreadStatic]
    private static ScratchStack<FlexLine>? _lineScratch;

    // CSS Flexbox §9 (Taffy's compute_flexbox_layout, design §3.2). The steps keep the numbers of §9. A layout run also returns
    // the item whose first baseline gives the container's (§8.5), none when it has no item; the baseline itself is read only
    // when a parent asks for it (ReadBaseline).
    private static Size ComputeFlex(
        UiTree tree,
        in LayoutStyle style,
        FlexProps props,
        NodeHandle firstChild,
        in LayoutInput input,
        bool commit,
        bool wantsBaseline,
        out NodeHandle baselineItem,
        out float measuredBaseline
    )
    {
        baselineItem = default;
        measuredBaseline = commit ? float.NaN : BaselineNotMeasured;
        OptionalSize parent = input.ParentSize;
        Size inset = PaddingBorder(tree, in style, parent.Width).Sum();
        OptionalSize min = MinSize(in style, parent);
        OptionalSize max = MaxSize(in style, parent);
        OptionalSize clampedStyleSize =
            input.SizingMode == SizingMode.InherentSize ? StyleSize(tree, in style, parent).Clamp(min, max) : OptionalSize.None;
        OptionalSize given = input.KnownDimensions;
        OptionalSize fixedByLimits = MinMaxDefinite(min, max);

        // A content-height run (SizingMode.ContentHeight) gives a row its line's cross size and a column none: a column's
        // items keep their hypothetical sizes, and the known height is only the basis of their percentages (as a block's). The
        // height is the content's, neither the known one nor one of the limits.
        bool contentHeight = input.SizingMode == SizingMode.ContentHeight;
        float columnPercentBasis = float.NaN;
        if (contentHeight)
        {
            bool isRow = props.Direction is FlexDirection.Row or FlexDirection.RowReverse;
            columnPercentBasis = isRow || !input.KnownHeightIsDefinite ? float.NaN : given.Height;
            given = isRow ? given : given with { Height = float.NaN };
            fixedByLimits = fixedByLimits with { Height = float.NaN };
        }

        OptionalSize known = given.Or(fixedByLimits.Or(clampedStyleSize).AtLeast(inset));

        if (!commit && !wantsBaseline && !contentHeight)
        {
            if (known.IsComplete)
            {
                return ToSize(known);
            }

            if (input.Axis == RequestedAxis.Horizontal && !float.IsNaN(known.Width))
            {
                return new Size(known.Width, 0);
            }
        }

        // Only the sizes the parent passed can be indefinite; those from the node's own style are definite.
        bool widthIsDefinite = input.KnownWidthIsDefinite || float.IsNaN(input.KnownDimensions.Width);
        bool heightIsDefinite = input.KnownHeightIsDefinite || float.IsNaN(input.KnownDimensions.Height);

        FlexConstants constants = FlexConstantsOf(tree, in style, props, known, widthIsDefinite, heightIsDefinite, input, min, max);
        constants.ContentHeight = contentHeight;

        // Kept out of FlexConstants and the items, whose size the wrap scene's item walks feel (PR #1983).
        float percentMain = PercentMain(in constants, Maybe.Max(columnPercentBasis - constants.Inset.Vertical, 0));
        constants.ContainerStyleVersion = tree.Nodes.GetRef(tree.Nodes.GetRef(firstChild).Parent).Versions.LayoutStyle;
        int count = 0;
        for (NodeHandle c = firstChild; !c.IsNone; c = tree.Nodes.GetRef(c).NextSibling)
        {
            count++;
        }

        bool anyOutOfFlow = tree.Nodes.GetRef(tree.Nodes.GetRef(firstChild).Parent).Layout.OutOfFlowChildren > 0;
        if (anyOutOfFlow)
        {
            count = 0;
            for (NodeHandle c = firstChild; !c.IsNone; c = tree.Nodes.GetRef(c).NextSibling)
            {
                count += tree.Nodes.GetRef(c).Layout.Style.IsInFlow ? 1 : 0;
            }
        }

        ScratchStack<FlexItem> itemScratch = _itemScratch ??= new ScratchStack<FlexItem>();
        ScratchStack<FlexLine> lineScratch = _lineScratch ??= new ScratchStack<FlexLine>();
        int itemTop = itemScratch.Top;
        int lineTop = lineScratch.Top;
        try
        {
            Span<FlexItem> items = itemScratch.Push(count);
            Span<FlexLine> lineSpace = lineScratch.Push(Math.Max(count, 1));
            bool row = constants.Row;

            // 9.1.1 Generate the flex items.
            GenerateFlexItems(tree, firstChild, ref constants, items, anyOutOfFlow, percentMain);

            // 9.2.2 The available main and cross space for the items.
            AvailableSize available = FlexAvailableSpace(known, input.Available, in constants);

            // 9.2.3 The flex base size and hypothetical main size of each item.
            DetermineFlexBaseSizes(tree, in constants, available, items, commit, percentMain);

            // A box that hides the children that do not fit lays out the others alone (design §13.1, "The overflow").
            NodeHandle container = tree.Nodes.GetRef(firstChild).Parent;
            if (tree.Nodes.GetRef(container).IsOverflowRow)
            {
                items = items[..HideOverflowingItems(tree, container, items, available, in constants, commit)];
            }

            // 9.3.5 Collect the items into lines.
            Span<FlexLine> lines = lineSpace[..CollectFlexLines(in constants, available, items, lineSpace)];

            // 9.2.4 The container's main size, unless it is known; then the main gap against it.
            float knownInnerMain = constants.NodeInnerSize.Main(row);
            if (!float.IsNaN(knownInnerMain))
            {
                constants.InnerContainerMain = knownInnerMain;
                constants.ContainerMain = knownInnerMain + constants.Inset.MainSum(row);
            }
            else
            {
                DetermineContainerMainSize(tree, available, items, lines, ref constants);
                constants.NodeInnerSize = constants.NodeInnerSize.WithMain(row, constants.InnerContainerMain);
                constants.GapMain = (row ? props.ColumnGap : props.RowGap).ResolveOrZero(constants.InnerContainerMain);
            }

            if (!commit && input.Axis == (row ? RequestedAxis.Horizontal : RequestedAxis.Vertical))
            {
                return row ? new Size(constants.ContainerMain, 0) : new Size(0, constants.ContainerMain);
            }

            // 9.3.6 Resolve the flexible lengths of each line.
            foreach (ref FlexLine line in lines)
            {
                ResolveFlexibleLengths(items.Slice(line.Start, line.Count), in constants);
            }

            // 9.4.7 The hypothetical cross size of each item, then the baselines that baseline alignment needs.
            foreach (ref FlexLine line in lines)
            {
                DetermineHypotheticalCrossSizes(tree, items.Slice(line.Start, line.Count), in constants, known, available);
            }

            if (constants.AnyBaseline)
            {
                CalculateChildrenBaselines(tree, items, lines, in constants, known, available, commit);
            }

            // 9.4.8 The cross size of each line, 9.4.9 `align-content: stretch`, and 9.4.11 the used cross size of each item.
            CalculateLineCrossSizes(items, lines, known, in constants);
            StretchLines(lines, known, in constants);
            foreach (ref FlexLine line in lines)
            {
                DetermineUsedCrossSizes(items.Slice(line.Start, line.Count), line.CrossSize, in constants);
            }

            // 9.5.12 Distribute the remaining free space, and 9.6.13-14 align the items across their line.
            // With the initial values (`flex-start` along a line that is not reversed, no gap, every item stretched, no
            // automatic margin) every offset stays 0, so the steps are skipped.
            bool mainAtStart =
                constants.JustifyContent.Keyword is AlignContentKeyword.FlexStart or AlignContentKeyword.Start
                && !constants.Reverse
                && constants.GapMain == 0;
            bool crossAtStart = constants.AllStretched && !constants.WrapReverse;
            foreach (ref FlexLine line in lines)
            {
                if (!mainAtStart || constants.AnyAutoMargin)
                {
                    DistributeRemainingFreeSpace(items.Slice(line.Start, line.Count), in constants);
                }

                if (!crossAtStart || constants.AnyAutoMargin)
                {
                    AlignItemsAcrossTheLine(items.Slice(line.Start, line.Count), line.CrossSize, in constants);
                }
            }

            // 9.6.15 The container's cross size.
            float totalLineCross = 0;
            foreach (ref FlexLine line in lines)
            {
                totalLineCross += line.CrossSize;
            }

            float insetCross = constants.Inset.CrossSum(row);
            float outerCross = Math.Max(
                Maybe.Clamp(
                    Maybe.Or(known.Cross(row), totalLineCross + GapSum(constants.GapCross, lines.Length) + insetCross),
                    min.Cross(row),
                    max.Cross(row)
                ),
                insetCross - constants.GutterCross
            );

            // A content-height run's height is the content's: its lines as their items fill them (SizingMode.ContentHeight).
            if (contentHeight && row)
            {
                outerCross = Math.Max(
                    ContentCross(items, lines) + GapSum(constants.GapCross, lines.Length) + insetCross,
                    insetCross - constants.GutterCross
                );
            }

            float innerCross = Math.Max(outerCross - insetCross, 0);
            Size containerSize = row ? new Size(constants.ContainerMain, outerCross) : new Size(outerCross, constants.ContainerMain);
            if (!commit)
            {
                // The baseline, for a parent that reads it: the lines aligned as the layout aligns them, and the baseline item
                // measured at its final size (Issue #1161).
                if (wantsBaseline)
                {
                    AlignLines(lines, innerCross, totalLineCross, in constants);
                    measuredBaseline = MeasuredFlexBaseline(tree, items, lines, containerSize, in constants);
                }

                return containerSize;
            }

            // 9.6.16 Align the lines, then the final layout of each item.
            AlignLines(lines, innerCross, totalLineCross, in constants);
            FinalLayoutPass(tree, items, lines, containerSize, in constants);
            if (anyOutOfFlow)
            {
                LayOutFlexOutOfFlowChildren(tree, firstChild, in style, containerSize, in constants, parent.Width);
            }

            baselineItem = BaselineItem(items, lines, in constants);
            return containerSize;
        }
        finally
        {
            itemScratch.PopTo(itemTop);
            lineScratch.PopTo(lineTop);
        }
    }

    private static FlexConstants FlexConstantsOf(
        UiTree tree,
        in LayoutStyle style,
        FlexProps props,
        OptionalSize known,
        bool widthIsDefinite,
        bool heightIsDefinite,
        in LayoutInput input,
        OptionalSize min,
        OptionalSize max
    )
    {
        bool row = props.Direction is FlexDirection.Row or FlexDirection.RowReverse;

        // The content box is inside the scrollbars' room too (Taffy's content_box_inset of the padding, the border, and the
        // scrollbar gutter); the floors of the container's sizes are the padding and border alone (GutterMain, GutterCross).
        Size gutter = style.ScrollbarGutter;
        Edges inset = WithGutter(PaddingBorder(tree, in style, input.ParentSize.Width), in style);

        // A right-to-left container is laid out in its mirror: the left and the right of its inset and of its items' margins change
        // places (MirrorMargins), the algorithm runs as it does left to right, and FinalLayoutPass mirrors each item's place back.
        // So the main axis of a row and the cross axis of a column run from the right (Flutter's _flipMainAxis and _flipCrossAxis,
        // rendering/flex.dart lines 847 to 871; Taffy 0.15.1's flexbox.rs lines 753 to 760).
        if (style.RightToLeft)
        {
            inset = Mirrored(inset);
        }

        bool mainIsDefinite = row ? widthIsDefinite : heightIsDefinite;
        bool crossIsDefinite = row ? heightIsDefinite : widthIsDefinite;
        bool hasDefiniteCross = crossIsDefinite && !float.IsNaN(known.Cross(row));
        OptionalSize inner = known.Minus(inset.Sum());

        // A gap resolves against the content box, 0 where it is not known; the main gap again once the main size is known.
        float columnGap = props.ColumnGap.ResolveOrZero(Maybe.Or(inner.Width, 0));
        float rowGap = props.RowGap.ResolveOrZero(Maybe.Or(inner.Height, 0));

        // `normal` behaves as `stretch` across the line and for the lines, and as `flex-start` along the main axis.
        ItemAlignment alignItems =
            props.AlignItems.Keyword == AlignItemsKeyword.Normal ? props.AlignItems with { Keyword = AlignItemsKeyword.Stretch } : props.AlignItems;
        ContentAlignment alignContent =
            props.AlignContent.Keyword == AlignContentKeyword.Normal
                ? props.AlignContent with
                {
                    Keyword = AlignContentKeyword.Stretch,
                }
                : props.AlignContent;
        ContentAlignment justifyContent =
            props.JustifyContent.Keyword == AlignContentKeyword.Normal
                ? props.JustifyContent with
                {
                    Keyword = AlignContentKeyword.FlexStart,
                }
                : props.JustifyContent;
        return new FlexConstants
        {
            Row = row,
            Reverse = props.Direction is FlexDirection.RowReverse or FlexDirection.ColumnReverse,
            Wrap = props.Wrap != FlexWrap.NoWrap,
            WrapReverse = props.Wrap == FlexWrap.WrapReverse,
            Min = min,
            Max = max,
            Inset = inset,
            GutterMain = row ? gutter.Width : gutter.Height,
            GutterCross = row ? gutter.Height : gutter.Width,
            NodeOuterSize = known,
            NodeInnerSize = inner,
            KnownMainSizeIsDefinite = mainIsDefinite,
            KnownMainIsContentSize = !row && input.KnownHeightIsContentSize && !float.IsNaN(known.Height),
            HasDefiniteMainSize = mainIsDefinite && !float.IsNaN(known.Main(row)),
            HasDefiniteCrossSize = hasDefiniteCross,
            CrossAvailableSpaceIsDefinite = hasDefiniteCross || input.Available.Cross(row).IsDefinite,
            RightToLeft = style.RightToLeft,
            GapMain = row ? columnGap : rowGap,
            GapCross = row ? rowGap : columnGap,
            AlignItems = alignItems,
            AlignContent = alignContent,
            JustifyContent = justifyContent,
            AllStretched = true,
        };
    }

    // Also notes whether any item aligns by baseline or has an automatic margin, so that the steps for them run only then.
    private static void GenerateFlexItems(
        UiTree tree,
        NodeHandle firstChild,
        ref FlexConstants constants,
        Span<FlexItem> items,
        bool anyOutOfFlow,
        float percentMain
    )
    {
        bool row = constants.Row;

        // Percentages of the items resolve against the container's content box only where it is definite.
        OptionalSize percentBasis = constants.NodeInnerSize.WithMain(row, percentMain);
        float innerWidth = constants.NodeInnerSize.Width;
        int i = 0;
        for (NodeHandle child = firstChild; !child.IsNone; )
        {
            ref UiNode c = ref tree.Nodes.GetRef(child);
            ref readonly LayoutStyle s = ref c.Layout.Style;

            // An absolutely positioned or hidden child is no item (LayOutFlexOutOfFlowChildren).
            if (anyOutOfFlow && !s.IsInFlow)
            {
                child = c.NextSibling;
                continue;
            }

            // Field by field into the pooled item: the later steps write every other field before they read it.
            ref FlexItem item = ref items[i];
            item.Node = child;
            if (c.Layout.HasBox)
            {
                ref readonly ResolvedBox box = ref tree.MeasuresOf(child).Box;
                item.Size = box.Size;
                item.Min = box.Min;
                item.Max = box.Max;
                item.Margin = box.Margin;
                item.PaddingBorder = box.PaddingBorder;
            }
            else
            {
                item.Size = StyleSize(tree, in s, percentBasis);
                item.Min = MinSize(in s, percentBasis);
                item.Max = MaxSize(in s, percentBasis);
                item.Margin = EdgeInsets.ResolveOrZero(s.Margin, innerWidth);
                item.PaddingBorder = PaddingBorder(tree, in s, innerWidth);
            }

            item.MainStyle = row ? s.Width : s.Height;
            item.CrossStyle = row ? s.Height : s.Width;
            item.FlexBasisStyle = s.FlexBasis;
            item.AutoLeft = s.Margin.Left.IsAuto;
            item.AutoTop = s.Margin.Top.IsAuto;
            item.AutoRight = s.Margin.Right.IsAuto;
            item.AutoBottom = s.Margin.Bottom.IsAuto;
            item.FlexGrow = s.FlexGrow;
            item.FlexShrink = s.FlexShrink;
            item.HasInset = c.Layout.HasInset;
            item.AspectRatio = s.AspectRatio;
            item.HasKeywordLimits = c.Layout.HasKeywordLimits;
            item.IsScrollContainer = s.OverflowX >= Overflow.Hidden || s.OverflowY >= Overflow.Hidden;
            item.MainScrolls = (row ? s.OverflowX : s.OverflowY) >= Overflow.Hidden;
            ItemAlignment alignSelf = (s.AlignSelf ?? constants.AlignItems).Resolve(!row && s.RightToLeft != constants.RightToLeft);
            item.AlignSelf = alignSelf.Keyword == AlignItemsKeyword.Normal ? alignSelf with { Keyword = AlignItemsKeyword.Stretch } : alignSelf;
            constants.AnyBaseline |= item.AlignSelf.Keyword == AlignItemsKeyword.Baseline;
            constants.AnyAutoMargin |= item.AutoLeft | item.AutoTop | item.AutoRight | item.AutoBottom;

            // A cross size of stretch stretches the item to its line whatever its alignment (Taffy's is_stretched).
            item.Stretched =
                !item.HasAutoCrossMargin(row)
                && (item.CrossStyle.Kind == LengthKind.Stretch || (item.CrossStyle.IsAuto && item.AlignSelf.Keyword == AlignItemsKeyword.Stretch));
            constants.AllStretched &= item.Stretched;

            // A stretched item's maximum resolves against the content box even where it is indefinite (Chrome and Firefox,
            // as Taffy), and does not follow the aspect ratio; only a percentage differs from the maximum above.
            Length maxCross = row ? s.MaxHeight : s.MaxWidth;
            item.StretchMaxCross =
                maxCross.IsPercent ? maxCross.Resolve(constants.NodeInnerSize.Cross(row))
                : s.HasAspectRatio ? MaxSizeIgnoringAspectRatio(in s, percentBasis).Cross(row)
                : item.Max.Cross(row);
            item.FlexBasisIsDefinite = false;
            item.Baseline = 0;
            item.OffsetMain = 0;
            item.OffsetCross = 0;
            child = c.NextSibling;
            i++;
        }

        if (constants.RightToLeft)
        {
            MirrorMargins(items);
        }
    }

    // The items of a right-to-left container in its mirror (FlexConstantsOf): the left and the right margin change places.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void MirrorMargins(Span<FlexItem> items)
    {
        foreach (ref FlexItem item in items)
        {
            item.Margin = Mirrored(item.Margin);
            (item.AutoLeft, item.AutoRight) = (item.AutoRight, item.AutoLeft);
        }
    }

    private static Edges Mirrored(Edges edges) => new(edges.Right, edges.Top, edges.Left, edges.Bottom);

    // The minimum and the maximum an item's sizing keywords give it (row L3): stretch takes the container's content box less
    // the item's margins, and a content keyword in a height is the content's height, measured with no height of the item on a
    // column's main axis, where the item's height is the flexed one (Chrome, Issue #1820). A stretched item's
    // maximum is the resolved one, before the aspect ratio (as StretchMaxCross is for a fixed maximum).
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void ResolveFlexKeywordLimits(UiTree tree, ref FlexItem item, in FlexConstants constants, float percentMain)
    {
        bool row = constants.Row;
        float mainStretch = Maybe.Max(percentMain - item.Margin.MainSum(row), 0);
        float crossStretch = Maybe.Max(constants.NodeInnerSize.Cross(row) - item.Margin.CrossSum(row), 0);
        Size stretch = row ? new Size(mainStretch, crossStretch) : new Size(crossStretch, mainStretch);
        var limits = KeywordLimits.Of(in tree.Nodes.GetRef(item.Node).Layout.Style);
        OptionalSize min = item.Min;
        OptionalSize max = item.Max;
        var unratioed = limits with { AspectRatio = float.NaN };
        ResolveKeywordLimits(
            tree,
            item.Node,
            unratioed,
            item.Size,
            constants.NodeInnerSize,
            stretch,
            heightIsFlexMain: !row,
            heightStretched: row && item.IsStretched(row),
            ref min,
            ref max
        );
        if ((row ? limits.MaxHeight : limits.MaxWidth).IsSizingKeyword)
        {
            item.StretchMaxCross = max.Cross(row);
        }

        item.Min = WithAspectRatio(min, limits.AspectRatio);
        item.Max = WithAspectRatio(max, limits.AspectRatio);
    }

    // 9.2.2: the container's content box where it is known, otherwise the space the parent gave less the padding and border.
    private static AvailableSize FlexAvailableSpace(OptionalSize known, AvailableSize outer, in FlexConstants constants)
    {
        Size inset = constants.Inset.Sum();
        return new AvailableSize(InnerSpace(known.Width, outer.Width, inset.Width), InnerSpace(known.Height, outer.Height, inset.Height));
    }

    // Whether a stretched item's cross size is definite: the container's cross size is, and it does not wrap (CSS Flexbox §9.8).
    private static bool StretchIsDefinite(in FlexConstants constants) => constants.HasDefiniteCrossSize && !constants.Wrap;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static AvailableSpace InnerSpace(float known, AvailableSpace outer, float inset) =>
        float.IsNaN(known) ? outer.Minus(inset).AtLeast(0) : AvailableSpace.Definite(Math.Max(0, known - inset));

    // The basis of the items' percentages along the main axis: the container's inner main size where it is definite, and in a
    // column's content-height run, whose known height is only that basis, columnPercentBasis, the content box of the known
    // height (Issue #1911).
    private static float PercentMain(in FlexConstants constants, float columnPercentBasis)
    {
        bool row = constants.Row;
        float main = constants.KnownMainSizeIsDefinite ? constants.NodeInnerSize.Main(row) : float.NaN;
        return float.IsNaN(main) && constants.ContentHeight && !row ? columnPercentBasis : main;
    }

    // A clean item whose step read the same container values as last time takes its results from FlexBaseMemo (row L4).
    private static void DetermineFlexBaseSizes(
        UiTree tree,
        in FlexConstants constants,
        AvailableSize available,
        Span<FlexItem> items,
        bool commit,
        float percentMain
    )
    {
        bool row = constants.Row;
        float crossParent = constants.NodeInnerSize.Cross(row);
        OptionalSize childParentSize = OptionalSize.None.WithCross(row, crossParent);
        float innerWidth = constants.NodeInnerSize.Width;
        AvailableSpace crossSpace = available.Cross(row);
        bool minContentMain = available.Main(row).Kind == AvailableSpaceKind.MinContent;

        foreach (ref FlexItem item in items)
        {
            if (TryReuseBaseSize(tree, ref item, in constants, commit, innerWidth, crossParent, percentMain, crossSpace, minContentMain))
            {
                continue;
            }

            // Keyword limits measure the item, so they are resolved here rather than with its other lengths. An item with them
            // keeps no memo (the spaces they read are not in it), so the check stays off the path of a reused step: placed
            // before the memo, it made one change of row L1a's scene with CSS's defaults 3.1 % slower than main, against 1.1 %
            // without it (layout-loop auto_min change, main and the branch alternated 12 times each).
            if (item.HasKeywordLimits)
            {
                ResolveFlexKeywordLimits(tree, ref item, in constants, percentMain);
            }

            bool readContent = false;
            float minCross = item.Min.Cross(row);
            float maxCross = item.Max.Cross(row);
            AvailableSpace childCross = crossSpace.Kind switch
            {
                AvailableSpaceKind.Definite => AvailableSpace.Definite(
                    Maybe.Clamp(Math.Max(0, Maybe.Or(crossParent, crossSpace.Value) - item.Margin.CrossSum(row)), minCross, maxCross)
                ),
                AvailableSpaceKind.MinContent => float.IsNaN(minCross) ? AvailableSpace.MinContent : AvailableSpace.Definite(minCross),
                _ => float.IsNaN(maxCross) ? AvailableSpace.MaxContent : AvailableSpace.Definite(maxCross),
            };

            // A stretched item with an automatic cross size takes the cross space as its known cross size when that size is definite:
            // when the container's cross size is and the container does not wrap (CSS Flexbox §9.8). Otherwise the space only
            // bounds it, so that content that takes one side from the other (an image's ratio) does not grow to the space (#2270).
            OptionalSize childKnown = item.Size.WithMain(row, float.NaN);
            childKnown = childKnown.WithCross(row, Maybe.Clamp(childKnown.Cross(row), minCross, maxCross));
            if (
                item.AlignSelf.Keyword == AlignItemsKeyword.Stretch
                && !item.HasAutoCrossMargin(row)
                && float.IsNaN(childKnown.Cross(row))
                && StretchIsDefinite(in constants)
            )
            {
                childKnown = childKnown.WithCross(row, childCross.ToOption());
            }

            float flexBasis = item.FlexBasisStyle.Resolve(percentMain);
            float mainSize = item.Size.Main(row);
            float mainStretch = Maybe.Max(percentMain - item.Margin.MainSum(row), 0);
            item.FlexBasis = float.NaN;
            AvailableSpace? keywordSpace = null;
            if (item.FlexBasisStyle.IsSizingKeyword)
            {
                // A stretch basis is definite; a keyword that cannot be resolved here behaves as content.
                item.FlexBasis = StretchOf(item.FlexBasisStyle, mainStretch);
                item.FlexBasisIsDefinite = !float.IsNaN(item.FlexBasis);
                keywordSpace = MeasureSpaceOf(item.FlexBasisStyle, mainStretch);
            }
            else
            {
                // `flex-basis: content` (Length.Content) is neither a keyword nor auto, and resolves to NaN: it skips the main size
                // and falls through to the measuring below, as CSS asks (row V2). A new kind of Length must keep that.
                float definite = Maybe.Or(flexBasis, item.FlexBasisStyle.IsAuto ? mainSize : float.NaN);
                if (!float.IsNaN(definite))
                {
                    item.FlexBasisIsDefinite = true;
                    item.FlexBasis = definite;
                }
                else if (item.FlexBasisStyle.IsAuto)
                {
                    item.FlexBasis = StretchOf(item.MainStyle, mainStretch);
                    item.FlexBasisIsDefinite = !float.IsNaN(item.FlexBasis);
                    keywordSpace = MeasureSpaceOf(item.MainStyle, mainStretch);
                }
            }

            // 9.2.3 B: an item with an aspect ratio and a definite cross size takes its basis from them. A stretched item's
            // cross size is definite when the container's is and the container does not wrap (§9.8).
            float ratio = item.AspectRatio;
            bool crossIsDefinite =
                !float.IsNaN(item.Size.Cross(row))
                || (!constants.Wrap && constants.HasDefiniteCrossSize && !float.IsNaN(crossParent) && !float.IsNaN(childKnown.Cross(row)));
            if (float.IsNaN(item.FlexBasis) && ratio > 0 && crossIsDefinite && !float.IsNaN(childKnown.Cross(row)))
            {
                item.FlexBasis = row ? childKnown.Cross(row) * ratio : childKnown.Cross(row) / ratio;
                item.FlexBasisIsDefinite = true;
            }

            if (float.IsNaN(item.FlexBasis))
            {
                readContent = true;

                // 9.2.3 E: the content's size, treating `content` as max-content (min-content under a min-content constraint).
                AvailableSpace mainSpace = keywordSpace
                    ?? (available.Main(row).Kind == AvailableSpaceKind.MinContent ? AvailableSpace.MinContent : AvailableSpace.MaxContent);
                item.FlexBasis = MeasureChild(
                    tree,
                    item.Node,
                    childKnown,
                    childParentSize,
                    AvailableSize.FromAxes(row, mainSpace, childCross),
                    SizingMode.ContentSize,
                    horizontal: row
                );
            }

            // The basis is never smaller than the padding and border (Chrome and Firefox; Taffy's note on the spec).
            float paddingBorderMain = item.PaddingBorder.MainSum(row);
            item.FlexBasis = Math.Max(item.FlexBasis, paddingBorderMain);
            item.InnerFlexBasis = item.FlexBasis - paddingBorderMain;

            // CSS Flexbox §4.5: an automatic minimum is the content's min-content size, no larger than the specified size; 0 along
            // an axis the item scrolls (Taffy's maybe_into_automatic_min_size).
            float styleMinMain = item.Min.Main(row);
            if (float.IsNaN(styleMinMain) && (item.MainScrolls || (row && IsTrimmedText(tree, item.Node))))
            {
                styleMinMain = 0;
            }

            if (float.IsNaN(styleMinMain))
            {
                readContent = true;
                float minContent = MeasureChild(
                    tree,
                    item.Node,
                    childKnown,
                    childParentSize,
                    AvailableSize.FromAxes(row, AvailableSpace.MinContent, childCross),
                    SizingMode.ContentSize,
                    horizontal: row
                );
                styleMinMain = Math.Max(Maybe.Min(Maybe.Min(minContent, mainSize), item.Max.Main(row)), paddingBorderMain);
            }

            item.ResolvedMinMain = styleMinMain;
            float hypotheticalInner = Maybe.Clamp(item.FlexBasis, Math.Max(styleMinMain, paddingBorderMain), item.Max.Main(row));
            item.HypotheticalInnerMain = hypotheticalInner;
            item.HypotheticalOuterMain = hypotheticalInner + item.Margin.MainSum(row);

            ref UiNode child = ref tree.Nodes.GetRef(item.Node);
            ref MeasureCache cache = ref tree.MeasuresOf(item.Node);
            (commit ? ref cache.LayoutBase : ref cache.MeasureBase) = new FlexBaseMemo
            {
                Valid = !item.HasKeywordLimits,
                Row = row,
                ReadContent = readContent,
                MinContentMain = minContentMain,
                CrossKind = crossSpace.Kind,
                CrossValue = crossSpace.Value,
                DefiniteCross = constants.HasDefiniteCrossSize,
                InnerWidth = child.Layout.HasBox ? float.NaN : innerWidth,
                CrossParent = crossParent,
                PercentMain = ReadsContainerMain(in item, child.Layout.HasBox) ? percentMain : float.NaN,
                ContainerStyle = constants.ContainerStyleVersion,
                FlexBasis = item.FlexBasis,
                FlexBasisIsDefinite = item.FlexBasisIsDefinite,
                ResolvedMinMain = item.ResolvedMinMain,
            };
        }
    }

    // Whether an item's base-size step reads the container's main size: through a percentage in its style, or through a basis
    // or a main size that is a content keyword, measured against the space the item may stretch into. Otherwise a new main
    // size of the container (a width change of a row) leaves the step's results as they were. The width an item's percentage
    // margins and padding resolve against is compared apart: a row's width can be known but not definite.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool ReadsContainerMain(in FlexItem item, bool hasBox) =>
        !hasBox || item.FlexBasisStyle.IsPercent || item.FlexBasisStyle.IsSizingKeyword || item.MainStyle.IsSizingKeyword;

    // The base-size step's results of an item from its container's last run (dropped when the item is marked dirty), where the
    // step would read the same values of the container: its style, the content-box sizes the item reads, and the spaces.
    // Content the step measured last time is marked as read again, as measuring marks it.
    private static bool TryReuseBaseSize(
        UiTree tree,
        ref FlexItem item,
        in FlexConstants constants,
        bool commit,
        float innerWidth,
        float crossParent,
        float percentMain,
        AvailableSpace crossSpace,
        bool minContentMain
    )
    {
        ref UiNode child = ref tree.Nodes.GetRef(item.Node);
        ref MeasureCache cache = ref tree.MeasuresOf(item.Node);
        ref readonly FlexBaseMemo memo = ref commit ? ref cache.LayoutBase : ref cache.MeasureBase;
        if (
            !memo.Valid
            || memo.ContainerStyle != constants.ContainerStyleVersion
            || memo.Row != constants.Row
            || memo.MinContentMain != minContentMain
            || memo.CrossKind != crossSpace.Kind
            || !Maybe.Same(memo.CrossValue, crossSpace.Value)
            || memo.DefiniteCross != constants.HasDefiniteCrossSize
            || !Maybe.Same(memo.InnerWidth, child.Layout.HasBox ? float.NaN : innerWidth)
            || !Maybe.Same(memo.CrossParent, crossParent)
            || !Maybe.Same(memo.PercentMain, ReadsContainerMain(in item, child.Layout.HasBox) ? percentMain : float.NaN)
        )
        {
            return false;
        }

        if (memo.ReadContent)
        {
            child.Layout.ContentReadGeneration = tree.Nodes.GetRef(child.Parent).Layout.CacheGeneration;
        }

        bool row = constants.Row;
        item.FlexBasis = memo.FlexBasis;
        item.FlexBasisIsDefinite = memo.FlexBasisIsDefinite;
        item.InnerFlexBasis = memo.FlexBasis - item.PaddingBorder.MainSum(row);
        item.ResolvedMinMain = memo.ResolvedMinMain;
        float hypotheticalInner = Maybe.Clamp(memo.FlexBasis, Math.Max(memo.ResolvedMinMain, item.PaddingBorder.MainSum(row)), item.Max.Main(row));
        item.HypotheticalInnerMain = hypotheticalInner;
        item.HypotheticalOuterMain = hypotheticalInner + item.Margin.MainSum(row);
        return true;
    }

    // 9.3.5: one line unless the container wraps against a definite or a known main size; then as many items on each line as
    // fit, at least one. Under a min-content constraint every item takes its own line; under a max-content constraint, one line.
    private static int CollectFlexLines(in FlexConstants constants, AvailableSize available, Span<FlexItem> items, Span<FlexLine> lines)
    {
        bool row = constants.Row;
        float maxMain = constants.Max.Main(row);
        bool knownMain = !float.IsNaN(constants.NodeOuterSize.Main(row));
        bool contentSize = constants.KnownMainIsContentSize || (constants.ContentHeight && !row);
        if (!constants.Wrap || (contentSize && float.IsNaN(maxMain)))
        {
            lines[0] = new FlexLine { Start = 0, Count = items.Length };
            return 1;
        }

        // A known main size wraps the lines even when it is not definite, as a flex item's flexed size (Blink's fixed block size,
        // Issue #1782), unless it came from the container's own content: a column of automatic height breaks at its maximum, or
        // not at all (CSS Flexbox §9.3; Chrome, Issue #1333).
        AvailableSpace mainSpace;
        AvailableSpace availableMain = available.Main(row);
        if (contentSize)
        {
            mainSpace = AvailableSpace.Definite(Maybe.Max(maxMain, constants.Min.Main(row)));
        }
        else if (!float.IsNaN(maxMain))
        {
            // Without a definite main size the container is at most its maximum, so the maximum is the limit items wrap at.
            float space = Maybe.Or(availableMain.ToOption(), maxMain);
            space = constants.HasDefiniteMainSize ? space : Math.Min(space, maxMain);
            mainSpace = AvailableSpace.Definite(Maybe.Max(space, constants.Min.Main(row)));
        }
        else if (!row && !knownMain)
        {
            // A column's automatic main size is its content's, so neither a definite space from an ancestor nor a content
            // constraint makes it wrap: a block axis has one content size, as when an item's basis or minimum is measured
            // (Issue #1782).
            mainSpace = AvailableSpace.MaxContent;
        }
        else
        {
            mainSpace = availableMain;
        }

        if (mainSpace.Kind == AvailableSpaceKind.MaxContent)
        {
            lines[0] = new FlexLine { Start = 0, Count = items.Length };
            return 1;
        }

        if (mainSpace.Kind == AvailableSpaceKind.MinContent)
        {
            if (items.Length == 0)
            {
                return EmptyLine(lines);
            }

            for (int i = 0; i < items.Length; i++)
            {
                lines[i] = new FlexLine { Start = i, Count = 1 };
            }

            return items.Length;
        }

        int count = 0;
        int start = 0;
        while (start < items.Length)
        {
            float length = 0;
            int end = start;
            for (; end < items.Length; end++)
            {
                length += items[end].HypotheticalOuterMain + (end == start ? 0 : constants.GapMain);
                if (length > mainSpace.Value && end != start)
                {
                    break;
                }
            }

            lines[count++] = new FlexLine { Start = start, Count = end - start };
            start = end;
        }

        return count == 0 ? EmptyLine(lines) : count;
    }

    // The height of a content-height run's lines (SizingMode.ContentHeight): each line's largest outer cross size of an item, as
    // laid out in the line. An item stretched to a line the container's height gave counts that height, and a fixed one its own,
    // also past the line (Chrome, Issue #1820).
    private static float ContentCross(Span<FlexItem> items, Span<FlexLine> lines)
    {
        float total = 0;
        foreach (ref FlexLine line in lines)
        {
            float largest = 0;
            foreach (ref FlexItem item in items.Slice(line.Start, line.Count))
            {
                largest = Math.Max(largest, item.OuterTargetCross);
            }

            total += largest;
        }

        return total;
    }

    private static int EmptyLine(Span<FlexLine> lines)
    {
        lines[0] = new FlexLine { Start = 0, Count = 0 };
        return 1;
    }

    // 9.2.4 for a container whose main size is not known: under a definite space the longest line of the items' bases; under
    // a content constraint the items' content contributions (CSS Flexbox §9.9.1, as Chrome computes it).
    private static void DetermineContainerMainSize(
        UiTree tree,
        AvailableSize available,
        Span<FlexItem> items,
        Span<FlexLine> lines,
        ref FlexConstants constants
    )
    {
        bool row = constants.Row;
        float insetMain = constants.Inset.MainSum(row);
        float outerMain = constants.NodeOuterSize.Main(row);
        if (float.IsNaN(outerMain))
        {
            AvailableSpace mainSpace = available.Main(row);
            float longest = 0;

            // A wrapping row is at least as large as its largest item (Chrome; matters with negative margins).
            bool floorByLargest = constants.Wrap && row;

            if (mainSpace.IsDefinite && !constants.Wrap)
            {
                // One line in a definite space, as Chrome sizes it (Issue #1716). A row fits its content to the space (CSS Sizing
                // §5.1, fit-content: the max-content size, at most the space and at least the min-content size), from the items'
                // contributions, which their minimums and maximums bound. A column is as long as its items' hypothetical sizes: an
                // item with a zero basis and no minimum adds nothing, though its content is longer (PR #1746's review). The space is
                // the inner one: the insets are added after the content is fitted to it.
                float most;
                if (row)
                {
                    AvailableSpace cross = available.Cross(row);
                    most = LineContribution(tree, items, AvailableSize.FromAxes(row, AvailableSpace.MaxContent, cross), in constants);
                    float least = LineContribution(tree, items, AvailableSize.FromAxes(row, AvailableSpace.MinContent, cross), in constants);
                    most = Math.Min(most, Math.Max(least, mainSpace.Value));
                }
                else
                {
                    most = GapSum(constants.GapMain, items.Length);
                    foreach (ref FlexItem item in items)
                    {
                        most += item.HypotheticalOuterMain;
                    }
                }

                outerMain = most + insetMain;
            }
            else if (mainSpace.IsDefinite || (mainSpace.Kind == AvailableSpaceKind.MinContent && constants.Wrap))
            {
                foreach (ref FlexLine line in lines)
                {
                    float sum = GapSum(constants.GapMain, line.Count);
                    float largest = 0;
                    foreach (ref FlexItem item in items.Slice(line.Start, line.Count))
                    {
                        // The padding and border floor the item's border box, not its margin box: a negative margin takes the
                        // outer size below them, as under max-content (Chrome; Taffy 0.15.1 floors the margin box, Issue #1333).
                        float size =
                            Math.Max(Maybe.Max(item.FlexBasis, item.Min.Main(row)), item.PaddingBorder.MainSum(row)) + item.Margin.MainSum(row);
                        sum += size;
                        largest = Math.Max(largest, size);
                    }

                    longest = Math.Max(longest, floorByLargest ? Math.Max(largest, sum) : sum);
                }

                // Several lines fill the space they wrapped at, which is the inner one (PR #1746's review).
                if (mainSpace.IsDefinite && lines.Length > 1)
                {
                    longest = Math.Max(longest, mainSpace.Value);
                }

                outerMain = longest + insetMain;
            }
            else
            {
                foreach (ref FlexLine line in lines)
                {
                    float sum = 0;
                    float largest = 0;
                    foreach (ref FlexItem item in items.Slice(line.Start, line.Count))
                    {
                        float size = ContentContribution(tree, ref item, available, in constants);
                        sum += size;
                        largest = Math.Max(largest, size);
                    }

                    sum += GapSum(constants.GapMain, line.Count);
                    longest = Math.Max(longest, floorByLargest ? Math.Max(largest, sum) : sum);
                }

                outerMain = longest + insetMain;
            }
        }

        // A content-height run's height is the content's, unclamped (SizingMode.ContentHeight).
        if (!constants.ContentHeight || row)
        {
            outerMain = Maybe.Clamp(outerMain, constants.Min.Main(row), constants.Max.Main(row));
        }

        outerMain = Math.Max(outerMain, insetMain - constants.GutterMain);
        constants.ContainerMain = outerMain;
        constants.InnerContainerMain = Math.Max(outerMain - insetMain, 0);
    }

    // The length the items of a line that does not wrap add to their container under the space given: their contributions and the
    // gaps between them.
    private static float LineContribution(UiTree tree, Span<FlexItem> items, AvailableSize available, in FlexConstants constants)
    {
        float sum = GapSum(constants.GapMain, items.Length);
        foreach (ref FlexItem item in items)
        {
            sum += ContentContribution(tree, ref item, available, in constants);
        }

        return sum;
    }

    // The size an item adds to its container's min- or max-content size: its content contribution clamped by its sizes and its
    // flex factors, plus its margins (Taffy's determine_container_main_size).
    private static float ContentContribution(UiTree tree, ref FlexItem item, AvailableSize available, in FlexConstants constants)
    {
        bool row = constants.Row;
        float styleMin = item.Min.Main(row);
        float stylePreferred = item.Size.Main(row);
        float styleMax = item.Max.Main(row);
        float marginSum = item.Margin.MainSum(row);

        // For rows the larger of the basis and the preferred size clamps; for columns the basis alone (Chrome and Firefox).
        float clampingBasis = row ? Maybe.Max(item.FlexBasis, stylePreferred) : item.FlexBasis;
        float basisMin = item.FlexShrink == 0 ? clampingBasis : float.NaN;
        float basisMax = item.FlexGrow == 0 ? clampingBasis : float.NaN;
        float minMain = Math.Max(Maybe.Or(Maybe.Or(Maybe.Max(styleMin, basisMin), basisMin), item.ResolvedMinMain), item.ResolvedMinMain);
        float maxMain = Maybe.Or(Maybe.Or(Maybe.Min(styleMax, basisMax), basisMax), float.PositiveInfinity);

        float contribution;
        if (!float.IsNaN(stylePreferred) && (maxMain <= minMain || maxMain <= stylePreferred))
        {
            contribution = Math.Max(Math.Min(stylePreferred, maxMain), minMain) + marginSum;
        }
        else if (maxMain <= minMain)
        {
            contribution = minMain + marginSum;
        }
        else if (item.IsScrollContainer)
        {
            contribution = item.FlexBasis + marginSum;
        }
        else if (!float.IsNaN(stylePreferred))
        {
            float inner = Math.Max(stylePreferred, item.PaddingBorder.MainSum(row));

            // The minimum and the maximum bound the item's size; its margins are added after (Issue #1171).
            contribution =
                (row ? Maybe.Clamp(inner, styleMin, styleMax) : Maybe.Clamp(Math.Max(inner, item.FlexBasis), styleMin, styleMax)) + marginSum;
        }
        else
        {
            float crossParent = constants.NodeInnerSize.Cross(row);
            AvailableSpace crossSpace = available.Cross(row);
            AvailableSpace childCross = (
                crossSpace.IsDefinite
                    ? AvailableSpace.Definite(Math.Max(0, Maybe.Or(crossParent, crossSpace.Value) - item.Margin.CrossSum(row)))
                    : crossSpace
            ).Clamp(item.Min.Cross(row), item.Max.Cross(row));
            OptionalSize childKnown = item.Size.WithMain(row, float.NaN);
            childKnown = childKnown.WithCross(row, Maybe.Clamp(childKnown.Cross(row), item.Min.Cross(row), item.Max.Cross(row)));
            if (item.AlignSelf.Keyword == AlignItemsKeyword.Stretch && float.IsNaN(childKnown.Cross(row)) && StretchIsDefinite(in constants))
            {
                childKnown = childKnown.WithCross(row, childCross.ToOption());
            }

            float measured = MeasureChild(
                tree,
                item.Node,
                childKnown,
                constants.NodeInnerSize,
                AvailableSize.FromAxes(row, available.Main(row), childCross),
                SizingMode.ContentSize,
                horizontal: row
            );

            // A known cross size gives a main size through the aspect ratio, which floors the content's (Taffy).
            float ratio = item.AspectRatio;
            float knownCross = childKnown.Cross(row);
            if (ratio > 0 && !float.IsNaN(knownCross))
            {
                measured = Math.Max(measured, row ? knownCross * ratio : knownCross / ratio);
            }

            contribution =
                (row ? Maybe.Clamp(measured, styleMin, styleMax) : Maybe.Clamp(Math.Max(measured, item.FlexBasis), styleMin, styleMax)) + marginSum;
        }

        float difference = contribution - marginSum - item.FlexBasis;
        float fraction =
            difference > 0 ? difference / Math.Max(1, item.FlexGrow)
            : difference < 0 ? difference / (Math.Max(1, item.FlexShrink) * item.InnerFlexBasis)
            : 0;
        float flexContribution;
        if (fraction > 0)
        {
            flexContribution = Math.Max(1, item.FlexGrow) * fraction;
        }
        else if (fraction < 0)
        {
            float scaledShrink = Math.Max(1, item.FlexShrink) * item.InnerFlexBasis;
            flexContribution = scaledShrink == 0 ? 0 : scaledShrink * fraction;
        }
        else
        {
            flexContribution = 0;
        }

        return item.FlexBasis + flexContribution + marginSum;
    }

    // 9.7 Resolving flexible lengths: grow or shrink the unfrozen items of a line, freeze those clamped by their minimum or
    // maximum, and repeat.
    private static void ResolveFlexibleLengths(Span<FlexItem> items, in FlexConstants constants)
    {
        bool row = constants.Row;
        float innerMain = Maybe.Or(constants.NodeInnerSize.Main(row), 0);
        float gaps = GapSum(constants.GapMain, items.Length);
        float hypotheticalSum = gaps;
        foreach (ref FlexItem item in items)
        {
            hypotheticalSum += item.HypotheticalOuterMain;
        }

        bool growing = hypotheticalSum < innerMain;
        bool shrinking = hypotheticalSum > innerMain;
        bool exactlySized = !growing && !shrinking;

        // 2. Freeze the inflexible items at their hypothetical main size.
        foreach (ref FlexItem item in items)
        {
            item.TargetMain = item.HypotheticalInnerMain;
            item.Frozen = false;
            if (
                exactlySized
                || (item.FlexGrow == 0 && item.FlexShrink == 0)
                || (growing && item.FlexBasis > item.HypotheticalInnerMain)
                || (shrinking && item.FlexBasis < item.HypotheticalInnerMain)
            )
            {
                item.Frozen = true;
                item.OuterTargetMain = item.TargetMain + item.Margin.MainSum(row);
            }
        }

        if (exactlySized)
        {
            return;
        }

        // 3. The initial free space.
        float usedSpace = gaps;
        foreach (ref FlexItem item in items)
        {
            usedSpace += item.Frozen ? item.OuterTargetMain : item.FlexBasis + item.Margin.MainSum(row);
        }

        float initialFreeSpace = innerMain - usedSpace;

        // 4. Loop.
        while (true)
        {
            bool allFrozen = true;
            float itemsSpace = 0;
            float sumGrow = 0;
            float sumShrink = 0;
            foreach (ref FlexItem item in items)
            {
                if (item.Frozen)
                {
                    itemsSpace += item.OuterTargetMain;
                }
                else
                {
                    allFrozen = false;
                    itemsSpace += item.FlexBasis + item.Margin.MainSum(row);
                    sumGrow += item.FlexGrow;
                    sumShrink += item.FlexShrink;
                }
            }

            if (allFrozen)
            {
                break;
            }

            // b. The remaining free space; flex factors that sum below one take only that share of the initial free space, which
            // already holds the gaps (Issue #1171).
            float remaining = innerMain - (gaps + itemsSpace);
            float freeSpace =
                growing && sumGrow < 1 ? Math.Min(initialFreeSpace * sumGrow, remaining)
                : shrinking && sumShrink < 1 ? Math.Max(initialFreeSpace * sumShrink, remaining)
                : remaining;

            // c. Distribute it by the flex factors.
            if (float.IsNormal(freeSpace))
            {
                if (growing && sumGrow > 0)
                {
                    foreach (ref FlexItem item in items)
                    {
                        if (!item.Frozen)
                        {
                            item.TargetMain = item.FlexBasis + (freeSpace * (item.FlexGrow / sumGrow));
                        }
                    }
                }
                else if (shrinking && sumShrink > 0)
                {
                    float sumScaledShrink = 0;
                    foreach (ref FlexItem item in items)
                    {
                        if (!item.Frozen)
                        {
                            sumScaledShrink += item.InnerFlexBasis * item.FlexShrink;
                        }
                    }

                    if (sumScaledShrink > 0)
                    {
                        foreach (ref FlexItem item in items)
                        {
                            if (!item.Frozen)
                            {
                                item.TargetMain = item.FlexBasis + (freeSpace * (item.InnerFlexBasis * item.FlexShrink / sumScaledShrink));
                            }
                        }
                    }
                }
            }

            // d. Fix the minimum and maximum violations.
            float totalViolation = 0;
            foreach (ref FlexItem item in items)
            {
                if (item.Frozen)
                {
                    continue;
                }

                float clamped = Math.Max(Maybe.Clamp(item.TargetMain, item.ResolvedMinMain, item.Max.Main(row)), 0);
                item.Violation = clamped - item.TargetMain;
                item.TargetMain = clamped;
                item.OuterTargetMain = clamped + item.Margin.MainSum(row);
                totalViolation += item.Violation;
            }

            // e. Freeze the over-flexed items.
            foreach (ref FlexItem item in items)
            {
                if (!item.Frozen)
                {
                    item.Frozen =
                        totalViolation > 0 ? item.Violation > 0
                        : totalViolation < 0 ? item.Violation < 0
                        : true;
                }
            }
        }
    }

    // 9.4.7: lay each item out at its used main size, an automatic cross size fitting the content (`fit-content`).
    private static void DetermineHypotheticalCrossSizes(
        UiTree tree,
        Span<FlexItem> items,
        in FlexConstants constants,
        OptionalSize known,
        AvailableSize available
    )
    {
        bool row = constants.Row;

        // A single line of a container with a known cross size takes that size, so a stretched item needs no measuring.
        bool lineCrossIsKnown = !constants.Wrap && !float.IsNaN(known.Cross(row));
        foreach (ref FlexItem item in items)
        {
            item.HypotheticalInnerCross = 0;
            item.HypotheticalOuterCross = 0;
            if (lineCrossIsKnown && item.IsStretched(row) && !item.ParticipatesInBaseline(row))
            {
                continue;
            }

            float paddingBorderCross = item.PaddingBorder.CrossSum(row);
            float minCross = item.Min.Cross(row);
            float maxCross = item.Max.Cross(row);
            float childCross = Maybe.Max(Maybe.Clamp(item.Size.Cross(row), minCross, maxCross), paddingBorderCross);
            AvailableSpace availableCross = available
                .Cross(row)
                .Minus(item.Margin.CrossSum(row))
                .AtLeast(0)
                .Clamp(minCross, maxCross)
                .AtLeast(paddingBorderCross);
            float crossStretch = Maybe.Max(constants.NodeInnerSize.Cross(row) - item.Margin.CrossSum(row), 0);
            if (MeasureSpaceOf(item.CrossStyle, crossStretch) is { } keywordSpace)
            {
                availableCross = keywordSpace;
            }

            float innerCross = childCross;
            if (float.IsNaN(innerCross))
            {
                AvailableSpace availableMain = AvailableSpace.Definite(Math.Max(0, constants.ContainerMain - item.Margin.MainSum(row)));
                var input = new LayoutInput(
                    row ? new OptionalSize(item.TargetMain, float.NaN) : new OptionalSize(float.NaN, item.TargetMain),
                    row ? IsKnownMainDefinite(in constants, in item) : IsKnownCrossDefinite(in constants, in item),
                    row ? IsKnownCrossDefinite(in constants, in item) : IsKnownMainDefinite(in constants, in item),
                    constants.NodeInnerSize,
                    AvailableSize.FromAxes(row, availableMain, availableCross),
                    SizingMode.ContentSize,
                    row ? RequestedAxis.Vertical : RequestedAxis.Horizontal
                );
                Size measured = LayoutChild(tree, item.Node, in input, commit: false);
                innerCross = Math.Max(Maybe.Clamp(row ? measured.Height : measured.Width, minCross, maxCross), paddingBorderCross);
            }

            item.HypotheticalInnerCross = innerCross;
            item.HypotheticalOuterCross = innerCross + item.Margin.CrossSum(row);
        }
    }

    // The first baselines of the items that align by them, in a row's line that has two or more of them: each such item is
    // laid out at its hypothetical size and its baseline read. The read marks the item (ReadBaseline): an item of fixed cross
    // size is not measured before, so no measuring run marks it.
    private static void CalculateChildrenBaselines(
        UiTree tree,
        Span<FlexItem> items,
        Span<FlexLine> lines,
        in FlexConstants constants,
        OptionalSize known,
        AvailableSize available,
        bool commit
    )
    {
        if (!constants.Row)
        {
            return;
        }

        foreach (ref FlexLine line in lines)
        {
            Span<FlexItem> lineItems = items.Slice(line.Start, line.Count);
            int participating = 0;
            foreach (ref FlexItem item in lineItems)
            {
                participating += item.ParticipatesInBaseline(row: true) ? 1 : 0;
            }

            if (participating <= 1)
            {
                continue;
            }

            foreach (ref FlexItem item in lineItems)
            {
                if (!item.ParticipatesInBaseline(row: true))
                {
                    continue;
                }

                var input = new LayoutInput(
                    new OptionalSize(item.TargetMain, item.HypotheticalInnerCross),
                    IsKnownMainDefinite(in constants, in item),
                    IsKnownCrossDefinite(in constants, in item),
                    constants.NodeInnerSize,
                    new AvailableSize(
                        AvailableSpace.Definite(Math.Max(0, constants.ContainerMain - item.Margin.Horizontal)),
                        available.Height.OrDefinite(known.Height).Minus(item.Margin.Vertical).AtLeast(0)
                    ),
                    SizingMode.ContentSize,
                    RequestedAxis.Both,
                    KnownHeightIsContentSize: !IsKnownCrossDefinite(in constants, in item)
                );

                // A measuring run of the container measures the item, which leaves it where it was (Issue #1161); a layout lays it
                // out, as its final pass then finds it laid out with the same input when the sizes stay.
                float baseline;
                Size size;
                if (commit)
                {
                    size = LayoutChild(tree, item.Node, in input, commit: true);
                    baseline = ReadBaseline(tree, item.Node);
                }
                else
                {
                    size = MeasureBaseline(tree, item.Node, in input, out baseline);
                }

                item.Baseline = Maybe.Or(baseline, size.Height) + item.Margin.Top;
            }
        }
    }

    // 9.4.8: the container's inner cross size for a single line with a known cross size; otherwise each line's largest outer
    // hypothetical cross size, baseline-aligned items measured from the line's largest baseline, and for a single line clamped
    // by the container's minimum and maximum.
    private static void CalculateLineCrossSizes(Span<FlexItem> items, Span<FlexLine> lines, OptionalSize known, in FlexConstants constants)
    {
        bool row = constants.Row;
        float insetCross = constants.Inset.CrossSum(row);
        float minCross = constants.Min.Cross(row);
        float maxCross = constants.Max.Cross(row);
        if (!constants.Wrap && !float.IsNaN(known.Cross(row)))
        {
            lines[0].CrossSize = Math.Max(Maybe.Clamp(known.Cross(row), minCross, maxCross) - insetCross, 0);
            return;
        }

        foreach (ref FlexLine line in lines)
        {
            Span<FlexItem> lineItems = items.Slice(line.Start, line.Count);
            float maxBaseline = 0;
            foreach (ref FlexItem item in lineItems)
            {
                maxBaseline = Math.Max(maxBaseline, item.Baseline);
            }

            float cross = 0;
            foreach (ref FlexItem item in lineItems)
            {
                cross = Math.Max(
                    cross,
                    item.ParticipatesInBaseline(row) ? maxBaseline - item.Baseline + item.HypotheticalOuterCross : item.HypotheticalOuterCross
                );
            }

            line.CrossSize = cross;
        }

        if (!constants.Wrap)
        {
            lines[0].CrossSize = Maybe.Clamp(lines[0].CrossSize, minCross - insetCross, maxCross - insetCross);
        }
    }

    // 9.4.9 `align-content: stretch`: lines shorter together than the container's inner cross size share the rest equally.
    private static void StretchLines(Span<FlexLine> lines, OptionalSize known, in FlexConstants constants)
    {
        if (constants.AlignContent.Keyword != AlignContentKeyword.Stretch)
        {
            return;
        }

        bool row = constants.Row;
        float minCross = constants.Min.Cross(row);
        float maxCross = constants.Max.Cross(row);
        float containerMinInner = Maybe.Max(Maybe.Clamp(Maybe.Or(known.Cross(row), minCross), minCross, maxCross) - constants.Inset.CrossSum(row), 0);
        if (float.IsNaN(containerMinInner))
        {
            return;
        }

        float total = GapSum(constants.GapCross, lines.Length);
        foreach (ref FlexLine line in lines)
        {
            total += line.CrossSize;
        }

        if (total < containerMinInner)
        {
            float addition = (containerMinInner - total) / lines.Length;
            foreach (ref FlexLine line in lines)
            {
                line.CrossSize += addition;
            }
        }
    }

    private static void DetermineUsedCrossSizes(Span<FlexItem> items, float lineCross, in FlexConstants constants)
    {
        bool row = constants.Row;
        foreach (ref FlexItem item in items)
        {
            if (item.Stretched)
            {
                item.TargetCross = Maybe.Clamp(Math.Max(lineCross - item.Margin.CrossSum(row), 0), item.Min.Cross(row), item.StretchMaxCross);
            }
            else
            {
                item.TargetCross = item.HypotheticalInnerCross;
            }

            item.OuterTargetCross = item.TargetCross + item.Margin.CrossSum(row);
        }
    }

    // 9.5.12: a line's free space goes to its automatic main margins, or else is distributed by `justify-content`.
    private static void DistributeRemainingFreeSpace(Span<FlexItem> items, in FlexConstants constants)
    {
        bool row = constants.Row;
        float used = GapSum(constants.GapMain, items.Length);
        int autoMargins = 0;
        foreach (ref FlexItem item in items)
        {
            used += item.OuterTargetMain;
            if (constants.AnyAutoMargin)
            {
                autoMargins += (item.AutoMainStart(row) ? 1 : 0) + (item.AutoMainEnd(row) ? 1 : 0);
            }
        }

        float freeSpace = constants.InnerContainerMain - used;
        if (freeSpace > 0 && autoMargins > 0)
        {
            float margin = freeSpace / autoMargins;
            foreach (ref FlexItem item in items)
            {
                if (item.AutoMainStart(row))
                {
                    item.Margin = row ? item.Margin with { Left = margin } : item.Margin with { Top = margin };
                }

                if (item.AutoMainEnd(row))
                {
                    item.Margin = row ? item.Margin with { Right = margin } : item.Margin with { Bottom = margin };
                }
            }

            freeSpace = 0;
        }

        AlignContentKeyword mode = AlignmentFallback(freeSpace, items.Length, constants.JustifyContent);
        for (int i = 0; i < items.Length; i++)
        {
            // A reversed line distributes from its last item, which comes first along the physical axis.
            int index = constants.Reverse ? items.Length - 1 - i : i;
            items[index].OffsetMain = AlignmentOffset(freeSpace, items.Length, constants.GapMain, mode, constants.Reverse, i == 0);
        }
    }

    // 9.6.13-14: an item's automatic cross margins take the free space of its line; otherwise `align-self` places it.
    private static void AlignItemsAcrossTheLine(Span<FlexItem> items, float lineCross, in FlexConstants constants)
    {
        bool row = constants.Row;
        float maxBaseline = 0;
        float maxBaselineToBottom = 0;
        if (constants.AnyBaseline)
        {
            foreach (ref FlexItem item in items)
            {
                maxBaseline = Math.Max(maxBaseline, item.Baseline);
                if (item.ParticipatesInBaseline(row))
                {
                    maxBaselineToBottom = Math.Max(maxBaselineToBottom, item.OuterTargetCross - item.Baseline);
                }
            }
        }

        foreach (ref FlexItem item in items)
        {
            float freeSpace = lineCross - item.OuterTargetCross;
            bool autoStart = constants.AnyAutoMargin && (row ? item.AutoTop : item.AutoLeft);
            bool autoEnd = constants.AnyAutoMargin && (row ? item.AutoBottom : item.AutoRight);
            if (autoStart && autoEnd)
            {
                item.Margin = row
                    ? item.Margin with
                    {
                        Top = freeSpace / 2,
                        Bottom = freeSpace / 2,
                    }
                    : item.Margin with
                    {
                        Left = freeSpace / 2,
                        Right = freeSpace / 2,
                    };
            }
            else if (autoStart)
            {
                item.Margin = row ? item.Margin with { Top = freeSpace } : item.Margin with { Left = freeSpace };
            }
            else if (autoEnd)
            {
                item.Margin = row ? item.Margin with { Bottom = freeSpace } : item.Margin with { Right = freeSpace };
            }
            else
            {
                item.OffsetCross = CrossOffset(in item, freeSpace, maxBaseline, maxBaselineToBottom, in constants);
            }
        }
    }

    // Where `align-self` puts an item in the free space of its line; `wrap-reverse` flips the flex-relative keywords. A safe
    // alignment of an item that overflows goes to the start.
    private static float CrossOffset(in FlexItem item, float freeSpace, float maxBaseline, float maxBaselineToBottom, in FlexConstants constants)
    {
        AlignItemsKeyword keyword = item.AlignSelf.Safe && freeSpace < 0 ? AlignItemsKeyword.Start : item.AlignSelf.Keyword;
        bool flip = constants.WrapReverse;
        return keyword switch
        {
            AlignItemsKeyword.Start => 0,
            AlignItemsKeyword.End => freeSpace,
            AlignItemsKeyword.FlexEnd => flip ? 0 : freeSpace,
            AlignItemsKeyword.Center => freeSpace / 2,
            AlignItemsKeyword.Baseline when constants.Row => flip
                ? freeSpace + item.OuterTargetCross - maxBaselineToBottom - item.Baseline
                : maxBaseline - item.Baseline,
            _ => flip ? freeSpace : 0,
        };
    }

    // 9.6.16: the free cross space distributed among the lines by `align-content`.
    private static void AlignLines(Span<FlexLine> lines, float innerCross, float totalLineCross, in FlexConstants constants)
    {
        float freeSpace = innerCross - totalLineCross - GapSum(constants.GapCross, lines.Length);
        AlignContentKeyword mode = AlignmentFallback(freeSpace, lines.Length, constants.AlignContent);
        for (int i = 0; i < lines.Length; i++)
        {
            int index = constants.WrapReverse ? lines.Length - 1 - i : i;
            lines[index].OffsetCross = AlignmentOffset(freeSpace, lines.Length, constants.GapCross, mode, constants.WrapReverse, i == 0);
        }
    }

    // The final layout of each item at its target size, placed along the main axis after the items before it (in reverse
    // order for a reversed direction) and across after the lines before it (in reverse order for `wrap-reverse`).
    // The input of an item's final layout (9.6.16). A row's item that is neither stretched nor of a fixed height has the height
    // of its own content: a wrapping column breaks its lines at its maximum, not at that height (Chrome, Issue #1782).
    private static LayoutInput FinalItemInput(in FlexItem item, Size containerSize, in FlexConstants constants)
    {
        bool row = constants.Row;
        return new LayoutInput(
            row ? new OptionalSize(item.TargetMain, item.TargetCross) : new OptionalSize(item.TargetCross, item.TargetMain),
            row ? IsKnownMainDefinite(in constants, in item) : IsKnownCrossDefinite(in constants, in item),
            row ? IsKnownCrossDefinite(in constants, in item) : IsKnownMainDefinite(in constants, in item),
            constants.NodeInnerSize,
            new AvailableSize(
                AvailableSpace.Definite(Math.Max(0, containerSize.Width - item.Margin.Horizontal)),
                AvailableSpace.Definite(Math.Max(0, containerSize.Height - item.Margin.Vertical))
            ),
            SizingMode.ContentSize,
            RequestedAxis.Both,
            KnownHeightIsContentSize: row && !IsKnownCrossDefinite(in constants, in item)
        );
    }

    // Whether a content keyword limits a stretched row item's height (Issue #1911), so that its children's percentages resolve
    // against PercentCross. Read from the style where the final layout needs it, behind the item's HasKeywordLimits, and not kept
    // on the item: any byte more on each item slows the wrap scene's item walks (PR #1983).
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static bool CrossKeywordLimited(UiTree tree, NodeHandle node) =>
        HasContentKeywordHeightLimit(KeywordLimits.Of(in tree.Nodes.GetRef(node).Layout.Style));

    // The height a stretched row item's children resolve their percentages against when a content keyword limits its height
    // (Issue #1911): the stretched height within its fixed limits, the ones the keywords leave out. Taken here, for the few items it
    // concerns, and not kept on every item: 16 more bytes on each item made the wrap scene's changes 6 % slower (PR #1983, job 49f).
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static float PercentCross(UiTree tree, in FlexItem item, float lineCross, in FlexConstants constants)
    {
        ref readonly UiNode node = ref tree.Nodes.GetRef(item.Node);
        OptionalSize min;
        OptionalSize max;
        if (node.Layout.HasBox)
        {
            ref readonly ResolvedBox box = ref tree.MeasuresOf(item.Node).Box;
            (min, max) = (box.Min, box.Max);
        }
        else
        {
            // A row's main axis, where the content-height basis of a column does not apply.
            float percentWidth = constants.KnownMainSizeIsDefinite ? constants.NodeInnerSize.Width : float.NaN;
            OptionalSize percentBasis = constants.NodeInnerSize.WithMain(row: true, percentWidth);
            (min, max) = (MinSize(in node.Layout.Style, percentBasis), MaxSize(in node.Layout.Style, percentBasis));
        }

        return Maybe.Clamp(Math.Max(lineCross - item.Margin.CrossSum(row: true), 0), min.Height, max.Height);
    }

    private static void FinalLayoutPass(UiTree tree, Span<FlexItem> items, Span<FlexLine> lines, Size containerSize, in FlexConstants constants)
    {
        bool row = constants.Row;
        float totalCross = constants.Inset.CrossStart(row);
        for (int l = 0; l < lines.Length; l++)
        {
            int lineIndex = constants.WrapReverse ? lines.Length - 1 - l : l;
            ref FlexLine line = ref lines[lineIndex];
            float totalMain = constants.Inset.MainStart(row);
            Span<FlexItem> lineItems = items.Slice(line.Start, line.Count);
            for (int i = 0; i < lineItems.Length; i++)
            {
                int index = constants.Reverse ? lineItems.Length - 1 - i : i;
                ref FlexItem item = ref lineItems[index];
                LayoutInput input = FinalItemInput(in item, containerSize, in constants);

                // HasKeywordLimits first: it is false for nearly every item, so the common item takes one test that falls through
                // to LayoutChild. Tested after row and Stretched, a stretched row item (each of the wrap scene's 10,000) ran eight
                // more instructions, two of them jumps out of line and back (PR #1983).
                Size size =
                    item.HasKeywordLimits && row && item.Stretched && CrossKeywordLimited(tree, item.Node)
                        ? LayoutWithPercentHeight(tree, item.Node, in input, PercentCross(tree, in item, line.CrossSize, in constants))
                        : LayoutChild(tree, item.Node, in input, commit: true);
                float main = totalMain + item.OffsetMain + item.Margin.MainStart(row);
                float crossOffset = totalCross + item.OffsetCross + line.OffsetCross;
                float cross = crossOffset + item.Margin.CrossStart(row);
                (float dx, float dy) = item.HasInset
                    ? RelativeOffset(
                        in tree.Nodes.GetRef(item.Node).Layout.Style,
                        constants.NodeInnerSize.Width,
                        constants.NodeInnerSize.Height,
                        constants.RightToLeft
                    )
                    : (0, 0);
                tree.Nodes.GetRef(item.Node).Layout.RelativeY = dy;
                (float x, float y) = row ? (main, cross) : (cross, main);
                if (constants.RightToLeft)
                {
                    x = containerSize.Width - x - size.Width;
                }

                Place(tree, item.Node, x + dx, y + dy);

                totalMain += item.OffsetMain + item.Margin.MainSum(row) + (row ? size.Width : size.Height);
            }

            totalCross += line.OffsetCross + line.CrossSize;
        }
    }

    // The first baseline a layout with the same input gives the container (ReadBaseline after FinalLayoutPass), from a measuring
    // run: the baseline item's top, from the container's border box, as FinalLayoutPass places it before its relative offset (design
    // §3.3, "baseline と相対位置"), plus the item's own baseline, or its height when it has none. The item is on the startmost line,
    // which the pass places first; in a column it is the startmost item, which the pass places at the line's start.
    private static float MeasuredFlexBaseline(UiTree tree, Span<FlexItem> items, Span<FlexLine> lines, Size containerSize, in FlexConstants constants)
    {
        bool row = constants.Row;
        FlexLine line = lines[constants.WrapReverse ? lines.Length - 1 : 0];
        if (line.Count == 0)
        {
            return float.NaN;
        }

        NodeHandle node = BaselineItem(items, lines, in constants);
        Span<FlexItem> lineItems = items.Slice(line.Start, line.Count);
        int index = 0;
        while (lineItems[index].Node != node)
        {
            index++;
        }

        ref FlexItem item = ref lineItems[index];
        LayoutInput input = FinalItemInput(in item, containerSize, in constants);
        float top = row
            ? constants.Inset.CrossStart(row) + item.OffsetCross + line.OffsetCross + item.Margin.CrossStart(row)
            : constants.Inset.MainStart(row) + item.OffsetMain + item.Margin.MainStart(row);
        Size size = MeasureBaseline(tree, node, in input, out float baseline);
        return top + Maybe.Or(baseline, size.Height);
    }

    // CSS Flexbox §8.5: the item whose first baseline gives the container's, on the startmost line (the last for
    // `wrap-reverse`): in a row, its first item that aligns by baseline, else its first item; in a column, its startmost item.
    private static NodeHandle BaselineItem(Span<FlexItem> items, Span<FlexLine> lines, in FlexConstants constants)
    {
        FlexLine line = lines[constants.WrapReverse ? lines.Length - 1 : 0];
        if (line.Count == 0)
        {
            return default;
        }

        Span<FlexItem> lineItems = items.Slice(line.Start, line.Count);
        if (!constants.Row)
        {
            return lineItems[constants.Reverse ? lineItems.Length - 1 : 0].Node;
        }

        foreach (ref FlexItem item in lineItems)
        {
            if (item.ParticipatesInBaseline(row: true))
            {
                return item.Node;
            }
        }

        return lineItems[0].Node;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static float GapSum(float gap, int count) => count <= 1 ? 0 : gap * (count - 1);

    // CSS Box Alignment's fallbacks (Taffy's apply_alignment_fallback): a distribution with one subject or no free space falls
    // back to a start or a center, and a safe alignment with no free space to the start.
    private static AlignContentKeyword AlignmentFallback(float freeSpace, int count, ContentAlignment alignment)
    {
        AlignContentKeyword keyword = alignment.Keyword == AlignContentKeyword.Normal ? AlignContentKeyword.Stretch : alignment.Keyword;
        bool safe = alignment.Safe;
        if (count <= 1 || freeSpace <= 0)
        {
            switch (keyword)
            {
                case AlignContentKeyword.Stretch or AlignContentKeyword.SpaceBetween:
                    keyword = AlignContentKeyword.FlexStart;
                    safe = true;
                    break;
                case AlignContentKeyword.SpaceAround or AlignContentKeyword.SpaceEvenly:
                    keyword = AlignContentKeyword.Center;
                    safe = true;
                    break;
            }
        }

        return freeSpace <= 0 && safe ? AlignContentKeyword.Start : keyword;
    }

    // The offset of a subject from the one before it (Taffy's compute_alignment_offset): the first takes its place in the free
    // space, every other the gap and its share of the space between.
    private static float AlignmentOffset(float freeSpace, int count, float gap, AlignContentKeyword mode, bool reversed, bool isFirst)
    {
        if (isFirst)
        {
            return mode switch
            {
                AlignContentKeyword.FlexStart => reversed ? freeSpace : 0,
                AlignContentKeyword.End => freeSpace,
                AlignContentKeyword.FlexEnd => reversed ? 0 : freeSpace,
                AlignContentKeyword.Center => freeSpace / 2,
                AlignContentKeyword.SpaceAround => freeSpace >= 0 ? freeSpace / count / 2 : freeSpace / 2,
                AlignContentKeyword.SpaceEvenly => freeSpace >= 0 ? freeSpace / (count + 1) : freeSpace / 2,
                _ => 0,
            };
        }

        float positive = Math.Max(freeSpace, 0);
        return gap
            + mode switch
            {
                AlignContentKeyword.SpaceBetween => positive / (count - 1),
                AlignContentKeyword.SpaceAround => positive / count,
                AlignContentKeyword.SpaceEvenly => positive / (count + 1),
                _ => 0,
            };
    }

    // CSS Flexbox §9.8: an item's main size is definite when the container's is or its basis is.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool IsKnownMainDefinite(in FlexConstants constants, in FlexItem item) =>
        constants.HasDefiniteMainSize || item.FlexBasisIsDefinite;

    // A stretched item's cross size is definite, and so is a fixed one; a column item's fit-content width is definite when the
    // container's cross space is.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool IsKnownCrossDefinite(in FlexConstants constants, in FlexItem item) =>
        item.IsStretched(constants.Row)
        || !float.IsNaN(item.Size.Cross(constants.Row))
        || (!constants.Row && constants.CrossAvailableSpaceIsDefinite);

    private struct FlexConstants
    {
        public bool Row;
        public bool Reverse;
        public bool Wrap;
        public bool WrapReverse;
        public OptionalSize Min;
        public OptionalSize Max;
        public Edges Inset;

        // The scrollbars' room along and across the main axis, which Inset holds and the floors of the container's sizes do not.
        public float GutterMain;

        public float GutterCross;
        public OptionalSize NodeOuterSize;
        public OptionalSize NodeInnerSize;
        public bool KnownMainSizeIsDefinite;

        // The known main size came from the container's own content (LayoutInput.KnownHeightIsContentSize): it does not bound
        // the lines.
        public bool KnownMainIsContentSize;

        // The run measures the content's height (SizingMode.ContentHeight): a column breaks its lines at its maximum height or
        // not at all, and neither axis's height is clamped.
        public bool ContentHeight;
        public bool HasDefiniteMainSize;
        public bool HasDefiniteCrossSize;
        public bool CrossAvailableSpaceIsDefinite;

        // The container is laid out in its mirror (FlexConstantsOf): Inset's left is the box's right.
        public bool RightToLeft;
        public float GapMain;
        public float GapCross;
        public ItemAlignment AlignItems;
        public ContentAlignment AlignContent;
        public ContentAlignment JustifyContent;
        public bool AnyBaseline;
        public bool AnyAutoMargin;
        public bool AllStretched;
        public float ContainerMain;
        public float InnerContainerMain;
        public ulong ContainerStyleVersion;
    }

    private struct FlexLine
    {
        public int Start;
        public int Count;
        public float CrossSize;
        public float OffsetCross;
    }

    private struct FlexItem
    {
        public NodeHandle Node;
        public OptionalSize Size;
        public OptionalSize Min;
        public OptionalSize Max;
        public Length MainStyle;
        public Length CrossStyle;
        public Length FlexBasisStyle;
        public Edges Margin;
        public bool AutoLeft;
        public bool AutoTop;
        public bool AutoRight;
        public bool AutoBottom;
        public Edges PaddingBorder;
        public float FlexGrow;
        public float FlexShrink;
        public ItemAlignment AlignSelf;
        public bool FlexBasisIsDefinite;
        public float FlexBasis;
        public float InnerFlexBasis;
        public float ResolvedMinMain;
        public float HypotheticalInnerMain;
        public float HypotheticalOuterMain;
        public float HypotheticalInnerCross;
        public float HypotheticalOuterCross;
        public float TargetMain;
        public float OuterTargetMain;
        public float TargetCross;
        public float OuterTargetCross;
        public float Violation;
        public bool Frozen;
        public bool Stretched;
        public bool HasInset;
        public bool HasKeywordLimits;

        // A scroll container's content contribution is its flex basis (Taffy's flexbox.rs 1525), and its automatic minimum along an
        // axis it scrolls is 0 (flexbox.rs 1139, design §3.4.1). Read with the style's other fields here: read from the node where
        // the minimum is automatic, they made a width change of row L1a's percent scene about 1 % slower (row V2).
        public bool IsScrollContainer;
        public bool MainScrolls;

        // The style's aspect ratio, copied with the item's other lengths: two later steps read it for every item, and taking
        // the node from the arena again for it was part of the 10,000 instructions a relayout of row L1a's scene gained in L2
        // (row L8, docs/benchmarks/l8-counters.md).
        public float AspectRatio;
        public float StretchMaxCross;
        public float Baseline;
        public float OffsetMain;
        public float OffsetCross;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public readonly bool AutoMainStart(bool row) => row ? AutoLeft : AutoTop;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public readonly bool AutoMainEnd(bool row) => row ? AutoRight : AutoBottom;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public readonly bool HasAutoCrossMargin(bool row) => row ? AutoTop || AutoBottom : AutoLeft || AutoRight;

        // `align-self: stretch` with an automatic cross size and no automatic cross margin.
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public readonly bool IsStretched(bool row) => Stretched;

        // `align-self: baseline` with no automatic cross margin (CSS Flexbox §9.4).
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public readonly bool ParticipatesInBaseline(bool row) => AlignSelf.Keyword == AlignItemsKeyword.Baseline && !HasAutoCrossMargin(row);
    }
}
