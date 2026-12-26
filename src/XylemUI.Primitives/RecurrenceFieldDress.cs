using static XylemUI.Elements;

namespace XylemUI.Primitives;

/// <summary>
/// The parts a recurrence field is made of: the primitives' own, which a theme replaces with its own.
/// </summary>
internal class RecurrenceFieldDress
{
    /// <summary>Makes a choice of one from a list.</summary>
    /// <typeparam name="T">The type of an option.</typeparam>
    /// <param name="value">The option chosen.</param>
    /// <param name="options">The options.</param>
    /// <param name="item">Makes an option's look.</param>
    /// <param name="settings">The settings.</param>
    /// <returns>The part.</returns>
    public virtual Element Select<T>(Signal<T> value, IReadOnlyList<T> options, Func<T, Element> item, SelectOptions<T> settings) =>
        Primitive.Select(value, options, item, settings);

    /// <summary>Makes a box of a number.</summary>
    /// <param name="value">The number.</param>
    /// <param name="options">The settings.</param>
    /// <returns>The part.</returns>
    public virtual Element Number(Signal<double?> value, NumberBoxOptions options) => Primitive.NumberBox(value, options);

    /// <summary>Makes the row of the weekdays.</summary>
    /// <param name="chosen">The weekdays chosen.</param>
    /// <param name="days">The weekdays in their order.</param>
    /// <param name="item">Makes a weekday's look.</param>
    /// <param name="made">Takes each weekday's button and its index, to name it.</param>
    /// <param name="options">The settings.</param>
    /// <returns>The part.</returns>
    public virtual Element Weekdays(
        Signal<IReadOnlySet<DayOfWeek>> chosen,
        IReadOnlyList<DayOfWeek> days,
        Func<DayOfWeek, Element> item,
        Action<Element, int> made,
        SegmentedButtonOptions<DayOfWeek> options
    ) => Primitive.SegmentedButton(chosen, days, item, options, made);

    /// <summary>Makes one choice of a radio group.</summary>
    /// <typeparam name="T">The type of the group's value.</typeparam>
    /// <param name="value">The choice's value.</param>
    /// <param name="content">The choice's text.</param>
    /// <returns>The part.</returns>
    public virtual Element Radio<T>(T value, Element content)
        where T : notnull => Primitive.Radio(value, content);

    /// <summary>Makes the box of the last day.</summary>
    /// <param name="value">The day.</param>
    /// <param name="options">The settings.</param>
    /// <returns>The part.</returns>
    public virtual Element Date(Signal<DateOnly?> value, CalendarDatePickerOptions options) => Primitive.CalendarDatePicker(value, options);

    /// <summary>Makes a part with its label and its message.</summary>
    /// <param name="label">The label.</param>
    /// <param name="control">Makes the part.</param>
    /// <param name="options">The settings.</param>
    /// <returns>The part.</returns>
    public virtual Element Field(Element label, Func<Element> control, FieldOptions options) => Primitive.Field(label, control, options);

    /// <summary>Lays out parts beside each other.</summary>
    /// <param name="parts">The parts.</param>
    /// <returns>The row.</returns>
    public virtual Element Line(params ReadOnlySpan<Element> parts) => Row(parts).AlignItems(AlignItems.Center);

    /// <summary>Lays out a part above the part it belongs to.</summary>
    /// <param name="first">The part above.</param>
    /// <param name="second">The part below.</param>
    /// <returns>The column.</returns>
    public virtual Element Above(Element first, Element second) => Column(first, second);

    /// <summary>Lays out the fields and the sentence below each other.</summary>
    /// <param name="parts">The fields in their order, the sentence last.</param>
    /// <returns>The field.</returns>
    public virtual Element Stack(params ReadOnlySpan<Element> parts) => Column(parts);
}
