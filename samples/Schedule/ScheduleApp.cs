using XylemUI;
using XylemUI.Primitives;
using XylemUI.Theme.Fluent;
using static XylemUI.Elements;

namespace Schedule;

/// <summary>
/// The app of row SC2's schedule, whose bar also has row SC8's timeline of the week of two rooms: the week of Monday 2000-01-03, a fixed one so that what a screen reader reads of it can be compared
/// with the texts.
/// </summary>
public static class ScheduleApp
{
    private static readonly DateTime Monday = new(2000, 1, 3);
    private static readonly AppointmentCategory Work = new("Work", Color.FromRgb(0x0F6CBD));
    private static readonly AppointmentCategory Home = new("Home", Color.FromRgb(0x107C10));

    private static readonly ScheduleStyle Style = new()
    {
        Views = [ScheduleView.Days(1), ScheduleView.WorkWeek, ScheduleView.Week, ScheduleView.Month, ScheduleView.TimelineWeek],
    };

    private static readonly ScheduleResource[] Rooms = [new("1", "Room 1"), new("2", "Room 2")];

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
                            Resources = static () => Rooms,
                            ResourceColumns = [new ScheduleResourceColumn("Seats", static room => room.Key == "1" ? "8" : "20")],
                            Create = draft =>
                            {
                                IReadOnlyList<Appointment<int>> all = appointments.Get();
                                int key = all.Count == 0 ? 1 : all.Max(static one => one.Key) + 1;
                                var made = new Appointment<int>(key, draft.Title, draft.Start, draft.End)
                                {
                                    AllDay = draft.AllDay,
                                    Category = draft.Category,
                                };
                                appointments.Set([.. all, made]);
                                return null;
                            },
                            Delete = deleted =>
                            {
                                appointments.Set([.. appointments.Get().Where(one => one.Key != deleted.Key)]);
                                return null;
                            },
                            Categories = [Work, Home],
                        },
                        Style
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
        return
        [
            new(1, "Review", Monday.AddHours(9), Monday.AddHours(10))
            {
                Category = Work,
                Repeats = true,
                Resources = ["1"],
            },
            new(2, "Dentist", Monday.AddHours(14), Monday.AddHours(15)) { Category = Home, Resources = ["1"] },
            new(3, "Lunch", Monday.AddHours(36), Monday.AddHours(37)) { Resources = ["2"] },
            new(4, "Design", Monday.AddHours(36.5), Monday.AddHours(38)) { Category = Work },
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
