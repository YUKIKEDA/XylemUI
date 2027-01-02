namespace XylemUI.Primitives;

/// <summary>
/// The columns of a schedule that has one for each resource in each of its days, and the places of the appointments in them (design
/// §13.1, "予定表の列の表示"). It is made when the appointments, the resources, or the days change, and gives another when the folded
/// groups do (<see cref="Collapse"/>); a change of the width does not change it.
/// </summary>
/// <typeparam name="TKey">The type of an appointment's key.</typeparam>
internal sealed class ScheduleColumnLayout<TKey>
    where TKey : notnull
{
    private readonly ScheduleResourceLayout _order;

    private ScheduleColumnLayout(IReadOnlyList<DateOnly> dates, ScheduleLine<TKey>[] lines, ScheduleResourceLayout order) =>
        (Dates, Lines, _order) = (dates, lines, order);

    /// <summary>Gets the days shown, in their order.</summary>
    public IReadOnlyList<DateOnly> Dates { get; }

    /// <summary>Gets what the columns of a day stand for: the appointments given to nobody, the resources in no group, and those of
    /// each group.</summary>
    public ScheduleLine<TKey>[] Lines { get; }

    /// <summary>Gets how many columns there are.</summary>
    public int Count => Lines.Length * Dates.Count;

    // One day has one order: the day is over the resources.
    private bool DaysAreFirst => _order == ScheduleResourceLayout.DaysFirst || Dates.Count == 1;

    /// <summary>
    /// Makes the columns, with every group open, and places the appointments.
    /// </summary>
    /// <param name="appointments">The appointments; one with no part in the days shown is left out.</param>
    /// <param name="resources">The resources, in their order.</param>
    /// <param name="dates">The days shown, in their order, at least one.</param>
    /// <param name="order">The order of the columns.</param>
    /// <param name="leastMinutes">The least minutes a box covers.</param>
    /// <returns>The layout.</returns>
    /// <exception cref="ArgumentException">Two appointments or two resources have one key, or an appointment ends before it
    /// starts.</exception>
    public static ScheduleColumnLayout<TKey> Create(
        IReadOnlyList<Appointment<TKey>> appointments,
        IReadOnlyList<ScheduleResource> resources,
        IReadOnlyList<DateOnly> dates,
        ScheduleResourceLayout order,
        int leastMinutes
    )
    {
        var keys = new HashSet<TKey>(appointments.Count);
        var shown = new List<Appointment<TKey>>(appointments.Count);
        foreach (Appointment<TKey> appointment in appointments)
        {
            ScheduleLayout<TKey>.Check(appointment, keys);
            if (Touches(appointment, dates))
            {
                shown.Add(appointment);
            }
        }

        // The days of a resource are apart where the days come first, so a bar has a box in each.
        bool splits = order == ScheduleResourceLayout.DaysFirst;
        List<int>[] given = ScheduleResourceOrder.Give(shown, static one => one.Resources, resources, out List<int> unassigned);
        var lines = new List<ScheduleLine<TKey>>(resources.Count + 1);
        if (unassigned.Count > 0)
        {
            lines.Add(new ScheduleLine<TKey> { Places = PlacesOf(unassigned) });
        }

        (List<int> alone, List<(string Name, List<int> Members)> groups) = ScheduleResourceOrder.Of(resources);
        foreach (int one in alone)
        {
            lines.Add(LineOf(one));
        }

        foreach ((_, List<int> members) in groups)
        {
            foreach (int member in members)
            {
                lines.Add(LineOf(member));
            }
        }

        return new ScheduleColumnLayout<TKey>(dates, [.. lines], order);

        ScheduleLine<TKey> LineOf(int resource) =>
            new()
            {
                Resource = resources[resource],
                Group = resources[resource].Group,
                Places = PlacesOf(given[resource]),
            };

        ScheduleLayout<TKey> PlacesOf(List<int> members) =>
            ScheduleLayout<TKey>.Place([.. members.Select(member => shown[member])], dates, leastMinutes, splits);
    }

    /// <summary>
    /// Returns the layout with groups folded: a folded one has one column in each day, with the times something of it is.
    /// </summary>
    /// <param name="collapsed">The names of the folded groups; one that no resource has is no mistake.</param>
    /// <returns>The layout, which is this one when no group is folded.</returns>
    public ScheduleColumnLayout<TKey> Collapse(IReadOnlySet<string> collapsed)
    {
        if (!Array.Exists(Lines, line => line.Group is { } name && collapsed.Contains(name)))
        {
            return this;
        }

        var lines = new List<ScheduleLine<TKey>>(Lines.Length);
        int next = 0;
        while (next < Lines.Length)
        {
            if (Lines[next].Group is not { } name || !collapsed.Contains(name))
            {
                lines.Add(Lines[next++]);
                continue;
            }

            // The lines of a group are side by side.
            int first = next;
            while (next < Lines.Length && Lines[next].Group == name)
            {
                next++;
            }

            lines.Add(Fold(name, Lines.AsSpan(first, next - first)));
        }

        return new ScheduleColumnLayout<TKey>(Dates, [.. lines], _order);
    }

    /// <summary>
    /// Returns what a column stands for, and its day.
    /// </summary>
    /// <param name="column">The index of the column.</param>
    /// <returns>The index of the line and of the day.</returns>
    public (int Line, int Day) At(int column) =>
        DaysAreFirst ? (column % Lines.Length, column / Lines.Length) : (column / Dates.Count, column % Dates.Count);

    /// <summary>
    /// Returns the column of a line in a day.
    /// </summary>
    /// <param name="line">The index of the line.</param>
    /// <param name="day">The index of the day.</param>
    /// <returns>The index of the column.</returns>
    public int ColumnOf(int line, int day) => DaysAreFirst ? (day * Lines.Length) + line : (line * Dates.Count) + day;

    /// <summary>
    /// Returns the width of a column: the columns fill a view they all have room in, and keep their least width in a narrower one.
    /// </summary>
    /// <param name="view">The width the columns show in.</param>
    /// <param name="least">The least width of a column.</param>
    /// <returns>The width.</returns>
    public float WidthIn(float view, float least) => Count == 0 ? least : Math.Max(least, view / Count);

    /// <summary>
    /// Returns the headings of the days.
    /// </summary>
    /// <returns>The headings, from the left.</returns>
    public ScheduleHeading[] DayHeadings() => Headings(static (x, y) => x.Day == y.Day);

    /// <summary>
    /// Returns the headings of the lines.
    /// </summary>
    /// <returns>The headings, from the left.</returns>
    public ScheduleHeading[] LineHeadings() => Headings((x, y) => x.Line == y.Line && (!DaysAreFirst || x.Day == y.Day));

    /// <summary>
    /// Returns the headings of the groups, and one with no name over the columns in none; none at all when no resource has a group.
    /// </summary>
    /// <returns>The headings, from the left.</returns>
    public ScheduleHeading[] GroupHeadings() =>
        Array.Exists(Lines, static line => line.Group is not null)
            ? Headings((x, y) => Lines[x.Line].Group == Lines[y.Line].Group && (!DaysAreFirst || x.Day == y.Day))
            : [];

    /// <summary>
    /// Returns the column the slot goes to with an arrow to the left or the right: the next one that is no folded group.
    /// </summary>
    /// <param name="column">The column the slot is in.</param>
    /// <param name="sign">1 for right, -1 for left.</param>
    /// <returns>The column; the same one at the end.</returns>
    public int NextColumn(int column, int sign)
    {
        for (int i = column + sign; i >= 0 && i < Count; i += sign)
        {
            if (!IsFolded(i))
            {
                return i;
            }
        }

        return column;
    }

    /// <summary>
    /// Returns the column the slot goes to with Page Up or Page Down: the farthest one, no folded group, that is no more than the view
    /// from it, but at least the next one.
    /// </summary>
    /// <param name="column">The column the slot is in.</param>
    /// <param name="sign">1 for right, -1 for left.</param>
    /// <param name="whole">How many whole columns the view shows.</param>
    /// <returns>The column; the same one at the end.</returns>
    public int PageColumn(int column, int sign, int whole)
    {
        for (int i = Math.Clamp(column + (sign * whole), 0, Count - 1); (i - column) * sign > 0; i -= sign)
        {
            if (!IsFolded(i))
            {
                return i;
            }
        }

        return NextColumn(column, sign);
    }

    private bool IsFolded(int column) => Lines[At(column).Line].Folded > 0;

    // Whether an appointment has a part in a day shown.
    private static bool Touches(Appointment<TKey> appointment, IReadOnlyList<DateOnly> dates)
    {
        if (ScheduleDragMath.IsBar(appointment))
        {
            return ScheduleLayout<TKey>.TryPlaceDays(appointment, dates, out _);
        }

        for (int day = 0; day < dates.Count; day++)
        {
            if (ScheduleLayout<TKey>.TryPlaceHours(appointment, dates[day], day, 0, out _))
            {
                return true;
            }
        }

        return false;
    }

    // One heading over each run of columns that are the same to it.
    private ScheduleHeading[] Headings(Func<ScheduleHeading, (int Line, int Day), bool> isSame)
    {
        var headings = new List<ScheduleHeading>();
        for (int column = 0; column < Count; column++)
        {
            (int line, int day) = At(column);
            if (headings.Count > 0 && isSame(headings[^1], (line, day)))
            {
                headings[^1] = headings[^1] with { Columns = headings[^1].Columns + 1 };
                continue;
            }

            headings.Add(new ScheduleHeading(column, 1, line, day));
        }

        return [.. headings];
    }

    // One line for those of a group. An appointment of two of them counts once in a day.
    private ScheduleLine<TKey> Fold(string name, ReadOnlySpan<ScheduleLine<TKey>> members)
    {
        var keys = new HashSet<(TKey Key, int Day)>();
        var bars = new List<ScheduleSegment<TKey>>();
        var timed = new List<ScheduleSegment<TKey>>[Dates.Count];
        for (int day = 0; day < timed.Length; day++)
        {
            timed[day] = [];
        }

        foreach (ScheduleLine<TKey> member in members)
        {
            // An appointment is of whole days or of the hours, so its key is in one of the two alone.
            Add(member.Places.AllDay, bars);
            for (int day = 0; day < timed.Length; day++)
            {
                Add(member.Places.Timed[day], timed[day]);
            }
        }

        ScheduleSegment<TKey>[][] parts = [.. timed.Select(static day => ScheduleLayout<TKey>.InOrder(day))];
        return new ScheduleLine<TKey>
        {
            Group = name,
            Folded = members.Length,
            Places = ScheduleLayout<TKey>.Folded(Dates, ScheduleLayout<TKey>.InOrder(bars), parts),
            Busy = [.. parts.Select(static day => Join(day))],
            BusyDays = JoinDays(bars),
        };

        void Add(ScheduleSegment<TKey>[] from, List<ScheduleSegment<TKey>> to)
        {
            foreach (ScheduleSegment<TKey> segment in from)
            {
                if (keys.Add((segment.Appointment.Key, segment.Day)))
                {
                    to.Add(segment);
                }
            }
        }
    }

    // The days that at least one bar covers, joined where they overlap or touch.
    private (int First, int Count)[] JoinDays(List<ScheduleSegment<TKey>> bars)
    {
        var joined = new List<(int First, int Count)>();
        for (int day = 0; day < Dates.Count; day++)
        {
            if (!bars.Exists(bar => day >= bar.Day && day < bar.Day + bar.Days))
            {
                continue;
            }

            if (joined.Count > 0 && joined[^1].First + joined[^1].Count == day)
            {
                joined[^1] = (joined[^1].First, joined[^1].Count + 1);
                continue;
            }

            joined.Add((day, 1));
        }

        return [.. joined];
    }

    // The minutes that at least one part covers, joined where they overlap or touch. The parts are in the order of their start.
    private static (float Start, float End)[] Join(ScheduleSegment<TKey>[] parts)
    {
        var joined = new List<(float Start, float End)>();
        foreach (ScheduleSegment<TKey> part in parts)
        {
            if (joined.Count > 0 && part.Start <= joined[^1].End)
            {
                joined[^1] = (joined[^1].Start, Math.Max(joined[^1].End, part.End));
                continue;
            }

            joined.Add((part.Start, part.End));
        }

        return [.. joined];
    }
}
