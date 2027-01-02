using System.Numerics;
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
            /// Gives the focus to an appointment with the resource of the slot, else with the first of its others that shows it, else to the
            /// slot.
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

            /// <summary>
            /// Gets the scroll of the grid.
            /// </summary>
            public abstract ScrollState Scroll { get; }

            /// <summary>
            /// Arms a drag from a press on an appointment's box or on a free time.
            /// </summary>
            /// <param name="e">The press.</param>
            /// <returns>Whether the press was the grid's.</returns>
            public abstract bool Arm(in PointerEvent e);

            /// <summary>
            /// Arms a drag from a long press on an appointment, which it selects and gives the focus, or on a free time.
            /// </summary>
            /// <param name="e">The long press.</param>
            /// <returns>Whether the press was the grid's; the drag has begun then, unless the appointment does not move.</returns>
            public abstract bool ArmLong(in PointerEvent e);

            /// <summary>
            /// Returns the cursor over a box before a press: the one that resizes over the edges along the time.
            /// </summary>
            /// <param name="target">The node under the pointer.</param>
            /// <param name="at">Where the pointer is in the window.</param>
            /// <param name="input">The window's input.</param>
            /// <param name="box">The box, or none.</param>
            /// <returns>The cursor, or <see langword="null"/> for the box's own.</returns>
            public abstract CursorKind? EdgeCursor(NodeHandle target, Vector2 at, WindowInput input, out NodeHandle box);

            /// <summary>
            /// Returns the cell and the row or the column under a place in the window. The cell is a day in a row of whole days, else a
            /// slot; a resize and a trace stay with the resource they started in.
            /// </summary>
            /// <param name="at">The place.</param>
            /// <param name="row">What the row or the column stands for.</param>
            /// <returns>The cell.</returns>
            public abstract ScheduleCell CellAt(Vector2 at, out (ScheduleTimelineRowKind Kind, string Name) row);

            /// <summary>
            /// Shows the box of the appointment where it would go: with the resource under the pointer, over the time it would have.
            /// </summary>
            /// <param name="appointment">The appointment.</param>
            /// <param name="row">What the row or the column stands for.</param>
            public abstract void ShowTarget(Appointment<TKey> appointment, (ScheduleTimelineRowKind Kind, string Name) row);

            /// <summary>
            /// Shows the times traced, with the resource they started in.
            /// </summary>
            /// <param name="range">The times.</param>
            public virtual void ShowRange(in ScheduleRange range) { }

            /// <summary>
            /// Sets the opacity of the boxes of an appointment that are not among the schedule's own.
            /// </summary>
            /// <param name="key">The appointment's key.</param>
            /// <param name="opacity">The opacity.</param>
            public virtual void MarkDragged(TKey key, float opacity) { }

            /// <summary>
            /// Gives the focus to the slot where a trace starts, with no scroll.
            /// </summary>
            /// <param name="from">The cell the trace starts in.</param>
            public abstract void FocusTraceSlot(ScheduleCell from);

            /// <summary>
            /// Ends a trace: the slot goes to its start, and the editor opens for a new appointment of the resource.
            /// </summary>
            /// <param name="range">The times traced.</param>
            public abstract void EndTrace(in ScheduleRange range);

            /// <summary>
            /// Opens the editor for a new appointment at the slot, with the slot's resource.
            /// </summary>
            /// <returns>Whether there was a place to make it in.</returns>
            public abstract bool RequestAtSlot();

            /// <summary>
            /// Gets whether the keys stretch the times from the slot that way.
            /// </summary>
            /// <param name="step">The step.</param>
            /// <returns>Whether they do.</returns>
            public virtual bool Stretches(ScheduleStep step) => true;

            /// <summary>
            /// Gives the focus to the box the drag held, and has the slot where it was dropped: once the app's data has the change, the
            /// focus goes to the box there.
            /// </summary>
            /// <param name="key">The appointment's key.</param>
            public abstract void FocusDropped(TKey key);

            /// <summary>
            /// Has the slot with a resource, so that what takes the focus once the app's data changes is there.
            /// </summary>
            /// <param name="row">What the row or the column stands for.</param>
            public abstract void StayInRow((ScheduleTimelineRowKind Kind, string Name) row);

            /// <summary>
            /// Gives the focus, once the app's data has a change of a series, to the box with the slot's resource of the occurrence
            /// at the times it was dropped at, else of the one held, else to the slot at those times.
            /// </summary>
            /// <param name="landed">The change.</param>
            public abstract void FocusSeries(in AppointmentChange<TKey> landed);

            /// <summary>
            /// Returns how far the pointer is into the room at the edges that scrolls the grid, in each direction: negative at the
            /// left and the top, positive at the right and the bottom.
            /// </summary>
            /// <param name="pointer">The pointer in the window.</param>
            /// <param name="pressedAt">Where the press was.</param>
            /// <param name="room">The room at an edge.</param>
            /// <returns>How far in each direction.</returns>
            public abstract Vector2 PastEdge(Vector2 pointer, Vector2 pressedAt, float room);

            /// <summary>
            /// Returns the edge the pointer waits at to turn to the days before or after: none in a grid that does not turn.
            /// </summary>
            /// <param name="pointer">The pointer in the window.</param>
            /// <param name="pressedAt">Where the press was.</param>
            /// <param name="room">The room at an edge.</param>
            /// <returns>-1 at the left, 1 at the right, 0 for no wait.</returns>
            public virtual int TurnAt(Vector2 pointer, Vector2 pressedAt, float room) => 0;

            /// <summary>
            /// Scrolls the grid by an amount, and returns whether it moved.
            /// </summary>
            /// <param name="by">The amount.</param>
            /// <returns>Whether the scroll changed.</returns>
            public bool ScrollBy(Vector2 by)
            {
                Vector2 offset = Scroll.OffsetValue;
                Scroll.ScrollTo(offset + by);
                return Scroll.OffsetValue != offset;
            }

            // The room inside the edge on the side the pointer has moved to: a press near an edge scrolls only once it moves that way.
            protected static float Past(float fromStart, float toEnd, float moved, float room) =>
                fromStart < room && moved < 0 ? Math.Max(fromStart, 0) - room
                : toEnd < room && moved > 0 ? room - Math.Max(toEnd, 0)
                : 0;

            // The resource a row or a column stands for: none for those given to nobody, and for every appointment where the app gives no
            // resources.
            protected static IReadOnlyList<string> ResourcesOf((ScheduleTimelineRowKind Kind, string Name) row) =>
                ResourceOf(row) is { } key ? [key] : [];
        }
    }
}
