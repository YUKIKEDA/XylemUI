using System.Diagnostics;
using XylemUI.Primitives;

namespace XylemUI.E2E;

// The time of the dates of recurrence rules (row SC7, design §13.1, "予定表の繰り返し", "測ること"), with no window. An app calls
// RecurrenceRule.GetDates for each of its rules when the schedule's range or its data changes. 500 rules, 100 of each of: every day,
// every second week on Monday and Wednesday, the 15th of each month, the second Tuesday of each month, and a date of each year. They
// are asked for one week and for six weeks from 2026-01-05, with starts 1 year and 20 years before, once with no end and once with a
// count that the range does not reach, which walks from the start. Then one rule alone: every day with no end over one month, started
// 1 year, 20 years, and 2,000 years before. Each case runs unmeasured first, then 15 batches; the report gives the microseconds of one
// pass over the rules (the median, least, and most of the batches), the bytes of a pass, and the dates of a pass, which is checked in
// each batch so that no call is optimized away.
internal static class RecurrenceCost
{
    private const int Batches = 15;

    public static int Run(int passes)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(passes);
        using var report = new Report("recurrence");
        report.Number("passes", passes);
        report.Number("batches", Batches);
        var monday = new DateOnly(2026, 1, 5);
        foreach (int weeks in (int[])[1, 6])
        {
            var range = new DateRange(monday, monday.AddDays((7 * weeks) - 1));
            foreach (int years in (int[])[1, 20])
            {
                Measure(report, $"rules500_{weeks}w_{years}y_endless", Rules(RecurrenceEnd.Never), monday.AddYears(-years), range, passes);
                Measure(report, $"rules500_{weeks}w_{years}y_count", Rules(RecurrenceEnd.After(1_000_000)), monday.AddYears(-years), range, passes);
            }
        }

        RecurrenceRule[] daily = [new RecurrenceRule(RecurrenceFrequency.Daily)];
        var month = new DateRange(new DateOnly(2026, 1, 1), new DateOnly(2026, 1, 31));
        foreach (int years in (int[])[1, 20, 2_000])
        {
            Measure(report, $"daily_month_{years}y", daily, month.Start.AddYears(-years), month, passes * 500);
        }

        return 0;
    }

    private static RecurrenceRule[] Rules(RecurrenceEnd end)
    {
        var rules = new RecurrenceRule[500];
        for (int i = 0; i < rules.Length; i++)
        {
            rules[i] = (i % 5) switch
            {
                0 => new RecurrenceRule(RecurrenceFrequency.Daily) { End = end },
                1 => new RecurrenceRule(RecurrenceFrequency.Weekly)
                {
                    Interval = 2,
                    DaysOfWeek = [DayOfWeek.Monday, DayOfWeek.Wednesday],
                    End = end,
                },
                2 => new RecurrenceRule(RecurrenceFrequency.Monthly) { DayOfMonth = 15, End = end },
                3 => new RecurrenceRule(RecurrenceFrequency.Monthly)
                {
                    Week = RecurrenceWeek.Second,
                    DaysOfWeek = [DayOfWeek.Tuesday],
                    End = end,
                },
                _ => new RecurrenceRule(RecurrenceFrequency.Yearly)
                {
                    Month = 1 + ((i / 5) % 12),
                    DayOfMonth = 10,
                    End = end,
                },
            };
        }

        return rules;
    }

    private static void Measure(Report report, string name, RecurrenceRule[] rules, DateOnly start, DateRange range, int passes)
    {
        long expected = Pass(rules, start, range, Math.Max(passes / 5, 1)) / Math.Max(passes / 5, 1);
        if (expected == 0)
        {
            throw new InvalidOperationException($"The rules of {name} have no date in the range.");
        }

        var microseconds = new double[Batches];
        long frequency = Stopwatch.Frequency;
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < Batches; i++)
        {
            long begin = Stopwatch.GetTimestamp();
            long found = Pass(rules, start, range, passes);
            microseconds[i] = (Stopwatch.GetTimestamp() - begin) * 1e6 / frequency / passes;
            if (found != expected * passes)
            {
                throw new InvalidOperationException($"A batch of {name} found another number of dates than the first.");
            }
        }

        long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
        Array.Sort(microseconds);
        report.Number($"{name}_us_p50", microseconds[Batches / 2]);
        report.Number($"{name}_us_min", microseconds[0]);
        report.Number($"{name}_us_max", microseconds[^1]);
        report.Number($"{name}_bytes", (double)bytes / Batches / passes);
        report.Number($"{name}_dates", expected);
    }

    private static long Pass(RecurrenceRule[] rules, DateOnly start, DateRange range, int passes)
    {
        long found = 0;
        for (int i = 0; i < passes; i++)
        {
            foreach (RecurrenceRule rule in rules)
            {
                found += rule.GetDates(start, range).Count;
            }
        }

        return found;
    }
}
