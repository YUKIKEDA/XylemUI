using XylemUI.RecordTextSwitches.Primitives;

namespace XylemUI.Primitives;

/// <summary>
/// The days a schedule shows, its selection, its hours, and the looks of its parts (design §13.1, "予定表"). A look of
/// <see langword="null"/> is the primitive's own: a text with no background.
/// </summary>
/// <typeparam name="TKey">The type of an appointment's key.</typeparam>
public sealed record ScheduleOptions<TKey>
    where TKey : notnull
{
    /// <summary>
    /// Gets the signal of the view, which the schedule reads; <see langword="null"/>, the default, shows the week.
    /// </summary>
    public Signal<ScheduleView>? View { get; init; }

    /// <summary>
    /// Gets the signal of a date in the days shown, written both ways: a view of a number of days starts at it, a week or a month holds it.
    /// <see langword="null"/>, the default, lets the schedule keep it, today at first.
    /// </summary>
    public Signal<DateOnly>? Date { get; init; }

    /// <summary>
    /// Gets the signal of the selected appointment, <see langword="null"/> for none, written both ways and compared by its key;
    /// <see langword="null"/>, the default, lets the schedule keep it. An appointment is selected as the focus comes to it, so the
    /// signal changes with every arrow key: an app that loads something for it should wait a moment first.
    /// </summary>
    public Signal<Appointment<TKey>?>? Selected { get; init; }

    /// <summary>
    /// Gets the first day of the week; <see langword="null"/>, the default, is the locale's (<see cref="LocaleData.FirstDayOfWeek"/>).
    /// </summary>
    public DayOfWeek? FirstDayOfWeek { get; init; }

    /// <summary>
    /// Gets a value indicating whether a month shows the number of each of its weeks; <see langword="false"/> by default.
    /// </summary>
    public bool ShowWeekNumbers { get; init; }

    /// <summary>
    /// Gets a value indicating whether a line shows the time it is now; <see langword="true"/> by default.
    /// </summary>
    public bool ShowNow { get; init; } = true;

    /// <summary>
    /// Gets the time at the top of the grid of the hours when the schedule opens; 6:00 by default. The days before and after keep
    /// the position the user scrolled to.
    /// </summary>
    public TimeOnly InitialTime { get; init; } = new(6, 0);

    /// <summary>
    /// Gets the minutes of a slot, which the keys move by and a press falls into: 5, 10, 15, 20, 30, the default, or 60.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is another number.</exception>
    public int SlotMinutes
    {
        get;
        init =>
            field = value is 5 or 10 or 15 or 20 or 30 or 60
                ? value
                : throw new ArgumentOutOfRangeException(nameof(SlotMinutes), value, "The slot of a schedule is 5, 10, 15, 20, 30, or 60 minutes.");
    } = 30;

    /// <summary>
    /// Gets the height of an hour, in logical pixels; 48 by default.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not a finite number above 0.</exception>
    public float HourHeight
    {
        get;
        init =>
            field =
                float.IsFinite(value) && value > 0
                    ? value
                    : throw new ArgumentOutOfRangeException(nameof(HourHeight), value, "The height of an hour is a finite number above 0.");
    } = 48;

    /// <summary>
    /// Gets what a drag that moved an appointment or changed its length asks as it is released: the app writes the change to its data
    /// and returns <see langword="null"/>, or returns why it does not, which shows next to the appointment. It runs on the UI thread
    /// and is not awaited: an app that saves slowly changes its data first, and changes it back when the save fails.
    /// <see langword="null"/>, the default, lets no appointment be dragged.
    /// </summary>
    /// <remarks>
    /// The standard editor of a theme's schedule asks it too, when it saves an appointment that it changed; why the app does not
    /// write the change then shows in the editor, which stays open. Without an <see cref="OpenEditor"/>, it lets Enter and a second
    /// press on an appointment that is not read only open that editor.
    /// </remarks>
    public Func<AppointmentChange<TKey>, string?>? Change { get; init; }

    /// <summary>
    /// Gets what the standard editor of a theme's schedule asks as it saves a new appointment: the app gives the draft a key, writes
    /// it to its data, and returns <see langword="null"/>, or returns why it does not, which shows in the editor, which stays open.
    /// The title may be empty. It runs on the UI thread and is not awaited. Without an <see cref="OpenEditor"/>, it lets Enter on a
    /// free time, a second press on it, and a drag over the times of the new appointment open the editor. <see langword="null"/>,
    /// the default, lets no appointment be made there.
    /// </summary>
    public Func<AppointmentDraft, string?>? Create { get; init; }

    /// <summary>
    /// Gets the categories the standard editor of a theme's schedule lets the user choose from, after the choice of none; empty, the
    /// default, leaves the choice out. An appointment whose category is none of them keeps it among the choices.
    /// </summary>
    public IReadOnlyList<AppointmentCategory> Categories { get; init; } = [];

    /// <summary>
    /// Gets what a drag asks each time it comes to other times: whether the appointment may go there. Where it may not, the target
    /// and the cursor show it, and a release puts the appointment back with no <see cref="Change"/>. <see langword="null"/>, the
    /// default, lets it go anywhere.
    /// </summary>
    public Func<AppointmentChange<TKey>, bool>? CanChange { get; init; }

    /// <summary>
    /// Gets what the Delete key asks for the appointment that has the focus: the app takes it out of its data and returns
    /// <see langword="null"/>, or returns why it does not, which shows next to the appointment. It runs on the UI thread and is not
    /// awaited. <see langword="null"/>, the default, lets no appointment be deleted.
    /// </summary>
    public Func<Appointment<TKey>, string?>? Delete { get; init; }

    /// <summary>
    /// Gets what opens the app's editor: for a new appointment, from Enter on a free time, a second press on it, or a drag over the
    /// times it is to have; and for an appointment, from Enter or a second press on it, one that is read only included. The app
    /// writes what the editor saves to its data. <see langword="null"/>, the default, opens the standard editor of a theme's schedule,
    /// for a new appointment with <see cref="Create"/> and for one there is with <see cref="Change"/>; a schedule of no theme has
    /// none, and opens nothing.
    /// </summary>
    /// <remarks>
    /// The code of the Fluent theme's standard editor stays in the NativeAOT binary of an app that sets this, about 1 MB in a small
    /// app, unless the app's project sets the property <c>XylemUIScheduleEditorSupport</c> to <c>false</c>. With nothing written, the
    /// standard editor is there and opens.
    /// </remarks>
    public Action<AppointmentRequest<TKey>>? OpenEditor { get; init; }

    /// <summary>
    /// Gets the content of an appointment's box; <see langword="null"/>, the default, is its title.
    /// </summary>
    public Func<AppointmentLook<TKey>, Element>? Appointment { get; init; }

    /// <summary>
    /// Gets the content of the head of a day's column, which a month does not have, from the day and whether it is today; <see langword="null"/>, the default, is
    /// the short date with its weekday.
    /// </summary>
    public Func<DateOnly, IReadOnlySignal<bool>, Element>? DayHeader { get; init; }

    /// <summary>
    /// Gets the content of an hour's label, whose top is at the hour; <see langword="null"/>, the default, is the time.
    /// </summary>
    public Func<TimeOnly, Element>? TimeLabel { get; init; }

    /// <summary>
    /// Gets what returns the people, the rooms, or the other things a timeline has a row for, in the order of their rows; it is called
    /// again when a signal it read changes. An appointment is in the row of each of its <see cref="Appointment{TKey}.Resources"/>, and
    /// one that names none of these is in a row over the others. <see langword="null"/>, the default, puts every appointment in one
    /// row with no names beside it. The other views do not read it.
    /// </summary>
    public Func<IReadOnlyList<ScheduleResource>>? Resources { get; init; }

    /// <summary>
    /// Gets the columns after the resources' names in a timeline, such as how many a room holds; none by default. They stay in place
    /// as the time scrolls, unless they leave it no room.
    /// </summary>
    public IReadOnlyList<ScheduleResourceColumn> ResourceColumns { get; init; } = [];

    /// <summary>
    /// Gets the width of the column of the resources' names in a timeline, in logical pixels; 160 by default.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not a finite number above 0.</exception>
    public float ResourceNameWidth
    {
        get;
        init => field = Above0(value, nameof(ResourceNameWidth), "The width of the names' column");
    } = 160;

    /// <summary>
    /// Gets the signal of the names of the folded groups of a timeline, written both ways; a name that no resource has is no mistake.
    /// <see langword="null"/>, the default, lets the schedule keep it, with every group open at first.
    /// </summary>
    public Signal<IReadOnlySet<string>>? CollapsedGroups { get; init; }

    /// <summary>
    /// Gets the least width of an hour in the timeline of a day or a week, in logical pixels; 60 by default. A view with more room
    /// makes the hours wider, to its end.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not a finite number above 0.</exception>
    public float TimelineHourWidth
    {
        get;
        init => field = Above0(value, nameof(TimelineHourWidth), "The width of an hour");
    } = 60;

    /// <summary>
    /// Gets the least width of a day in the timeline of a month, in logical pixels; 40 by default. A view with more room makes the
    /// days wider, to its end.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not a finite number above 0.</exception>
    public float TimelineDayWidth
    {
        get;
        init => field = Above0(value, nameof(TimelineDayWidth), "The width of a day");
    } = 40;

    /// <summary>
    /// Gets the most lines of appointments in a row of a timeline; those that overlap more are behind a button that shows them.
    /// <see langword="null"/>, the default, makes a row as tall as its appointments need.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is less than 1.</exception>
    public int? TimelineMaxStack
    {
        get;
        init =>
            field = value is null or >= 1
                ? value
                : throw new ArgumentOutOfRangeException(nameof(TimelineMaxStack), value, "A row of a timeline has 1 line or more.");
    }

    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "ScheduleOptions";
        }

        var text = RecordText.Begin("ScheduleOptions");
        return RecordText.End(text, PrintMembers(text));
    }

    private static float Above0(float value, string name, string what) =>
        float.IsFinite(value) && value > 0 ? value : throw new ArgumentOutOfRangeException(name, value, $"{what} is a finite number above 0.");
}
