namespace XylemUI.Primitives.Tests;

// The times a drag gives an appointment (row SC4, design §13.1, "予定表", "ドラッグ"): ScheduleDragMath with slots of 30 minutes, from
// Monday 2000-01-03, whose hours the tests write as numbers.
public sealed class ScheduleDragMathTests
{
    private static readonly DateOnly Monday = new(2000, 1, 3);

    /// <summary>
    /// A press resizes within 6 of an edge, and within a quarter of a short box, so that the middle half always moves; an edge
    /// where the box is cut off does not resize.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Boxes 12, 24, and 48 long.
    ///
    /// Steps:
    /// - Ask what a press holds at every half pixel; ask again for a box that shows neither end.
    ///
    /// Expected:
    /// - The start up to 3, 6, and 6; the end from 9, 18, and 42; the middle between. The middle everywhere for the last.
    /// </remarks>
    /// <param name="length">The box's length.</param>
    /// <param name="edge">The room of an edge.</param>
    [Theory]
    [InlineData(12, 3)]
    [InlineData(24, 6)]
    [InlineData(48, 6)]
    public void Grip_LeavesTheMiddleHalfToMove(float length, float edge)
    {
        for (float at = 0; at < length; at += 0.5f)
        {
            ScheduleGrip expected =
                at < edge ? ScheduleGrip.Start
                : at >= length - edge ? ScheduleGrip.End
                : ScheduleGrip.Whole;
            Assert.Equal(expected, ScheduleDragMath.GripAt(at, length, hasStart: true, hasEnd: true));
            Assert.Equal(ScheduleGrip.Whole, ScheduleDragMath.GripAt(at, length, hasStart: false, hasEnd: false));
        }
    }

    /// <summary>
    /// A drag in the grid of the hours moves or resizes by the distance between the two slots: the minutes past a slot stay, and an
    /// appointment gets no shorter than a slot.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An appointment of Monday from 9:10 to 10:40; for the last two rows, from 9:10 to 9:20, shorter than a slot.
    ///
    /// Steps:
    /// - Drag the part from a slot of Monday to a slot of another day.
    ///
    /// Expected:
    /// - The start and the end in minutes from Monday's midnight.
    /// </remarks>
    /// <param name="grip">What the drag holds: 0 the whole, 1 the start, 2 the end.</param>
    /// <param name="end">The end before, in minutes.</param>
    /// <param name="from">The slot of the press, in minutes.</param>
    /// <param name="day">The day of the target.</param>
    /// <param name="to">The slot of the target, in minutes.</param>
    /// <param name="newStart">The start after.</param>
    /// <param name="newEnd">The end after.</param>
    [Theory]
    [InlineData(0, 640, 570, 0, 600, 580, 670)]
    [InlineData(0, 640, 570, 2, 540, 3400, 3490)]
    [InlineData(0, 640, 570, -1, 570, -890, -800)]
    [InlineData(1, 640, 540, 0, 480, 490, 640)]
    [InlineData(1, 640, 540, 0, 900, 610, 640)]
    [InlineData(2, 640, 630, 0, 690, 550, 700)]
    [InlineData(2, 640, 630, 0, 60, 550, 580)]
    [InlineData(1, 560, 540, 0, 600, 550, 560)]
    [InlineData(2, 560, 540, 0, 570, 550, 590)]
    public void Hours_ChangeByTheDistance(int grip, int end, int from, int day, int to, int newStart, int newEnd)
    {
        Appointment<string> before = Minutes(550, end);

        Appointment<string> after = ScheduleDragMath.Apply(before, (ScheduleGrip)grip, Slot(0, from), Slot(day, to), 30);

        Assert.Equal(before with { Start = Minutes(newStart, 0).Start, End = Minutes(0, newEnd).End }, after);
    }

    /// <summary>
    /// A bar moves and resizes by days, and gets no shorter than a day; the hours of one of 24 hours or more stay.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An all-day appointment of Monday and Tuesday; one from Monday 18:00 to Wednesday 12:00.
    ///
    /// Steps:
    /// - Move each a day on; bring the end of each 5 days back and its start 5 days on; take its end a day on.
    ///
    /// Expected:
    /// - The all-day one covers Tuesday and Wednesday, Monday, Tuesday, and Monday to Wednesday. The other starts and ends a day
    ///   later, ends on Tuesday 18:00, starts on Tuesday 12:00, and ends on Thursday 12:00.
    /// </remarks>
    [Fact]
    public void Bars_ChangeByDays()
    {
        Appointment<string> all = Minutes(0, 2 * 1440) with { AllDay = true };
        Appointment<string> trip = Minutes(18 * 60, (2 * 1440) + (12 * 60));

        (int, int)[] Of(Appointment<string> before) =>
            [
                Read(ScheduleDragMath.Apply(before, ScheduleGrip.Whole, Day(0), Day(1), 30)),
                Read(ScheduleDragMath.Apply(before, ScheduleGrip.End, Day(1), Day(-4), 30)),
                Read(ScheduleDragMath.Apply(before, ScheduleGrip.Start, Day(0), Day(5), 30)),
                Read(ScheduleDragMath.Apply(before, ScheduleGrip.End, Day(1), Day(2), 30)),
            ];

        Assert.Equal([(24, 72), (0, 24), (24, 48), (0, 72)], Of(all));
        Assert.Equal([(42, 84), (18, 42), (36, 60), (18, 84)], Of(trip));
    }

    /// <summary>
    /// From the grid of the hours to the all-day row an appointment takes the whole day; back, it takes an hour, and one of 24 hours
    /// or more keeps its length.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An appointment of Monday 9:10 to 10:40, an all-day one of three days, and one of Monday 18:00 to Wednesday 12:00.
    ///
    /// Steps:
    /// - Drag the first to Tuesday of the row, and the others to Tuesday 13:00.
    ///
    /// Expected:
    /// - All of Tuesday; Tuesday 13:00 to 14:00, no longer all-day; and 42 hours from Tuesday 13:00.
    /// </remarks>
    [Fact]
    public void Rows_ChangeBetweenHoursAndDays()
    {
        Appointment<string> whole = ScheduleDragMath.Apply(Minutes(550, 640), ScheduleGrip.Whole, Slot(0, 540), Day(1), 30);
        Appointment<string> hour = ScheduleDragMath.Apply(Minutes(0, 3 * 1440) with { AllDay = true }, ScheduleGrip.Whole, Day(2), Slot(1, 780), 30);
        Appointment<string> trip = ScheduleDragMath.Apply(Minutes(1080, 3600), ScheduleGrip.Whole, Day(0), Slot(1, 780), 30);

        Assert.Equal((true, (24, 48)), (whole.AllDay, Read(whole)));
        Assert.Equal((false, (37, 38)), (hour.AllDay, Read(hour)));
        Assert.Equal((false, (37, 79)), (trip.AllDay, Read(trip)));
    }

    /// <summary>
    /// A drag that changes nothing, or that would leave the calendar, gives back the appointment itself.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An appointment of the first day of <see cref="DateTime"/> and one of its last.
    ///
    /// Steps:
    /// - Drag the first to its own slot and an hour up from its 0:30, and the last to 23:30.
    ///
    /// Expected:
    /// - The same instances.
    /// </remarks>
    [Fact]
    public void NoChange_GivesTheAppointmentBack()
    {
        DateOnly first = DateOnly.MinValue;
        DateOnly last = DateOnly.MaxValue;
        var early = new Appointment<string>("a", "a", DateTime.MinValue.AddMinutes(30), DateTime.MinValue.AddHours(2));
        var late = new Appointment<string>("b", "b", last.ToDateTime(new TimeOnly(9, 0)), last.ToDateTime(new TimeOnly(10, 0)));

        Assert.Same(early, ScheduleDragMath.Apply(early, ScheduleGrip.Whole, new(first, 60), new(first, 60), 30));
        Assert.Same(early, ScheduleDragMath.Apply(early, ScheduleGrip.Whole, new(first, 60), new(first, 0), 30));
        Assert.Same(late, ScheduleDragMath.Apply(late, ScheduleGrip.Whole, new(last, 540), new(last, 1410), 30));
    }

    /// <summary>
    /// A drag to another row of a timeline gives the appointment that row's resource in place of the one it was held in, and the others
    /// stay; the row of nobody's takes the one held away, and gives one of nobody's to the row it goes to, after the keys no row has.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A meeting of t (Tanaka) and s (Sato), held in t's row; one of nobody's; one of x and y, keys no row has, held in nobody's
    ///   row.
    ///
    /// Steps:
    /// - Drop the meeting on the rows of u (Suzuki), s, nobody, and t; drop the others on u's row and on nobody's.
    ///
    /// Expected:
    /// - u and s; the same list for s's row and t's; s alone; u alone for the one of nobody; x, y, and u for the one of x and y; the
    ///   same lists on nobody's row.
    /// </remarks>
    [Fact]
    public void Resources_GiveWayToTheRowDroppedOn()
    {
        string[] meeting = ["t", "s"];
        string[] nobody = [];
        string[] unknown = ["x", "y"];

        Assert.Equal(["u", "s"], ScheduleDragMath.ResourcesAfter(meeting, "t", "u"));
        Assert.Same(meeting, ScheduleDragMath.ResourcesAfter(meeting, "t", "s"));
        Assert.Equal(["s"], ScheduleDragMath.ResourcesAfter(meeting, "t", null));
        Assert.Same(meeting, ScheduleDragMath.ResourcesAfter(meeting, "t", "t"));
        Assert.Equal(["u"], ScheduleDragMath.ResourcesAfter(nobody, null, "u"));
        Assert.Equal(["x", "y", "u"], ScheduleDragMath.ResourcesAfter(unknown, null, "u"));
        Assert.Same(nobody, ScheduleDragMath.ResourcesAfter(nobody, null, null));
        Assert.Same(unknown, ScheduleDragMath.ResourcesAfter(unknown, null, null));
    }

    private static ScheduleCell Slot(int day, int minute) => new(Monday.AddDays(day), minute);

    private static ScheduleCell Day(int day) => new(Monday.AddDays(day), -1);

    private static Appointment<string> Minutes(int start, int end)
    {
        DateTime midnight = Monday.ToDateTime(TimeOnly.MinValue);
        return new Appointment<string>("a", "a", midnight.AddMinutes(start), midnight.AddMinutes(end));
    }

    // The hours of the start and the end from Monday's midnight.
    private static (int Start, int End) Read(Appointment<string> appointment)
    {
        DateTime midnight = Monday.ToDateTime(TimeOnly.MinValue);
        return ((int)(appointment.Start - midnight).TotalHours, (int)(appointment.End - midnight).TotalHours);
    }
}
