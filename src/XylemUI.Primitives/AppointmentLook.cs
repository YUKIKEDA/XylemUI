using XylemUI.RecordTextSwitches.Primitives;

namespace XylemUI.Primitives;

/// <summary>
/// What the function that makes the content of an appointment sees of it (design §13.1, "予定表"). The schedule places the content in a
/// box that takes the focus, the press, and the pseudo-state <c>Selected</c>, and the content fills that box. An
/// appointment over midnight is shown once a day.
/// </summary>
/// <typeparam name="TKey">The type of the appointment's key.</typeparam>
/// <param name="Appointment">The appointment, written again when the app gives another of the same key.</param>
/// <param name="IsSelected">Whether the appointment is selected.</param>
/// <param name="InAllDayRow">Whether the box is in the row of the all-day appointments, or is a band of a month or a timeline.</param>
/// <param name="ContinuesBefore">Whether the appointment starts before what the box shows of it.</param>
/// <param name="ContinuesAfter">Whether the appointment ends after what the box shows of it.</param>
public readonly record struct AppointmentLook<TKey>(
    IReadOnlySignal<Appointment<TKey>> Appointment,
    IReadOnlySignal<bool> IsSelected,
    bool InAllDayRow,
    IReadOnlySignal<bool> ContinuesBefore,
    IReadOnlySignal<bool> ContinuesAfter
)
    where TKey : notnull
{
    /// <summary>
    /// Gets a value indicating whether the box is one line high, in a month: a band of whole days when <see cref="InAllDayRow"/> is
    /// <see langword="true"/>, else an appointment within a day.
    /// </summary>
    public bool InMonth { get; init; }

    /// <summary>
    /// Gets the resource whose row of a timeline the box is in; <see langword="null"/> in the row of the appointments given to nobody
    /// and in the other views.
    /// </summary>
    public ScheduleResource? Resource { get; init; }

    /// <summary>
    /// Gets the box of the timeline that the theme's own look dresses, and returns the title alone for, so that the title stays at the
    /// visible start of the box; none for an app's look, which fills the box.
    /// </summary>
    internal Element? Band { get; init; }

    /// <summary>
    /// Gets what returns the width of the box, its edges included, in logical pixels, of which a timeline counts what is in view: 0 before
    /// the first layout. It is <see langword="null"/> in the list of a popup, whose width the schedule does not know. The theme's own look
    /// reads it, so that a box costs the layout nothing for it.
    /// </summary>
    internal Func<float>? Room { get; init; }

    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "AppointmentLook";
        }

        var text = RecordText.Begin("AppointmentLook");
        return RecordText.End(text, PrintMembers(text));
    }
}
