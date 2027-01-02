using System.Numerics;

namespace XylemUI;

// A touch's and a pen's drag of a scroll container, and its fling (row I1b, design §7, "Touch and pen"): the drag starts when a
// press's move, bubbling, reaches a scroll container past 18 logical pixels along the container's axes, and the release's
// velocity, from Flutter's VelocityTracker, flings it with Flutter's ClampingScrollSimulation, one frame at a time.
internal sealed partial class WindowInput
{
    // Flutter's kMinFlingVelocity and kMaxFlingVelocity (gestures/constants.dart lines 90 and 95), in logical pixels a second.
    private const double MinFlingVelocity = 50;
    private const double MaxFlingVelocity = 8_000;

    // Flutter's default spring of a scroll's ballistics, which a snapping container's release moves by (design §3.4.1, "スナップ",
    // question 54): mass 0.5, stiffness 100, and a damping ratio of 1.1 (widgets/scroll_physics.dart lines 411 to 415), whose damping
    // is ratio × 2√(mass × stiffness) (physics/spring_simulation.dart lines 40 to 44).
    private static readonly Spring SnapSpring = new(100, 1.1f * 2 * MathF.Sqrt(0.5f * 100), 0.5f);

    // The drags and flings running, few at a time, and the ones that ended, kept to be used again.
    private readonly List<ScrollDrag> _drags = new(4);
    private readonly Stack<ScrollDrag> _spareDrags = new(4);

    /// <summary>
    /// Moves the flings one frame on (design §7, "Touch and pen"): each container's position becomes the fling's at the frame's
    /// time, counted from the first frame of the fling; a fling ends when its time is over or the position reaches an end of the
    /// range. The frames call it after the scroll ranges are written.
    /// </summary>
    /// <param name="frameTime">The frame's time (<see cref="WindowFrames.FrameTime"/>).</param>
    /// <returns>Whether a fling goes on, and asks for the next frame.</returns>
    internal bool AdvanceFlings(TimeSpan frameTime)
    {
        bool more = false;
        for (int i = _drags.Count - 1; i >= 0; i--)
        {
            ScrollDrag drag = _drags[i];
            if (!drag.Flinging)
            {
                continue;
            }

            if (drag.Swipe is { } swipe)
            {
                if (SettleSwipe(drag, swipe, frameTime))
                {
                    more = true;
                }

                continue;
            }

            // A move by index after the fling started ends it (ScrollState.IndexMoves).
            if (!_tree.Nodes.IsAlive(drag.Container) || (_tree.ScrollStateOf(drag.Container) is { } moved && moved.IndexMoves != drag.IndexMoves))
            {
                Release(drag);
                continue;
            }

            if (!drag.Started)
            {
                drag.Started = true;
                drag.Start = frameTime;
                drag.Last = frameTime;
            }

            double t = (frameTime - drag.Start).TotalSeconds;
            ScrollState state = _tree.ScrollStateFor(drag.Container);
            Vector2 current = state.OffsetValue;
            Vector2 max = state.MaxOffsetValue;
            Vector2 next = current;

            // What a layout moved the position by since the last frame, to keep what shows in place, moves the fling's way too.
            Vector2 corrected = state.Corrected - drag.Corrected;
            if (corrected != Vector2.Zero)
            {
                drag.Corrected = state.Corrected;
                drag.Shift += corrected;
                drag.SnapPosition += corrected;
                drag.SnapTarget += corrected;
            }

            if (drag.Snapping)
            {
                double seconds = (frameTime - drag.Last).TotalSeconds;
                drag.Last = frameTime;
                next = Settle(drag, max, seconds);
            }
            else if (drag.FlingX)
            {
                next.X = Step(ref drag.FlingX, drag.X, t, drag.Shift.X, max.X);
            }

            if (!drag.Snapping && drag.FlingY)
            {
                next.Y = Step(ref drag.FlingY, drag.Y, t, drag.Shift.Y, max.Y);
            }

            if (next != current)
            {
                _ = state.SetOffset(next, ScrollSource.Pan);
            }

            if (drag.FlingX || drag.FlingY)
            {
                more = true;
            }
            else
            {
                Release(drag);
            }
        }

        // The factor's flow after a pinch (decision 14).
        return AdvanceZoomFling(frameTime) | more;
    }

    // One frame of a swipe's spring toward where its release sent the pages, as a snapping container's (Settle): the pages move by
    // the spring's step, and come to rest on the target once within 1/s logical pixels and slower than 1/(0.05 s) a second. Returns
    // whether the spring goes on.
    private bool SettleSwipe(ScrollDrag drag, ISwipeHost swipe, TimeSpan frameTime)
    {
        if (!_tree.Nodes.IsAlive(drag.Container))
        {
            Release(drag);
            swipe.SwipeSettled();
            return false;
        }

        if (!drag.Started)
        {
            drag.Started = true;
            drag.Last = frameTime;
        }

        double seconds = (frameTime - drag.Last).TotalSeconds;
        drag.Last = frameTime;
        float position = drag.SnapPosition.X;
        float target = drag.SnapTarget.X;
        SnapSpring.Step(ref position, ref drag.SnapVelocity.X, target, seconds);
        bool rest = MathF.Abs(position - target) < 1 / _frames.Scale && MathF.Abs(drag.SnapVelocity.X) < 1 / (0.050f * _frames.Scale);
        if (rest)
        {
            position = target;
        }

        float moved = position - drag.SnapPosition.X;
        drag.SnapPosition.X = position;
        if (moved != 0)
        {
            swipe.SwipeMoved(moved);
        }

        if (!rest)
        {
            return true;
        }

        Release(drag);
        swipe.SwipeSettled();
        return false;
    }

    // One axis of a fling at t seconds: its position, kept in the range; the axis stops when its time is over or the range cut it
    // (Flutter's BallisticScrollActivity goes idle when the position does not move all the way, scroll_activity.dart lines 620 to
    // 621).
    private static float Step(ref bool running, in ClampingFling fling, double t, float shift, float max)
    {
        double position = fling.At(t) + shift;
        double kept = Math.Clamp(position, 0, max);
        if (kept != position || t >= fling.Duration)
        {
            running = false;
        }

        return (float)kept;
    }

    // One frame of a snapping container's springs: each axis that runs moves toward its border, kept in the range, and stops on it
    // once it is within 1/s logical pixels and slower than 1/(0.05 s) a second, s the window's scale (Flutter's toleranceFor,
    // widgets/scroll_physics.dart lines 439 to 444, and ScrollSpringSimulation, physics/spring_simulation.dart lines 259 to 262 and
    // 280). Returns the position.
    private Vector2 Settle(ScrollDrag drag, Vector2 max, double seconds)
    {
        float distance = 1 / _frames.Scale;
        float speed = 1 / (0.050f * _frames.Scale);
        Vector2 position = drag.SnapPosition;
        if (drag.FlingX)
        {
            drag.SnapTarget.X = Math.Min(drag.SnapTarget.X, max.X);
            SnapSpring.Step(ref position.X, ref drag.SnapVelocity.X, drag.SnapTarget.X, seconds);
            if (MathF.Abs(position.X - drag.SnapTarget.X) < distance && MathF.Abs(drag.SnapVelocity.X) < speed)
            {
                (position.X, drag.FlingX) = (drag.SnapTarget.X, false);
            }
        }

        if (drag.FlingY)
        {
            drag.SnapTarget.Y = Math.Min(drag.SnapTarget.Y, max.Y);
            SnapSpring.Step(ref position.Y, ref drag.SnapVelocity.Y, drag.SnapTarget.Y, seconds);
            if (MathF.Abs(position.Y - drag.SnapTarget.Y) < distance && MathF.Abs(drag.SnapVelocity.Y) < speed)
            {
                (position.Y, drag.FlingY) = (drag.SnapTarget.Y, false);
            }
        }

        drag.SnapPosition = position;
        return Vector2.Clamp(position, Vector2.Zero, max);
    }

    // A pointer's move: its position and hover, the tap's slop, the velocity's position, the route, and, for the finger that
    // drives a drag that ran before this move, the container's position by the move's difference (Flutter's latestPointer). The
    // move that starts a drag moves nothing: the pointer had no drag before it. Released marks the move that a release makes.
    private void Move(PointerState pointer, in PointerInput input, bool released)
    {
        int previousX = pointer.Last.X;
        int previousY = pointer.Last.Y;
        bool driving = pointer.Drag is { Flinging: false };
        Point(pointer, input);
        if (pointer.Pressing && !pointer.PastSlop && pointer.Type == PointerType.Touch)
        {
            pointer.PastSlop = Vector2.Distance(new Vector2(input.X, input.Y), pointer.DownAt) > TouchSlop * _frames.Scale;
        }

        Track(pointer, input, reset: false);
        PinchMove(pointer, input);

        // A drag armed or running moves first (design §7, "Drag and drop"); the move then goes to the capture, the source's once a
        // drag starts.
        if (_arm.Active || Dragging)
        {
            DragMove(pointer, input, released);
        }

        Route(PointerEventKind.Move, Target(pointer), input, bubbleOnly: false);
        LongPressMove(pointer, input);
        if (driving && pointer.Drag is { } drag && drag.Active == input.PointerId)
        {
            Vector2 moved = new Vector2(input.X - previousX, input.Y - previousY) / _frames.Scale;
            if (drag.Swipe is { } swipe)
            {
                swipe.SwipeMoved(moved.X);
                return;
            }

            _ = ScrollBy(drag.Container, new Vector2(drag.Horizontal ? -moved.X : 0, drag.Vertical ? -moved.Y : 0), ScrollSource.Pan);
        }
    }

    // A touch's or a pen's position in contact, in logical pixels, for the velocity of a drag; a press of the left button starts the
    // positions again. Flutter adds the down and each move of a pointer (monodrag.dart lines 656 to 667).
    private void Track(PointerState pointer, in PointerInput input, bool reset)
    {
        if (pointer.Type == PointerType.Mouse || (input.Buttons & PointerButtons.Left) == 0)
        {
            return;
        }

        VelocityTracker tracker = pointer.Tracker ??= new VelocityTracker();
        if (reset && input.Button == PointerButton.Left)
        {
            tracker.Reset();
        }

        float scale = _frames.Scale;
        tracker.Add(input.Timestamp, input.X / scale, input.Y / scale);
    }

    // A press over a scroll container that is flinging or dragged: the flings under it stop, and the press goes to the innermost
    // such container, not to the nodes inside (Flutter ignores their pointers while it drags and flings, scroll_activity.dart line
    // 538). A touch or a pen on a container another finger drags joins the drag and drives it. Returns whether it took the press.
    // A touchpad's pan and its fling keep no press out (Flutter's shouldIgnorePointer is false for a trackpad): a touch's or a pen's
    // press stops its fling and goes on inside, and the mouse's leaves it alone (row I1c).
    private bool HoldScroll(PointerState pointer, in PointerInput input)
    {
        if (_drags.Count == 0)
        {
            return false;
        }

        NodeHandle holder = default;
        ScrollDrag? dragged = null;
        for (NodeHandle node = LiveHit(pointer); !node.IsNone; node = _tree.Nodes.GetRef(node).Parent)
        {
            if (FindDrag(node) is not { } drag)
            {
                continue;
            }

            // The mouse does not swipe, and leaves a swipe's pages to settle.
            if (drag.Swipe is not null && pointer.Type == PointerType.Mouse)
            {
                continue;
            }

            if (drag.FromTouchpad)
            {
                if (drag.Flinging && pointer.Type != PointerType.Mouse)
                {
                    Release(drag);
                }

                continue;
            }

            if (holder.IsNone)
            {
                holder = node;
                dragged = drag.Flinging && drag.Swipe is null ? null : drag;
            }

            // A swipe's pages that settle stop where they are, and the press's finger drives them (Flutter's HoldScrollActivity
            // under a PageView's spring); a scroll container's fling stops.
            if (drag.Flinging && drag.Swipe is not null)
            {
                drag.Flinging = false;
            }
            else if (drag.Flinging)
            {
                Release(drag);
            }
        }

        if (holder.IsNone)
        {
            return false;
        }

        if (CapturedNode(pointer).IsNone)
        {
            pointer.Capture = holder;
            TakeOsCapture(pointer);
        }

        pointer.ClickOrigin = default;
        if (input.Button == PointerButton.Left)
        {
            pointer.Pressing = true;
            pointer.PastSlop = true;
            pointer.DownAt = new Vector2(input.X, input.Y);
        }

        if (dragged is not null && pointer.Type != PointerType.Mouse && pointer.Drag is null)
        {
            dragged.Add(input.PointerId);
            dragged.Active = input.PointerId;
            pointer.Drag = dragged;
        }

        Route(PointerEventKind.Down, CapturedNode(pointer), input, bubbleOnly: false);
        return true;
    }

    // The pointer of a move that may turn into a drag: a touch or a pen in contact, pressed, in no drag yet, and not held by a
    // pinch.
    private PointerState? DragCandidate(in PointerInput input)
    {
        PointerState pointer = _pointers[input.PointerId];

        // A touch that drags a value does not scroll (design §7, "Drag and drop").
        return
            pointer.Type != PointerType.Mouse
            && pointer.Pressing
            && pointer.Drag is null
            && !HeldByPinch(pointer)
            && (input.Buttons & PointerButtons.Left) != 0
            && SourceDrag?.PointerId != input.PointerId
            ? pointer
            : null;
    }

    // Whether the node, a scroll container the move bubbles through, takes the pointer's drag: the move from the press, along the
    // container's axes, is past the slop, and the container can still move that way. The press's node gets a cancel and no click,
    // and the container takes the capture. The drag starts from here: this move does not move the position (Flutter's
    // DragStartBehavior.start, monodrag.dart lines 806 to 808).
    private bool TryStartDrag(NodeHandle node, PointerState pointer, in PointerInput input)
    {
        float scale = _frames.Scale;
        if (_tree.SwipeHostOf(node) is { } swipe)
        {
            return TakeSwipe(node, swipe, pointer, input, (input.X - pointer.DownAt.X) / scale);
        }

        return TakeScroll(node, pointer, input, (input.X - pointer.DownAt.X) / scale, (input.Y - pointer.DownAt.Y) / scale, cancelPress: true);
    }

    // Whether the node, a scroll container, takes the pointer's scroll for a move of (dx, dy) logical pixels from where it started
    // (row I1b, and a touchpad's pan, row I1c): along the container's axes, past the slop, with room that way, and not in another
    // drag. A press's node then gets a cancel and no click, and the container takes the capture.
    private bool TakeScroll(NodeHandle node, PointerState pointer, in PointerInput input, float dx, float dy, bool cancelPress)
    {
        (bool horizontal, bool vertical) = _tree.ScrollAxesOf(node);
        if ((!horizontal && !vertical) || FindDrag(node) is not null)
        {
            return false;
        }

        float distance =
            horizontal && vertical ? MathF.Sqrt((dx * dx) + (dy * dy))
            : vertical ? Math.Abs(dy)
            : Math.Abs(dx);
        if (distance <= TouchSlop)
        {
            return false;
        }

        // A finger that moves down moves the position up.
        Vector2 offset = _tree.ScrollOffsetOf(node);
        Vector2 max = _tree.ScrollStateOf(node)?.MaxOffsetValue ?? _tree.ScrollRangeOf(node);
        bool canMove =
            (vertical && ((dy < 0 && offset.Y < max.Y) || (dy > 0 && offset.Y > 0)))
            || (horizontal && ((dx < 0 && offset.X < max.X) || (dx > 0 && offset.X > 0)));
        if (!canMove)
        {
            return false;
        }

        if (cancelPress)
        {
            NodeHandle pressed = CapturedNode(pointer);
            pointer.ClickOrigin = default;
            pointer.Pressing = false;
            ClearPressed(pointer);
            if (!pressed.IsNone)
            {
                Route(PointerEventKind.Cancel, pressed, input, bubbleOnly: false);
            }

            // A handler of the cancel removed the container.
            if (!_tree.Nodes.IsAlive(node))
            {
                return false;
            }
        }

        pointer.Capture = node;
        ScrollDrag drag = _spareDrags.Count > 0 ? _spareDrags.Pop() : new ScrollDrag();
        drag.Begin(node, horizontal, vertical, input.PointerId);
        _drags.Add(drag);
        pointer.Drag = drag;
        return true;
    }

    // Whether the node, which swipes (design §13.1, "The content's touch swipe"), takes the pointer's drag for a move of dx logical
    // pixels across from the press: past the slop, with a page that way, and not in another drag. It is measured across alone, as a
    // container that scrolls across is, so that a container inside that scrolls down takes a finger that passes the slop down first.
    // The press's node gets a cancel and no click, and the node takes the capture.
    private bool TakeSwipe(NodeHandle node, ISwipeHost swipe, PointerState pointer, in PointerInput input, float dx)
    {
        if (Math.Abs(dx) <= TouchSlop || FindDrag(node) is not null || !swipe.CanSwipe(dx < 0))
        {
            return false;
        }

        NodeHandle pressed = CapturedNode(pointer);
        pointer.ClickOrigin = default;
        pointer.Pressing = false;
        ClearPressed(pointer);
        if (!pressed.IsNone)
        {
            Route(PointerEventKind.Cancel, pressed, input, bubbleOnly: false);
        }

        if (!_tree.Nodes.IsAlive(node))
        {
            return false;
        }

        pointer.Capture = node;
        ScrollDrag drag = _spareDrags.Count > 0 ? _spareDrags.Pop() : new ScrollDrag();
        drag.Begin(node, horizontal: true, vertical: false, input.PointerId);
        drag.Swipe = swipe;
        _drags.Add(drag);
        pointer.Drag = drag;
        swipe.SwipeStarted(dx < 0);
        return true;
    }

    // A pointer leaves its drag: a release, or a capture lost. The drag passes to the first finger still on it (monodrag.dart lines
    // 781 to 782); the last one's release flings the container when Flutter's conditions hold.
    private void EndDrag(PointerState pointer, in PointerInput input, bool fling)
    {
        ScrollDrag drag = pointer.Drag!;
        pointer.Drag = null;
        drag.Remove(input.PointerId);
        if (drag.Count > 0)
        {
            if (drag.Active == input.PointerId)
            {
                drag.Active = drag.First;
            }

            return;
        }

        if (!_tree.Nodes.IsAlive(drag.Container))
        {
            ISwipeHost? removed = drag.Swipe;
            Release(drag);
            removed?.SwipeSettled();
            return;
        }

        if (drag.Swipe is { } swipe)
        {
            (double, double, double, double) swiped = fling && pointer.Tracker is { } swipeTracker ? swipeTracker.Estimate(input.Timestamp) : default;
            (double vx, _, bool flings) = ReleaseVelocity(drag, swiped);
            if (swipe.SwipeReleased(vx, flings, cancelled: !fling, out float offset, out float target))
            {
                drag.FlingX = true;
                drag.FlingY = false;
                drag.Snapping = true;
                drag.SnapPosition = new Vector2(offset, 0);
                drag.SnapTarget = new Vector2(target, 0);
                drag.SnapVelocity = new Vector2((float)vx, 0);
                drag.Flinging = true;
                drag.Started = false;
                _frames.RequestFrame();
                return;
            }

            Release(drag);
            return;
        }

        if (_tree.SnapOf(drag.Container) is { } snap)
        {
            (double, double, double, double) estimate = fling && pointer.Tracker is { } snapTracker ? snapTracker.Estimate(input.Timestamp) : default;
            if (StartSnap(drag, snap, estimate))
            {
                _frames.RequestFrame();
                return;
            }
        }
        else if (fling && pointer.Tracker is { } tracker && StartFling(drag, tracker.Estimate(input.Timestamp)))
        {
            _frames.RequestFrame();
            return;
        }

        Release(drag);
    }

    // The release of a snapping container's drag (design §3.4.1, "スナップ", questions 54 and 55): each axis of the drag moves at most
    // one page, to the next border in the velocity's direction when the release passes the conditions of a fling, otherwise to the
    // nearer border, by Flutter's default spring from the position and the velocity of the release (PageScrollPhysics,
    // widgets/page_view.dart lines 590 to 620, whose tolerance is the fling's conditions here). Returns whether an axis moves.
    private bool StartSnap(ScrollDrag drag, SnapPoints snap, (double VelocityX, double VelocityY, double OffsetX, double OffsetY) estimate)
    {
        (double vx, double vy, bool flings) = ReleaseVelocity(drag, estimate);
        ScrollState state = _tree.ScrollStateFor(drag.Container);
        Vector2 offset = state.OffsetValue;
        Vector2 max = state.MaxOffsetValue;
        Size viewport = _tree.ViewportOf(drag.Container);

        // The position moves against the finger.
        var velocity = new Vector2((float)-vx, (float)-vy);
        Vector2 target = snap.NearestOf(offset, drag.Horizontal, drag.Vertical, max, viewport);
        if (flings)
        {
            Vector2 next = snap.Step(offset, velocity, max, viewport, SnapPoints.SlackFor(_frames.Scale));
            target = new Vector2(drag.Horizontal && velocity.X != 0 ? next.X : target.X, drag.Vertical && velocity.Y != 0 ? next.Y : target.Y);
        }

        drag.FlingX = drag.Horizontal && target.X != offset.X;
        drag.FlingY = drag.Vertical && target.Y != offset.Y;
        if (!drag.FlingX && !drag.FlingY)
        {
            return false;
        }

        drag.Snapping = true;
        drag.SnapPosition = offset;
        drag.SnapTarget = target;
        drag.SnapVelocity = new Vector2(drag.FlingX ? velocity.X : 0, drag.FlingY ? velocity.Y : 0);
        drag.Flinging = true;
        drag.Started = false;
        drag.Corrected = _tree.ScrollStateOf(drag.Container)?.Corrected ?? default;
        drag.Shift = default;
        drag.IndexMoves = _tree.ScrollStateOf(drag.Container)?.IndexMoves ?? 0;
        return true;
    }

    // The release's velocity on the drag's axes, cut as a fling cuts it, and whether it passes the conditions of a fling (design §7,
    // "Touch and pen"): for one axis, its velocity past 50 and its offset past the slop, the velocity cut to 8,000 (monodrag.dart
    // lines 942 to 960); for both axes, the same of their lengths (PanGestureRecognizer, lines 1063 to 1077).
    private static (double VelocityX, double VelocityY, bool Flings) ReleaseVelocity(
        ScrollDrag drag,
        (double VelocityX, double VelocityY, double OffsetX, double OffsetY) estimate
    )
    {
        (double vx, double vy, double ox, double oy) = estimate;
        if (!drag.Horizontal)
        {
            (vx, ox) = (0, 0);
        }

        if (!drag.Vertical)
        {
            (vy, oy) = (0, 0);
        }

        double speed = Math.Sqrt((vx * vx) + (vy * vy));
        bool flings = speed > MinFlingVelocity && Math.Sqrt((ox * ox) + (oy * oy)) > TouchSlop;
        if (drag.Horizontal && drag.Vertical)
        {
            if (speed > MaxFlingVelocity)
            {
                (vx, vy) = (vx * MaxFlingVelocity / speed, vy * MaxFlingVelocity / speed);
            }
        }
        else
        {
            vx = Math.Clamp(vx, -MaxFlingVelocity, MaxFlingVelocity);
            vy = Math.Clamp(vy, -MaxFlingVelocity, MaxFlingVelocity);
        }

        return (vx, vy, flings);
    }

    // Whether the release's estimate flings the drag's container (design §7, "Touch and pen"): for one axis, its velocity past 50
    // and its offset past the slop, the velocity cut to 8,000 (monodrag.dart lines 942 to 960); for both axes, the same of their
    // lengths (PanGestureRecognizer, lines 1063 to 1077). Each axis then flings unless its velocity is under the tolerance or it is
    // at the end it moves to (ClampingScrollPhysics, scroll_physics.dart lines 442 and 914 to 922).
    private bool StartFling(ScrollDrag drag, (double VelocityX, double VelocityY, double OffsetX, double OffsetY) estimate)
    {
        (double vx, double vy, bool flings) = ReleaseVelocity(drag, estimate);
        if (!flings)
        {
            return false;
        }

        // The position moves against the finger.
        Vector2 offset = _tree.ScrollOffsetOf(drag.Container);
        Vector2 max = _tree.ScrollStateOf(drag.Container)?.MaxOffsetValue ?? _tree.ScrollRangeOf(drag.Container);
        double tolerance = 1.0 / (0.050 * _frames.Scale);
        drag.FlingX = drag.Horizontal && Flings(-vx, offset.X, max.X, tolerance);
        drag.FlingY = drag.Vertical && Flings(-vy, offset.Y, max.Y, tolerance);
        if (!drag.FlingX && !drag.FlingY)
        {
            return false;
        }

        drag.X = drag.FlingX ? new ClampingFling(offset.X, -vx) : default;
        drag.Y = drag.FlingY ? new ClampingFling(offset.Y, -vy) : default;
        drag.Snapping = false;
        drag.Flinging = true;
        drag.Started = false;
        drag.Corrected = _tree.ScrollStateOf(drag.Container)?.Corrected ?? default;
        drag.Shift = default;
        drag.IndexMoves = _tree.ScrollStateOf(drag.Container)?.IndexMoves ?? 0;
        return true;
    }

    private static bool Flings(double velocity, float position, float max, double tolerance) =>
        Math.Abs(velocity) >= tolerance && !(velocity > 0 && position >= max) && !(velocity < 0 && position <= 0);

    /// <summary>
    /// Stops the fling of a container, if it flings: a wheel or a key on it does before it scrolls (Flutter's <c>pointerScroll</c>
    /// goes idle, <c>scroll_position_with_single_context.dart</c> line 224), and so does a reveal that moves it
    /// (<see cref="FocusManager.RevealPending"/>).
    /// </summary>
    /// <param name="node">The scroll container.</param>
    internal void StopFling(NodeHandle node)
    {
        StopZoomFling(node);
        if (_drags.Count > 0 && FindDrag(node) is { Flinging: true } drag)
        {
            Release(drag);
        }
    }

    private ScrollDrag? FindDrag(NodeHandle node)
    {
        foreach (ScrollDrag drag in _drags)
        {
            if (drag.Container == node)
            {
                return drag;
            }
        }

        return null;
    }

    private void Release(ScrollDrag drag)
    {
        _ = _drags.Remove(drag);
        drag.Flinging = false;
        _spareDrags.Push(drag);
        if (_tree.Nodes.IsAlive(drag.Container))
        {
            _tree.VirtualHostOf(drag.Container)?.ScrollEnded();
        }
    }

    // The drag of one scroll container: its axes, the pointers on it in the order they came, the one that drives it, and its fling
    // once the last is released.
    private sealed class ScrollDrag
    {
        private int[] _pointers = new int[4];

        public NodeHandle Container;
        public bool Horizontal;
        public bool Vertical;

        // Whether a touchpad's pan made it (row I1c), which keeps no press out of the container.
        public bool FromTouchpad;

        // What a swipe moves in place of a scroll position (design §13.1, "The content's touch swipe"); none for a container.
        public ISwipeHost? Swipe;
        public int Active;
        public bool Flinging;
        public bool Started;

        // The container's count of moves by index when the fling started (ScrollState.IndexMoves).
        public uint IndexMoves;

        // The container's corrections by layouts (ScrollState.Corrected) that the fling has taken, and those since it started.
        public Vector2 Corrected;
        public Vector2 Shift;
        public TimeSpan Start;
        public bool FlingX;
        public bool FlingY;
        public ClampingFling X;
        public ClampingFling Y;

        // A snapping container's springs in place of the fling (design §3.4.1, "スナップ"): FlingX and FlingY say which axes run, and
        // the position is kept apart from the state's, which the range cuts. The time of the last frame that moved them.
        public bool Snapping;
        public Vector2 SnapPosition;
        public Vector2 SnapTarget;
        public Vector2 SnapVelocity;
        public TimeSpan Last;

        public int Count { get; private set; }

        public int First => _pointers[0];

        public void Begin(NodeHandle container, bool horizontal, bool vertical, int pointer)
        {
            Container = container;
            Horizontal = horizontal;
            Vertical = vertical;
            FromTouchpad = false;
            Swipe = null;
            Count = 0;
            Flinging = false;
            Snapping = false;
            Add(pointer);
            Active = pointer;
        }

        public void Add(int pointer)
        {
            if (Count == _pointers.Length)
            {
                Array.Resize(ref _pointers, Count * 2);
            }

            _pointers[Count++] = pointer;
        }

        public void Remove(int pointer)
        {
            int at = Array.IndexOf(_pointers, pointer, 0, Count);
            if (at < 0)
            {
                return;
            }

            Array.Copy(_pointers, at + 1, _pointers, at, Count - at - 1);
            Count--;
        }
    }
}
