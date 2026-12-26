namespace XylemUI.Primitives;

/// <summary>
/// Walks the days that match a rule, oldest first. It starts at the period (the day, week, month, or year of the rule's unit) that
/// holds the first day asked for, so that the periods between the rule's start and that day cost nothing.
/// </summary>
/// <remarks>
/// A year is the calendar's year also for <c>BYWEEKNO</c>: December 29, 2025, which is in week 1 of 2026, belongs to 2025 when the
/// rule counts every second year. RFC 5545 does not say which year such a day counts in.
/// </remarks>
internal struct RecurrenceWalk
{
    private readonly RecurrenceParts _parts;
    private readonly int _interval;
    private readonly int _weekStart;

    // The first and the last day to return, as DateOnly.DayNumber.
    private readonly int _first;
    private readonly int _last;

    // Whether a day has to be split into its month and year to be matched.
    private readonly bool _readsCalendar;

    // The days BYSETPOS chose in the open period, and the next of them. Null without BYSETPOS.
    private readonly int[]? _chosen;
    private int _chosenCount;
    private int _chosenNext;

    // The next period to open: a day, the first day of a week, a month counted from year 0, or a year.
    private long _period;

    // The rest of the open period.
    private int _day;
    private int _periodLast = -1;

    // The month and the year of the last day matched.
    private int _month;
    private int _monthFirst;
    private int _monthLast = -1;
    private int _yearFirst;
    private int _yearLast = -1;

    /// <summary>
    /// Initializes a new instance of the <see cref="RecurrenceWalk"/> struct.
    /// </summary>
    /// <param name="parts">The parts, whose days are complete (<see cref="RecurrenceParts.Complete"/>).</param>
    /// <param name="interval">The number of units from one period to the next.</param>
    /// <param name="weekStart">The first day of the week.</param>
    /// <param name="start">The first day of the appointment, whose period is the first one.</param>
    /// <param name="first">The first day to return.</param>
    /// <param name="last">The last day to return.</param>
    public RecurrenceWalk(RecurrenceParts parts, int interval, DayOfWeek weekStart, DateOnly start, DateOnly first, DateOnly last)
    {
        _parts = parts;
        _weekStart = (int)weekStart;
        _first = Math.Max(start.DayNumber, first.DayNumber);
        _last = last.DayNumber;
        _readsCalendar = parts.Unit >= RecurrenceUnit.Monthly || parts.Months.Length + parts.MonthDays.Length + parts.YearDays.Length > 0;
        _chosen = parts.Positions.Length > 0 ? new int[366] : null;

        // A week is 7 days of the period's count, so its interval is too. The product of the largest interval fits in a long.
        long step = parts.Unit == RecurrenceUnit.Weekly ? 7L * interval : interval;
        long origin = PeriodOf(start);
        long wanted = PeriodOf(DateOnly.FromDayNumber(_first));
        _period = origin + ((wanted - origin) / step * step);
        _interval = interval;
    }

    /// <summary>
    /// Moves to the next day.
    /// </summary>
    /// <param name="date">The day.</param>
    /// <returns><see langword="false"/> when there is none up to the last day asked for.</returns>
    public bool MoveNext(out DateOnly date)
    {
        while (true)
        {
            if (_chosen is not null)
            {
                while (_chosenNext < _chosenCount)
                {
                    int day = _chosen[_chosenNext++];
                    if (day >= _first && day <= _last)
                    {
                        date = DateOnly.FromDayNumber(day);
                        return true;
                    }
                }
            }
            else if (FindMatch(_periodLast, out int day))
            {
                date = DateOnly.FromDayNumber(day);
                return true;
            }

            if (!OpenPeriod())
            {
                date = default;
                return false;
            }
        }
    }

    // The days from January 1 of year 1 to January 1 of a year, for the years 0 to 10001, which a week at either end of DateOnly's
    // range can reach.
    private static int YearStart(int year)
    {
        if (year == 0)
        {
            return -366;
        }

        int before = year - 1;
        return (before * 365) + (before / 4) - (before / 100) + (before / 400);
    }

    // Whether a set holds a number counted from the start, or from the end as -1 and down.
    private static bool Holds(int[] set, int number, int total) => set.AsSpan().Contains(number) || set.AsSpan().Contains(number - total - 1);

    // The first day of the week of a day. It is before DateOnly.MinValue for the first days of year 1.
    private readonly int WeekFirst(int day)
    {
        // Day 0 is a Monday.
        int offset = (day + 1 - _weekStart) % 7;
        return day - (offset < 0 ? offset + 7 : offset);
    }

    private readonly long PeriodOf(DateOnly date) =>
        _parts.Unit switch
        {
            RecurrenceUnit.Daily => date.DayNumber,
            RecurrenceUnit.Weekly => WeekFirst(date.DayNumber),
            RecurrenceUnit.Monthly => (date.Year * 12L) + date.Month - 1,
            _ => date.Year,
        };

    // Opens the next period; false when it starts after the last day.
    private bool OpenPeriod()
    {
        long period = _period;
        long first;
        long last;
        switch (_parts.Unit)
        {
            case RecurrenceUnit.Daily:
                first = last = period;
                _period += _interval;
                break;
            case RecurrenceUnit.Weekly:
                first = period;
                last = period + 6;
                _period += 7L * _interval;
                break;
            case RecurrenceUnit.Monthly:
                if (period >= 10_000 * 12)
                {
                    return false;
                }

                var month = new DateOnly((int)(period / 12), (int)(period % 12) + 1, 1);
                first = month.DayNumber;
                last = first + DateTime.DaysInMonth(month.Year, month.Month) - 1;
                _period += _interval;
                break;
            default:
                if (period >= 10_000)
                {
                    return false;
                }

                first = YearStart((int)period);
                last = YearStart((int)period + 1) - 1;
                _period += _interval;
                break;
        }

        if (first > _last)
        {
            return false;
        }

        if (_chosen is null)
        {
            _day = (int)Math.Max(first, _first);
            _periodLast = (int)Math.Min(last, _last);
        }
        else
        {
            Choose((int)Math.Max(first, 0), (int)Math.Min(last, DateOnly.MaxValue.DayNumber));
        }

        return true;
    }

    // Applies BYSETPOS to a whole period: the days before the start of the appointment count in it too.
    private void Choose(int first, int last)
    {
        int[] days = _chosen!;
        int total = 0;
        _day = first;
        while (FindMatch(last, out int day))
        {
            days[total++] = day;
        }

        _chosenNext = 0;
        _chosenCount = 0;
        for (int i = 0; i < total; i++)
        {
            if (Holds(_parts.Positions, i + 1, total))
            {
                days[_chosenCount++] = days[i];
            }
        }
    }

    // Finds the next matching day from _day to a last one, and leaves _day after it.
    private bool FindMatch(int last, out int day)
    {
        RecurrenceParts parts = _parts;
        for (day = _day; day <= last; day++)
        {
            if (_readsCalendar)
            {
                if (day < _monthFirst || day > _monthLast)
                {
                    ReadMonth(day);
                }

                if (parts.Months.Length > 0 && !parts.Months.AsSpan().Contains(_month))
                {
                    day = _monthLast;
                    continue;
                }

                if (parts.MonthDays.Length > 0 && !Holds(parts.MonthDays, day - _monthFirst + 1, _monthLast - _monthFirst + 1))
                {
                    continue;
                }

                if (parts.YearDays.Length > 0 && !Holds(parts.YearDays, day - _yearFirst + 1, _yearLast - _yearFirst + 1))
                {
                    continue;
                }

                if (parts.WeekNumbers.Length > 0 && !IsInWeekNumbers(day))
                {
                    continue;
                }
            }

            if (parts.Days.Length > 0 && !IsInDays(day))
            {
                continue;
            }

            _day = day + 1;
            return true;
        }

        _day = day;
        return false;
    }

    private void ReadMonth(int day)
    {
        DateOnly date = DateOnly.FromDayNumber(day);
        _month = date.Month;
        _monthFirst = day - date.Day + 1;
        _monthLast = _monthFirst + DateTime.DaysInMonth(date.Year, date.Month) - 1;
        if (day < _yearFirst || day > _yearLast)
        {
            _yearFirst = YearStart(date.Year);
            _yearLast = YearStart(date.Year + 1) - 1;
        }
    }

    private readonly bool IsInDays(int day)
    {
        int weekday = (day + 1) % 7;
        bool inYear = _parts.Unit == RecurrenceUnit.Yearly && _parts.Months.Length == 0;
        int first = inYear ? _yearFirst : _monthFirst;
        int last = inYear ? _yearLast : _monthLast;
        foreach (int value in _parts.Days)
        {
            if ((int)RecurrenceParts.WeekdayOf(value) != weekday)
            {
                continue;
            }

            int ordinal = RecurrenceParts.OrdinalOf(value);
            if (ordinal == 0 || ordinal == ((day - first) / 7) + 1 || ordinal == -((last - day) / 7) - 1)
            {
                return true;
            }
        }

        return false;
    }

    // A week belongs to the year that holds 4 of its days or more, so to the year of its fourth day.
    private readonly bool IsInWeekNumbers(int day)
    {
        int week = WeekFirst(day);
        int year = DateOnly.FromDayNumber(day).Year;
        if (week + 3 < _yearFirst)
        {
            year--;
        }
        else if (week + 3 > _yearLast)
        {
            year++;
        }

        int firstWeek = WeekFirst(YearStart(year) + 3);
        int total = (WeekFirst(YearStart(year + 1) + 3) - firstWeek) / 7;
        return Holds(_parts.WeekNumbers, ((week - firstWeek) / 7) + 1, total);
    }
}
