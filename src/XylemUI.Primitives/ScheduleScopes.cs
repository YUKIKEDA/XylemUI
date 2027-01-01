namespace XylemUI.Primitives;

/// <summary>
/// What a schedule needs for the series of its appointments: the question which occurrences a change applies to, and the changes of a
/// series. A schedule reaches it only through <see cref="ScheduleOptions{TKey}.Scoping"/>, which <see cref="ScheduleOptions{TKey}.Series"/>
/// sets, so that NativeAOT leaves the dialog, its choices, and the computation out of an app that gives no series.
/// </summary>
/// <typeparam name="TKey">The type of the keys.</typeparam>
internal abstract class ScheduleScopes<TKey>
    where TKey : notnull
{
    /// <summary>
    /// Returns the host of the question's dialog, for the scope that is being made.
    /// </summary>
    /// <returns>The host.</returns>
    public abstract DialogHost UseDialogs();

    /// <summary>
    /// Returns the occurrences the user may choose from, in the order they are shown in: the one alone first.
    /// </summary>
    /// <param name="options">The options of the schedule.</param>
    /// <param name="series">The series and the occurrence.</param>
    /// <param name="takesOne">Whether the app takes the occurrence alone.</param>
    /// <returns>The choices; empty when the app takes none.</returns>
    public abstract RecurrenceScope[] ScopesOf(ScheduleOptions<TKey> options, AppointmentSeries series, bool takesOne);

    /// <summary>
    /// Returns whether a change moves the days of a rule that the fields cannot show, whose new days are not known.
    /// </summary>
    /// <param name="series">The series and the occurrence.</param>
    /// <param name="before">The occurrence.</param>
    /// <param name="after">The occurrence changed.</param>
    /// <returns>Whether it does.</returns>
    public abstract bool MovesFixedDays(AppointmentSeries series, Appointment<TKey> before, Appointment<TKey> after);

    /// <summary>
    /// Returns the change of a series that a change of an occurrence makes.
    /// </summary>
    /// <param name="series">The series and the occurrence.</param>
    /// <param name="scope">The occurrences it applies to: not the one alone.</param>
    /// <param name="before">The occurrence.</param>
    /// <param name="after">The occurrence changed; <see langword="null"/> for a deletion.</param>
    /// <returns>The change.</returns>
    public abstract AppointmentSeriesChange<TKey> Change(
        AppointmentSeries series,
        RecurrenceScope scope,
        Appointment<TKey> before,
        Appointment<TKey>? after
    );

    /// <summary>
    /// Asks the user which occurrences a change applies to.
    /// </summary>
    /// <param name="dialogs">The host of the dialog.</param>
    /// <param name="strings">The words of the parts.</param>
    /// <param name="look">The theme's look of a choice; <see langword="null"/> for a radio with no look.</param>
    /// <param name="scopes">The choices.</param>
    /// <param name="open">Those that can be chosen, the first of which is chosen first.</param>
    /// <param name="deletes">Whether the change is a deletion.</param>
    /// <param name="cancellationToken">Closes the question.</param>
    /// <returns>What the user chose; <see langword="null"/> when the user cancelled or the question was closed.</returns>
    public abstract Task<RecurrenceScope?> AskAsync(
        DialogHost dialogs,
        IReadOnlySignal<PrimitiveStrings> strings,
        ScheduleScopeLook? look,
        RecurrenceScope[] scopes,
        RecurrenceScope[] open,
        bool deletes,
        CancellationToken cancellationToken
    );
}
