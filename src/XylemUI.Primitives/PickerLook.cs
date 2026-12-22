namespace XylemUI.Primitives;

/// <summary>
/// What a part of a date picker's or a time picker's field and popup shows (design §13.1, "The date and time group", "DatePicker と
/// TimePicker"): a column, the field's text, or a column's row, each of which a theme dresses by its part.
/// </summary>
internal enum PickerPart : byte
{
    /// <summary>
    /// The day.
    /// </summary>
    Day,

    /// <summary>
    /// The month.
    /// </summary>
    Month,

    /// <summary>
    /// The year.
    /// </summary>
    Year,

    /// <summary>
    /// The hour.
    /// </summary>
    Hour,

    /// <summary>
    /// The minute.
    /// </summary>
    Minute,

    /// <summary>
    /// The second.
    /// </summary>
    Second,

    /// <summary>
    /// The day period (AM or PM).
    /// </summary>
    DayPeriod,
}

/// <summary>
/// A theme's look of a date picker's or a time picker's popup and of a date picker's field, beyond the public looks of the options
/// (design §13.1, "テーマの PR で決めた細部（DatePicker と TimePicker）"): the rows a column shows, each column and each row by its
/// part, the field's texts, and the buttons' content.
/// </summary>
internal sealed class PickerLook
{
    /// <summary>
    /// Gets the rows a column shows, an odd number so that one row is in the middle.
    /// </summary>
    public int Rows { get; init; } = 7;

    /// <summary>
    /// Gets what a theme runs to dress a column: given its part, its place among the columns, and the column.
    /// </summary>
    public Action<PickerPart, int, Element>? Column { get; init; }

    /// <summary>
    /// Gets the look of a column's row: given the column's part, the row's text, and whether it holds the column's value, it
    /// returns a node that holds the text.
    /// </summary>
    public Func<PickerPart, Element, bool, Element>? Item { get; init; }

    /// <summary>
    /// Gets the look of a date picker's text in its field: given its part, its place among the texts, and the text, it returns a
    /// node that holds the text.
    /// </summary>
    public Func<PickerPart, int, Element, Element>? FieldText { get; init; }

    /// <summary>
    /// Gets the content of a button of the popup in place of its text; the button keeps the text's words as its name.
    /// </summary>
    public Func<PickerButton, Element>? ButtonContent { get; init; }

    /// <summary>
    /// Gets what is told the node that holds a date picker's field's focus, once the picker has made it focusable: the app's look
    /// around the field where it gives one, else the field's own; a theme's box draws its focus from it.
    /// </summary>
    public Action<Element>? FieldFocus { get; init; }
}
