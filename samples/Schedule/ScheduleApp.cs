using XylemUI;
using XylemUI.Primitives;
using XylemUI.Theme.Fluent;
using static XylemUI.Elements;

namespace Schedule;

/// <summary>
/// The app of row SC2's schedule: the week of Monday 2000-01-03, a fixed one so that what a screen reader reads of it can be compared
/// with the texts.
/// </summary>
public static class ScheduleApp
{
    private static readonly DateTime Monday = new(2000, 1, 3);

    /// <summary>
    /// Makes the root: the schedule in the whole window.
    /// </summary>
    /// <param name="count">How many appointments the week has, spread over its days; 0 for the sample's own.</param>
    /// <returns>The schedule.</returns>
    public static Element Root(int count = 0)
    {
        Signal<IReadOnlyList<Appointment<int>>> appointments = Signal.Create(count > 0 ? Many(count) : Few());
        return Column(
                Fluent
                    .Schedule(
                        range => InRange(appointments.Get(), range),
                        new ScheduleOptions<int>
                        {
                            Date = Signal.Create(DateOnly.FromDateTime(Monday)),
                            FirstDayOfWeek = DayOfWeek.Sunday,
                            Change = change =>
                            {
                                appointments.Set([.. appointments.Get().Select(one => one.Key == change.After.Key ? change.After : one)]);
                                return null;
                            },
                        }
                    )
                    .FlexGrow(1)
                    .FlexBasis(0)
            )
            .HeightFraction(1);
    }

    private static IReadOnlyList<Appointment<int>> InRange(IReadOnlyList<Appointment<int>> all, DateRange range) =>
        [
            .. all.Where(one =>
                DateOnly.FromDateTime(one.Start) <= range.End && (DateOnly.FromDateTime(one.End) >= range.Start || one.Start == one.End)
            ),
        ];

    private static IReadOnlyList<Appointment<int>> Few()
    {
        var work = new AppointmentCategory("Work", Color.FromRgb(0x0F6CBD));
        var home = new AppointmentCategory("Home", Color.FromRgb(0x107C10));
        return
        [
            new(1, "Review", Monday.AddHours(9), Monday.AddHours(10)) { Category = work, Repeats = true },
            new(2, "Dentist", Monday.AddHours(14), Monday.AddHours(15)) { Category = home },
            new(3, "Lunch", Monday.AddHours(36), Monday.AddHours(37)),
            new(4, "Design", Monday.AddHours(36.5), Monday.AddHours(38)) { Category = work },
        ];
    }

    // An hour each, at every half hour from 0:00 to 22:00 in turn, over the seven days.
    private static IReadOnlyList<Appointment<int>> Many(int count) =>
        [
            .. Enumerable
                .Range(0, count)
                .Select(i =>
                {
                    DateTime start = Monday.AddDays((i % 7) - 1).AddMinutes(((i / 7) % 45) * 30);
                    return new Appointment<int>(i, $"Appointment {i}", start, start.AddHours(1));
                }),
        ];
}
