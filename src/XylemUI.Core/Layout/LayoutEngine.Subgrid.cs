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
        pairs.Sort();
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
            item.Extra = inline ? item.Extra with { Left = before, Right = after } : item.Extra with { Top = before, Bottom = after };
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
        float marginBasis
    )
    {
        int count = 0;
        for (int i = 0; i < items.Length; i++)
        {
            for (byte axis = ColumnAxis; axis <= RowAxis; axis <<= 1)
            {
                if (!items[i].Hoisted && (items[i].SubgridAxes & axis) != 0)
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
                if (items[i].Hoisted || (items[i].SubgridAxes & axis) == 0 || EdgeCount(items, i, inline, out bool atStart, out bool atEnd) == 0)
                {
                    continue;
                }

                ref readonly GridItemState subgrid = ref items[i];
                ref readonly LayoutStyle style = ref StyleOf(tree, in subgrid);
                Edges room =
                    EdgeInsets.ResolveOrZero(style.Margin, marginBasis)
                    + subgrid.Extra
                    + WithGutter(
                        EdgeInsets.ResolveOrZero(style.Padding, marginBasis) + EdgeInsets.ResolveOrZero(style.Border, marginBasis),
                        in style
                    );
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
            for (int k = 0; k < subgrid.HoistCount; k++)
            {
                ref readonly GridItemState item = ref items[subgrid.HoistStart + k];
                if ((item.SkipAxes & axis) != 0 && (item.SubgridAxes & axis) == 0)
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
            edge.Phantom = true;
            edge.Hoisted = false;
            edge.SubgridAxes = 0;
            edge.HoistCount = 0;
            edge.ForeignAxes = 0;
            edge.SkipAxes = (byte)((ColumnAxis | RowAxis) & ~axis);
            edge.Bare = false;
            edge.HasGridAreaSize = false;
            edge.HasKnownDimensions = false;
            edge.MinContentCache = OptionalSize.None;
            edge.MaxContentCache = OptionalSize.None;
            edge.MinimumCache = OptionalSize.None;
            if (axis == ColumnAxis)
            {
                (edge.ColumnStart, edge.ColumnEnd) = (start, end);
                edge.Extra = new Edges(before, 0, after, 0);
            }
            else
            {
                (edge.RowStart, edge.RowEnd) = (start, end);
                edge.Extra = new Edges(0, before, 0, after);
            }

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

        public SubgridParent(
            TrackCounts columnCounts,
            TrackCounts rowCounts,
            ReadOnlySpan<long> columnNames,
            ReadOnlySpan<long> rowNames,
            float columnGap,
            float rowGap,
            float columnBaseGap,
            float rowBaseGap,
            float marginBasis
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
        OptionalSize innerNodeSize
    )
    {
        int direct = items.Length;
        int exportBase = subgrids.ExportCount;
        var exportInput = new LayoutInput(
            OptionalSize.None,
            true,
            true,
            innerNodeSize,
            new AvailableSize(AvailableSpace.MaxContent, AvailableSpace.MaxContent),
            SizingMode.InherentSize,
            RequestedAxis.Both
        );
        int hoisted = 0;
        for (int i = 0; i < direct; i++)
        {
            if (items[i].SubgridAxes == 0)
            {
                continue;
            }

            items[i].Frame = PushSubgridFrame(tree, subgrids, in items[i], SubgridMode.Export, in parent);
            int mark = subgrids.ExportCount;
            tree.MeasuresOf(items[i].Node).Clear();
            LayoutChild(tree, items[i].Node, in exportInput, commit: false);
            tree.MeasuresOf(items[i].Node).Clear();
            items[i].HoistStart = mark;
            items[i].HoistCount = subgrids.ExportCount - mark;
            hoisted += items[i].HoistCount;
            subgrids.Frames[items[i].Frame].Mode = SubgridMode.Layout;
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
                if (items[i].SubgridAxes == 0)
                {
                    continue;
                }

                int start = items[i].HoistStart;
                items[i].HoistStart = next;
                for (int k = 0; k < items[i].HoistCount; k++)
                {
                    items[next++] = Hoist(subgrids.Exports[start + k], in items[i]);
                }
            }

            for (int i = direct; i < items.Length; i++)
            {
                if (items[i].SubgridAxes != 0)
                {
                    items[i].Frame = PushSubgridFrame(tree, subgrids, in items[i], SubgridMode.Layout, in parent);
                }
            }
        }

        subgrids.ExportCount = exportBase;
        return items;
    }

    // An item a subgrid gave, with its lines in this grid in the axes the subgrid shares; in the others it takes the subgrid's
    // area and does not size this grid's tracks.
    private static GridItemState Hoist(in GridItemState entry, in GridItemState subgrid)
    {
        GridItemState item = entry;
        byte shared = subgrid.SubgridAxes;
        if ((shared & ColumnAxis) != 0)
        {
            item.ColumnStart += subgrid.ColumnStart;
            item.ColumnEnd += subgrid.ColumnStart;
        }
        else
        {
            (item.ColumnStart, item.ColumnEnd) = (subgrid.ColumnStart, subgrid.ColumnEnd);
            item.SkipAxes |= ColumnAxis;
            if ((item.ForeignAxes & ColumnAxis) == 0)
            {
                item.ForeignAxes |= ColumnAxis;
                item.ForeignArea = item.ForeignArea with { Width = float.NaN };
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
            item.SkipAxes |= RowAxis;
            if ((item.ForeignAxes & RowAxis) == 0)
            {
                item.ForeignAxes |= RowAxis;
                item.ForeignArea = item.ForeignArea with { Height = float.NaN };
            }
        }

        item.SubgridAxes &= shared;
        item.Hoisted = true;
        item.Bare = false;

        // A subgrid among them gave its own items through this one, which follow in the grid's items (NumberHoistedInExport).
        if (item.SubgridAxes != 0 && item.HoistCount > 0)
        {
            item.HoistStart += subgrid.HoistStart;
        }
        else
        {
            item.HoistCount = 0;
        }

        item.Baseline = float.NaN;
        item.BaselineShim = 0;
        item.HasGridAreaSize = false;
        item.HasKnownDimensions = false;
        item.MinContentCache = OptionalSize.None;
        item.MaxContentCache = OptionalSize.None;
        item.MinimumCache = OptionalSize.None;
        return item;
    }

    // Pushes the frame of a subgrid item: the span of each axis it shares, the room before and after it, the gaps, and, for an
    // item of the grid's own, the names of the lines it spans.
    private static int PushSubgridFrame(UiTree tree, SubgridStack subgrids, in GridItemState item, SubgridMode mode, scoped in SubgridParent parent)
    {
        Edges margin = EdgeInsets.ResolveOrZero(StyleOf(tree, in item).Margin, parent.MarginBasis);
        SubgridAxis columns = default;
        SubgridAxis rows = default;
        if ((item.SubgridAxes & ColumnAxis) != 0)
        {
            columns = SharedAxisOf(
                subgrids,
                item.ColumnStart,
                item.ColumnEnd,
                parent.ColumnCounts,
                item.Hoisted ? [] : parent.ColumnNames,
                margin.Left + item.Extra.Left,
                margin.Right + item.Extra.Right,
                parent.ColumnBaseGap,
                item.Hoisted ? item.ParentGapColumns : parent.ColumnGap
            );
        }

        if ((item.SubgridAxes & RowAxis) != 0)
        {
            rows = SharedAxisOf(
                subgrids,
                item.RowStart,
                item.RowEnd,
                parent.RowCounts,
                item.Hoisted ? [] : parent.RowNames,
                margin.Top + item.Extra.Top,
                margin.Bottom + item.Extra.Bottom,
                parent.RowBaseGap,
                item.Hoisted ? item.ParentGapRows : parent.RowGap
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
        float parentGap
    )
    {
        var axis = new SubgridAxis
        {
            Span = end - start,
            TrackIndex = counts.LineToTrackListIndex(start),
            LeadIn = leadIn,
            LeadOut = leadOut,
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
                local[next++] = (pair & ~0xFFFF_FFFFL) | (uint)(line - start + 1);
            }
        }

        return axis;
    }

    // Copies the sizes and places of the tracks the subgrids share into their frames, from the start of each one's area, and
    // drops the subgrids' measurements, which the tracks' old sizes gave.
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
            tree.MeasuresOf(subgrids.Frames[f].Node).Clear();
            Refresh(subgrids, in subgrids.Frames[f].Columns, columns);
            Refresh(subgrids, in subgrids.Frames[f].Rows, rows);
        }

        static void Refresh(SubgridStack subgrids, in SubgridAxis axis, Span<GridTrackState> tracks)
        {
            if (!axis.IsShared)
            {
                return;
            }

            int entries = axis.Entries;
            Span<float> floats = subgrids.Floats.AsSpan(axis.Floats, 2 * entries);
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
            if (item.SubgridAxes != RowAxis || item.HoistCount == 0)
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
            subgrids.Frames[item.Frame].Mode = SubgridMode.ExportForeign;
            int mark = subgrids.ExportCount;
            tree.MeasuresOf(item.Node).Clear();
            LayoutChild(tree, item.Node, in input, commit: false);
            tree.MeasuresOf(item.Node).Clear();
            if (subgrids.ExportCount - mark == item.HoistCount)
            {
                for (int k = 0; k < item.HoistCount; k++)
                {
                    ref GridItemState hoisted = ref items[item.HoistStart + k];
                    hoisted.ForeignArea = hoisted.ForeignArea with { Width = subgrids.Exports[mark + k].ForeignArea.Width };
                    hoisted.HasGridAreaSize = false;
                }
            }

            subgrids.ExportCount = mark;
            subgrids.Frames[item.Frame].Mode = SubgridMode.Layout;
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

            ref GridItemState entry = ref subgrids.PushExport();
            entry = item;
            if (!item.Hoisted)
            {
                entry.ParentGapColumns = columnGap;
                entry.ParentGapRows = rowGap;
            }

            if (foreign && (entry.ForeignAxes & ColumnAxis) == 0)
            {
                float width = 0;
                for (int i = item.ColumnIndexStart + 1; i < item.ColumnIndexEnd; i++)
                {
                    width += columns[i].BaseSize;
                }

                entry.ForeignArea = entry.ForeignArea with { Width = width };
            }
        }
    }

    private static bool IsExported(in GridItemState item, byte sharedAxes) => (~item.SkipAxes & sharedAxes) != 0;

    // Numbers the items each subgrid item hoisted here in the export's order, from the first entry: the parent finds them by
    // these numbers (Hoist). A hoisted subgrid item's items lie inside those of the item that hoisted it. The run ends after its
    // export, so nothing else reads the numbers.
    private static void NumberHoistedInExport(Span<GridItemState> items, byte sharedAxes)
    {
        bool any = false;
        foreach (ref GridItemState item in items)
        {
            any |= item.SubgridAxes != 0 && item.HoistCount > 0;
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
                if (item.SubgridAxes != 0 && item.HoistCount > 0)
                {
                    int start = item.HoistStart;
                    item.HoistStart = before[start];
                    item.HoistCount = before[start + item.HoistCount] - before[start];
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
            ref GridItemState item = ref items[i];
            if ((item.SubgridAxes & RowAxis) == 0 || item.HoistCount == 0)
            {
                continue;
            }

            ref SubgridAxis rows = ref subgrids.Frames[item.Frame].Rows;
            if (rows.ShimCount != item.HoistCount)
            {
                rows.Shims = subgrids.PushFloats(item.HoistCount);
                rows.ShimCount = item.HoistCount;
            }

            for (int k = 0; k < item.HoistCount; k++)
            {
                subgrids.Floats[rows.Shims + k] = items[item.HoistStart + k].BaselineShim;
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
            count += (~item.SkipAxes & sharedAxes) == 0 ? 0 : 1;
        }

        if (count != rows.ShimCount)
        {
            return;
        }

        int k = 0;
        foreach (ref GridItemState item in items)
        {
            if ((~item.SkipAxes & sharedAxes) == 0)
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

        // The index in SubgridStack.Floats of the sizes of the shared track list's entries, then their places from the area's
        // start.
        public int Floats;

        // The parent's names of the lines, from 1 at the subgrid's first line, in SubgridStack.Names.
        public int Names;
        public int NameCount;

        // The subgrid's margins and the extra margins its parent gives it, at the start and the end.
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

    private struct SubgridFrame
    {
        public NodeHandle Node;
        public SubgridMode Mode;
        public SubgridAxis Columns;
        public SubgridAxis Rows;

        // The node's innermost frame before this one, plus 1 (0 for none): it is again the innermost when this one is popped.
        public int Previous;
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
        public int ExportCount;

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

        public ref GridItemState PushExport()
        {
            if (ExportCount == Exports.Length)
            {
                Array.Resize(ref Exports, ExportCount * 2);
            }

            return ref Exports[ExportCount++];
        }
    }
}
