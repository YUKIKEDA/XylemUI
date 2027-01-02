using XylemUI;
using XylemUI.Primitives;
using XylemUI.Theme.Fluent;
using static XylemUI.Elements;

namespace Schedule;

/// <summary>
/// The app of row SC2's schedule, whose bar also has the week of two rooms as row SC8's timeline and as row SC11's columns: the week of Monday 2000-01-03, a
/// fixed one so that what a screen reader reads of it can be compared with the texts.
/// </summary>
public static class ScheduleApp
{
    private static readonly DateTime Monday = new(2000, 1, 3);
    private static readonly AppointmentCategory Work = new("Work", Color.FromRgb(0x0F6CBD));
    private static readonly AppointmentCategory Home = new("Home", Color.FromRgb(0x107C10));

    private static readonly ScheduleStyle Style = new()
    {
        Views =
        [
            ScheduleView.Days(1),
            ScheduleView.WorkWeek,
            ScheduleView.Week,
            ScheduleView.Month,
            ScheduleView.TimelineWeek,
            ScheduleView.ResourceWeek,
        ],
    };

    private static readonly ScheduleResource[] Rooms = [new("1", "Room 1"), new("2", "Room 2")];

    /// <summary>
    /// Makes the root: the schedule in the whole window.
    /// </summary>
    /// <param name="count">How many appointments the week has, spread over its days; 0 for the sample's own.</param>
    /// <returns>The schedule.</returns>
    public static Element Root(int count = 0)
    {
        ScheduleData data = count > 0 ? new ScheduleData(Many(count), []) : Few();
        return Column(
                Fluent
                    .Schedule(
                        data.InRange,
                        new ScheduleOptions<string>
                        {
                            Date = Signal.Create(DateOnly.FromDateTime(Monday)),
                            FirstDayOfWeek = DayOfWeek.Sunday,
                            Change = change => data.Change(change.Before, change.After),
                            Create = data.Create,
                            Delete = appointment => data.Change(appointment, null),
                            Series = data.SeriesOf,
                            ChangeSeries = data.ChangeSeries,
                            Resources = static () => Rooms,
                            ResourceLayout = ScheduleResourceLayout.ResourcesFirst,
                            ResourceColumns = [new ScheduleResourceColumn("Seats", static room => room.Key == "1" ? "8" : "20")],
                            Categories = [Work, Home],
                        },
                        Style
                    )
                    .FlexGrow(1)
                    .FlexBasis(0)
            )
            .HeightFraction(1);
    }

    // Review is every Monday from the one before the week shown, but for the Monday after it, when it is at 14:00. Club is on two days of
    // each month, which the fields of the editor cannot show.
    private static ScheduleData Few()
    {
        DateTime first = Monday.AddDays(-7);
        DateTime moved = Monday.AddDays(7);
        return new ScheduleData(
            [
                new("dentist", "Dentist", Monday.AddHours(14), Monday.AddHours(15)) { Category = Home, Resources = ["1"] },
                new("lunch", "Lunch", Monday.AddHours(36), Monday.AddHours(37)) { Resources = ["2"] },
                new("offsite", "Offsite", Monday.AddHours(106), Monday.AddHours(107)) { Resources = ["1", "2"] },
                new("design", "Design", Monday.AddHours(36.5), Monday.AddHours(38)) { Category = Work },
            ],
            [
                new(
                    "review",
                    new AppointmentDraft("Review", first.AddHours(9), first.AddHours(10), AllDay: false, Work)
                    {
                        Recurrence = new(RecurrenceFrequency.Weekly) { DaysOfWeek = [DayOfWeek.Monday] },
                    },
                    new Dictionary<DateOnly, Appointment<string>?>
                    {
                        [DateOnly.FromDateTime(moved)] = new("review 2000-01-10", "Review", moved.AddHours(14), moved.AddHours(15))
                        {
                            Category = Work,
                            Repeats = true,
                            Resources = ["1"],
                        },
                    },
                    Resources: ["1"]
                ),
                new(
                    "club",
                    new AppointmentDraft("Club", Monday.AddHours(88), Monday.AddHours(89), AllDay: false, Home)
                    {
                        Recurrence = RecurrenceRule.Parse("FREQ=MONTHLY;BYMONTHDAY=6,20"),
                    },
                    new Dictionary<DateOnly, Appointment<string>?>(),
                    Resources: []
                ),
            ]
        );
    }

    // An hour each, at every half hour from 0:00 to 22:00 in turn, over the seven days.
    private static IReadOnlyList<Appointment<string>> Many(int count) =>
        [
            .. Enumerable
                .Range(0, count)
                .Select(i =>
                {
                    DateTime start = Monday.AddDays((i % 7) - 1).AddMinutes(((i / 7) % 45) * 30);
                    return new Appointment<string>($"appointment-{i}", $"Appointment {i}", start, start.AddHours(1));
                }),
        ];
}
