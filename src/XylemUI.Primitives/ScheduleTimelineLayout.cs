using System.Runtime.InteropServices;

namespace XylemUI.Primitives;

/// <summary>
/// The rows of a schedule's timeline and the places of the appointments in them (design §13.1, "予定表のタイムライン"): the row of the
/// appointments given to nobody, the resources in no group, and the groups. It is made when the appointments, the resources, or
/// the days change, and gives another when the folded groups do (<see cref="Folded"/>); a change of the width does not change it.
/// </summary>
/// <typeparam name="TKey">The type of an appointment's key.</typeparam>
internal sealed class ScheduleTimelineLayout<TKey>
    where TKey : notnull
{
    private ScheduleTimelineLayout(ScheduleTimelineRow<TKey>[] rows) => Rows = rows;

    /// <summary>
    /// Gets the rows, from the top.
    /// </summary>
    public ScheduleTimelineRow<TKey>[] Rows { get; }

    /// <summary>
    /// Makes the rows, with every group open, and places the appointments.
    /// </summary>
    /// <param name="appointments">The appointments; one with no part in the days shown is left out.</param>
    /// <param name="resources">The resources, in the order of their rows; <see langword="null"/> puts every appointment in one row.</param>
    /// <param name="axis">The days shown.</param>
    /// <param name="maxStack">The most lines of appointments in a row, at least 1; <see langword="null"/> for no limit.</param>
    /// <returns>The layout.</returns>
    /// <exception cref="ArgumentException">Two appointments or two resources have one key, or an appointment ends before it
    /// starts.</exception>
    public static ScheduleTimelineLayout<TKey> Create(
        IReadOnlyList<Appointment<TKey>> appointments,
        IReadOnlyList<ScheduleResource>? resources,
        ScheduleTimelineAxis axis,
        int? maxStack
    )
    {
        ReadOnlySpan<ScheduleTimelineItem<TKey>> placed = CollectionsMarshal.AsSpan(Place(appointments, axis));
        var ends = new List<float>();
        if (resources is null)
        {
            var every = new List<int>(placed.Length);
            for (int i = 0; i < placed.Length; i++)
            {
                every.Add(i);
            }

            return new ScheduleTimelineLayout<TKey>([RowOf(ScheduleTimelineRowKind.All, null, -1, placed, every, maxStack, ends)]);
        }

        List<int>[] given = Give(placed, resources, out List<int> unassigned);
        var rows = new List<ScheduleTimelineRow<TKey>>(resources.Count + 1);
        if (unassigned.Count > 0)
        {
            rows.Add(RowOf(ScheduleTimelineRowKind.Unassigned, null, -1, placed, unassigned, maxStack, ends));
        }

        // The groups in the order they first come in, after the rows in none.
        var names = new List<string>();
        var groups = new Dictionary<string, List<int>>();
        for (int i = 0; i < resources.Count; i++)
        {
            if (resources[i].Group is not { } name)
            {
                rows.Add(RowOf(ScheduleTimelineRowKind.Resource, resources[i], -1, placed, given[i], maxStack, ends));
                continue;
            }

            if (!groups.TryGetValue(name, out List<int>? members))
            {
                members = [];
                groups.Add(name, members);
                names.Add(name);
            }

            members.Add(i);
        }

        int[] counted = new int[placed.Length];
        foreach (string name in names)
        {
            List<int> members = groups[name];
            int heading = rows.Count;
            rows.Add(HeadingOf(name, members, given, counted, heading + 1));
            foreach (int member in members)
            {
                rows.Add(RowOf(ScheduleTimelineRowKind.Resource, resources[member], heading, placed, given[member], maxStack, ends));
            }
        }

        return new ScheduleTimelineLayout<TKey>([.. rows]);
    }

    /// <summary>
    /// Returns the layout with groups folded: a folded one's heading, with the times something of it is, stands for its rows. Only the
    /// headings are made again; no appointment is placed.
    /// </summary>
    /// <param name="collapsed">The names of the folded groups; one that no resource has is no mistake.</param>
    /// <returns>The layout, which is this one when no group is folded.</returns>
    public ScheduleTimelineLayout<TKey> Folded(IReadOnlySet<string> collapsed)
    {
        if (!Array.Exists(Rows, row => row.Group is { } name && collapsed.Contains(name)))
        {
            return this;
        }

        var rows = new List<ScheduleTimelineRow<TKey>>(Rows.Length);
        int heading = -1;
        for (int i = 0; i < Rows.Length; i++)
        {
            ScheduleTimelineRow<TKey> row = Rows[i];
            if (row.Group is not { } name)
            {
                rows.Add(row.Heading < 0 ? row : row.Under(heading));
                continue;
            }

            heading = rows.Count;
            if (!collapsed.Contains(name))
            {
                rows.Add(row);
                continue;
            }

            rows.Add(row.Collapsed(Join(Rows.AsSpan(i + 1, row.Resources))));
            i += row.Resources;
        }

        return new ScheduleTimelineLayout<TKey>([.. rows]);
    }

    /// <summary>
    /// Returns the height of a row, which the list of the rows takes without measuring it.
    /// </summary>
    /// <param name="row">The index of the row.</param>
    /// <param name="lane">The height of a line, with the gap under it.</param>
    /// <param name="padding">The space over the first line and under the last.</param>
    /// <returns>The height.</returns>
    public float HeightOf(int row, float lane, float padding) => (Rows[row].Lanes * lane) + (2 * padding);

    /// <summary>
    /// Returns the row the slot goes to with an arrow up or down: the next one that is no heading.
    /// </summary>
    /// <param name="row">The row the slot is in.</param>
    /// <param name="sign">1 for down, -1 for up.</param>
    /// <returns>The row; the same one at the end.</returns>
    public int NextRow(int row, int sign)
    {
        for (int i = row + sign; i >= 0 && i < Rows.Length; i += sign)
        {
            if (Rows[i].Kind != ScheduleTimelineRowKind.Group)
            {
                return i;
            }
        }

        return row;
    }

    /// <summary>
    /// Returns the row the slot goes to with Page Up or Page Down: the farthest one, no heading, whose top is no more than the view
    /// from the row's, but at least the next one.
    /// </summary>
    /// <param name="row">The row the slot is in.</param>
    /// <param name="sign">1 for down, -1 for up.</param>
    /// <param name="view">The height the rows show in.</param>
    /// <param name="lane">The height of a line, as <see cref="HeightOf"/> takes it.</param>
    /// <param name="padding">The space over the first line and under the last.</param>
    /// <returns>The row; the same one at the end.</returns>
    public int PageRow(int row, int sign, float view, float lane, float padding)
    {
        int to = NextRow(row, sign);
        float moved = 0;
        for (int i = row; i + sign >= 0 && i + sign < Rows.Length; i += sign)
        {
            moved += HeightOf(sign > 0 ? i : i - 1, lane, padding);
            if (moved > view)
            {
                break;
            }

            if (Rows[i + sign].Kind != ScheduleTimelineRowKind.Group)
            {
                to = i + sign;
            }
        }

        return to;
    }

    /// <summary>
    /// Returns the appointment the focus goes to with an arrow up or down: the one nearest in time of the next row that has one.
    /// </summary>
    /// <param name="row">The row of the appointment that has the focus.</param>
    /// <param name="item">Its index in the row's <see cref="ScheduleTimelineRow{TKey}.Items"/>.</param>
    /// <param name="sign">1 for down, -1 for up.</param>
    /// <returns>The row and the index of the appointment; the same ones when no row that way has one.</returns>
    public (int Row, int Item) NextItem(int row, int item, int sign) => FirstFrom(row + sign, Rows[row].Items[item].Span.Start, sign) ?? (row, item);

    /// <summary>
    /// Returns the appointment nearest in time of the first row that has one.
    /// </summary>
    /// <param name="row">The row to look at first.</param>
    /// <param name="time">The minute, from the start of the first day shown.</param>
    /// <param name="sign">1 to go on down, -1 to go on up.</param>
    /// <returns>The row and the index of the appointment; <see langword="null"/> when no row that way has one.</returns>
    public (int Row, int Item)? NearestFrom(int row, float time, int sign) => FirstFrom(row, time, sign);

    /// <summary>
    /// Returns the appointment the focus goes to with Page Up or Page Down: the one nearest in time of the first row that has one, from
    /// the row a page away on, and of the last one before it where none after has.
    /// </summary>
    /// <param name="row">The row of the appointment that has the focus.</param>
    /// <param name="item">Its index in the row's <see cref="ScheduleTimelineRow{TKey}.Items"/>.</param>
    /// <param name="sign">1 for down, -1 for up.</param>
    /// <param name="view">The height the rows show in.</param>
    /// <param name="lane">The height of a line, as <see cref="HeightOf"/> takes it.</param>
    /// <param name="padding">The space over the first line and under the last.</param>
    /// <returns>The row and the index of the appointment; the same ones when no row that way has one.</returns>
    public (int Row, int Item) PageItem(int row, int item, int sign, float view, float lane, float padding)
    {
        float time = Rows[row].Items[item].Span.Start;
        int page = PageRow(row, sign, view, lane, padding);
        if (page == row)
        {
            return (row, item);
        }

        if (FirstFrom(page, time, sign) is { } after)
        {
            return after;
        }

        // Back from the page: a row between is nearer to it than the one the focus is in, which ends the way back.
        return FirstFrom(page - sign, time, -sign) is { } before && before.Row != row ? before : (row, item);
    }

    // The appointment nearest in time of the first row that has one, from a row on; the earlier of two as near.
    private (int Row, int Item)? FirstFrom(int row, float time, int sign)
    {
        for (int i = row; i >= 0 && i < Rows.Length; i += sign)
        {
            ScheduleTimelineItem<TKey>[] items = Rows[i].Items;
            int nearest = -1;
            for (int at = 0; at < items.Length; at++)
            {
                float distance = Math.Abs(items[at].Span.Start - time);
                float least = nearest < 0 ? float.MaxValue : Math.Abs(items[nearest].Span.Start - time);
                if (distance < least || (distance == least && items[at].Span.Start < items[nearest].Span.Start))
                {
                    nearest = at;
                }
            }

            if (nearest >= 0)
            {
                return (i, nearest);
            }
        }

        return null;
    }

    // The appointments with a part in the days shown, in the order they take their lines: the all-day ones, then by the earlier start,
    // then the longer, then the app's order. A row's appointments are in that order too, so that no row sorts its own.
    private static List<ScheduleTimelineItem<TKey>> Place(IReadOnlyList<Appointment<TKey>> appointments, ScheduleTimelineAxis axis)
    {
        var keys = new HashSet<TKey>(appointments.Count);
        var placed = new List<ScheduleTimelineItem<TKey>>(appointments.Count);
        foreach (Appointment<TKey> appointment in appointments)
        {
            ScheduleLayout<TKey>.Check(appointment, keys);
            if (axis.TryPlace(appointment, out ScheduleTimelineSpan span))
            {
                // The app's order until the appointment has a line, as the sort is not stable.
                placed.Add(new ScheduleTimelineItem<TKey>(appointment, span, placed.Count));
            }
        }

        placed.Sort(
            static (x, y) =>
            {
                int order = y.Appointment.AllDay.CompareTo(x.Appointment.AllDay);
                order = order != 0 ? order : x.Span.Start.CompareTo(y.Span.Start);
                order = order != 0 ? order : y.Span.End.CompareTo(x.Span.End);
                return order != 0 ? order : x.Lane.CompareTo(y.Lane);
            }
        );
        return placed;
    }

    // The appointments of each resource, and those that name none there is.
    private static List<int>[] Give(
        ReadOnlySpan<ScheduleTimelineItem<TKey>> placed,
        IReadOnlyList<ScheduleResource> resources,
        out List<int> unassigned
    )
    {
        var rows = new Dictionary<string, int>(resources.Count);
        var given = new List<int>[resources.Count];
        for (int i = 0; i < given.Length; i++)
        {
            given[i] = [];
            if (!rows.TryAdd(resources[i].Key, i))
            {
                throw new ArgumentException($"Two resources of a schedule have the key {resources[i].Key}.");
            }
        }

        unassigned = [];
        for (int i = 0; i < placed.Length; i++)
        {
            bool found = false;

            // By the index: an enumerator of the list would be an object for each appointment.
            IReadOnlyList<string> keys = placed[i].Appointment.Resources;
            for (int at = 0; at < keys.Count; at++)
            {
                // A key named twice puts the appointment in the row once: it is the last one there then.
                if (rows.TryGetValue(keys[at], out int row))
                {
                    found = true;
                    if (given[row].Count == 0 || given[row][^1] != i)
                    {
                        given[row].Add(i);
                    }
                }
            }

            if (!found)
            {
                unassigned.Add(i);
            }
        }

        return given;
    }

    // Puts each appointment on the first line that is free at its start. The all-day ones have the top lines to themselves, whatever part
    // of the days shows, so that they stay in their place as the timeline scrolls.
    private static ScheduleTimelineRow<TKey> RowOf(
        ScheduleTimelineRowKind kind,
        ScheduleResource? resource,
        int heading,
        ReadOnlySpan<ScheduleTimelineItem<TKey>> placed,
        List<int> members,
        int? maxStack,
        List<float> ends
    )
    {
        int most = maxStack ?? int.MaxValue;
        ends.Clear();
        ScheduleTimelineItem<TKey>[] items = members.Count == 0 ? [] : new ScheduleTimelineItem<TKey>[members.Count];
        int count = 0;
        var over = new List<ScheduleTimelineItem<TKey>>();
        int top = 0;
        bool timed = false;
        foreach (int member in members)
        {
            ScheduleTimelineItem<TKey> item = placed[member];
            if (!item.Appointment.AllDay && !timed)
            {
                timed = true;
                top = ends.Count;
            }

            int lane = top;
            while (lane < ends.Count && ends[lane] > item.Span.Start)
            {
                lane++;
            }

            if (lane >= most)
            {
                over.Add(item);
                continue;
            }

            if (lane == ends.Count)
            {
                ends.Add(0);
            }

            ends[lane] = item.Span.End;
            items[count++] = item with { Lane = lane };
        }

        Array.Resize(ref items, count);

        ScheduleTimelineMore<TKey>[] more = Chains(over);
        return new ScheduleTimelineRow<TKey>
        {
            Kind = kind,
            Resource = resource,
            Heading = heading,
            Appointments = members.Count,
            Items = items,
            More = more,
            Lanes = Math.Max(1, ends.Count + (more.Length > 0 ? 1 : 0)),
        };
    }

    // The heading of a group: how much is in it. An appointment counted has the group's mark, so that one in two rows counts once.
    private static ScheduleTimelineRow<TKey> HeadingOf(string name, List<int> members, List<int>[] given, int[] counted, int mark)
    {
        int all = 0;
        foreach (int member in members)
        {
            foreach (int one in given[member])
            {
                all += counted[one] == mark ? 0 : 1;
                counted[one] = mark;
            }
        }

        return new ScheduleTimelineRow<TKey>
        {
            Kind = ScheduleTimelineRowKind.Group,
            Group = name,
            Resources = members.Count,
            Appointments = all,
        };
    }

    // The times that at least one appointment of the rows covers, joined where they overlap or touch.
    private static ScheduleTimelineSpan[] Join(ReadOnlySpan<ScheduleTimelineRow<TKey>> rows)
    {
        var spans = new List<ScheduleTimelineSpan>();
        foreach (ScheduleTimelineRow<TKey> row in rows)
        {
            foreach (ScheduleTimelineItem<TKey> item in row.Items)
            {
                spans.Add(item.Span);
            }

            // A chain of those over the limit covers its times without a gap.
            foreach (ScheduleTimelineMore<TKey> more in row.More)
            {
                spans.Add(new ScheduleTimelineSpan(more.Start, more.End, false, false));
            }
        }

        spans.Sort(static (x, y) => x.Start.CompareTo(y.Start));
        int count = 0;
        for (int i = 0; i < spans.Count; i++)
        {
            ScheduleTimelineSpan span = spans[i];

            // The joined spans take the places of those read already.
            if (count > 0 && span.Start <= spans[count - 1].End)
            {
                spans[count - 1] = spans[count - 1] with { End = Math.Max(spans[count - 1].End, span.End) };
                continue;
            }

            spans[count++] = new ScheduleTimelineSpan(span.Start, span.End, false, false);
        }

        return [.. spans[..count]];
    }

    // The appointments over the limit, those that overlap in a chain together.
    private static ScheduleTimelineMore<TKey>[] Chains(List<ScheduleTimelineItem<TKey>> over)
    {
        if (over.Count == 0)
        {
            return [];
        }

        // By the start alone: an all-day one stands with the others of its day here.
        ScheduleTimelineItem<TKey>[] ordered = [.. over.OrderBy(static item => item.Span.Start)];
        var chains = new List<ScheduleTimelineMore<TKey>>();
        int first = 0;
        float end = ordered[0].Span.End;
        for (int i = 1; i <= ordered.Length; i++)
        {
            if (i < ordered.Length && ordered[i].Span.Start < end)
            {
                end = Math.Max(end, ordered[i].Span.End);
                continue;
            }

            chains.Add(
                new ScheduleTimelineMore<TKey>(ordered[first].Span.Start, end, [.. ordered[first..i].Select(static item => item.Appointment)])
            );
            if (i < ordered.Length)
            {
                (first, end) = (i, ordered[i].Span.End);
            }
        }

        return [.. chains];
    }
}
