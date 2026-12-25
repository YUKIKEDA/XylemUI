using XylemUI.RecordTextSwitches.Primitives;

namespace XylemUI.Primitives;

/// <summary>
/// The dates a date picker takes, the columns it shows, and the looks of its field, its popup, its rows, and its buttons (design
/// §13.1, "The date and time group", "DatePicker と TimePicker"). A look of <see langword="null"/> is the primitive's own: no
/// background.
/// </summary>
public sealed record DatePickerOptions
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "DatePickerOptions";
        }

        var text = RecordText.Begin("DatePickerOptions");
        return RecordText.End(text, PrintMembers(text));
    }

    /// <summary>
    /// Gets the least date the picker takes; <see langword="null"/>, the default, is today's date 100 years before, as the
    /// calendar's. The year column starts at its year.
    /// </summary>
    public DateOnly? Min { get; init; }

    /// <summary>
    /// Gets the greatest date the picker takes; <see langword="null"/>, the default, is today's date 100 years after. The year
    /// column ends at its year.
    /// </summary>
    public DateOnly? Max { get; init; }

    /// <summary>
    /// Gets a value indicating whether the field and the popup show the day; <see langword="true"/> by default.
    /// </summary>
    public bool ShowDay { get; init; } = true;

    /// <summary>
    /// Gets a value indicating whether the field and the popup show the month; <see langword="true"/> by default.
    /// </summary>
    public bool ShowMonth { get; init; } = true;

    /// <summary>
    /// Gets a value indicating whether the field and the popup show the year; <see langword="true"/> by default.
    /// </summary>
    public bool ShowYear { get; init; } = true;

    /// <summary>
    /// Gets the skeleton the month is written in: <c>M</c>, <c>MMM</c>, <c>MMMM</c>, <c>LLL</c>, or <c>LLLL</c>, the default (the
    /// month's name as it stands alone).
    /// </summary>
    /// <exception cref="ArgumentException">The value is not one of the five.</exception>
    public string MonthSkeleton
    {
        get;
        init =>
            field = value is "M" or "MMM" or "MMMM" or "LLL" or "LLLL"
                ? value
                : throw new ArgumentException("The MonthSkeleton of a date picker is M, MMM, MMMM, LLL, or LLLL.", nameof(MonthSkeleton));
    } = "LLLL";

    /// <summary>
    /// Gets the look of the field: given the row of the columns' texts, it returns a node that holds it. <see langword="null"/>,
    /// the default, shows the row with no look.
    /// </summary>
    public Func<Element, Element>? Field { get; init; }

    /// <summary>
    /// Gets the look of the popup: given the row of the columns over the row of the buttons, it returns a node that holds it.
    /// <see langword="null"/>, the default, shows them with no look.
    /// </summary>
    public Func<Element, Element>? Panel { get; init; }

    /// <summary>
    /// Gets the look of a column's row: given the row's text and whether it holds the column's value, it returns a node that holds
    /// it. <see langword="null"/>, the default, shows the text with no look. It is called for each row made, not for each item: a
    /// column makes the rows that show and one on either side, and a row takes other items as the column turns. State belongs to the
    /// item, not to the row: keep none in what the function makes (a signal, a count), which stays with the row when the row takes
    /// another item. Write a look that follows the pointer with <c>Hovered</c> and <c>Pressed</c>, and what follows the value from
    /// the picker's value outside the rows.
    /// </summary>
    public Func<Element, bool, Element>? Item { get; init; }

    /// <summary>
    /// Gets the look of a button of the popup: given which it is and its text, it returns a node that holds the text.
    /// <see langword="null"/>, the default, shows the text with no look.
    /// </summary>
    public Func<PickerButton, Element, Element>? Button { get; init; }

    /// <summary>
    /// Gets how the popup comes in and leaves; <see langword="null"/> for at once.
    /// </summary>
    public ShowMotion? Motion { get; init; }

    /// <summary>
    /// Gets a theme's look of the field's texts, the columns, their rows, and the buttons' content, inside the app's looks;
    /// <see langword="null"/> for none.
    /// </summary>
    internal PickerLook? Look { get; init; }
}
