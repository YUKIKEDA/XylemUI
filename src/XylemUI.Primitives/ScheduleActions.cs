namespace XylemUI.Primitives;

/// <summary>
/// An action of a schedule (design §13.1, "予定表", "キーと a11y"; §7, "The default keys and actions"): the base type of the part's
/// actions, so that the part has one handler for them all. They work from the slot or the appointment that has the focus.
/// </summary>
public abstract class ScheduleAction : IAction
{
    /// <inheritdoc/>
    static void IAction.RegisterGroup() => PrimitiveGroups.Schedule();

    /// <summary>
    /// Initializes a new instance of the <see cref="ScheduleAction"/> class.
    /// </summary>
    private protected ScheduleAction() { }

    /// <summary>
    /// Gets what the schedule does.
    /// </summary>
    internal abstract ScheduleStep Step { get; }
}

/// <summary>
/// What a <see cref="ScheduleAction"/> does.
/// </summary>
internal enum ScheduleStep
{
    /// <summary>Moves a day back.</summary>
    Previous,

    /// <summary>Moves a day on.</summary>
    Next,

    /// <summary>Moves to the slot above, or to the appointment before on the day.</summary>
    Up,

    /// <summary>Moves to the slot below, or to the appointment after on the day.</summary>
    Down,

    /// <summary>Shows the days before.</summary>
    PreviousPage,

    /// <summary>Shows the days after.</summary>
    NextPage,

    /// <summary>Ends a drag with no change.</summary>
    CancelDrag,
}

/// <summary>
/// The actions of a schedule (design §13.1, "予定表", "キーと a11y"). From an appointment, a day back or on goes to the appointment
/// nearest in time of the next day that has one.
/// </summary>
public static class ScheduleActions
{
    /// <summary>
    /// Moves a day back; the default of the left arrow.
    /// </summary>
    [Action("schedule::Previous")]
    public sealed class Previous : ScheduleAction
    {
        /// <inheritdoc/>
        internal override ScheduleStep Step => ScheduleStep.Previous;
    }

    /// <summary>
    /// Moves a day on; the default of the right arrow.
    /// </summary>
    [Action("schedule::Next")]
    public sealed class Next : ScheduleAction
    {
        /// <inheritdoc/>
        internal override ScheduleStep Step => ScheduleStep.Next;
    }

    /// <summary>
    /// Moves to the slot above, or to the appointment before on the day; the default of the up arrow.
    /// </summary>
    [Action("schedule::Up")]
    public sealed class Up : ScheduleAction
    {
        /// <inheritdoc/>
        internal override ScheduleStep Step => ScheduleStep.Up;
    }

    /// <summary>
    /// Moves to the slot below, or to the appointment after on the day; the default of the down arrow.
    /// </summary>
    [Action("schedule::Down")]
    public sealed class Down : ScheduleAction
    {
        /// <inheritdoc/>
        internal override ScheduleStep Step => ScheduleStep.Down;
    }

    /// <summary>
    /// Shows the days before; the default of Page Up and of Alt and Page Up.
    /// </summary>
    [Action("schedule::PreviousPage")]
    public sealed class PreviousPage : ScheduleAction
    {
        /// <inheritdoc/>
        internal override ScheduleStep Step => ScheduleStep.PreviousPage;
    }

    /// <summary>
    /// Shows the days after; the default of Page Down and of Alt and Page Down.
    /// </summary>
    [Action("schedule::NextPage")]
    public sealed class NextPage : ScheduleAction
    {
        /// <inheritdoc/>
        internal override ScheduleStep Step => ScheduleStep.NextPage;
    }

    /// <summary>
    /// Ends a drag of an appointment, which stays where it was; with no drag, the action goes on to the ancestors. The default of
    /// Escape.
    /// </summary>
    [Action("schedule::CancelDrag")]
    public sealed class CancelDrag : ScheduleAction
    {
        /// <inheritdoc/>
        internal override ScheduleStep Step => ScheduleStep.CancelDrag;
    }
}
