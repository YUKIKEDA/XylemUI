using System.Collections.Immutable;
using System.Runtime.CompilerServices;

namespace XylemUI;

// Subgrids (design §3.3, "P02f2 で入れる形"; CSS Grid 2 §9): a grid whose columns or rows are the tracks its area spans in its
// parent grid. The parent places the subgrid, then hoists the subgrid's items into its own items for the axes they share, with
// the subgrid's margin, border, and padding, and half the difference of the gaps, as extra margins; their contributions size
// the parent's tracks. The parent then hands the sizes and places of the shared tracks to the subgrid through a frame, which the
// subgrid reads when it is measured or laid out. A subgrid is never cached on its own: its layout depends on its parent's
// tracks, which no input of its own holds (LayoutChild, Invalidation.IsLayoutBoundaryForInvalidation).
internal static partial class LayoutEngine
{
    // The axes of an item, as bits.
    private const byte ColumnAxis = 1;
    private const byte RowAxis = 2;

    [ThreadStatic]
    private static SubgridStack? _subgrids;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static byte AxisBit(bool inline) => inline ? ColumnAxis : RowAxis;

    // A subgrid item stretches in the axes it is a subgrid in, and is not bare. Apart from GenerateGridItems, whose frame held a
    // copy of the props for it and grew by 80 bytes (docs/benchmarks/p02f2.md).
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void StretchSubgridItem(ref GridItemState item, in LayoutStyle style)
    {
        if (style.Algorithm is not LayoutAlgorithm.Grid grid)
        {
            return;
        }

        item.Bare = false;
        if (grid.Props.SubgridColumns)
        {
            item.JustifySelf = new ItemAlignment(AlignItemsKeyword.Stretch);
        }

        if (grid.Props.SubgridRows)
        {
            item.AlignSelf = new ItemAlignment(AlignItemsKeyword.Stretch);
        }
    }

    // The margin sums of an item with subgrid state: a subgrid's extra margins add to the item's own (CSS Grid 2 §9); a
    // hypothetical item has those alone. Apart from MarginSums, which a plain item takes without this frame.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static Size WithSubgridExtra(in GridItemState item, Size sums)
    {
        ref readonly SubgridItemState side = ref SideOf(in item);
        Size extra = side.Extra.Sum();
        return side.Phantom ? extra : new Size(sums.Width + extra.Width, sums.Height + extra.Height);
    }

    // The subgrid's effective gap in an axis: its own, else the parent's in a shared axis (`normal`, CSS Grid 2 §9), else 0.
    private static float EffectiveGap(LengthPercentage? gap, in SubgridAxis shared, float basis)
    {
        if (gap is { } value)
        {
            return value.IsPercent ? value.Value * Maybe.Or(basis, 0) : value.Value;
        }

        return shared.IsShared ? shared.ParentGap : 0;
    }

    // The line name pairs of an axis: the template's, or a shared axis's own names and the ones its parent gives its lines.
    private static Span<long> AxisNamePairs(
        ScratchStack<long> scratch,
        ImmutableArray<GridTrack> template,
        int repetitions,
        scoped in SubgridAxis shared,
        SubgridStack? subgrids
    )
    {
        if (!shared.IsShared)
        {
            Span<long> pairs = scratch.Push(LineNamePairs(template, repetitions, []));
            return pairs[..LineNamePairs(template, repetitions, pairs)];
        }

        ImmutableArray<GridTrack> names = template[0].SubgridNames;
        int own = SubgridNamePairs(names, shared.Span, []);
        Span<long> all = scratch.Push(own + shared.NameCount);
        SubgridNamePairs(names, shared.Span, all);
        subgrids!.Names.AsSpan(shared.Names, shared.NameCount).CopyTo(all[own..]);
        return all[..SortUnique(all)];
    }

    // The names of a subgrid's own lines (CSS Grid 2 §7.2.3.1), unsorted: a line entry names one line, a repetition of line
    // entries names one line for each entry each time, and an automatic one repeats as many times as the lines left over fit.
    // Names past the last line of the span are dropped. pairs is empty to count them only.
    private static int SubgridNamePairs(ImmutableArray<GridTrack> names, int span, Span<long> pairs)
    {
        if (names.IsDefaultOrEmpty)
        {
            return 0;
        }

        int lastLine = span + 1;
        int fixedLines = 0;
        int autoLines = 0;
        foreach (GridTrack entry in names)
        {
            if (entry.IsLine)
            {
                fixedLines++;
            }
            else if (entry.IsAutoRepeat)
            {
                autoLines = entry.RepeatedNames.Length;
            }
            else
            {
                fixedLines += entry.Count * entry.RepeatedNames.Length;
            }
        }

        int autoTimes = autoLines == 0 ? 0 : Math.Max(lastLine - fixedLines, 0) / autoLines;
        bool write = !pairs.IsEmpty;
        int count = 0;
        int line = 1;
        foreach (GridTrack entry in names)
        {
            if (entry.IsLine)
            {
                count = AddNames(pairs, write, count, entry.LineNames, line++, lastLine);
                continue;
            }

            int times = entry.IsAutoRepeat ? autoTimes : entry.Count;
            for (int i = 0; i < times && line <= lastLine; i++)
            {
                foreach (ImmutableArray<int> lineNames in entry.RepeatedNames)
                {
                    count = AddNames(pairs, write, count, lineNames, line++, lastLine);
                }
            }
        }

        return count;

        static int AddNames(Span<long> pairs, bool write, int count, ImmutableArray<int> lineNames, int line, int lastLine)
        {
            if (line > lastLine)
            {
                return count;
            }

            foreach (int name in lineNames)
            {
                if (write)
                {
                    pairs[count] = ((long)name << 32) | (uint)line;
                }

                count++;
            }

            return count;
        }
    }

    // Sorts the pairs and keeps each once; returns how many are kept.
    private static int SortUnique(Span<long> pairs)
    {
        HeapSort.Sort(pairs);
        int unique = 0;
        for (int i = 0; i < pairs.Length; i++)
        {
            if (i == 0 || pairs[i] != pairs[unique - 1])
            {
                pairs[unique++] = pairs[i];
            }
        }

        return unique;
    }

    // A shared axis has no implicit tracks (CSS Grid 2 §9): an item's lines are clamped into its span before the placement, so
    // that an item past the last line takes the last track and the auto-placement avoids it there, as Chrome does
    // (Fixtures/XylemUI, subgrid_local_line_names); a span is at most the subgrid's.
    private static void ClampSharedPlacements(Span<GridItemState> items, bool inline, int span)
    {
        foreach (ref GridItemState item in items)
        {
            ref OriginZeroPlacement placement = ref inline ? ref item.ColumnPlacement : ref item.RowPlacement;
            if (placement.IsDefinite)
            {
                placement.ResolveDefinite(out int start, out int end);
                start = Math.Clamp(start, 0, span - 1);
                end = Math.Clamp(end, start + 1, span);
                placement = new OriginZeroPlacement
                {
                    StartKind = GridLineKind.Line,
                    Start = start,
                    EndKind = GridLineKind.Line,
                    End = end,
                };
            }
            else if (placement.IndefiniteSpan > span)
            {
                placement = new OriginZeroPlacement { StartKind = GridLineKind.Span, Start = span };
            }
        }
    }

    // After the placement, the lines an auto-placement put past a shared axis's span are clamped into it too.
    private static void ClampToSharedTracks(Span<GridItemState> items, bool inline, int span)
    {
        foreach (ref GridItemState item in items)
        {
            ref int start = ref inline ? ref item.ColumnStart : ref item.RowStart;
            ref int end = ref inline ? ref item.ColumnEnd : ref item.RowEnd;
            start = Math.Clamp(start, 0, span - 1);
            end = Math.Clamp(end, start + 1, span);
        }
    }

    // The tracks of a shared axis: fixed at the sizes of the parent's tracks and gutters, with the outer lines collapsed.
    private static void InitializeSharedTracks(Span<GridTrackState> tracks, in SubgridAxis shared, SubgridStack subgrids)
    {
        ReadOnlySpan<float> sizes = subgrids.Floats.AsSpan(shared.Floats, shared.Entries);
        for (int j = 0; j < tracks.Length; j++)
        {
            var size = new TrackFunction(TrackKind.Px, sizes[j]);
            tracks[j] = j % 2 == 1 ? GridTrackState.Track(size, size) : GridTrackState.Gutter(size);
        }

        tracks[0].Collapse();
        tracks[^1].Collapse();
    }

    // The places of a shared axis's tracks from the parent's, from the subgrid's border box.
    private static void ApplySharedOffsets(Span<GridTrackState> tracks, in SubgridAxis shared, SubgridStack subgrids)
    {
        ReadOnlySpan<float> offsets = subgrids.Floats.AsSpan(shared.Floats + shared.Entries, shared.Entries);
        for (int j = 0; j < tracks.Length; j++)
        {
            tracks[j].Offset = offsets[j] - shared.LeadIn;
        }
    }

    // The size of a subgrid's border box in a shared axis: its area less its margins and the extra margins its parent gives it.
    private static float SharedBorderBoxSize(in SubgridAxis shared, SubgridStack subgrids)
    {
        ReadOnlySpan<float> sizes = subgrids.Floats.AsSpan(shared.Floats, shared.Entries);
        float sum = 0;
        foreach (float size in sizes)
        {
            sum += size;
        }

        return sum - shared.LeadIn - shared.LeadOut;
    }

    // The extra margins of a subgrid's own items in a shared axis (CSS Grid 2 §9): at an edge of the subgrid, its margin,
    // border, and padding and the extra margin its parent gives it; between two of its tracks, half the difference of its gap
    // and the gap of the tracks it shares.
    private static void ApplySharedExtras(Span<GridItemState> items, bool inline, in SubgridAxis shared, float insetStart, float insetEnd, float gap)
    {
        float inner = (gap - shared.BaseGap) / 2;
        int span = shared.Span;
        foreach (ref GridItemState item in items)
        {
            int start = inline ? item.ColumnStart : item.RowStart;
            int end = inline ? item.ColumnEnd : item.RowEnd;
            float before = start == 0 ? shared.LeadIn + insetStart : inner;
            float after = end == span ? shared.LeadOut + insetEnd : inner;
            ref Edges extra = ref SideOf(in item).Extra;
            extra = inline ? extra with { Left = before, Right = after } : extra with { Top = before, Bottom = after };
            item.Bare = false;
        }
    }

    // The hypothetical items of this grid's own subgrid items (CSS Grid 2 §9): at each edge of a shared axis
    // whose track holds none of the subgrid's items, one item of no size in that track alone, its margin there the subgrid's
    // margin, extra margin, padding, border, and gutter at the edge (one item for both edges of a one-track subgrid). Chrome 159
    // does so, where the spec copies the items of the occupied track nearest the edge with their spans grown to it, and does
    // so for an empty subgrid too, where the spec adds none (Fixtures/XylemUI, subgrid_padding_empty_edge_track,
    // subgrid_empty_padding_auto_tracks; design §3.3). In an axis this grid shares, they go up with its items (IsExported), so
    // the grid that sizes the tracks has those of every subgrid in it. Returns the items with them after.
    private static Span<GridItemState> AddSubgridEdges(
        UiTree tree,
        ScratchStack<GridItemState> itemScratch,
        int itemTop,
        Span<GridItemState> items,
        float marginBasis,
        bool rightToLeft
    )
    {
        int count = 0;
        for (int i = 0; i < items.Length; i++)
        {
            for (byte axis = ColumnAxis; axis <= RowAxis; axis <<= 1)
            {
                if (!SideOf(in items[i]).Hoisted && (SideOf(in items[i]).SubgridAxes & axis) != 0)
                {
                    count += EdgeCount(items, i, axis == ColumnAxis, out _, out _);
                }
            }
        }

        if (count == 0)
        {
            return items;
        }

        int length = items.Length;
        Span<GridItemState> own = items;
        itemScratch.PopTo(itemTop);
        items = itemScratch.Push(length + count);
        own.CopyTo(items);
        int next = length;
        for (int i = 0; i < length; i++)
        {
            for (byte axis = ColumnAxis; axis <= RowAxis; axis <<= 1)
            {
                bool inline = axis == ColumnAxis;
                if (
                    SideOf(in items[i]).Hoisted
                    || (SideOf(in items[i]).SubgridAxes & axis) == 0
                    || EdgeCount(items, i, inline, out bool atStart, out bool atEnd) == 0
                )
                {
                    continue;
                }

                ref readonly GridItemState subgrid = ref items[i];
                ref readonly LayoutStyle style = ref StyleOf(tree, in subgrid);
                Edges box =
                    EdgeInsets.ResolveOrZero(style.Margin, marginBasis)
                    + WithGutter(EdgeInsets.ResolveOrZero(style.Padding, marginBasis) + BorderOf(tree, in style, marginBasis), in style);
                Edges room = (rightToLeft ? Mirrored(box) : box) + SideOf(in subgrid).Extra;
                float before = inline ? room.Left : room.Top;
                float after = inline ? room.Right : room.Bottom;
                int start = inline ? subgrid.ColumnStart : subgrid.RowStart;
                int end = inline ? subgrid.ColumnEnd : subgrid.RowEnd;
                if (end - start == 1)
                {
                    items[next++] = Edge(in subgrid, axis, start, end, before, after);
                    continue;
                }

                if (atStart)
                {
                    items[next++] = Edge(in subgrid, axis, start, start + 1, before, 0);
                }

                if (atEnd)
                {
                    items[next++] = Edge(in subgrid, axis, end - 1, end, 0, after);
                }
            }
        }

        return items;

        // The edge items of the subgrid item at i in an axis: 1 for a one-track subgrid that holds no item, else 1 for each edge
        // track that holds none. An item holds a track where it sizes the axis there or is a subgrid that shares it.
        static int EdgeCount(Span<GridItemState> items, int i, bool inline, out bool atStart, out bool atEnd)
        {
            ref readonly GridItemState subgrid = ref items[i];
            byte axis = AxisBit(inline);
            int start = inline ? subgrid.ColumnStart : subgrid.RowStart;
            int end = inline ? subgrid.ColumnEnd : subgrid.RowEnd;
            atStart = true;
            atEnd = true;
            int hoistStart = SideOf(in subgrid).HoistStart;
            int hoistCount = SideOf(in subgrid).HoistCount;
            for (int k = 0; k < hoistCount; k++)
            {
                ref readonly GridItemState item = ref items[hoistStart + k];
                if ((SideOf(in item).SkipAxes & axis) != 0 && (SideOf(in item).SubgridAxes & axis) == 0)
                {
                    continue;
                }

                atStart &= (inline ? item.ColumnStart : item.RowStart) != start;
                atEnd &= (inline ? item.ColumnEnd : item.RowEnd) != end;
            }

            return end - start == 1 ? (atStart ? 1 : 0) : (atStart ? 1 : 0) + (atEnd ? 1 : 0);
        }

        static GridItemState Edge(in GridItemState subgrid, byte axis, int start, int end, float before, float after)
        {
            GridItemState edge = subgrid;
            var side = new SubgridItemState { Phantom = true, SkipAxes = (byte)((ColumnAxis | RowAxis) & ~axis) };
            edge.Bare = false;
            edge.HasGridAreaSize = false;
            edge.HasKnownDimensions = false;
            edge.MinContentCache = OptionalSize.None;
            edge.MaxContentCache = OptionalSize.None;
            edge.MinimumCache = OptionalSize.None;
            if (axis == ColumnAxis)
            {
                (edge.ColumnStart, edge.ColumnEnd) = (start, end);
                side.Extra = new Edges(before, 0, after, 0);
            }
            else
            {
                (edge.RowStart, edge.RowEnd) = (start, end);
                side.Extra = new Edges(0, before, 0, after);
            }

            edge.Side = _subgrids!.PushSide(in side);
            return edge;
        }
    }

    // What a grid knows of itself that its subgrids' frames take.
    private readonly ref struct SubgridParent
    {
        public readonly TrackCounts ColumnCounts;
        public readonly TrackCounts RowCounts;
        public readonly ReadOnlySpan<long> ColumnNames;
        public readonly ReadOnlySpan<long> RowNames;

        // The grid's effective gaps, which a subgrid's `normal` takes, and the sizes of its gutters.
        public readonly float ColumnGap;
        public readonly float RowGap;
        public readonly float ColumnBaseGap;
        public readonly float RowBaseGap;

        // What the margins of the subgrid items resolve against.
        public readonly float MarginBasis;

        // Whether the grid runs right to left.
        public readonly bool RightToLeft;

        public SubgridParent(
            TrackCounts columnCounts,
            TrackCounts rowCounts,
            ReadOnlySpan<long> columnNames,
            ReadOnlySpan<long> rowNames,
            float columnGap,
            float rowGap,
            float columnBaseGap,
            float rowBaseGap,
            float marginBasis,
            bool rightToLeft
        )
        {
            ColumnCounts = columnCounts;
            RowCounts = rowCounts;
            ColumnNames = columnNames;
            RowNames = rowNames;
            ColumnGap = columnGap;
            RowGap = rowGap;
            ColumnBaseGap = columnBaseGap;
            RowBaseGap = rowBaseGap;
            MarginBasis = marginBasis;
            RightToLeft = rightToLeft;
        }
    }

    // Hoists the items of the subgrid items into the grid's items (CSS Grid 2 §9): each subgrid gets a frame and gives the items
    // of the axes it shares, with their lines in this grid. Returns the items with the hoisted ones after the grid's own; a
    // hoisted subgrid gets a frame too, for its measurements here.
    private static Span<GridItemState> HoistSubgridItems(
        UiTree tree,
        ScratchStack<GridItemState> itemScratch,
        int itemTop,
        Span<GridItemState> items,
        SubgridStack subgrids,
        scoped in SubgridParent parent,
        OptionalSize innerNodeSize,
        bool keep
    )
    {
        int direct = items.Length;
        int exportBase = subgrids.ExportCount;

        // While the parent sizes its tracks, the subgrid's area is not decided: its percentage padding and gaps are 0 then, as
        // Chrome takes them (Fixtures/XylemUI, subgrid_percent_gap_and_padding).
        var exportInput = new LayoutInput(
            OptionalSize.None,
            true,
            true,
            OptionalSize.None,
            new AvailableSize(AvailableSpace.MaxContent, AvailableSpace.MaxContent),
            SizingMode.InherentSize,
            RequestedAxis.Both
        );
        int hoisted = 0;
        for (int i = 0; i < direct; i++)
        {
            if (SideOf(in items[i]).SubgridAxes == 0)
            {
                continue;
            }

            int frame = PushSubgridFrame(tree, subgrids, in items[i], SubgridMode.Export, in parent);
            subgrids.Frames[frame].Keep = keep;
            SideOf(in items[i]).Frame = frame;
            int mark = subgrids.ExportCount;

            // A subgrid gives the same items for the same frame and the same space: in a grid that runs inside another subgrid's
            // frame, an export of this layout request is given again (design §3.3, question 9).
            if (!keep || !subgrids.ReplayExport(frame, innerNodeSize))
            {
                subgrids.DropMeasures(tree, items[i].Node);
                LayoutChild(tree, items[i].Node, in exportInput, commit: false);
                subgrids.DropMeasures(tree, items[i].Node);
                if (keep)
                {
                    subgrids.KeepExport(frame, innerNodeSize, mark);
                }
            }

            ref SubgridItemState side = ref SideOf(in items[i]);
            side.HoistStart = mark;
            side.HoistCount = subgrids.ExportCount - mark;
            hoisted += side.HoistCount;
            subgrids.Frames[frame].Mode = SubgridMode.Layout;
        }

        if (hoisted > 0)
        {
            // The scratch may have grown under the subgrids' runs: the items move into one span with room for the hoisted ones.
            Span<GridItemState> own = items;
            itemScratch.PopTo(itemTop);
            items = itemScratch.Push(direct + hoisted);
            own.CopyTo(items);
            int next = direct;
            for (int i = 0; i < direct; i++)
            {
                if (SideOf(in items[i]).SubgridAxes == 0)
                {
                    continue;
                }

                int start = SideOf(in items[i]).HoistStart;
                int count = SideOf(in items[i]).HoistCount;
                SideOf(in items[i]).HoistStart = next;
                for (int k = 0; k < count; k++)
                {
                    items[next++] = Hoist(subgrids, start + k, in items[i], subgrids.Frames[SideOf(in items[i]).Frame].Columns.Reversed);
                }
            }

            for (int i = direct; i < items.Length; i++)
            {
                if (SideOf(in items[i]).SubgridAxes != 0)
                {
                    int frame = PushSubgridFrame(tree, subgrids, in items[i], SubgridMode.Layout, in parent);
                    subgrids.Frames[frame].Keep = keep;
                    SideOf(in items[i]).Frame = frame;
                }
            }
        }

        subgrids.ExportCount = exportBase;
        return items;
    }

    // An item a subgrid gave, with its lines in this grid in the axes the subgrid shares; in the others it takes the subgrid's
    // area and does not size this grid's tracks.
    private static GridItemState Hoist(SubgridStack subgrids, int entry, in GridItemState subgrid, bool reversed)
    {
        GridItemState item = subgrids.Exports[entry];
        SubgridItemState side = subgrids.ExportSides[entry];
        ref readonly SubgridItemState parent = ref SideOf(in subgrid);
        byte shared = parent.SubgridAxes;
        if ((shared & ColumnAxis) != 0)
        {
            if (reversed)
            {
                // The subgrid counts its columns from this grid's end, and its items' start is their end here.
                (item.ColumnStart, item.ColumnEnd) = (subgrid.ColumnEnd - item.ColumnEnd, subgrid.ColumnEnd - item.ColumnStart);
                side.Extra = Mirrored(side.Extra);
            }
            else
            {
                item.ColumnStart += subgrid.ColumnStart;
                item.ColumnEnd += subgrid.ColumnStart;
            }
        }
        else
        {
            (item.ColumnStart, item.ColumnEnd) = (subgrid.ColumnStart, subgrid.ColumnEnd);
            side.SkipAxes |= ColumnAxis;
            if ((side.ForeignAxes & ColumnAxis) == 0)
            {
                side.ForeignAxes |= ColumnAxis;
                side.ForeignArea = side.ForeignArea with { Width = float.NaN };
            }
        }

        if ((shared & RowAxis) != 0)
        {
            item.RowStart += subgrid.RowStart;
            item.RowEnd += subgrid.RowStart;
        }
        else
        {
            (item.RowStart, item.RowEnd) = (subgrid.RowStart, subgrid.RowEnd);
            side.SkipAxes |= RowAxis;
            if ((side.ForeignAxes & RowAxis) == 0)
            {
                side.ForeignAxes |= RowAxis;
                side.ForeignArea = side.ForeignArea with { Height = float.NaN };
            }
        }

        side.SubgridAxes &= shared;
        side.Hoisted = true;
        item.Bare = false;

        // A subgrid among them gave its own items through this one, which follow in the grid's items (NumberHoistedInExport).
        if (side.SubgridAxes != 0 && side.HoistCount > 0)
        {
            side.HoistStart += parent.HoistStart;
        }
        else
        {
            side.HoistCount = 0;
        }

        item.Baseline = float.NaN;
        item.BaselineShim = 0;
        item.HasGridAreaSize = false;
        item.HasKnownDimensions = false;
        item.MinContentCache = OptionalSize.None;
        item.MaxContentCache = OptionalSize.None;
        item.MinimumCache = OptionalSize.None;
        item.Side = subgrids.PushSide(in side);
        return item;
    }

    // Pushes the frame of a subgrid item: the span of each axis it shares, the room before and after it, the gaps, and, for an
    // item of the grid's own, the names of the lines it spans.
    private static int PushSubgridFrame(UiTree tree, SubgridStack subgrids, in GridItemState item, SubgridMode mode, scoped in SubgridParent parent)
    {
        ref readonly LayoutStyle style = ref StyleOf(tree, in item);
        Edges margin = EdgeInsets.ResolveOrZero(style.Margin, parent.MarginBasis);
        margin = parent.RightToLeft ? Mirrored(margin) : margin;
        bool reversed = style.RightToLeft != parent.RightToLeft;
        SubgridItemState side = SideOf(in item);
        SubgridAxis columns = default;
        SubgridAxis rows = default;
        if ((side.SubgridAxes & ColumnAxis) != 0)
        {
            columns = SharedAxisOf(
                subgrids,
                item.ColumnStart,
                item.ColumnEnd,
                parent.ColumnCounts,
                side.Hoisted ? [] : parent.ColumnNames,
                margin.Left + side.Extra.Left,
                margin.Right + side.Extra.Right,
                parent.ColumnBaseGap,
                side.Hoisted ? side.ParentGapColumns : parent.ColumnGap,
                reversed
            );
        }

        if ((side.SubgridAxes & RowAxis) != 0)
        {
            rows = SharedAxisOf(
                subgrids,
                item.RowStart,
                item.RowEnd,
                parent.RowCounts,
                side.Hoisted ? [] : parent.RowNames,
                margin.Top + side.Extra.Top,
                margin.Bottom + side.Extra.Bottom,
                parent.RowBaseGap,
                side.Hoisted ? side.ParentGapRows : parent.RowGap,
                reversed: false
            );
        }

        return subgrids.PushFrame(
            new SubgridFrame
            {
                Node = item.Node,
                Mode = mode,
                Columns = columns,
                Rows = rows,
            }
        );
    }

    private static SubgridAxis SharedAxisOf(
        SubgridStack subgrids,
        int start,
        int end,
        TrackCounts counts,
        ReadOnlySpan<long> names,
        float leadIn,
        float leadOut,
        float baseGap,
        float parentGap,
        bool reversed
    )
    {
        var axis = new SubgridAxis
        {
            Span = end - start,
            TrackIndex = counts.LineToTrackListIndex(start),
            Reversed = reversed,
            LeadIn = reversed ? leadOut : leadIn,
            LeadOut = reversed ? leadIn : leadOut,
            BaseGap = baseGap,
            ParentGap = parentGap,
        };
        axis.Floats = subgrids.PushFloats(2 * axis.Entries);

        // The parent's names of the lines in the span, from 1 at the subgrid's first line.
        int count = 0;
        foreach (long pair in names)
        {
            int line = OriginZeroOf(pair);
            count += line >= start && line <= end ? 1 : 0;
        }

        axis.Names = subgrids.PushNames(count);
        axis.NameCount = count;
        Span<long> local = subgrids.Names.AsSpan(axis.Names, count);
        int next = 0;
        foreach (long pair in names)
        {
            int line = OriginZeroOf(pair);
            if (line >= start && line <= end)
            {
                local[next++] = (pair & ~0xFFFF_FFFFL) | (uint)(reversed ? end - line + 1 : line - start + 1);
            }
        }

        return axis;
    }

    // Copies the sizes and places of the tracks the subgrids share into their frames, from the start of each one's area, and
    // gives each subgrid the measurements taken under the same frame in this run, or none (SubgridStack.SwitchMeasures).
    private static void RefreshSubgridFrames(
        UiTree tree,
        SubgridStack subgrids,
        int first,
        int end,
        Span<GridTrackState> columns,
        Span<GridTrackState> rows
    )
    {
        for (int f = first; f < end; f++)
        {
            Refresh(subgrids, in subgrids.Frames[f].Columns, columns);
            Refresh(subgrids, in subgrids.Frames[f].Rows, rows);
            subgrids.SwitchMeasures(tree, f);
        }

        static void Refresh(SubgridStack subgrids, in SubgridAxis axis, Span<GridTrackState> tracks)
        {
            if (!axis.IsShared)
            {
                return;
            }

            int entries = axis.Entries;
            Span<float> floats = subgrids.Floats.AsSpan(axis.Floats, 2 * entries);
            int last = axis.TrackIndex + entries - 1;
            if (axis.Reversed)
            {
                // From the area's end: an entry's place there is its end here, which for a line is where the next track starts.
                float areaEnd = tracks[last].Offset;
                for (int j = 0; j < entries; j++)
                {
                    ref GridTrackState track = ref tracks[last - j];
                    floats[j] = j == 0 || j == entries - 1 ? 0 : track.BaseSize;
                    floats[entries + j] =
                        j == 0 ? 0
                        : j % 2 == 1 ? areaEnd - track.Offset - track.BaseSize
                        : areaEnd - tracks[last - j + 1].Offset;
                }

                return;
            }

            float origin = tracks[axis.TrackIndex + 1].Offset;
            for (int j = 0; j < entries; j++)
            {
                ref GridTrackState track = ref tracks[axis.TrackIndex + j];
                floats[j] = j == 0 || j == entries - 1 ? 0 : track.BaseSize;
                floats[entries + j] = j == 0 ? 0 : track.Offset - origin;
            }
        }
    }

    // The widths of the items a subgrid that shares its rows and not its columns gave: the areas of its own columns, which the
    // rows' sizing measures them in (CSS Grid 2 §12.1). The subgrid sizes its columns in the width its area gives it. A hoisted
    // subgrid counts too: a subgrid of rows in a subgrid of both axes gives its items through that one.
    private static void ResolveForeignColumnAreas(
        UiTree tree,
        Span<GridItemState> items,
        SubgridStack subgrids,
        Span<GridTrackState> columns,
        Span<GridTrackState> rows,
        OptionalSize innerNodeSize
    )
    {
        for (int i = 0; i < items.Length; i++)
        {
            ref GridItemState item = ref items[i];
            SubgridItemState side = SideOf(in item);
            if (side.SubgridAxes != RowAxis || side.HoistCount == 0)
            {
                continue;
            }

            OptionalSize area = GridAreaSize(ref item, inline: false, rows, columns, innerNodeSize, estimateFromMax: false);
            OptionalSize known = KnownDimensions(tree, in item, area);
            float space = Maybe.Max(area.Width - MarginSums(tree, in item, area.Width).Width, 0);
            var input = new LayoutInput(
                known with
                {
                    Height = float.NaN,
                },
                true,
                true,
                area,
                new AvailableSize(float.IsNaN(space) ? AvailableSpace.MaxContent : AvailableSpace.Definite(space), AvailableSpace.MaxContent),
                SizingMode.InherentSize,
                RequestedAxis.Horizontal
            );
            subgrids.Frames[side.Frame].Mode = SubgridMode.ExportForeign;
            int mark = subgrids.ExportCount;
            NodeHandle node = item.Node;
            subgrids.DropMeasures(tree, node);
            LayoutChild(tree, node, in input, commit: false);
            subgrids.DropMeasures(tree, node);
            if (subgrids.ExportCount - mark == side.HoistCount)
            {
                for (int k = 0; k < side.HoistCount; k++)
                {
                    ref GridItemState hoisted = ref items[side.HoistStart + k];
                    ref OptionalSize foreign = ref SideOf(in hoisted).ForeignArea;
                    foreign = foreign with { Width = subgrids.ExportSides[mark + k].ForeignArea.Width };
                    hoisted.HasGridAreaSize = false;
                }
            }

            subgrids.ExportCount = mark;
            subgrids.Frames[side.Frame].Mode = SubgridMode.Layout;
        }
    }

    // A subgrid's items for its parent: those that size a track of an axis it shares, with their lines in its own grid. Under
    // ExportForeign, each also takes the width of its area in the subgrid's columns.
    private static void ExportSubgridItems(
        SubgridStack subgrids,
        Span<GridItemState> items,
        byte sharedAxes,
        float columnGap,
        float rowGap,
        Span<GridTrackState> columns,
        bool foreign
    )
    {
        NumberHoistedInExport(items, sharedAxes);
        foreach (ref GridItemState item in items)
        {
            if (!IsExported(in item, sharedAxes))
            {
                continue;
            }

            SubgridItemState side = SideOf(in item);
            if (!side.Hoisted)
            {
                side.ParentGapColumns = columnGap;
                side.ParentGapRows = rowGap;
            }

            if (foreign && (side.ForeignAxes & ColumnAxis) == 0)
            {
                float width = 0;
                for (int i = item.ColumnIndexStart + 1; i < item.ColumnIndexEnd; i++)
                {
                    width += columns[i].BaseSize;
                }

                side.ForeignArea = side.ForeignArea with { Width = width };
            }

            subgrids.PushExport(in item, in side);
        }
    }

    private static bool IsExported(in GridItemState item, byte sharedAxes) => (~SideOf(in item).SkipAxes & sharedAxes) != 0;

    // Numbers the items each subgrid item hoisted here in the export's order, from the first entry: the parent finds them by
    // these numbers (Hoist). A hoisted subgrid item's items lie inside those of the item that hoisted it. The run ends after its
    // export, so nothing else reads the numbers.
    private static void NumberHoistedInExport(Span<GridItemState> items, byte sharedAxes)
    {
        bool any = false;
        foreach (ref GridItemState item in items)
        {
            any |= SideOf(in item).SubgridAxes != 0 && SideOf(in item).HoistCount > 0;
        }

        if (!any)
        {
            return;
        }

        // before[p]: how many of the items before p are exported.
        ScratchStack<int> scratch = _gridOrderScratch ??= new ScratchStack<int>();
        int top = scratch.Top;
        try
        {
            Span<int> before = scratch.Push(items.Length + 1);
            before[0] = 0;
            for (int p = 0; p < items.Length; p++)
            {
                before[p + 1] = before[p] + (IsExported(in items[p], sharedAxes) ? 1 : 0);
            }

            foreach (ref GridItemState item in items)
            {
                ref SubgridItemState side = ref SideOf(in item);
                if (side.SubgridAxes != 0 && side.HoistCount > 0)
                {
                    int start = side.HoistStart;
                    side.HoistStart = before[start];
                    side.HoistCount = before[start + side.HoistCount] - before[start];
                }
            }
        }
        finally
        {
            scratch.PopTo(top);
        }
    }

    // The baseline shims this grid found for the items of its subgrids that share its rows, into their frames: the items align
    // by baseline with this grid's items in a shared row (CSS Grid 2 §9).
    private static void CopySubgridShims(Span<GridItemState> items, int direct, SubgridStack subgrids)
    {
        for (int i = 0; i < direct; i++)
        {
            SubgridItemState side = SideOf(in items[i]);
            if ((side.SubgridAxes & RowAxis) == 0 || side.HoistCount == 0)
            {
                continue;
            }

            ref SubgridAxis rows = ref subgrids.Frames[side.Frame].Rows;
            if (rows.ShimCount != side.HoistCount)
            {
                rows.Shims = subgrids.PushFloats(side.HoistCount);
                rows.ShimCount = side.HoistCount;
            }

            for (int k = 0; k < side.HoistCount; k++)
            {
                subgrids.Floats[rows.Shims + k] = items[side.HoistStart + k].BaselineShim;
            }
        }
    }

    // A subgrid that shares its rows takes the baseline shims its parent found for its items, in the order it gave them
    // (ExportSubgridItems), or none when it gave none.
    private static void ApplyParentShims(Span<GridItemState> items, byte sharedAxes, in SubgridAxis rows, SubgridStack subgrids)
    {
        if (rows.ShimCount == 0)
        {
            return;
        }

        int count = 0;
        foreach (ref GridItemState item in items)
        {
            count += (~SideOf(in item).SkipAxes & sharedAxes) == 0 ? 0 : 1;
        }

        if (count != rows.ShimCount)
        {
            return;
        }

        int k = 0;
        foreach (ref GridItemState item in items)
        {
            if ((~SideOf(in item).SkipAxes & sharedAxes) == 0)
            {
                continue;
            }

            float shim = subgrids.Floats[rows.Shims + k++];
            if (shim != item.BaselineShim)
            {
                item.BaselineShim = shim;
                item.HasKnownDimensions = false;
            }
        }
    }

    // The state of a grid item that a subgrid gives it or that is a subgrid (GridItemState.Side).
    private struct SubgridItemState
    {
        // A subgrid item: the axes it shares with this grid (design §3.3, "P02f2 で入れる形"), its frame, and where its items
        // are among the hoisted ones.
        public byte SubgridAxes;
        public int Frame;
        public int HoistStart;
        public int HoistCount;

        // The axes whose tracks the item's contributions do not size: a subgrid's shared ones, which its items size, and a
        // hoisted item's others.
        public byte SkipAxes;

        // An item a subgrid hoisted: the subgrid places it. In an axis the subgrid does not share, its area is ForeignArea, in
        // the subgrid's own tracks (NaN when not known).
        public bool Hoisted;
        public byte ForeignAxes;

        // A hypothetical item at an empty edge track of a subgrid (CSS Grid 2 §9): it only sizes the tracks of one shared axis.
        public bool Phantom;
        public OptionalSize ForeignArea;

        // The extra margins a subgrid's edges and gaps give the item (CSS Grid 2 §9), added to its margins.
        public Edges Extra;

        // The effective gaps of the grid the item is a child of, for the frame of a hoisted subgrid.
        public float ParentGapColumns;
        public float ParentGapRows;
    }

    // The subgrid state of an item that has one (GridItemState.Side). The reference holds until the next push of a state.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static ref SubgridItemState SideOf(in GridItemState item) => ref _subgrids!.Sides[item.Side - 1];

    // The axes whose tracks the item does not size (SubgridItemState.SkipAxes); 0 for an item with no subgrid state.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static byte SkipAxesOf(in GridItemState item) => item.Side == 0 ? (byte)0 : SideSkipAxes(in item);

    // Apart from the callers' loops, so that a plain item's path holds no read of the side array.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static byte SideSkipAxes(in GridItemState item) => SideOf(in item).SkipAxes;

    // The margins with a subgrid's extra margins added (CSS Grid 2 §9). Apart from AvailableMinusMargins, whose frame grew by 80
    // bytes with it (docs/benchmarks/p02f2.md).
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static Edges WithSubgridExtra(in GridItemState item, Edges margin)
    {
        Edges extra = SideOf(in item).Extra;
        return new Edges(margin.Left + extra.Left, margin.Top + extra.Top, margin.Right + extra.Right, margin.Bottom + extra.Bottom);
    }

    // Whether the item is placed by this grid: not a hoisted or a hypothetical one.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool PlacedHere(in GridItemState item) => item.Side == 0 || !(SideOf(in item).Hoisted || SideOf(in item).Phantom);

    // Gives each item a subgrid state, and a subgrid item the axes it shares: of a grid with a subgrid item, or of a subgrid.
    private static void AttachSubgridStates(UiTree tree, Span<GridItemState> items, SubgridStack subgrids)
    {
        foreach (ref GridItemState item in items)
        {
            SubgridItemState side = default;
            if (tree.Nodes.GetRef(item.Node).Layout.IsSubgrid && StyleOf(tree, in item).Algorithm is LayoutAlgorithm.Grid { Props: var props })
            {
                side.SubgridAxes = (byte)((props.SubgridColumns ? ColumnAxis : 0) | (props.SubgridRows ? RowAxis : 0));
                side.SkipAxes = side.SubgridAxes;
            }

            item.Side = subgrids.PushSide(in side);
        }
    }

    // How a subgrid's run answers its parent: lays out or measures it, or gives its items.
    private enum SubgridMode : byte
    {
        Layout,
        Export,
        ExportForeign,
    }

    // One axis of a subgrid's frame.
    private struct SubgridAxis
    {
        // The number of tracks shared; 0 where the axis is not shared.
        public int Span;

        // The index in the parent's track list of the area's first line.
        public int TrackIndex;

        // Columns of a subgrid whose direction is not its parent's: its first track and line 1 are the area's last in the parent
        // (CSS Grid 2 §9). The floats, the names, and the leads are the subgrid's, so a kept frame's key needs no more than them.
        public bool Reversed;

        // The index in SubgridStack.Floats of the sizes of the shared track list's entries, then their places from the area's
        // start, both in the subgrid's order.
        public int Floats;

        // The parent's names of the lines, from 1 at the subgrid's first line, in SubgridStack.Names.
        public int Names;
        public int NameCount;

        // The subgrid's margins and the extra margins its parent gives it, at the subgrid's own start and end.
        public float LeadIn;
        public float LeadOut;

        // The size of a gutter between the shared tracks.
        public float BaseGap;

        // The parent's effective gap, which `normal` takes.
        public float ParentGap;

        // In shared rows: the baseline shims the parent gave the subgrid's items, in the order they were given, in
        // SubgridStack.Floats; ShimCount 0 when it gave none.
        public int Shims;
        public int ShimCount;

        public readonly bool IsShared => Span > 0;

        // The number of entries of the shared track list: the tracks and the lines.
        public readonly int Entries => (2 * Span) + 1;
    }

    // A kept export (SubgridStack.ReplayExport): its key and its items in the kept arrays.
    private struct ExportEntry
    {
        public NodeHandle Node;
        public OptionalSize ParentSize;
        public KeptAxis Columns;
        public KeptAxis Rows;
        public int Items;
        public int ItemCount;
    }

    // The measurements a subgrid took under one frame (SubgridStack.SwitchMeasures), and the next version of the same node.
    private struct MeasureVersion
    {
        public KeptAxis Columns;
        public KeptAxis Rows;
        public MeasureCache Measures;
        public int Next;
    }

    // A node's versions in a run: the first, plus 1, and the one its measurements are now, plus 1 (0 for none).
    private struct NodeVersions
    {
        public int Run;
        public int Head;
        public int Current;
    }

    // One axis of a kept export's frame, with where its track sizes, shims, and names were copied.
    private struct KeptAxis
    {
        public SubgridAxis Axis;
        public int Floats;
        public int Names;
    }

    private struct SubgridFrame
    {
        public NodeHandle Node;
        public SubgridMode Mode;
        public SubgridAxis Columns;
        public SubgridAxis Rows;

        // The node's innermost frame before this one, plus 1 (0 for none): it is again the innermost when this one is popped.
        public int Previous;

        // Whether the subgrid's export and measurements under this frame are kept for the layout request: only where the grid
        // that gave the frame runs inside another subgrid's frame, and so may run again with the same tracks (design §3.3,
        // question 9). Elsewhere keeping them took 7.6 % of a one-level subgrid scene's time in four functions and saved no run
        // (docs/benchmarks/p02f2.md).
        public bool Keep;
    }

    // The frames of the subgrids being laid out on this thread and the items they give, last in, first out. Its arrays grow and
    // are kept: every access goes through them, so a copy on growth loses nothing.
    private sealed class SubgridStack
    {
        public SubgridFrame[] Frames = new SubgridFrame[4];
        public int FrameCount;
        public float[] Floats = new float[64];
        public int FloatCount;
        public long[] Names = new long[16];
        public int NameCount;
        public GridItemState[] Exports = new GridItemState[16];
        public SubgridItemState[] ExportSides = new SubgridItemState[16];
        public int ExportCount;
        public SubgridItemState[] Sides = new SubgridItemState[64];
        public int SideCount;

        // The innermost frame of each node that has one, plus 1, by the node's index: a subgrid finds its frame without a search,
        // which would cost each of n sibling subgrids the frames of its siblings.
        private int[] _innermost = new int[64];

        // The innermost frame of a subgrid, or -1.
        public int Find(NodeHandle node)
        {
            int i = node.Index < _innermost.Length ? _innermost[node.Index] - 1 : -1;
            return i >= 0 && i < FrameCount && Frames[i].Node == node ? i : -1;
        }

        // Pushes a frame, which becomes its node's innermost.
        public int PushFrame(in SubgridFrame frame)
        {
            if (FrameCount == Frames.Length)
            {
                Array.Resize(ref Frames, FrameCount * 2);
            }

            int node = frame.Node.Index;
            if (node >= _innermost.Length)
            {
                Array.Resize(ref _innermost, Math.Max(_innermost.Length * 2, node + 1));
            }

            Frames[FrameCount] = frame;
            Frames[FrameCount].Previous = _innermost[node];
            _innermost[node] = FrameCount + 1;
            return FrameCount++;
        }

        // Pops the frames from the given count up: each node's innermost frame is again the one before.
        public void PopFramesTo(int count)
        {
            for (int i = FrameCount - 1; i >= count; i--)
            {
                _innermost[Frames[i].Node.Index] = Frames[i].Previous;
            }

            FrameCount = count;
        }

        public int PushFloats(int count)
        {
            if (FloatCount + count > Floats.Length)
            {
                Array.Resize(ref Floats, Math.Max(Floats.Length * 2, FloatCount + count));
            }

            Floats.AsSpan(FloatCount, count).Clear();
            int at = FloatCount;
            FloatCount += count;
            return at;
        }

        public int PushNames(int count)
        {
            if (NameCount + count > Names.Length)
            {
                Array.Resize(ref Names, Math.Max(Names.Length * 2, NameCount + count));
            }

            int at = NameCount;
            NameCount += count;
            return at;
        }

        // The exports of the subgrids in one run of the outermost grid that has a subgrid item, by node (design §3.3, question
        // 9): a subgrid's export is given again while its key holds, the frame it was given in (the spans, the room before and
        // after, the gaps, the line names, the track sizes and places, the baseline shims) and the space its percentages resolve
        // against. A key that differs replaces the node's entry. The run's subtree does not change while it runs.
        private ExportEntry[] _exports = new ExportEntry[16];
        private int _exportEntries;
        private int[] _exportByNode = new int[64];
        private long[] _keptNames = new long[64];
        private int _keptNameCount;
        private float[] _keptFloats = new float[64];
        private int _keptFloatCount;
        private GridItemState[] _keptItems = new GridItemState[16];
        private SubgridItemState[] _keptSides = new SubgridItemState[16];
        private int _keptItemCount;

        // The measurements of the subgrids in the same run, by the frame they were taken under (design §3.3, question 9): a
        // subgrid's measurements hold for its frame, which no input of its own holds, so each frame a subgrid had in the run keeps
        // its own. Each node's versions are a list from its record; a record of an earlier run is empty.
        private MeasureVersion[] _versions = new MeasureVersion[16];
        private int _versionCount;
        private NodeVersions[] _nodeVersions = new NodeVersions[64];
        private int _run;

        // Whether the kept exports and measurements hold until the layout request ends (BeginRequest); else they hold for one run of
        // the outermost grid with a subgrid.
        private bool _inRequest;

        // Starts a layout request of RunLayoutPass: what is kept holds until EndRequest, as no node or content changes within one
        // (design §3.3, question 9).
        public void BeginRequest()
        {
            BeginExports();
            _inRequest = true;
        }

        // Ends the layout request: a run outside one, as a test or a measure function may start, keeps results for itself alone.
        public void EndRequest() => _inRequest = false;

        // Starts the run of the outermost grid with a subgrid: outside a layout request, it empties what is kept.
        public void BeginOutermostRun()
        {
            if (!_inRequest)
            {
                BeginExports();
            }
        }

        // Empties the exports and the measurements kept.
        private void BeginExports()
        {
            _run++;
            _versionCount = 0;
            _exportEntries = 0;
            _keptNameCount = 0;
            _keptFloatCount = 0;
            _keptItemCount = 0;
        }

        // Gives the frame's subgrid the measurements it took under the same frame in this run: keeps the ones it has under the
        // frame they were taken under, then takes those of the frame it has now, or none.
        public void SwitchMeasures(UiTree tree, int frame)
        {
            ref readonly SubgridFrame f = ref Frames[frame];
            if (!f.Keep)
            {
                DropMeasures(tree, f.Node);
                return;
            }

            ref NodeVersions record = ref RecordOf(f.Node);
            int match = 0;
            for (int v = record.Head; v != 0; v = _versions[v - 1].Next)
            {
                ref readonly MeasureVersion version = ref _versions[v - 1];
                if (SameAxis(in version.Columns, in f.Columns) && SameAxis(in version.Rows, in f.Rows))
                {
                    match = v;
                    break;
                }
            }

            if (match != 0 && match == record.Current)
            {
                return;
            }

            ref MeasureCache live = ref tree.MeasuresOf(f.Node);
            if (record.Current != 0)
            {
                _versions[record.Current - 1].Measures = live;
            }

            if (match != 0)
            {
                live = _versions[match - 1].Measures;
            }
            else
            {
                live.Clear();
                if (_versionCount == _versions.Length)
                {
                    Array.Resize(ref _versions, _versionCount * 2);
                }

                _versions[_versionCount] = new MeasureVersion
                {
                    Columns = KeepAxis(in f.Columns),
                    Rows = KeepAxis(in f.Rows),
                    Next = record.Head,
                };
                match = ++_versionCount;
                record.Head = match;
            }

            record.Current = match;
        }

        // Drops a subgrid's measurements, which no kept frame gave.
        public void DropMeasures(UiTree tree, NodeHandle node)
        {
            tree.MeasuresOf(node).Clear();
            RecordOf(node).Current = 0;
        }

        private ref NodeVersions RecordOf(NodeHandle node)
        {
            if (node.Index >= _nodeVersions.Length)
            {
                Array.Resize(ref _nodeVersions, Math.Max(_nodeVersions.Length * 2, node.Index + 1));
            }

            ref NodeVersions record = ref _nodeVersions[node.Index];
            if (record.Run != _run)
            {
                record = new NodeVersions { Run = _run };
            }

            return ref record;
        }

        // Pushes the export kept for the frame's node, if its key holds; returns whether it did.
        public bool ReplayExport(int frame, OptionalSize parentSize)
        {
            ref readonly SubgridFrame f = ref Frames[frame];
            int node = f.Node.Index;
            int e = node < _exportByNode.Length ? _exportByNode[node] - 1 : -1;
            if (e < 0 || e >= _exportEntries)
            {
                return false;
            }

            ref readonly ExportEntry entry = ref _exports[e];
            if (
                entry.Node != f.Node
                || !entry.ParentSize.Width.Equals(parentSize.Width)
                || !entry.ParentSize.Height.Equals(parentSize.Height)
                || !SameAxis(in entry.Columns, in f.Columns)
                || !SameAxis(in entry.Rows, in f.Rows)
            )
            {
                return false;
            }

            for (int k = 0; k < entry.ItemCount; k++)
            {
                PushExport(in _keptItems[entry.Items + k], in _keptSides[entry.Items + k]);
            }

            return true;
        }

        // Keeps the export the frame's node gave from mark on, as its node's entry.
        public void KeepExport(int frame, OptionalSize parentSize, int mark)
        {
            if (_exportEntries == _exports.Length)
            {
                Array.Resize(ref _exports, _exportEntries * 2);
            }

            ref readonly SubgridFrame f = ref Frames[frame];
            int count = ExportCount - mark;
            if (_keptItemCount + count > _keptItems.Length)
            {
                int length = Math.Max(_keptItems.Length * 2, _keptItemCount + count);
                Array.Resize(ref _keptItems, length);
                Array.Resize(ref _keptSides, length);
            }

            Exports.AsSpan(mark, count).CopyTo(_keptItems.AsSpan(_keptItemCount));
            ExportSides.AsSpan(mark, count).CopyTo(_keptSides.AsSpan(_keptItemCount));
            _exports[_exportEntries] = new ExportEntry
            {
                Node = f.Node,
                ParentSize = parentSize,
                Columns = KeepAxis(in f.Columns),
                Rows = KeepAxis(in f.Rows),
                Items = _keptItemCount,
                ItemCount = count,
            };
            _keptItemCount += count;
            int node = f.Node.Index;
            if (node >= _exportByNode.Length)
            {
                Array.Resize(ref _exportByNode, Math.Max(_exportByNode.Length * 2, node + 1));
            }

            _exportByNode[node] = ++_exportEntries;
        }

        private KeptAxis KeepAxis(in SubgridAxis axis)
        {
            int floats = axis.IsShared ? 2 * axis.Entries : 0;
            if (_keptFloatCount + floats + axis.ShimCount > _keptFloats.Length)
            {
                Array.Resize(ref _keptFloats, Math.Max(_keptFloats.Length * 2, _keptFloatCount + floats + axis.ShimCount));
            }

            if (_keptNameCount + axis.NameCount > _keptNames.Length)
            {
                Array.Resize(ref _keptNames, Math.Max(_keptNames.Length * 2, _keptNameCount + axis.NameCount));
            }

            var kept = new KeptAxis
            {
                Axis = axis,
                Floats = _keptFloatCount,
                Names = _keptNameCount,
            };
            Floats.AsSpan(axis.Floats, floats).CopyTo(_keptFloats.AsSpan(_keptFloatCount));
            _keptFloatCount += floats;
            Floats.AsSpan(axis.Shims, axis.ShimCount).CopyTo(_keptFloats.AsSpan(_keptFloatCount));
            _keptFloatCount += axis.ShimCount;
            Names.AsSpan(axis.Names, axis.NameCount).CopyTo(_keptNames.AsSpan(_keptNameCount));
            _keptNameCount += axis.NameCount;
            return kept;
        }

        private bool SameAxis(in KeptAxis kept, in SubgridAxis axis)
        {
            ref readonly SubgridAxis k = ref kept.Axis;
            if (
                k.Span != axis.Span
                || k.TrackIndex != axis.TrackIndex
                || !k.LeadIn.Equals(axis.LeadIn)
                || !k.LeadOut.Equals(axis.LeadOut)
                || !k.BaseGap.Equals(axis.BaseGap)
                || !k.ParentGap.Equals(axis.ParentGap)
                || k.NameCount != axis.NameCount
                || k.ShimCount != axis.ShimCount
            )
            {
                return false;
            }

            int floats = axis.IsShared ? 2 * axis.Entries : 0;
            return _keptFloats.AsSpan(kept.Floats, floats).SequenceEqual(Floats.AsSpan(axis.Floats, floats))
                && _keptFloats.AsSpan(kept.Floats + floats, axis.ShimCount).SequenceEqual(Floats.AsSpan(axis.Shims, axis.ShimCount))
                && _keptNames.AsSpan(kept.Names, axis.NameCount).SequenceEqual(Names.AsSpan(axis.Names, axis.NameCount));
        }

        // Pushes an export entry of an item and its state; returns its index.
        public int PushExport(in GridItemState item, in SubgridItemState side)
        {
            if (ExportCount == Exports.Length)
            {
                Array.Resize(ref Exports, ExportCount * 2);
                Array.Resize(ref ExportSides, ExportCount * 2);
            }

            Exports[ExportCount] = item;
            ExportSides[ExportCount] = side;
            return ExportCount++;
        }

        // Pushes an item's subgrid state; returns its index plus 1 (GridItemState.Side).
        public int PushSide(in SubgridItemState side)
        {
            if (SideCount == Sides.Length)
            {
                Array.Resize(ref Sides, SideCount * 2);
            }

            Sides[SideCount] = side;
            return ++SideCount;
        }
    }
}
