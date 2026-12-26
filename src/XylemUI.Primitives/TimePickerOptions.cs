using XylemUI.RecordTextSwitches.Primitives;

namespace XylemUI.Primitives;

/// <summary>
/// The minutes a time picker offers, its seconds and its hours, whether a time is required, where it writes what it found wrong,
/// and the looks of its segments, its field, its popup, its rows, and its buttons (design §13.1, "The date and time group",
/// "TimePicker"). A look of <see langword="null"/> is the primitive's own: no background.
/// </summary>
public sealed record TimePickerOptions
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "TimePickerOptions";
        }

        var text = RecordText.Begin("TimePickerOptions");
        return RecordText.End(text, PrintMembers(text));
    }

    /// <summary>
    /// Gets the step of the minute column, from 1, the default, to 59: the column offers the minutes that are its multiples. A
    /// minute typed in the field is not rounded to it.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is below 1 or above 59.</exception>
    public int MinuteIncrement
    {
        get;
        init =>
            field = value is >= 1 and <= 59
                ? value
                : throw new ArgumentOutOfRangeException(nameof(MinuteIncrement), value, "The MinuteIncrement of a time picker is from 1 to 59.");
    } = 1;

    /// <summary>
    /// Gets a value indicating whether the field and the popup show the seconds.
    /// </summary>
    public bool ShowSeconds { get; init; }

    /// <summary>
    /// Gets a value indicating whether the hours run from 0 to 23; <see langword="null"/>, the default, follows the window's
    /// <see cref="Localization.Use24HourFormat"/>.
    /// </summary>
    public bool? Use24HourFormat { get; init; }

    /// <summary>
    /// Gets a value indicating whether a time is required: an empty field is then <see cref="DateInputError.Empty"/>, and the field
    /// is required to assistive technology.
    /// </summary>
    public bool Required { get; init; }

    /// <summary>
    /// Gets the signal the picker writes what it found wrong to when it read its field, <see langword="null"/> when nothing was.
    /// <see langword="null"/>, the default, keeps it inside the picker.
    /// </summary>
    public Signal<DateInputProblem?>? Problem { get; init; }

    /// <summary>
    /// Gets the look of a segment of the field: given which it is and its text, it returns a node that holds the text.
    /// <see langword="null"/>, the default, shows the text with no look.
    /// </summary>
    public Func<DateTimeSegment, Element, Element>? Segment { get; init; }

    /// <summary>
    /// Gets the look of the field: given the row of the segments, it returns a node that holds it. <see langword="null"/>, the
    /// default, shows the row with no look.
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
    /// Gets a theme's look of the columns, their rows, and the buttons' content, inside the app's looks; <see langword="null"/> for
    /// none.
    /// </summary>
    internal PickerLook? Look { get; init; }

    /// <summary>
    /// Gets what a theme runs to give the field its box, as <see cref="DateTimeFieldOptions.SideDress"/>; <see langword="null"/> for
    /// none.
    /// </summary>
    internal Func<int, Element, Element?, Element>? SideDress { get; init; }

    /// <summary>
    /// Gets what a theme runs to make what the button that opens the popup shows; <see langword="null"/> for the primitive's own.
    /// </summary>
    internal Func<Element>? ButtonContent { get; init; }

    /// <summary>
    /// Gets what a theme runs to give a segment its look, as <see cref="DateTimeFieldOptions.SegmentDress"/>; <see langword="null"/>
    /// for none.
    /// </summary>
    internal Action<Element, IReadOnlySignal<bool>>? SegmentDress { get; init; }

    /// <summary>
    /// Gets the signal the field writes whether the last reading found it wrong to, which a theme's look reads;
    /// <see langword="null"/> for none.
    /// </summary>
    internal Signal<bool>? Invalid { get; init; }
}
