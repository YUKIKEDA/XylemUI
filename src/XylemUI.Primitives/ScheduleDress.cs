namespace XylemUI.Primitives;

/// <summary>
/// What a theme gives a schedule besides its options: the sizes of its parts, and the nodes it lays its look on.
/// </summary>
/// <param name="part">Takes each part's node once it is made; <see langword="null"/> for none.</param>
/// <param name="axisWidth">The width of the column of the hours' labels.</param>
/// <param name="allDayHeight">The height of a line of the all-day row.</param>
/// <param name="more">Makes the content of the button that opens the appointments the all-day row has no room for, from its text;
/// <see langword="null"/> for the text alone.</param>
/// <param name="popup">Makes the surface of the popup of those appointments around its content; <see langword="null"/> for none.</param>
/// <param name="monthDay">Makes the number of a day of a month from the day, whether it is today, and whether it is outside the
/// month; <see langword="null"/> for the number alone.</param>
/// <param name="dayHeight">The height of a day's number in a month, over its lines.</param>
/// <param name="lineHeight">The height of a line of a day of a month.</param>
/// <param name="weekWidth">The width of the column of the weeks' numbers of a month.</param>
/// <param name="target">Takes the box that shows where a dragged appointment would go, and whether the app refuses that place;
/// <see langword="null"/> for none.</param>
/// <param name="timesFrom">The height from which the look of an appointment shows its times, in logical pixels: a drag's target of
/// less has them next to it.</param>
/// <param name="editor">Opens the theme's standard editor, which a schedule without the app's own opens; <see langword="null"/> for
/// none.</param>
/// <param name="scope">The look of the choices in the dialog that asks which occurrences a change applies to;
/// <see langword="null"/> for a radio with no look.</param>
/// <param name="reusesLooks">Whether the look of an appointment is the theme's own, which holds nothing of the appointment it was made
/// for: its box may then show another one, and a timeline keeps its title at the visible start of the box.</param>
/// <param name="laneHeight">The height of a line of a timeline's row, with the gap under it.</param>
/// <param name="laneGap">The gap after and under an appointment of a timeline.</param>
/// <param name="rowPadding">The space over the first line of a timeline's row and under the last.</param>
/// <param name="dayHeadHeight">The height of the days' heads over a timeline.</param>
/// <param name="hourHeadHeight">The height of the hours' labels over a timeline.</param>
/// <param name="busyHeight">The height of the band of a time that a folded group has an appointment in.</param>
/// <param name="timelineLines">Takes the box under a timeline's rows, whose start is at the start of a day, with the width of a day
/// and whether the days have hours, to draw the lines of the times on; <see langword="null"/> for none.</param>
/// <param name="group">Makes the heading of a group from its name, the number of its rows, and whether it is folded;
/// <see langword="null"/> for the two texts alone.</param>
/// <param name="resourceHeadHeight">The height of the head of a resource's column with the name alone, and of a group's.</param>
/// <param name="resourceDetailHeight">How much taller the head is with the texts of the resource's columns.</param>
/// <param name="resourceEdge">Takes a column of a resource, or a head over some, and whether it is the first of its day, or of its
/// resource with the resources first, where there is more than one day; <see langword="null"/> for none.</param>
/// <param name="resourceDay">Takes the head of a day over columns of resources, and whether it is today;
/// <see langword="null"/> for none.</param>
internal sealed class ScheduleDress(
    Action<Element, SchedulePart>? part = null,
    float axisWidth = 64,
    float allDayHeight = 24,
    Func<Element, Element>? more = null,
    Func<Element, Element>? popup = null,
    Func<IReadOnlySignal<DateOnly>, IReadOnlySignal<bool>, IReadOnlySignal<bool>, Element>? monthDay = null,
    float dayHeight = 24,
    float lineHeight = 20,
    float weekWidth = 40,
    Action<Element, IReadOnlySignal<bool>>? target = null,
    float timesFrom = float.PositiveInfinity,
    Action<AppointmentEditing>? editor = null,
    ScheduleScopeLook? scope = null,
    bool reusesLooks = false,
    float laneHeight = 28,
    float laneGap = 2,
    float rowPadding = 4,
    float dayHeadHeight = 24,
    float hourHeadHeight = 24,
    float busyHeight = 6,
    Action<Element, IReadOnlySignal<(float DayWidth, bool HasHours)>>? timelineLines = null,
    Func<Element, Element, IReadOnlySignal<bool>, Element>? group = null,
    float resourceHeadHeight = 24,
    float resourceDetailHeight = 16,
    Action<Element, IReadOnlySignal<bool>>? resourceEdge = null,
    Action<Element, IReadOnlySignal<bool>>? resourceDay = null
)
{
    /// <summary>
    /// Gets what takes each part's node.
    /// </summary>
    public Action<Element, SchedulePart>? Part { get; } = part;

    /// <summary>
    /// Gets the width of the column of the hours' labels.
    /// </summary>
    public float AxisWidth { get; } = axisWidth;

    /// <summary>
    /// Gets the height of a line of the all-day row.
    /// </summary>
    public float AllDayHeight { get; } = allDayHeight;

    /// <summary>
    /// Gets what makes the content of the button of the appointments not shown.
    /// </summary>
    public Func<Element, Element>? More { get; } = more;

    /// <summary>
    /// Gets what makes the surface of the popup.
    /// </summary>
    public Func<Element, Element>? Popup { get; } = popup;

    /// <summary>
    /// Gets what makes the number of a day of a month.
    /// </summary>
    public Func<IReadOnlySignal<DateOnly>, IReadOnlySignal<bool>, IReadOnlySignal<bool>, Element>? MonthDay { get; } = monthDay;

    /// <summary>
    /// Gets the height of a day's number in a month.
    /// </summary>
    public float DayHeight { get; } = dayHeight;

    /// <summary>
    /// Gets the height of a line of a day of a month.
    /// </summary>
    public float LineHeight { get; } = lineHeight;

    /// <summary>
    /// Gets the width of the column of the weeks' numbers.
    /// </summary>
    public float WeekWidth { get; } = weekWidth;

    /// <summary>
    /// Gets what takes the box of a drag's target.
    /// </summary>
    public Action<Element, IReadOnlySignal<bool>>? Target { get; } = target;

    /// <summary>
    /// Gets the height from which the look of an appointment shows its times.
    /// </summary>
    public float TimesFrom { get; } = timesFrom;

    /// <summary>
    /// Gets what opens the theme's standard editor.
    /// </summary>
    public Action<AppointmentEditing>? Editor { get; } = editor;

    /// <summary>
    /// Gets the look of the choices of the occurrences a change applies to.
    /// </summary>
    public ScheduleScopeLook? Scope { get; } = scope;

    /// <summary>
    /// Gets a value indicating whether the look of an appointment may show another one.
    /// </summary>
    public bool ReusesLooks { get; } = reusesLooks;

    /// <summary>
    /// Gets the height of a line of a timeline's row, with the gap under it.
    /// </summary>
    public float LaneHeight { get; } = laneHeight;

    /// <summary>
    /// Gets the gap after and under an appointment of a timeline.
    /// </summary>
    public float LaneGap { get; } = laneGap;

    /// <summary>
    /// Gets the space over the first line of a timeline's row and under the last.
    /// </summary>
    public float RowPadding { get; } = rowPadding;

    /// <summary>
    /// Gets the height of the days' heads over a timeline.
    /// </summary>
    public float DayHeadHeight { get; } = dayHeadHeight;

    /// <summary>
    /// Gets the height of the hours' labels over a timeline.
    /// </summary>
    public float HourHeadHeight { get; } = hourHeadHeight;

    /// <summary>
    /// Gets the height of the band of a time that a folded group has an appointment in.
    /// </summary>
    public float BusyHeight { get; } = busyHeight;

    /// <summary>
    /// Gets what takes the box the lines of a timeline's times are drawn on.
    /// </summary>
    public Action<Element, IReadOnlySignal<(float DayWidth, bool HasHours)>>? TimelineLines { get; } = timelineLines;

    /// <summary>
    /// Gets what makes the heading of a group of a timeline.
    /// </summary>
    public Func<Element, Element, IReadOnlySignal<bool>, Element>? Group { get; } = group;

    /// <summary>Gets the height of the head of a resource's column with the name alone, and of the head of a group.</summary>
    public float ResourceHeadHeight { get; } = resourceHeadHeight;

    /// <summary>Gets how much taller the head is with the texts of the resource's columns.</summary>
    public float ResourceDetailHeight { get; } = resourceDetailHeight;

    /// <summary>Gets what takes a column of a resource, or a head over some, and whether a day or a resource starts anew at it.</summary>
    public Action<Element, IReadOnlySignal<bool>>? ResourceEdge { get; } = resourceEdge;

    /// <summary>Gets what takes the head of a day over columns of resources, and whether it is today.</summary>
    public Action<Element, IReadOnlySignal<bool>>? ResourceDay { get; } = resourceDay;
}
