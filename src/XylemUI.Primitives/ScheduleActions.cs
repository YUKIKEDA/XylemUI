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

    /// <summary>In a timeline, a page of rows up; in another view, the days before.</summary>
    PageUp,

    /// <summary>In a timeline, a page of rows down; in another view, the days after.</summary>
    PageDown,

    /// <summary>Ends a drag with no change.</summary>
    CancelDrag,

    /// <summary>Opens the editor.</summary>
    Open,

    /// <summary>Deletes the appointment.</summary>
    Delete,

    /// <summary>Stretches the times to the slot above.</summary>
    StretchUp,

    /// <summary>Stretches the times to the slot below.</summary>
    StretchDown,

    /// <summary>Stretches the times a day back.</summary>
    StretchPrevious,

    /// <summary>Stretches the times a day on.</summary>
    StretchNext,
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
    /// Shows the days before; the default of Alt and Page Up.
    /// </summary>
    [Action("schedule::PreviousPage")]
    public sealed class PreviousPage : ScheduleAction
    {
        /// <inheritdoc/>
        internal override ScheduleStep Step => ScheduleStep.PreviousPage;
    }

    /// <summary>
    /// Shows the days after; the default of Alt and Page Down.
    /// </summary>
    [Action("schedule::NextPage")]
    public sealed class NextPage : ScheduleAction
    {
        /// <inheritdoc/>
        internal override ScheduleStep Step => ScheduleStep.NextPage;
    }

    /// <summary>
    /// In a timeline, moves up by as many rows as show, at the same time; in another view, shows the days before as
    /// <see cref="PreviousPage"/> does. The default of Page Up.
    /// </summary>
    [Action("schedule::PageUp")]
    public sealed class PageUp : ScheduleAction
    {
        /// <inheritdoc/>
        internal override ScheduleStep Step => ScheduleStep.PageUp;
    }

    /// <summary>
    /// In a timeline, moves down by as many rows as show, at the same time; in another view, shows the days after as
    /// <see cref="NextPage"/> does. The default of Page Down.
    /// </summary>
    [Action("schedule::PageDown")]
    public sealed class PageDown : ScheduleAction
    {
        /// <inheritdoc/>
        internal override ScheduleStep Step => ScheduleStep.PageDown;
    }

    /// <summary>
    /// Ends a drag of an appointment, which stays where it was, or lets go of the times stretched from the slot; with neither, the
    /// action goes on to the ancestors. The default of Escape.
    /// </summary>
    [Action("schedule::CancelDrag")]
    public sealed class CancelDrag : ScheduleAction
    {
        /// <inheritdoc/>
        internal override ScheduleStep Step => ScheduleStep.CancelDrag;
    }

    /// <summary>
    /// Opens the editor: for a new appointment at the slot or over the times stretched from it, or for the appointment. The default
    /// of Enter; with no <see cref="ScheduleOptions{TKey}.OpenEditor"/>, the action goes on to the ancestors.
    /// </summary>
    [Action("schedule::Open")]
    public sealed class Open : ScheduleAction
    {
        /// <inheritdoc/>
        internal override ScheduleStep Step => ScheduleStep.Open;
    }

    /// <summary>
    /// Deletes the appointment; the default of Delete. With no <see cref="ScheduleOptions{TKey}.Delete"/>, the action goes on to the
    /// ancestors.
    /// </summary>
    [Action("schedule::Delete")]
    public sealed class Delete : ScheduleAction
    {
        /// <inheritdoc/>
        internal override ScheduleStep Step => ScheduleStep.Delete;
    }

    /// <summary>
    /// Stretches the times from the slot to the slot above; the default of Shift+Up.
    /// </summary>
    [Action("schedule::StretchUp")]
    public sealed class StretchUp : ScheduleAction
    {
        /// <inheritdoc/>
        internal override ScheduleStep Step => ScheduleStep.StretchUp;
    }

    /// <summary>
    /// Stretches the times from the slot to the slot below; the default of Shift+Down.
    /// </summary>
    [Action("schedule::StretchDown")]
    public sealed class StretchDown : ScheduleAction
    {
        /// <inheritdoc/>
        internal override ScheduleStep Step => ScheduleStep.StretchDown;
    }

    /// <summary>
    /// Stretches the times from the slot a day back, within the days shown; the default of Shift+Left.
    /// </summary>
    [Action("schedule::StretchPrevious")]
    public sealed class StretchPrevious : ScheduleAction
    {
        /// <inheritdoc/>
        internal override ScheduleStep Step => ScheduleStep.StretchPrevious;
    }

    /// <summary>
    /// Stretches the times from the slot a day on, within the days shown; the default of Shift+Right.
    /// </summary>
    [Action("schedule::StretchNext")]
    public sealed class StretchNext : ScheduleAction
    {
        /// <inheritdoc/>
        internal override ScheduleStep Step => ScheduleStep.StretchNext;
    }
}
