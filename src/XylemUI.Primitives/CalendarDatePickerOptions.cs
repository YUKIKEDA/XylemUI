using XylemUI.RecordTextSwitches.Primitives;

namespace XylemUI.Primitives;

/// <summary>
/// The calendar of a calendar date picker, whether its text can be typed, whether a date is required, where it writes what it found
/// wrong, and the looks of its field and its popup (design §13.1, "The date and time group", "CalendarDatePicker"). A look of
/// <see langword="null"/> is the primitive's own: no background.
/// </summary>
public sealed record CalendarDatePickerOptions
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "CalendarDatePickerOptions";
        }

        var text = RecordText.Begin("CalendarDatePickerOptions");
        return RecordText.End(text, PrintMembers(text));
    }

    /// <summary>
    /// Gets the options of the calendar the popup shows: its least and greatest dates and its disabled days also check a typed date.
    /// <see langword="null"/>, the default, is the calendar's defaults (today's date 100 years before and after, no disabled day).
    /// </summary>
    public CalendarOptions? Calendar { get; init; }

    /// <summary>
    /// Gets a value indicating whether the date can be typed in the field; <see langword="true"/> by default. Without it the field
    /// is read-only and a press on it opens the calendar.
    /// </summary>
    public bool AllowTextInput { get; init; } = true;

    /// <summary>
    /// Gets a value indicating whether a date is required: an empty field is then <see cref="DateInputError.Empty"/>, and its
    /// field is required to assistive technology.
    /// </summary>
    public bool Required { get; init; }

    /// <summary>
    /// Gets the signal the picker writes what it found wrong to when it read its text, <see langword="null"/> when nothing was;
    /// for a range, the first problem of its two fields. <see langword="null"/>, the default, keeps it inside the picker.
    /// </summary>
    public Signal<DateInputProblem?>? Problem { get; init; }

    /// <summary>
    /// Gets the text of a problem the picker reports to the form field around it (<see cref="Primitive.Field(Element, Func{Element}, FieldOptions?)"/>), which shows it and gives it
    /// to assistive technology as the error message; <see langword="null"/>, the default, writes the primitives' strings of the
    /// window's locale (design §13.1, "誤り"). A picker outside a form field writes no text: it marks itself invalid, and the app reads
    /// <see cref="Problem"/>.
    /// </summary>
    public Func<DateInputProblem, string>? Message { get; init; }

    /// <summary>
    /// Gets the look of the field: given the row of the text field (two for a range that can be typed) and the button that opens
    /// the calendar, it returns a node that holds it. <see langword="null"/>, the default, shows the row with no look.
    /// </summary>
    public Func<Element, Element>? Field { get; init; }

    /// <summary>
    /// Gets the look of the popup: given the calendar, it returns a node that holds it. <see langword="null"/>, the default, shows
    /// the calendar with no look.
    /// </summary>
    public Func<Element, Element>? Panel { get; init; }

    /// <summary>
    /// Gets how the popup comes in and leaves; <see langword="null"/> for at once.
    /// </summary>
    public ShowMotion? Motion { get; init; }
}
