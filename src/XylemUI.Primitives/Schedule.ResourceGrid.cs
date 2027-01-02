using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.Primitives;

/// <content>
/// What the schedule asks of a grid that shows each resource apart: the timeline, and the columns side by side.
/// </content>
public static partial class Primitive
{
    private sealed partial class ScheduleState<TKey>
    {
        // A grid with a row or a column for each resource, in which an appointment has a box for each of its resources.
        private abstract class ResourceGrid
        {
            /// <summary>
            /// Returns the appointment a node is the box of, or <see langword="null"/>.
            /// </summary>
            /// <param name="node">The node.</param>
            /// <returns>The appointment.</returns>
            public abstract Appointment<TKey>? AppointmentAt(NodeHandle node);

            /// <summary>
            /// Returns the appointment that takes the focus when a box's goes: the next of its row or column, else the one before.
            /// </summary>
            /// <param name="node">The box.</param>
            /// <returns>The appointment, or <see langword="null"/> when there is no other.</returns>
            public abstract Appointment<TKey>? After(NodeHandle node);

            /// <summary>
            /// Has the slot with the resource of a box, so that what takes the focus after it is there.
            /// </summary>
            /// <param name="node">The box; any other node changes nothing.</param>
            public abstract void StayIn(NodeHandle node);

            /// <summary>
            /// Returns an appointment's box with the resource of the slot.
            /// </summary>
            /// <param name="key">The appointment's key.</param>
            /// <returns>The box, or none when there is none made.</returns>
            public abstract NodeHandle BoxInRow(TKey key);

            /// <summary>
            /// Gives the focus to an appointment with the resource of the slot, else to the slot.
            /// </summary>
            /// <param name="key">The appointment's key.</param>
            public abstract void FocusNear(TKey key);

            /// <summary>
            /// Returns the part that shows of an appointment's box, the one that has the focus first, or <see langword="null"/>.
            /// </summary>
            /// <param name="key">The appointment's key.</param>
            /// <returns>The box in the window.</returns>
            public abstract Rect? BoxOf(TKey key);

            /// <summary>
            /// Follows the focus to a node of the grid.
            /// </summary>
            /// <param name="node">The node that took it.</param>
            public abstract void FocusIn(NodeHandle node);

            /// <summary>
            /// Does what a key asks.
            /// </summary>
            /// <param name="target">The node that has the focus.</param>
            /// <param name="step">The step.</param>
            /// <returns>Whether the step was the grid's.</returns>
            public abstract bool Act(NodeHandle target, ScheduleStep step);

            /// <summary>
            /// Scrolls the slot into view.
            /// </summary>
            public abstract void RevealSlot();
        }
    }
}
