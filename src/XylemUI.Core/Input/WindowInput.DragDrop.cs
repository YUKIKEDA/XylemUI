using System.Numerics;

namespace XylemUI;

// Drag and drop in the app (row DD1, design §7, "Drag and drop"): a drag source's press is armed; a mouse's move past the OS's drag
// size, or a touch's or a pen's press held still for 500 ms, starts the drag, which takes the capture to the source, opens the
// preview, and from then on hit tests each move for the drop target, until a release drops it or Esc, the window's deactivation,
// or a lost capture cancels it. One drag at a time in the app (AppDrag). It may go over another window of the app (row MW1, design
// §6.0.1, "窓をまたぐドラッグ"): the window it began in keeps the pointer's capture and finds the window under the pointer, and what
// touches a target, a preview, or a scroll container runs on the input of that window (DragSession.Over).
internal sealed partial class WindowInput : IExternalDropTarget
{
    // Flutter's EdgeDraggingAutoScroller: the overscroll counted at most (scrollable_helpers.dart line 256) and the speed for each
    // logical pixel of it, a reorderable list's default (reorderable_list.dart line 611).
    private const float AutoScrollMax = 20;
    private const float AutoScrollScalar = 50;

    // Flutter's kLongPressTimeout (gestures/constants.dart line 29), and the tooltip's long press (design §13.1).
    private static readonly TimeSpan LongPressDelay = TimeSpan.FromMilliseconds(500);

    private readonly DragArm _arm = new();
    private readonly AppDrag _appDrag;

    // A drag that left the window with a value the OS can take, to be handed to the OS once the input's delivery ends.
    private (DragSession Drag, ExternalDragData Data)? _promotion;

    /// <inheritdoc/>
    public DragEffects DropEnter(object value, int x, int y, DragEffects allowed, KeyModifiers modifiers)
    {
        ArgumentNullException.ThrowIfNull(value);
        return EnterFromOs(new DragSession(-1, value, new ExternalSourceEntry(value, allowed), null, default, Vector2.Zero), x, y, modifiers);
    }

    /// <inheritdoc/>
    public DragEffects DropReturn(int x, int y, KeyModifiers modifiers) =>
        _appDrag.Handed is { } drag
            ? EnterFromOs(new DragSession(-1, drag.Value, drag.Entry, null, default, drag.Grab) { Returned = true }, x, y, modifiers)
            : DragEffects.None;

    /// <inheritdoc/>
    public DragEffects DropOver(int x, int y, KeyModifiers modifiers)
    {
        if (OsDrag is not { } drag)
        {
            return DragEffects.None;
        }

        ReactiveRuntime.EnterBatch();
        try
        {
            MoveFromOs(drag, x, y, modifiers);
            return drag.Effect;
        }
        finally
        {
            ReactiveRuntime.ExitBatch();
        }
    }

    /// <inheritdoc/>
    public void DropLeave()
    {
        if (OsDrag is null)
        {
            return;
        }

        ReactiveRuntime.EnterBatch();
        try
        {
            EndDragSession(drop: false);
        }
        finally
        {
            ReactiveRuntime.ExitBatch();
        }
    }

    /// <inheritdoc/>
    public DragEffects Drop(int x, int y, KeyModifiers modifiers)
    {
        if (OsDrag is not { } drag)
        {
            return DragEffects.None;
        }

        ReactiveRuntime.EnterBatch();
        try
        {
            // OLE drops where the last move was; a drop elsewhere, or with other modifiers, chooses again first.
            if (drag.At.X != x || drag.At.Y != y || drag.Modifiers != modifiers)
            {
                MoveFromOs(drag, x, y, modifiers);
            }

            DragEffects effect = drag.TargetEntry is null ? DragEffects.None : drag.Effect;
            EndDragSession(drop: true);
            return effect;
        }
        finally
        {
            ReactiveRuntime.ExitBatch();
        }
    }

    // The drag over the window whose moves the OS gives, or null.
    private DragSession? OsDrag => _appDrag.Current is { PointerId: -1 } drag && drag.Over == this ? drag : null;

    // The drag that began in the window, whose pointer it has captured, or null.
    private DragSession? SourceDrag => _appDrag.Current is { } drag && drag.From == this ? drag : null;

    private DragEffects EnterFromOs(DragSession drag, int x, int y, KeyModifiers modifiers)
    {
        if (_appDrag.Current is not null)
        {
            return DragEffects.None;
        }

        ReactiveRuntime.EnterBatch();
        try
        {
            _appDrag.Current = drag;
            drag.Over = this;
            OpenPreview(drag);
            MoveFromOs(drag, x, y, modifiers);
            _window.NoteWork();
            return drag.Effect;
        }
        finally
        {
            ReactiveRuntime.ExitBatch();
        }
    }

    private void MoveFromOs(DragSession drag, int x, int y, KeyModifiers modifiers)
    {
        drag.At = External(x, y, modifiers);
        drag.Modifiers = modifiers;

        // The OS may pass over a disabled window and give the drag to the one behind it: nothing is dropped through a window that a
        // modal one keeps from input (design §6.0.1, "窓をまたぐドラッグ").
        drag.Covered =
            _window.Core is { IsClosed: false } core
            && (
                !core.TakesInput
                || (_appDrag.HasOtherWindows && _appDrag.WindowAt(core.Window.ClientToScreen(new Vector2(x, y))) is { TakesInput: false })
            );
        Retarget(drag);
    }

    /// <summary>
    /// Gets a value indicating whether a drag runs in the window.
    /// </summary>
    internal bool Dragging => _appDrag.Current is { } drag && (drag.From == this || drag.Over == this);

    /// <summary>
    /// Arms a drag from a drag source's press: the left button's down that reached the source in the bubble phase (design §7, "Drag
    /// and drop", "A press a part takes"). The innermost source the press reaches is armed; an outer one is not.
    /// </summary>
    /// <param name="e">The down.</param>
    /// <param name="source">The drag source.</param>
    /// <param name="entry">What it was made with.</param>
    internal void ArmDrag(in PointerEvent e, NodeHandle source, DragSourceEntry entry)
    {
        if (_appDrag.Current is not null || e.Button != PointerButton.Left || (_arm.Active && _arm.PointerId == e.PointerId))
        {
            return;
        }

        PointerState pointer = _pointers[e.PointerId];
        _arm.Active = true;
        _arm.PointerId = e.PointerId;
        _arm.Source = source;
        _arm.Entry = entry;
        _arm.DownAt = new Vector2(pointer.Last.X, pointer.Last.Y);
        _arm.Mouse = e.PointerType == PointerType.Mouse;
        if (!_arm.Mouse)
        {
            _arm.Ui = SynchronizationContext.Current;
            _arm.DueAt = _window.Time.GetElapsedTime(0) + LongPressDelay;
            if (_arm.Timer is null)
            {
                _arm.Timer = _window.Time.CreateTimer(
                    static state => ((WindowInput)state!).LongPressTick(),
                    this,
                    LongPressDelay,
                    Timeout.InfiniteTimeSpan
                );
            }
            else
            {
                _ = _arm.Timer.Change(LongPressDelay, Timeout.InfiniteTimeSpan);
            }
        }
    }

    /// <summary>
    /// Moves the capture of a pointer to a node, or releases it with none (design §7, "Drag and drop", "The explicit capture"): the
    /// node that had it gets a cancel along its route. The capture still ends when every button is up.
    /// </summary>
    /// <param name="pointerId">The pointer.</param>
    /// <param name="node">The node, or none.</param>
    internal void CapturePointer(int pointerId, NodeHandle node)
    {
        if (pointerId < 0 || pointerId >= _pointers.Length || !_pointers[pointerId].Live)
        {
            return;
        }

        PointerState pointer = _pointers[pointerId];
        NodeHandle old = CapturedNode(pointer);
        if (old == node || (!node.IsNone && !_tree.Nodes.IsAlive(node)))
        {
            return;
        }

        pointer.Capture = node;
        UiTree.NotePointerLetGo(_window);

        // Between presses too, the moves outside the window come while the window holds the OS's capture (Avalonia's Pointer.Capture asks
        // the platform). With a button down, the press took it, and its release gives it back.
        if (!node.IsNone)
        {
            TakeOsCapture(pointer);
        }
        else if (pointer.Last.Buttons == PointerButtons.None)
        {
            ReleaseOsCapture(pointer);
        }

        if (!old.IsNone)
        {
            Route(PointerEventKind.Cancel, old, pointer.Last, bubbleOnly: false);
        }

        // The hover follows the capture, as at its end.
        if (pointer.Inside)
        {
            UpdateHover(pointer, pointer.Last);
        }
    }

    /// <summary>
    /// Moves the drag's auto-scroll one frame on (design §7, "Drag and drop", "Auto-scroll at the edge"): while the preview's box, or
    /// the pointer's point with no preview, is past an edge of the scroll container last under the pointer, the container moves that
    /// way by the overscroll, at most 20 logical pixels, times 50 a second.
    /// </summary>
    /// <param name="frameTime">The frame's time.</param>
    /// <returns>Whether it scrolls on, and asks for the next frame.</returns>
    internal bool AdvanceDragScroll(TimeSpan frameTime)
    {
        if (_appDrag.Current is not { } drag || drag.Over != this || drag.Scroll.IsNone || !_tree.Nodes.IsAlive(drag.Scroll))
        {
            return false;
        }

        (float dx, float dy) = EdgeOverscroll(drag);
        if (dx == 0 && dy == 0)
        {
            drag.ScrolledAt = null;
            return false;
        }

        // The first frame past the edge starts the clock; each next one moves by the speed over the time since the one before. A frame
        // that moves the box no more (it reached its end) stops asking for frames, as Flutter's EdgeDraggingAutoScroller stops
        // (widgets/scrollable_helpers.dart lines 308 to 310, Issue #1241); a move of the drag starts the clock again.
        // A frame at the same time as the one before moves nothing and goes on, as the list box's band does.
        if (drag.ScrolledAt is { } before && frameTime > before)
        {
            float seconds = (float)(frameTime - before).TotalSeconds;
            if (!ScrollBy(drag.Scroll, new Vector2(dx, dy) * AutoScrollScalar * seconds, ScrollSource.App))
            {
                drag.ScrolledAt = null;
                return false;
            }

            Retarget(drag);
        }

        drag.ScrolledAt = frameTime;
        return true;
    }

    // How far the dragged box is past the edges of the drag's scroll container, on each axis that scrolls.
    private (float Dx, float Dy) EdgeOverscroll(DragSession drag)
    {
        ref readonly LayoutStyle style = ref _tree.Nodes.GetRef(drag.Scroll).Layout.Style;
        Rect box = _frames.WindowBox(drag.Scroll);
        Rect dragged = DraggedBox(drag);
        float dx = style.OverflowX == Overflow.Scroll ? Overscroll(dragged.X, dragged.X + dragged.Width, box.X, box.X + box.Width) : 0;
        float dy = style.OverflowY == Overflow.Scroll ? Overscroll(dragged.Y, dragged.Y + dragged.Height, box.Y, box.Y + box.Height) : 0;
        return (dx, dy);
    }

    // How far a box [start, end] is past the viewport [low, high] on one axis, at most AutoScrollMax: negative before it, positive
    // after it, 0 inside.
    private static float Overscroll(float start, float end, float low, float high) =>
        start < low ? -Math.Min(low - start, AutoScrollMax)
        : end > high ? Math.Min(end - high, AutoScrollMax)
        : 0;

    // The effect a drop chooses from the effects both sides allow: Alt for Link, Control for Copy, Move with neither (Avalonia's
    // InProcessDragSource.cs lines 83 to 96); one both do not allow gives way to the first of Move, Copy, and Link both allow.
    private static DragEffects ChooseEffect(DragEffects both, KeyModifiers modifiers)
    {
        DragEffects wanted =
            (modifiers & KeyModifiers.Alt) != 0 ? DragEffects.Link
            : (modifiers & KeyModifiers.Control) != 0 ? DragEffects.Copy
            : DragEffects.Move;
        if ((both & wanted) != 0)
        {
            return wanted;
        }

        return (both & DragEffects.Move) != 0 ? DragEffects.Move
            : (both & DragEffects.Copy) != 0 ? DragEffects.Copy
            : (both & DragEffects.Link) != 0 ? DragEffects.Link
            : DragEffects.None;
    }

    // The effect a drop from the OS chooses (PR #603's review): Copy with no key or Control, Move with Shift, Link with Control and
    // Shift (Microsoft's IDropTarget::DragOver page, but Copy with no key, as GPUI answers every drop, gpui_windows/src/window.rs lines
    // 1176, 1224, and 1266). Move tells the OS's source to remove its data (Microsoft's DROPEFFECT page), so a plain drop never asks
    // it. One both do not allow gives way to the first of Copy, Move, and Link both allow.
    private static DragEffects ChooseOsEffect(DragEffects both, KeyModifiers modifiers)
    {
        bool control = (modifiers & KeyModifiers.Control) != 0;
        bool shift = (modifiers & KeyModifiers.Shift) != 0;
        DragEffects wanted =
            control && shift ? DragEffects.Link
            : shift ? DragEffects.Move
            : DragEffects.Copy;
        if ((both & wanted) != 0)
        {
            return wanted;
        }

        return (both & DragEffects.Copy) != 0 ? DragEffects.Copy
            : (both & DragEffects.Move) != 0 ? DragEffects.Move
            : (both & DragEffects.Link) != 0 ? DragEffects.Link
            : DragEffects.None;
    }

    // A pointer's move while a drag is armed or runs: a mouse past the drag size starts the drag; a touch or a pen past the slop
    // before its long press disarms it; a running drag moves. The move of a release hands no drag to the OS: its button is up.
    private void DragMove(PointerState pointer, in PointerInput input, bool released)
    {
        if (_appDrag.Current is { } drag)
        {
            if (
                drag.From == this
                && drag.PointerId == input.PointerId
                && MoveDrag(drag, input)
                && !released
                && pointer.Type == PointerType.Mouse
                && (input.Buttons & PointerButtons.Left) != 0
                && !drag.ExternalRead
            )
            {
                Promote(drag);
            }

            return;
        }

        if (!_arm.Active || _arm.PointerId != input.PointerId)
        {
            return;
        }

        var at = new Vector2(input.X, input.Y);
        if (_arm.Mouse)
        {
            TextEditingSettings settings = _tree.TextEditing;
            if (Math.Abs(at.X - _arm.DownAt.X) > settings.DragWidth || Math.Abs(at.Y - _arm.DownAt.Y) > settings.DragHeight)
            {
                StartDrag(pointer, input);
            }
        }
        else if (Vector2.Distance(at, _arm.DownAt) > TouchSlop * _frames.Scale)
        {
            Disarm();
        }
    }

    // Moves the drag that began in the window to where the pointer is, in this window or another of the app. Returns whether the drag
    // still runs and the pointer is on none of them: the drag then stays in the window it was in last, whose scroll container goes on
    // past its edge.
    private bool MoveDrag(DragSession drag, in PointerInput input)
    {
        drag.Modifiers = input.Modifiers;
        drag.CapturedAt = (input.X, input.Y);
        bool outside = OutsideWindow(input);
        WindowInput? over = this;
        PointerInput at = input;
        if (_appDrag.HasOtherWindows && _window.Core is { IsClosed: false } core)
        {
            // Inside the client area too: another window of the app may lie over it.
            Vector2 screen = core.Window.ClientToScreen(new Vector2(input.X, input.Y));
            WindowCore? found = _appDrag.WindowAt(screen);
            if (found is not null && found != core)
            {
                outside = false;
                over = found is { TakesInput: true, IsClosed: false } ? found.Input : null;
            }
            else if (found is null && outside)
            {
                over = drag.Over ?? this;
            }

            if (over is not null && over != this)
            {
                Vector2 there = over._window.Core!.Window.ScreenToClient(screen);
                at = input with { X = (int)there.X, Y = (int)there.Y };
            }
        }

        if (!Enter(drag, over))
        {
            return false;
        }

        drag.At = at;
        if (over is null)
        {
            UpdateCursor();
            return false;
        }

        over.Retarget(drag);
        if (_appDrag.Current != drag)
        {
            return false;
        }

        // A move past an edge while the edge's scroll is idle (it stopped at an end, or never started) asks for a frame, which starts the
        // clock again (Issue #1241).
        if (
            drag.Over == over
            && drag.ScrolledAt is null
            && !drag.Scroll.IsNone
            && over._tree.Nodes.IsAlive(drag.Scroll)
            && over.EdgeOverscroll(drag) != default
        )
        {
            over._window.NoteWork();
        }

        return outside;
    }

    // Takes the drag into a window's tree, or into none: the window before it loses the target, the preview, and the scroll container.
    // Returns whether the drag still runs, as the leave's handler may end it.
    private bool Enter(DragSession drag, WindowInput? over)
    {
        if (drag.Over == over)
        {
            return true;
        }

        if (drag.Over is { } before)
        {
            before.LeaveTarget(drag);
            ClosePreview(drag);
            before._window.NoteWork();
        }

        if (_appDrag.Current != drag)
        {
            return false;
        }

        drag.Scroll = default;
        drag.ScrolledAt = null;
        drag.Over = over;
        over?.OpenPreview(drag);
        return true;
    }

    // The drag left the window's client area: when its source gives what the value is outside the app, the drag is handed to the
    // OS once this input's delivery ends (GPUI's promote_external_drag_to_platform, gpui/src/window.rs lines 5763 to 5791). A source
    // with none keeps the drag in the app, and is not asked again.
    private void Promote(DragSession drag)
    {
        drag.ExternalRead = true;
        if (drag.Entry.ReadExternal() is { } data)
        {
            _promotion = (drag, data);
        }
    }

    // Hands the drag to the OS: the target gets a leave and the preview closes, the window's capture goes to the OS's drag, and the
    // source's end runs with the effect the OS's drop chose. The OS took the release, so the press ends here as a lost capture.
    private void RunPromotion()
    {
        (DragSession drag, ExternalDragData data) = _promotion!.Value;
        _promotion = null;
        if (_appDrag.Current != drag)
        {
            return;
        }

        PointerState pointer = _pointers[drag.PointerId];
        ReactiveRuntime.EnterBatch();
        try
        {
            _appDrag.Current = null;
            if (drag.Over is { } over)
            {
                over.LeaveTarget(drag);
                ClosePreview(drag);
                over._window.NoteWork();
            }

            UpdateCursor();
        }
        finally
        {
            ReactiveRuntime.ExitBatch();
        }

        ReleaseOsCapture(pointer);
        DragEffects effect;
        _appDrag.Handed = drag;
        try
        {
            effect = _platform.StartExternalDrag(data, drag.Entry.Options.Allowed);
        }
        finally
        {
            _appDrag.Handed = null;
        }

        ReactiveRuntime.EnterBatch();
        try
        {
            drag.Entry.End(effect);
            if (pointer.Live)
            {
                CaptureLost(pointer, pointer.Last);
            }
        }
        finally
        {
            ReactiveRuntime.ExitBatch();
        }
    }

    // Whether a position is outside the window's client area.
    private bool OutsideWindow(in PointerInput input)
    {
        if (_window.Root.IsNone)
        {
            return false;
        }

        Rect window = _tree.Nodes.GetRef(_window.Root).Layout.Rect;
        var at = new Vector2(input.X, input.Y) / _frames.Scale;
        return at.X < 0 || at.Y < 0 || at.X >= window.Width || at.Y >= window.Height;
    }

    // A position of a drag from outside the app, as the input the drag's hit tests read.
    private static PointerInput External(int x, int y, KeyModifiers modifiers) =>
        new(PointerInputKind.Move, x, y, PointerButton.None, PointerButtons.Left, modifiers, 0, TimeSpan.Zero, PointerType.Mouse, PointerId: -1);

    // A pointer's release: the running drag drops; an armed one is disarmed.
    private void DragUp(in PointerInput input)
    {
        if (SourceDrag is { } drag && drag.PointerId == input.PointerId && input.Button == PointerButton.Left)
        {
            drag.Modifiers = input.Modifiers;
            if (drag.Over == this)
            {
                drag.At = input;
            }
            else if (drag.CapturedAt != (input.X, input.Y))
            {
                // Another window, or none, may be there.
                _ = MoveDrag(drag, input);
            }

            EndDragSession(drop: true);
        }

        if (_arm.Active && _arm.PointerId == input.PointerId)
        {
            Disarm();
        }
    }

    /// <summary>
    /// Cancels the drag of a pointer that began in the window, or disarms its press: its capture was lost, or no window of the app is
    /// active.
    /// </summary>
    /// <param name="pointerId">The pointer.</param>
    internal void CancelDrag(int pointerId)
    {
        if (SourceDrag is { } drag && drag.PointerId == pointerId)
        {
            EndDragSession(drop: false);
        }

        if (_arm.Active && _arm.PointerId == pointerId)
        {
            Disarm();
        }
    }

    // The window stopped being active. A drag of the app goes on while another of its windows becomes active, as when a drop target
    // activates its own (design §6.0.1, "窓をまたぐドラッグ"); the OS tells that window after this one.
    private void DragWindowDeactivated()
    {
        if (_arm.Active)
        {
            Disarm();
        }

        if (OsDrag is not null)
        {
            EndDragSession(drop: false);
        }
        else if (_appDrag.Current is { From: { } from } drag)
        {
            if (_appDrag.HasOtherWindows)
            {
                _appDrag.CancelUnlessActive();
            }
            else
            {
                from.CancelDrag(drag.PointerId);
            }
        }
    }

    /// <summary>
    /// Takes the window, which closed, out of the app's drag (design §6.0.1, "窓をまたぐドラッグ"): a drag that began in it is cancelled,
    /// and one over it leaves it and finds a window again at its next move.
    /// </summary>
    internal void LeaveDrag()
    {
        if (!Dragging)
        {
            return;
        }

        ReactiveRuntime.EnterBatch();
        try
        {
            DragSession drag = _appDrag.Current!;
            if (drag.From is not { } from || from == this)
            {
                EndDragSession(drop: false);
            }
            else if (Enter(drag, null))
            {
                from.UpdateCursor();
            }
        }
        finally
        {
            ReactiveRuntime.ExitBatch();
        }
    }

    // A key while a drag runs: Esc cancels it and is taken; a change of the modifier keys chooses the effect again.
    private bool DragKey(in KeyInput input)
    {
        if (_appDrag.Current is not { } drag)
        {
            return false;
        }

        if (input.Kind == KeyEventKind.Down && input.Key == Key.Escape)
        {
            EndDragSession(drop: false);
            return true;
        }

        if (input.Modifiers != drag.Modifiers)
        {
            drag.Modifiers = input.Modifiers;
            drag.Over?.Retarget(drag);
        }

        return false;
    }

    private void Disarm()
    {
        _arm.Active = false;
        _arm.Source = default;
        _arm.Entry = null;
        _ = _arm.Timer?.Change(Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
    }

    /// <summary>
    /// Stops the timers of the input, whose window closed: a long press that waits and the keys kept for a longer binding do nothing.
    /// </summary>
    internal void StopTimers()
    {
        Disarm();
        _arm.Timer?.Dispose();
        _arm.Timer = null;
        DisarmLongPress();
        _longPress.Timer?.Dispose();
        _longPress.Timer = null;
        ClearPendingKeys();
        _pendingTimer?.Dispose();
        _pendingTimer = null;
    }

    // The long press's timer may fire on another thread: its work runs on the UI thread.
    private void LongPressTick()
    {
        if (_arm.Ui is { } ui && SynchronizationContext.Current != ui)
        {
            ui.Post(static state => ((WindowInput)state!).LongPressElapsed(), this);
            return;
        }

        LongPressElapsed();
    }

    private void LongPressElapsed()
    {
        if (!_arm.Active || _arm.Mouse || _appDrag.Current is not null)
        {
            return;
        }

        // A callback posted before this press finds time left, and waits for it.
        if (TimerWait.Left(_arm.DueAt, _window.Time.GetElapsedTime(0)) is { } left)
        {
            _ = _arm.Timer?.Change(left, Timeout.InfiniteTimeSpan);
            return;
        }

        PointerState pointer = _pointers[_arm.PointerId];
        if (!pointer.Live || (pointer.Last.Buttons & PointerButtons.Left) == 0)
        {
            Disarm();
            return;
        }

        // The app's callbacks run in one batch, as in an input's delivery.
        ReactiveRuntime.EnterBatch();
        try
        {
            StartDrag(pointer, pointer.Last);
        }
        finally
        {
            ReactiveRuntime.ExitBatch();
        }
    }

    // The armed press starts a drag: the source gives its value, takes the capture, and its press gives no click; the preview opens.
    private void StartDrag(PointerState pointer, in PointerInput input)
    {
        DragSourceEntry entry = _arm.Entry!;
        NodeHandle source = _arm.Source;
        Vector2 down = _arm.DownAt / _frames.Scale;
        Disarm();
        if (!_tree.Nodes.IsAlive(source) || entry.Take() is not { } value)
        {
            return;
        }

        Rect box = _frames.WindowBox(source);
        var drag = new DragSession(input.PointerId, value, entry, this, source, down - new Vector2(box.X, box.Y)) { Over = this, At = input };
        _appDrag.Current = drag;
        pointer.ClickOrigin = default;
        ClearPressed(pointer);
        CapturePointer(input.PointerId, source);
        OpenPreview(drag);
        _ = MoveDrag(drag, input);
        _window.NoteWork();
    }

    // Hit tests the drag's last position in this window, the one it is over, for the drop target, sends it the enter, the over, or the
    // leave, and moves the preview.
    private void Retarget(DragSession drag)
    {
        Vector2 position = new Vector2(drag.At.X, drag.At.Y) / _frames.Scale;
        NodeHandle hit = drag.Covered ? default : HitAt(drag.At);
        NodeHandle target = default;
        DropTargetEntry? entry = null;
        DragEffects effect = DragEffects.None;
        NodeHandle scroll = default;
        Dictionary<NodeHandle, DropTargetEntry>? targets = _tree.DropTargets;
        for (NodeHandle node = hit; !node.IsNone; node = _tree.Nodes.GetRef(node).Parent)
        {
            ref UiNode n = ref _tree.Nodes.GetRef(node);
            if (scroll.IsNone && n.Layout.Style.IsScrollContainer)
            {
                scroll = node;
            }

            if (
                target.IsNone
                && targets is not null
                && (n.Pseudo & PseudoState.Disabled) == 0
                && targets.TryGetValue(node, out DropTargetEntry? candidate)
                && candidate.Takes(drag.Value, position - TopLeft(node))
            )
            {
                DragEffects both = drag.Entry.Options.Allowed & candidate.Accepts;
                DragEffects chosen = drag is { PointerId: < 0, Returned: false }
                    ? ChooseOsEffect(both, drag.Modifiers)
                    : ChooseEffect(both, drag.Modifiers);
                if (chosen != DragEffects.None)
                {
                    (target, entry, effect) = (node, candidate, chosen);
                }
            }
        }

        if (!scroll.IsNone || drag.Covered)
        {
            drag.Scroll = scroll;
        }

        if (target != drag.Target)
        {
            LeaveTarget(drag);

            // The leave's handler ended the drag, closed this window, or removed the next target.
            if (_appDrag.Current != drag || drag.Over != this)
            {
                return;
            }

            if (!_tree.Nodes.IsAlive(target))
            {
                (target, entry, effect) = (default, null, DragEffects.None);
            }

            drag.Target = target;
            drag.TargetEntry = entry;
            drag.Effect = effect;
            if (entry is not null)
            {
                _tree.SetPseudoState(target, PseudoState.DragOver, on: true);
                entry.Send(DropCall.Enter, drag.Value, position - TopLeft(target), effect, drag.Modifiers);
            }
        }
        else if (entry is not null)
        {
            drag.Effect = effect;
            entry.Send(DropCall.Over, drag.Value, position - TopLeft(target), effect, drag.Modifiers);
        }

        MovePreview(drag, position);
        drag.From?.UpdateCursor();
    }

    // The drag's target, if any and still there, gets a leave and loses its drag-over state.
    private void LeaveTarget(DragSession drag)
    {
        if (drag.TargetEntry is { } old && _tree.Nodes.IsAlive(drag.Target))
        {
            _tree.SetPseudoState(drag.Target, PseudoState.DragOver, on: false);
            Vector2 position = new Vector2(drag.At.X, drag.At.Y) / _frames.Scale;
            old.Send(DropCall.Leave, drag.Value, position - TopLeft(drag.Target), drag.Effect, drag.Modifiers);
        }

        drag.Target = default;
        drag.TargetEntry = null;
        drag.Effect = DragEffects.None;
    }

    // Ends the drag once, by whichever way out (design §7, "Drag and drop", "The ways in and out"): the target gets the drop or a
    // leave, the source its end with the effect, the preview closes, and the drag-over state goes.
    private void EndDragSession(bool drop)
    {
        if (_appDrag.Current is not { } drag)
        {
            return;
        }

        _appDrag.Current = null;
        WindowInput held = drag.From ?? this;
        UiTree.NotePointerLetGo(held._window);
        DragEffects effect = drag.Over?.EndOver(drag, drop) ?? DragEffects.None;

        // The end of a drag the OS runs comes when the OS's drag ends (RunPromotion).
        if (!drag.Returned)
        {
            drag.Entry.End(effect);
        }

        if (drag.From is { } from)
        {
            from.UpdateCursor();
            from._window.NoteWork();
        }
    }

    // The window's part of a drag's end: the target gets the drop or a leave, and the preview closes. Returns the drop's effect.
    private DragEffects EndOver(DragSession drag, bool drop)
    {
        DragEffects effect = DragEffects.None;
        if (drop && drag.TargetEntry is { } entry && _tree.Nodes.IsAlive(drag.Target))
        {
            effect = drag.Effect;
            _tree.SetPseudoState(drag.Target, PseudoState.DragOver, on: false);
            Vector2 position = new Vector2(drag.At.X, drag.At.Y) / _frames.Scale;
            entry.Send(DropCall.Drop, drag.Value, position - TopLeft(drag.Target), effect, drag.Modifiers);
        }
        else
        {
            LeaveTarget(drag);
        }

        ClosePreview(drag);
        _window.NoteWork();
        return effect;
    }

    // Shows the drag's preview in this window: the source's own in the source's window, and one made for this window in another, in a scope
    // under the source's (design §6.0.1, "窓をまたぐドラッグ"). The new one is as large in logical pixels, at this window's scale.
    private void OpenPreview(DragSession drag)
    {
        DragSourceEntry entry = drag.Entry;
        if (entry.PreviewWindow == _window)
        {
            entry.PreviewOpen!.Set(true);
            drag.Preview = entry.Preview;
        }
        else if (entry.PreviewWindow is not null)
        {
            drag.PreviewScope = entry.MakePreview(_window, out PopupBlock? preview);
            drag.Preview = preview;
        }
    }

    private static void ClosePreview(DragSession drag)
    {
        if (drag.PreviewScope.IsNone)
        {
            drag.Entry.PreviewOpen?.Set(false);
        }
        else if (Scope.IsAlive(drag.PreviewScope))
        {
            Scope.Dispose(drag.PreviewScope);
        }

        drag.PreviewScope = default;
        drag.Preview = null;
    }

    // Puts the preview's top left where the pointer is, less where the source was pressed.
    private void MovePreview(DragSession drag, Vector2 position)
    {
        if (drag.Preview is { } preview)
        {
            _window.Popups.MoveDragImage(preview.Popup, position - drag.Grab);
        }
    }

    // The box the auto-scroll tests: the preview's, or the pointer's point with no preview, in the window's logical pixels.
    private Rect DraggedBox(DragSession drag)
    {
        if (drag.Preview?.Popup is { } popup && _tree.Nodes.IsAlive(popup.Frame))
        {
            return _tree.Nodes.GetRef(popup.Frame).Layout.Rect;
        }

        Vector2 position = new Vector2(drag.At.X, drag.At.Y) / _frames.Scale;
        return new Rect(position.X, position.Y, 0, 0);
    }

    private Vector2 TopLeft(NodeHandle node)
    {
        Rect box = _frames.WindowBox(node);
        return new Vector2(box.X, box.Y);
    }

    // A press that may start a drag: one at a time in a window, its timer kept for the next.
    private sealed class DragArm
    {
        public bool Active;
        public int PointerId;
        public NodeHandle Source;
        public DragSourceEntry? Entry;
        public Vector2 DownAt;
        public bool Mouse;
        public TimeSpan DueAt;
        public SynchronizationContext? Ui;
        public ITimer? Timer;
    }
}
