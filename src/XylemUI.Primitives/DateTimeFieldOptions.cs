using XylemUI.RecordTextSwitches.Primitives;

namespace XylemUI.Primitives;

/// <summary>
/// The dates a segmented date and time field takes, its seconds and its hours, whether a value is required, where it writes what it
/// found wrong, and the looks of its segments and its field (design §13.1, "The date and time group", "区切られた欄"). A look of
/// <see langword="null"/> is the primitive's own: no background.
/// </summary>
public sealed record DateTimeFieldOptions
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "DateTimeFieldOptions";
        }

        var text = RecordText.Begin("DateTimeFieldOptions");
        return RecordText.End(text, PrintMembers(text));
    }

    /// <summary>
    /// Gets the least date the field takes; a value on an earlier day is <see cref="DateInputError.OutOfRange"/>.
    /// <see langword="null"/>, the default, is today's date 100 years before, as a calendar's. The time has no least.
    /// </summary>
    public DateOnly? Min { get; init; }

    /// <summary>
    /// Gets the greatest date the field takes; a value on a later day is <see cref="DateInputError.OutOfRange"/>.
    /// <see langword="null"/>, the default, is today's date 100 years after, as a calendar's. The time has no greatest.
    /// </summary>
    public DateOnly? Max { get; init; }

    /// <summary>
    /// Gets what tells the days the field does not take: a value on a day it returns <see langword="true"/> for is
    /// <see cref="DateInputError.DisabledDay"/>. <see langword="null"/>, the default, takes every day. The field calls it on the UI
    /// thread when it reads its segments.
    /// </summary>
    public Func<DateOnly, bool>? DayDisabled { get; init; }

    /// <summary>
    /// Gets a value indicating whether the field has a segment of the seconds (the locale's <c>jms</c> in place of <c>jm</c>).
    /// </summary>
    public bool ShowSeconds { get; init; }

    /// <summary>
    /// Gets a value indicating whether the hours are of 24; <see langword="null"/>, the default, follows
    /// <see cref="Localization.Use24HourFormat"/> and the locale (design §4.11, "12 or 24 hours").
    /// </summary>
    public bool? Use24HourFormat { get; init; }

    /// <summary>
    /// Gets a value indicating whether a value is required: a field whose segments are all empty is then
    /// <see cref="DateInputError.Empty"/>, and the field is required to assistive technology.
    /// </summary>
    public bool Required { get; init; }

    /// <summary>
    /// Gets the signal the field writes what it found wrong to when it read its segments, <see langword="null"/> when nothing was;
    /// for a range, the first problem of its two fields. <see langword="null"/>, the default, keeps it inside the field.
    /// </summary>
    public Signal<DateInputProblem?>? Problem { get; init; }

    /// <summary>
    /// Gets the text of a problem the field reports to the form field around it (<see cref="Primitive.Field(Element, Func{Element}, FieldOptions?)"/>), which shows it and gives it
    /// to assistive technology as the error message; <see langword="null"/>, the default, writes the primitives' strings of the
    /// window's locale (design §13.1, "誤り"). A field outside a form field writes no text: it marks itself invalid, and the app reads
    /// <see cref="Problem"/>.
    /// </summary>
    public Func<DateInputProblem, string>? Message { get; init; }

    /// <summary>
    /// Gets the look of a segment: given what the segment holds and the node of its text, it returns a node that holds the text,
    /// which takes the focus. <see langword="null"/>, the default, shows the text with no look.
    /// </summary>
    public Func<DateTimeSegment, Element, Element>? Segment { get; init; }

    /// <summary>
    /// Gets the look of the field: given the row of its segments and the text between them, it returns a node that holds it.
    /// <see langword="null"/>, the default, shows the row with no look.
    /// </summary>
    public Func<Element, Element>? Field { get; init; }

    /// <summary>
    /// Gets a value indicating whether each field has a button after its segments that opens a calendar of one day (design §13.1,
    /// "カレンダーのボタン（行 B12a）"): the day chosen writes the date's segments and keeps the time's. The default is
    /// <see langword="true"/>; a field of a time alone has no button.
    /// </summary>
    public bool ShowCalendarButton { get; init; } = true;

    /// <summary>
    /// Gets the options of the calendar the button opens: the first day of the week, the week numbers, and the looks of its cells.
    /// The days it takes are the field's (<see cref="Min"/>, <see cref="Max"/>, and <see cref="DayDisabled"/>), so the calendar's own
    /// are not given. <see langword="null"/>, the default, is the calendar's defaults.
    /// </summary>
    public CalendarOptions? Calendar { get; init; }

    /// <summary>
    /// Gets the look of the calendar's popup: given the calendar, it returns a node that holds it. <see langword="null"/>, the
    /// default, shows the calendar with no look.
    /// </summary>
    public Func<Element, Element>? Panel { get; init; }

    /// <summary>
    /// Gets how the calendar's popup comes in and leaves; <see langword="null"/> for at once.
    /// </summary>
    public ShowMotion? Motion { get; init; }

    /// <summary>
    /// Gets what a theme runs to give one field its box: given the field's index, 0 for the first and 1 for a range's end, and the
    /// row of its segments, and a time picker's button or <see langword="null"/>, it returns a node that holds them, made again with
    /// the segments. <see langword="null"/> for none.
    /// </summary>
    internal Func<int, Element, Element?, Element>? SideDress { get; init; }

    /// <summary>
    /// Gets what a theme shows in the calendar's button; <see langword="null"/> for the primitive's own.
    /// </summary>
    internal Func<Element>? CalendarButtonContent { get; init; }

    /// <summary>
    /// Gets what a theme runs to give the calendar its cells: given the calendar's options, it returns the options the calendar is made
    /// with and what dresses its parts. <see langword="null"/> for none.
    /// </summary>
    internal Func<CalendarOptions?, (CalendarOptions? Options, Action<Element, CalendarPart> Part)>? CalendarLook { get; init; }

    /// <summary>
    /// Gets what a theme runs to give a segment its look: given the node that takes the segment's focus and whether the segment is
    /// empty, which the field writes when the segment changes. <see langword="null"/> for none.
    /// </summary>
    internal Action<Element, IReadOnlySignal<bool>>? SegmentDress { get; init; }

    /// <summary>
    /// Gets the signals the field writes whether the last reading found its first and its second field wrong to, which a theme's
    /// look reads; <see langword="null"/> for none.
    /// </summary>
    internal (Signal<bool> Start, Signal<bool> End)? Invalid { get; init; }

    /// <summary>
    /// Gets the signal the field writes the text of what it found wrong to, <see langword="null"/> when nothing: a data grid's editor,
    /// which refuses to commit while there is one (design §13.1, "編集の公開の形"); <see langword="null"/> for none.
    /// </summary>
    internal Signal<string?>? InputError { get; init; }

    /// <summary>
    /// Gets what runs after Enter read the field's text: a data grid's editor, which commits on Enter (design §13.1, "列の型ごとの既定の
    /// 編集の部品"); <see langword="null"/> for nothing.
    /// </summary>
    internal Action? Submitted { get; init; }

    /// <summary>
    /// Gets a value indicating whether a range's end moves along when its start is changed, so that the length stays: the standard
    /// editor of a schedule (design §13.1, "予定表", "入力の画面").
    /// </summary>
    internal bool MovesEnd { get; init; }

    /// <summary>
    /// Gets a value indicating whether a range's start keeps its day: its field is then of the time alone, and the group of its
    /// segments is described by the day, which the theme shows beside it. The standard editor of a schedule asks for it where a rule that
    /// its fields cannot show holds the start (design §13.1, "予定表の繰り返し").
    /// </summary>
    internal bool KeepsStartDay { get; init; }
}
