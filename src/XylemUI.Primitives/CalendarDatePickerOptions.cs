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

    /// <summary>
    /// Gets what a theme runs to give a text field of the picker its look (<see cref="TextFieldOptions"/>): given the field's index,
    /// 0 for the first and 1 for a range's end, the dress of that field. <see langword="null"/> for none.
    /// </summary>
    internal Func<int, TextFieldDress>? FieldDress { get; init; }

    /// <summary>
    /// Gets what makes the content of the button that opens the calendar, which then sits in the last text field's box after its
    /// text, as a theme's field holds its icon; <see langword="null"/> for the primitive's own arrow beside the fields.
    /// </summary>
    internal Func<Element>? ButtonContent { get; init; }

    /// <summary>
    /// Gets the signals the picker writes whether the last reading found its first and its second text field wrong to, which a
    /// theme's look reads; <see langword="null"/> for none.
    /// </summary>
    internal (Signal<bool> Start, Signal<bool> End)? Invalid { get; init; }

    /// <summary>
    /// Gets what wraps the box of the start's field (0) and of the end's (1) of a range that is typed; <see langword="null"/> for none.
    /// </summary>
    internal Func<int, Element, Element>? SideDress { get; init; }

    /// <summary>
    /// Gets a value indicating whether a range's end moves along when its start is typed anew, so that the length stays: the
    /// standard editor of a schedule (design §13.1, "予定表", "入力の画面").
    /// </summary>
    internal bool MovesEnd { get; init; }

    /// <summary>
    /// Gets what a theme runs each time the popup opens to give its calendar its look: given the options of the calendar, the
    /// options the popup's calendar takes and what it runs with each of the calendar's parts when it is made.
    /// <see langword="null"/> for none.
    /// </summary>
    internal Func<CalendarOptions?, (CalendarOptions? Options, Action<Element, CalendarPart> Part)>? CalendarLook { get; init; }

    /// <summary>
    /// Gets the signal the picker writes the text of what it found wrong to, <see langword="null"/> when nothing: a data grid's editor,
    /// which refuses to commit while there is one (design §13.1, "編集の公開の形"); <see langword="null"/> for none.
    /// </summary>
    internal Signal<string?>? InputError { get; init; }

    /// <summary>
    /// Gets what runs after Enter read the picker's text: a data grid's editor, which commits on Enter (design §13.1, "列の型ごとの既定の
    /// 編集の部品"); <see langword="null"/> for nothing.
    /// </summary>
    internal Action? Submitted { get; init; }
}
