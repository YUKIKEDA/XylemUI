using XylemUI.Primitives;

namespace XylemUI.Theme.Fluent;

// The Fluent recurrence field (design §13.1, "予定表の繰り返し", "決まりを入れる欄"): the theme's own select, number box, segmented button,
// radio, and calendar date picker, each in the theme's field.
public static partial class Fluent
{
    /// <summary>
    /// Makes a recurrence field (<see cref="Primitive.RecurrenceField(Signal{RecurrenceRule?}, Signal{DateOnly}, RecurrenceFieldOptions?)"/>)
    /// of the theme's parts: each part in a <see cref="Field(Element, Func{Element}, FieldOptions?, FieldOrientation, FieldSize)"/> with
    /// its label, <see cref="FluentSpacing.SpacingVerticalM"/> apart, and the sentence below them.
    /// </summary>
    /// <param name="value">The rule, <see langword="null"/> for an appointment that does not repeat, written both ways. Making the field
    /// does not write it.</param>
    /// <param name="start">The first day of the appointment, written both ways.</param>
    /// <param name="options">The settings; the defaults when <see langword="null"/>. Its <see cref="RecurrenceFieldOptions.Parts"/>, when
    /// given, make every part: a class derived from <see cref="FluentRecurrenceFieldParts"/> keeps the theme's parts it does not
    /// override, and one derived from <see cref="RecurrenceFieldParts"/> has the primitives' for them, which have no look.</param>
    /// <returns>The field.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="value"/> or <paramref name="start"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">No theme is provided here; or no window's root function is running, or there is no
    /// current scope.</exception>
    [UiThreadOnly]
    public static Element RecurrenceField(Signal<RecurrenceRule?> value, Signal<DateOnly> start, RecurrenceFieldOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(value);
        ArgumentNullException.ThrowIfNull(start);
        options ??= new RecurrenceFieldOptions();
        return Primitive.RecurrenceField(value, start, options.Parts is null ? options with { Parts = new FluentRecurrenceFieldParts() } : options);
    }
}
