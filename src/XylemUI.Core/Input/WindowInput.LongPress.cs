using System.Numerics;

namespace XylemUI;

// The long press of a touch or a pen (row I2, design §7, "Gestures"): a press of the left button held within the touch slop for 500
// ms gives the node pressed a LongPress at the press's point; its later moves give LongPressMove and its release LongPressEnd, with
// the offset from the press, and the press gives no click. The mouse gives none (Avalonia's IsHoldWithMouseEnabled, false by
// default). Only a press under a handler of a long press waits for one; on a drag source, it waits 500 ms more than the drag (row
// DD1). One long press at a time in a window.
internal sealed partial class WindowInput
{
    private readonly LongPressArm _longPress = new();

    // After the route of a press: a touch's or a pen's press of the left button on a node arms the long press, unless neither the node nor an ancestor handles a long press: such a press clicks however long it is held (Flutter's
    // tap has no time limit; only a long press recognizer that wins takes it, gestures/long_press.dart lines 641 to 646).
    private void ArmLongPress(PointerState pointer, in PointerInput input, NodeHandle target)
    {
        if (
            pointer.Type == PointerType.Mouse
            || input.Button != PointerButton.Left
            || target.IsNone
            || _longPress.Active
            || !HandlesLongPress(target)
        )
        {
            return;
        }

        _longPress.Active = true;
        _longPress.Fired = false;
        _longPress.PointerId = input.PointerId;
        _longPress.Target = target;
        _longPress.DownAt = new Vector2(input.X, input.Y);
        _longPress.Ui = SynchronizationContext.Current;

        // A press that armed a drag starts it at 500 ms, and is a long press 500 ms after, if it has not moved past the slop: the
        // long press then cancels the drag (design §7, "Gestures", decision 13; WinUI's ContextMenuProcessor waits a timer of its own
        // over a part that drags).
        TimeSpan delay = _arm.Active && _arm.PointerId == input.PointerId ? LongPressDelay + LongPressDelay : LongPressDelay;
        _longPress.DueAt = _window.Time.GetElapsedTime(0) + delay;
        if (_longPress.Timer is null)
        {
            _longPress.Timer = _window.Time.CreateTimer(static state => ((WindowInput)state!).HoldTimerTick(), this, delay, Timeout.InfiniteTimeSpan);
        }
        else
        {
            _ = _longPress.Timer.Change(delay, Timeout.InfiniteTimeSpan);
        }
    }

    // Whether the node or an ancestor has a handler of a long press's events.
    private bool HandlesLongPress(NodeHandle target)
    {
        for (NodeHandle node = target; !node.IsNone; node = _tree.Nodes.GetRef(node).Parent)
        {
            if (_tree.Nodes.GetRef(node).Input is { } input)
            {
                foreach (HandlerEntry entry in input.Handlers)
                {
                    if (entry.Kind is PointerEventKind.LongPress or PointerEventKind.LongPressMove or PointerEventKind.LongPressEnd)
                    {
                        return true;
                    }
                }
            }
        }

        return false;
    }

    // A move of the pointer that pressed: past the slop before the 500 ms it ends the long press; after it, it is a LongPressMove.
    private void LongPressMove(PointerState pointer, in PointerInput input)
    {
        if (!_longPress.Active || _longPress.PointerId != input.PointerId)
        {
            return;
        }

        if (_longPress.Fired)
        {
            RouteLongPress(PointerEventKind.LongPressMove, pointer, input);
            return;
        }

        if (Vector2.Distance(new Vector2(input.X, input.Y), _longPress.DownAt) > TouchSlop * _frames.Scale)
        {
            DisarmLongPress();
        }
    }

    // After the route of a release: a long press that fired ends with LongPressEnd at the release's point.
    private void LongPressUp(PointerState pointer, in PointerInput input)
    {
        if (!_longPress.Active || _longPress.PointerId != input.PointerId || input.Button != PointerButton.Left)
        {
            return;
        }

        bool fired = _longPress.Fired;
        if (fired)
        {
            RouteLongPress(PointerEventKind.LongPressEnd, pointer, input);
        }

        DisarmLongPress();
    }

    // The pointer's press ended without a release (a lost capture, a leave, the scroll that took it): no long press.
    private void EndLongPress(int pointerId)
    {
        if (_longPress.Active && _longPress.PointerId == pointerId)
        {
            DisarmLongPress();
        }
    }

    private void DisarmLongPress()
    {
        _longPress.Active = false;
        _longPress.Fired = false;
        _longPress.Target = default;
        _ = _longPress.Timer?.Change(Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
    }

    // The timer may ring on another thread: its work runs on the UI thread.
    private void HoldTimerTick()
    {
        if (_longPress.Ui is { } ui && SynchronizationContext.Current != ui)
        {
            ui.Post(static state => ((WindowInput)state!).HoldElapsed(), this);
            return;
        }

        HoldElapsed();
    }

    private void HoldElapsed()
    {
        if (!_longPress.Active || _longPress.Fired)
        {
            return;
        }

        // A tick posted before this press finds time left, and waits for it (the drag's long press, Issue #1191).
        if (TimerWait.Left(_longPress.DueAt, _window.Time.GetElapsedTime(0)) is { } left)
        {
            _ = _longPress.Timer?.Change(left, Timeout.InfiniteTimeSpan);
            return;
        }

        PointerState pointer = _pointers[_longPress.PointerId];
        if (!pointer.Live || (pointer.Last.Buttons & PointerButtons.Left) == 0 || !_tree.Nodes.IsAlive(_longPress.Target))
        {
            DisarmLongPress();
            return;
        }

        // The press is a long press now: its release clicks nothing, neither the node nor a link of a text it pressed.
        _longPress.Fired = true;
        pointer.ClickOrigin = default;
        pointer.PressedLinkLeaf = default;
        pointer.PressedLink = -1;
        PointerInput at = pointer.Last with { X = (int)_longPress.DownAt.X, Y = (int)_longPress.DownAt.Y, Delta = default };

        // The drag the press started gives way to the long press, with no drop.
        CancelDrag(_longPress.PointerId);
        int popups = _window.Popups.Count;
        ReactiveRuntime.EnterBatch();
        try
        {
            Route(PointerEventKind.LongPress, _longPress.Target, at, bubbleOnly: false);
        }
        finally
        {
            ReactiveRuntime.ExitBatch();
        }

        // A handler opened a popup (a context menu): the finger is over it now, and its moves and release go to no long press.
        if (_window.Popups.Count > popups)
        {
            DisarmLongPress();
        }
    }

    // A LongPressMove or a LongPressEnd at the input's point, with its offset from the press in logical pixels.
    private void RouteLongPress(PointerEventKind kind, PointerState pointer, in PointerInput input)
    {
        if (!_tree.Nodes.IsAlive(_longPress.Target))
        {
            return;
        }

        Vector2 offset = (new Vector2(input.X, input.Y) - _longPress.DownAt) / _frames.Scale;
        Route(kind, _longPress.Target, input with { Delta = offset }, bubbleOnly: false);
    }

    private sealed class LongPressArm
    {
        public bool Active;
        public bool Fired;
        public int PointerId;
        public TimeSpan DueAt;
        public NodeHandle Target;
        public Vector2 DownAt;
        public SynchronizationContext? Ui;
        public ITimer? Timer;
    }
}
