using System.Globalization;

namespace XylemUI.Primitives.Tests;

/// <summary>
/// Random recurrence rules against a slow reading of RFC 5545, section 3.3.10, written here (design §13.1, "予定表の繰り返し").
/// </summary>
public sealed class RecurrenceRuleRandomTests
{
    private const int Rules = 4_000;

    private static readonly string[] Weekdays = ["SU", "MO", "TU", "WE", "TH", "FR", "SA"];

    /// <summary>
    /// The dates of a random rule are those a slow reading of the RFC finds, in any range, and stay so when the range or the rule is
    /// split and when the rule is written and read.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - 4,000 random rules of the seeds 0 to 3,999: each unit, intervals from 1 to 4, every BY part its unit allows with values from
    ///   the start and from the end, each start of the week, and each kind of end, from random days of 1996 to 2006.
    ///
    /// Steps:
    /// - Find the dates of 5 years, or 9 for a yearly rule, by testing every day with sets counted out one by one.
    /// - Compare them with GetDates of the whole time and of a random range in it.
    /// - Cut the range in two and join the dates of the halves.
    /// - Split the rule at a random date after its first, and join the dates of the two rules.
    /// - Write the rule and read it.
    ///
    /// Expected:
    /// - The same dates each time, and a rule equal to the first after it was written and read. More than half of the rules have a
    ///   date, and more than a quarter were split.
    /// </remarks>
    [Fact]
    public void GetDates_RandomRules_AgreeWithASlowReadingOfTheRfc()
    {
        int withDates = 0;
        int split = 0;
        for (int seed = 0; seed < Rules; seed++)
        {
            var random = new Random(seed);
            var spec = Spec.Next(random);
            string text = spec.Text();
            string name = $"seed {seed}: {spec.Start:yyyy-MM-dd} {text}";
            DateOnly last = spec.Start.AddYears(spec.Unit == 3 ? 9 : 5);
            List<DateOnly> expected = spec.Dates(last);
            RecurrenceRule rule = RecurrenceRule.Parse(text);

            AssertSame(expected, rule.GetDates(spec.Start, new DateRange(spec.Start.AddDays(-40), last)), name);

            int days = last.DayNumber - spec.Start.DayNumber;
            DateOnly from = spec.Start.AddDays(random.Next(days));
            DateOnly to = from.AddDays(random.Next(last.DayNumber - from.DayNumber + 1));
            DateOnly cut = from.AddDays(random.Next(to.DayNumber - from.DayNumber + 1));
            List<DateOnly> inRange = expected.FindAll(date => date >= from && date <= to);
            AssertSame(inRange, rule.GetDates(spec.Start, new DateRange(from, to)), name);
            var halves = new List<DateOnly>(rule.GetDates(spec.Start, new DateRange(from, cut)));
            if (cut < to)
            {
                halves.AddRange(rule.GetDates(spec.Start, new DateRange(cut.AddDays(1), to)));
            }

            AssertSame(inRange, halves, name);

            withDates += expected.Count > 0 ? 1 : 0;
            if (expected.Count > 1)
            {
                split++;
                DateOnly at = expected[random.Next(1, expected.Count)];
                (RecurrenceRule earlier, RecurrenceRule later) = rule.Split(spec.Start, at);
                var joined = new List<DateOnly>(earlier.GetDates(spec.Start, new DateRange(spec.Start, last)));
                joined.AddRange(later.GetDates(at, new DateRange(spec.Start, last)));
                AssertSame(expected, joined, $"{name} split at {at:yyyy-MM-dd}");
            }

            string written = rule.ToRRule();
            RecurrenceRule read = RecurrenceRule.Parse(written);
            Assert.True(rule == read && rule.GetHashCode() == read.GetHashCode(), $"{name} was written as {written}");
        }

        Assert.InRange(withDates, Rules / 2, Rules);
        Assert.InRange(split, Rules / 4, Rules);
    }

    private static void AssertSame(IReadOnlyList<DateOnly> expected, IReadOnlyList<DateOnly> actual, string name) =>
        Assert.True(expected.SequenceEqual(actual), $"{name}\nexpected {Text(expected)}\nactual   {Text(actual)}");

    private static string Text(IEnumerable<DateOnly> dates) =>
        string.Join(' ', dates.Take(20).Select(static date => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)));

    // A rule as lists of numbers, with the plainest reading of each part: a set is made by going through every day of its period.
    private sealed class Spec
    {
        private readonly List<int> _months = [];
        private readonly List<int> _weekNumbers = [];
        private readonly List<int> _yearDays = [];
        private readonly List<int> _monthDays = [];
        private readonly List<(int Ordinal, DayOfWeek Day)> _days = [];
        private readonly List<int> _positions = [];
        private int _interval = 1;
        private DayOfWeek _weekStart = DayOfWeek.Monday;
        private int? _count;
        private DateOnly? _until;

        // 0 is DAILY, 1 WEEKLY, 2 MONTHLY, and 3 YEARLY.
        public int Unit { get; private set; }

        public DateOnly Start { get; private set; }

        public static Spec Next(Random random)
        {
            var spec = new Spec
            {
                Unit = random.Next(4),
                Start = new DateOnly(1996, 1, 1).AddDays(random.Next(4_000)),
                _interval = random.Next(1, 5),
                _weekStart = (DayOfWeek)random.Next(7),
            };
            if (random.Next(4) == 0)
            {
                Fill(random, spec._months, 12, signed: false);
            }

            if (spec.Unit == 3 && random.Next(4) == 0)
            {
                Fill(random, spec._weekNumbers, 53, signed: true);
            }

            if (spec.Unit == 3 && random.Next(4) == 0)
            {
                Fill(random, spec._yearDays, 366, signed: true);
            }

            if (spec.Unit != 1 && random.Next(3) == 0)
            {
                Fill(random, spec._monthDays, 31, signed: true);
            }

            if (random.Next(2) == 0)
            {
                bool ordinals = spec.Unit >= 2 && spec._weekNumbers.Count == 0;
                for (int i = random.Next(1, 6); i > 0; i--)
                {
                    int most = spec.Unit == 3 && spec._months.Count == 0 ? 53 : 5;
                    int ordinal = ordinals && random.Next(2) == 0 ? random.Next(1, most + 1) * (random.Next(2) == 0 ? 1 : -1) : 0;
                    spec._days.Add((ordinal, (DayOfWeek)random.Next(7)));
                }
            }

            bool byPart = spec._months.Count + spec._weekNumbers.Count + spec._yearDays.Count + spec._monthDays.Count + spec._days.Count > 0;
            if (byPart && random.Next(4) == 0)
            {
                Fill(random, spec._positions, random.Next(2) == 0 ? 3 : 30, signed: true);
            }

            switch (random.Next(3))
            {
                case 0:
                    spec._count = random.Next(1, 40);
                    break;
                case 1:
                    spec._until = spec.Start.AddDays(random.Next(2_000));
                    break;
                default:
                    break;
            }

            return spec;
        }

        public string Text()
        {
            var parts = new List<string> { "FREQ=" + ((string[])["DAILY", "WEEKLY", "MONTHLY", "YEARLY"])[Unit] };
            Add("BYSETPOS", _positions);
            Add("BYMONTH", _months);
            Add("BYWEEKNO", _weekNumbers);
            Add("BYYEARDAY", _yearDays);
            Add("BYMONTHDAY", _monthDays);
            if (_days.Count > 0)
            {
                parts.Add(
                    "BYDAY="
                        + string.Join(',', _days.Select(static day => (day.Ordinal == 0 ? string.Empty : $"{day.Ordinal}") + Weekdays[(int)day.Day]))
                );
            }

            parts.Add($"INTERVAL={_interval}");
            parts.Add("WKST=" + Weekdays[(int)_weekStart]);
            if (_count is not null)
            {
                parts.Add($"COUNT={_count}");
            }

            if (_until is DateOnly until)
            {
                parts.Add("UNTIL=" + until.ToString("yyyyMMdd", CultureInfo.InvariantCulture));
            }

            return string.Join(';', parts);

            void Add(string name, List<int> values)
            {
                if (values.Count > 0)
                {
                    parts.Add(name + "=" + string.Join(',', values));
                }
            }
        }

        // The dates from the start to a day.
        public List<DateOnly> Dates(DateOnly last)
        {
            var dates = new List<DateOnly>();
            DateOnly first = PeriodFirst(Start);
            for (int index = 0; first <= last; index++)
            {
                DateOnly next = NextPeriod(first);
                if (index % _interval == 0)
                {
                    var set = new List<DateOnly>();
                    for (DateOnly day = first; day < next; day = day.AddDays(1))
                    {
                        if (Matches(day))
                        {
                            set.Add(day);
                        }
                    }

                    for (int i = 0; i < set.Count; i++)
                    {
                        bool chosen = _positions.Count == 0 || _positions.Contains(i + 1) || _positions.Contains(i - set.Count);
                        bool ended = dates.Count == _count || set[i] > _until || set[i] > last;
                        if (chosen && !ended && set[i] >= Start)
                        {
                            dates.Add(set[i]);
                        }
                    }
                }

                first = next;
            }

            return dates;
        }

        private static void Fill(Random random, List<int> values, int most, bool signed)
        {
            for (int i = random.Next(1, Math.Min(most, 12)); i > 0; i--)
            {
                values.Add(random.Next(1, most + 1) * (signed && random.Next(2) == 0 ? -1 : 1));
            }
        }

        // The number of a day among the days of a time that a condition holds for, from the start and from the end.
        private static bool IsCounted(DateOnly day, DateOnly first, DateOnly next, Func<DateOnly, bool> counts, Predicate<int> wanted)
        {
            int before = 0;
            int after = 0;
            for (DateOnly each = first; each < next; each = each.AddDays(1))
            {
                if (counts(each))
                {
                    before += each <= day ? 1 : 0;
                    after += each >= day ? 1 : 0;
                }
            }

            return wanted(before) || wanted(-after);
        }

        private DateOnly PeriodFirst(DateOnly day)
        {
            while (!IsPeriodFirst(day))
            {
                day = day.AddDays(-1);
            }

            return day;
        }

        private DateOnly NextPeriod(DateOnly first)
        {
            first = first.AddDays(1);
            while (!IsPeriodFirst(first))
            {
                first = first.AddDays(1);
            }

            return first;
        }

        private bool IsPeriodFirst(DateOnly day) =>
            Unit switch
            {
                0 => true,
                1 => day.DayOfWeek == _weekStart,
                2 => day.Day == 1,
                _ => day.DayOfYear == 1,
            };

        private bool Matches(DateOnly day)
        {
            var month = new DateOnly(day.Year, day.Month, 1);
            var year = new DateOnly(day.Year, 1, 1);
            bool noDay = _days.Count + _monthDays.Count + _yearDays.Count == 0;
            if (_months.Count > 0 && !_months.Contains(day.Month))
            {
                return false;
            }

            if (_monthDays.Count > 0 && !IsCounted(day, month, month.AddMonths(1), static _ => true, _monthDays.Contains))
            {
                return false;
            }

            if (_yearDays.Count > 0 && !IsCounted(day, year, year.AddYears(1), static _ => true, _yearDays.Contains))
            {
                return false;
            }

            if (_weekNumbers.Count > 0)
            {
                // The weeks of a year are those whose fourth day is in it.
                DateOnly fourth = day;
                while (fourth.DayOfWeek != _weekStart)
                {
                    fourth = fourth.AddDays(-1);
                }

                fourth = fourth.AddDays(3);
                var weekYear = new DateOnly(fourth.Year, 1, 1);
                if (!IsCounted(fourth, weekYear, weekYear.AddYears(1), each => each.DayOfWeek == fourth.DayOfWeek, _weekNumbers.Contains))
                {
                    return false;
                }
            }

            if (_days.Count > 0)
            {
                bool inYear = Unit == 3 && _months.Count == 0;
                DateOnly first = inYear ? year : month;
                DateOnly next = inYear ? year.AddYears(1) : month.AddMonths(1);
                return _days.Exists(each =>
                    each.Day == day.DayOfWeek
                    && (each.Ordinal == 0 || IsCounted(day, first, next, other => other.DayOfWeek == each.Day, n => n == each.Ordinal))
                );
            }

            // The day left out is the start's.
            return !noDay
                || Unit switch
                {
                    0 => true,
                    1 => day.DayOfWeek == Start.DayOfWeek,
                    2 => day.Day == Start.Day,
                    _ when _weekNumbers.Count > 0 => day.DayOfWeek == Start.DayOfWeek,
                    _ => day.Day == Start.Day && (_months.Count > 0 || day.Month == Start.Month),
                };
        }
    }
}
