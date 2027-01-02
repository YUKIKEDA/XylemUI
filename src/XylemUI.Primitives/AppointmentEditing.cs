namespace XylemUI.Primitives;

/// <summary>
/// What a theme's standard editor of a schedule edits, and what it asks for (design §13.1, "予定表", "入力の画面").
/// </summary>
/// <param name="draft">What the editor starts from.</param>
/// <param name="isNew">Whether it makes a new appointment.</param>
/// <param name="categories">The app's categories; empty to leave the choice out.</param>
/// <param name="save">Saves what was entered, and returns why the app refused it, or <see langword="null"/>.</param>
/// <param name="delete">Deletes the appointment, and returns why the app refused it, or <see langword="null"/>; no function where the
/// app lets none be deleted.</param>
/// <param name="repeats">Makes the recurrence field from the theme's look, the rule, and the first day; no function where the app takes
/// no rule for the appointment.</param>
/// <param name="closed">Runs once the editor has closed and has given the focus back.</param>
internal sealed class AppointmentEditing(
    AppointmentDraft draft,
    bool isNew,
    IReadOnlyList<AppointmentCategory> categories,
    Func<AppointmentDraft, string?> save,
    Func<string?>? delete,
    Func<ScheduleRepeatLook, Signal<RecurrenceRule?>, Signal<DateOnly>, Element>? repeats,
    Action closed
)
{
    /// <summary>
    /// Gets what the editor starts from.
    /// </summary>
    public AppointmentDraft Draft { get; } = draft;

    /// <summary>
    /// Gets a value indicating whether the editor makes a new appointment.
    /// </summary>
    public bool IsNew { get; } = isNew;

    /// <summary>
    /// Gets the app's categories.
    /// </summary>
    public IReadOnlyList<AppointmentCategory> Categories { get; } = categories;

    /// <summary>
    /// Gets the resources of the schedule's timeline, in the order the app gives them, of which the editor lets the user choose any
    /// (design §13.1, "予定表のタイムライン", "入力の画面"); empty to leave the choice out.
    /// </summary>
    public IReadOnlyList<ScheduleResource> Resources { get; init; } = [];

    /// <summary>
    /// Gets what saves the values entered.
    /// </summary>
    public Func<AppointmentDraft, string?> Save { get; } = save;

    /// <summary>
    /// Gets what deletes the appointment.
    /// </summary>
    public Func<string?>? Delete { get; } = delete;

    /// <summary>
    /// Gets what makes the recurrence field.
    /// </summary>
    public Func<ScheduleRepeatLook, Signal<RecurrenceRule?>, Signal<DateOnly>, Element>? Repeats { get; } = repeats;

    /// <summary>
    /// Gets what runs once the editor has closed.
    /// </summary>
    public Action Closed { get; } = closed;
}
