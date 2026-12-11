using XylemUI.RecordTextSwitches.Primitives;

namespace XylemUI.Primitives;

/// <summary>
/// The dates a calendar lets the user choose, the month it shows, its weeks, and the looks of its cells and buttons (design §13.1,
/// "The date and time group", "Calendar"). A look of <see langword="null"/> is the primitive's own: a text with no background.
/// </summary>
public sealed record CalendarOptions
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "CalendarOptions";
        }

        var text = RecordText.Begin("CalendarOptions");
        return RecordText.End(text, PrintMembers(text));
    }

    /// <summary>
    /// Gets the least date the user can choose; <see langword="null"/>, the default, is the date 100 years before today.
    /// </summary>
    public DateOnly? Min { get; init; }

    /// <summary>
    /// Gets the greatest date the user can choose; <see langword="null"/>, the default, is the date 100 years after today.
    /// </summary>
    public DateOnly? Max { get; init; }

    /// <summary>
    /// Gets which days cannot be chosen: a day the function returns <see langword="true"/> for is disabled. It still takes the
    /// focus, and a range over it is refused. <see langword="null"/>, the default, disables none. The calendar calls it on the UI
    /// thread, and draws its days again when a signal the function read changes.
    /// </summary>
    public Func<DateOnly, bool>? DayDisabled { get; init; }

    /// <summary>
    /// Gets the signal of the month shown, written both ways: the calendar writes the first day of the month it shows, and reads
    /// only the year and the month of a date the app writes. A month before <see cref="Min"/> or after <see cref="Max"/> shows the
    /// nearer end's. <see langword="null"/>, the default, lets the calendar keep it: first the month of the date chosen (the start
    /// of a range, the earliest of many days), else of today.
    /// </summary>
    public Signal<DateOnly>? DisplayMonth { get; init; }

    /// <summary>
    /// Gets the first day of the week; <see langword="null"/>, the default, is the locale's (<see cref="LocaleData.FirstDayOfWeek"/>).
    /// </summary>
    public DayOfWeek? FirstDayOfWeek { get; init; }

    /// <summary>
    /// Gets a value indicating whether a column of the weeks' numbers, as the locale counts them
    /// (<see cref="LocaleData.WeekOfYear"/>), stands before the days.
    /// </summary>
    public bool ShowWeekNumbers { get; init; }

    /// <summary>
    /// Gets the number of months shown side by side in the month view, from 1, the default, to 3.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is less than 1 or more than 3.</exception>
    public int MonthCount
    {
        get;
        init =>
            field = value is >= 1 and <= 3
                ? value
                : throw new ArgumentOutOfRangeException(nameof(MonthCount), value, "The MonthCount of a calendar is from 1 to 3.");
    } = 1;

    /// <summary>
    /// Gets the content of a day's cell from its date and its state; <see langword="null"/>, the default, is the number of the day.
    /// The calendar makes the content again when the day or its state changes, and makes the cell itself take the focus and the
    /// press.
    /// </summary>
    public Func<DateOnly, CalendarDayState, Element>? Day { get; init; }

    /// <summary>
    /// Gets the content of a cell of the year view (a month, from its first day) and of the decade view (a year, from its first
    /// day); <see langword="null"/>, the default, is the abbreviated name of the month or the number of the year.
    /// </summary>
    public Func<CalendarView, DateOnly, CalendarDayState, Element>? PeriodCell { get; init; }

    /// <summary>
    /// Gets the look of a button of the head: given the content the calendar made (the title's text, or an arrow's), it returns a
    /// node that holds it, which the calendar makes take the focus and the press; <see langword="null"/>, the default, is a box that
    /// holds the content.
    /// </summary>
    public Func<CalendarButton, Element, Element>? Button { get; init; }

    /// <summary>
    /// Gets the content of the head of a weekday's column; <see langword="null"/>, the default, is the weekday's short name.
    /// </summary>
    public Func<DayOfWeek, Element>? WeekdayHeader { get; init; }

    /// <summary>
    /// Gets the content of the head of a week's row from the week's number; <see langword="null"/>, the default, is the number.
    /// </summary>
    public Func<int, Element>? WeekNumber { get; init; }
}
