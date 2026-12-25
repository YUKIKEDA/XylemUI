using System.Numerics;

namespace XylemUI;

// The pinch of two touches or more (row I2, design §7, "Gestures"), with the numbers of Flutter's ScaleGestureRecognizer: the
// center is the touches' mean, and the spread their mean distance from it. While two touches or more press and none drags a scroll
// container, the first threshold passed decides (decision 1): the spread changing by more than 18 logical pixels, or by more than
// 5 %, starts a pinch; the center moving past 18 leaves the touches to the scroll (gestures/scale.dart lines 743 to 749). A pinch
// goes to the deepest node both touches pressed, whose presses get a cancel and no click; its scale and its turn are counted from
// its start, and a touch that comes or goes starts the spread and the line again from where they are, keeping the counts. One pinch
// at a time in a window.
internal sealed partial class WindowInput
{
    // Flutter's kScaleSlop (gestures/constants.dart line 80), in logical pixels, and the scale past which a pinch starts (scale.dart
    // line 748).
    private const float ScaleSlop = 18;
    private const float ScaleThreshold = 1.05f;

    private readonly PinchState _pinch = new();

    // After the route of a press: a touch's press of the left button joins the touches a pinch is counted from; the second one makes
    // a pinch possible, and one that comes during a pinch starts its spread and its line again.
    private void PinchDown(PointerState pointer, in PointerInput input)
    {
        if (pointer.Type == PointerType.Touch && pointer.Pressing)
        {
            StopZoomFlingUnder(pointer);
        }

        // Touches do not join a touchpad's pinch (WindowInput.TouchpadPinch.cs): one pinch at a time.
        if (pointer.Type != PointerType.Touch || input.Button != PointerButton.Left || !pointer.Pressing || pointer.InPinch || _pinch.Touchpad >= 0)
        {
            return;
        }

        pointer.InPinch = true;
        _pinch.Add(input.PointerId);
        if (_pinch.Count < 2)
        {
            return;
        }

        if (_pinch.Phase == PinchPhase.None)
        {
            // A second touch on a box that zooms and is dragged can still pinch it (decision 12); on any other dragged box it scrolls.
            _pinch.Phase = TouchDrags() && !DragsAZoomBox() ? PinchPhase.Scroll : PinchPhase.Possible;
        }
        else if (_pinch.Phase == PinchPhase.Active)
        {
            // A touch that comes during a pinch joins it: its press gets a cancel and no click.
            Join(pointer, _pinch.Target);
        }

        Reconfigure();
    }

    // A touch becomes one of the pinch's: the node it pressed gets a cancel, its press clicks nothing and starts no drag, and its
    // moves go to the pinch's node.
    private void Join(PointerState touch, NodeHandle target)
    {
        NodeHandle pressed = CapturedNode(touch);
        touch.ClickOrigin = default;
        touch.Pressing = false;
        ClearPressed(touch);
        touch.Capture = target;
        if (!pressed.IsNone)
        {
            Route(PointerEventKind.Cancel, pressed, touch.Last, bubbleOnly: false);
        }
    }

    // A move of a touch of the pinch, before its route: it passes a threshold while the pinch is possible, or moves the pinch.
    private void PinchMove(PointerState pointer, in PointerInput input)
    {
        if (!pointer.InPinch || _pinch.Count < 2 || _pinch.Phase is PinchPhase.None or PinchPhase.Scroll)
        {
            return;
        }

        (Vector2 center, float spread) = Measure();
        if (_pinch.Phase == PinchPhase.Possible)
        {
            float scale = _frames.Scale;
            float ratio = _pinch.StartSpread > 0 ? spread / _pinch.StartSpread : 1;
            if (MathF.Abs(spread - _pinch.StartSpread) > ScaleSlop * scale || MathF.Max(ratio, 1 / ratio) > ScaleThreshold)
            {
                StartPinch(center, spread, input);
            }
            else if (Vector2.Distance(center, _pinch.StartCenter) > TouchSlop * scale)
            {
                // The center moved first: the touches scroll, and no pinch starts until fewer than two press.
                _pinch.Phase = PinchPhase.Scroll;
            }

            return;
        }

        Count(center, spread);
        PinchZoom(center, input.Timestamp);
        RoutePinch(PointerEventKind.PinchUpdate, center, input);
    }

    // After the route of a release, a lost capture, or a leave: a touch leaves the pinch. With one touch or none left, a pinch that
    // started ends, and the touch left can scroll from where it is.
    private void PinchLift(PointerState pointer, in PointerInput input)
    {
        if (!pointer.InPinch)
        {
            return;
        }

        pointer.InPinch = false;
        _pinch.Remove(input.PointerId);

        // A touchpad's pinch has no touches: one that lifts during it changes nothing of it.
        if (_pinch.Touchpad >= 0)
        {
            return;
        }

        if (_pinch.Count >= 2)
        {
            Reconfigure();
            return;
        }

        if (_pinch.Phase == PinchPhase.Active)
        {
            EndPinchZoom(input.Timestamp);
            RoutePinch(PointerEventKind.PinchEnd, _pinch.Center, input);
            for (int i = 0; i < _pinch.Count; i++)
            {
                PointerState left = _pointers[_pinch.Ids[i]];
                left.Capture = default;
                left.Pressing = (left.Last.Buttons & PointerButtons.Left) != 0;
                left.PastSlop = false;
                left.DownAt = new Vector2(left.Last.X, left.Last.Y);
                Track(left, left.Last, reset: true);
            }
        }

        _pinch.Phase = PinchPhase.None;
        _pinch.Target = default;
        _pinch.ZoomBox = default;
    }

    // Whether a touch of the pinch drags a box whose content zooms.
    private bool DragsAZoomBox()
    {
        for (int i = 0; i < _pinch.Count; i++)
        {
            if (_pointers[_pinch.Ids[i]].Drag is { } drag && _tree.ZoomRangeOf(drag.Container) is not null)
            {
                return true;
            }
        }

        return false;
    }

    // Whether a touch of the pinch drags a scroll container: the second touch joined that drag, and the touches scroll.
    private bool TouchDrags()
    {
        for (int i = 0; i < _pinch.Count; i++)
        {
            if (_pointers[_pinch.Ids[i]].Drag is not null)
            {
                return true;
            }
        }

        return false;
    }

    // Whether the touch's moves wait for the pinch's threshold, or move a pinch, and so start no drag of a scroll container.
    private bool HeldByPinch(PointerState pointer) => pointer.InPinch && _pinch.Phase is PinchPhase.Possible or PinchPhase.Active;

    // The pinch starts at the move that passed its threshold: the nodes the touches pressed get a cancel, a long press waiting ends,
    // and the deepest node all of them pressed gets the start, with the counts from the spread and the line at the threshold.
    private void StartPinch(Vector2 center, float spread, in PointerInput input)
    {
        NodeHandle target = default;
        bool first = true;
        for (int i = 0; i < _pinch.Count; i++)
        {
            PointerState touch = _pointers[_pinch.Ids[i]];
            NodeHandle pressed = CapturedNode(touch);
            target = first ? pressed : CommonAncestor(target, pressed);
            first = false;
        }

        // A pinch is only for a node that takes one: with no handler of a pinch's events and no box that zooms at or above the
        // node, the touches stay their own presses, as two touches on two buttons (Flutter's scale recognizer is only there for a
        // widget that gives it a callback).
        if (!HandlesPinch(target))
        {
            _pinch.Phase = PinchPhase.Scroll;
            return;
        }

        _pinch.Phase = PinchPhase.Active;
        Count(center, spread);
        for (int i = 0; i < _pinch.Count; i++)
        {
            int id = _pinch.Ids[i];
            EndLongPress(id);

            // A drag of the box the pinch zooms gives way to the pinch, with no fling (decision 12): the pinch moves the content.
            PointerState touch = _pointers[id];
            if (touch.Drag is not null)
            {
                EndDrag(touch, touch.Last, fling: false);
            }

            Join(touch, target);
        }

        _pinch.Target = target;
        if (_tree.Nodes.IsAlive(target))
        {
            StartPinchZoom(center, input.Timestamp);
            RoutePinch(PointerEventKind.PinchStart, center, input);
        }
    }

    // Whether the node or an ancestor has a handler of a pinch's events, or zooms.
    private bool HandlesPinch(NodeHandle target)
    {
        for (NodeHandle node = target; !node.IsNone && _tree.Nodes.IsAlive(node); node = _tree.Nodes.GetRef(node).Parent)
        {
            if (_tree.ZoomRangeOf(node) is not null)
            {
                return true;
            }

            if (_tree.Nodes.GetRef(node).Input is { } input)
            {
                foreach (HandlerEntry entry in input.Handlers)
                {
                    if (entry.Kind is PointerEventKind.PinchStart or PointerEventKind.PinchUpdate or PointerEventKind.PinchEnd)
                    {
                        return true;
                    }
                }
            }
        }

        return false;
    }

    // The deepest node that is the first or an ancestor of it and the second or an ancestor of it; none when either is none.
    private NodeHandle CommonAncestor(NodeHandle a, NodeHandle b)
    {
        if (a.IsNone || b.IsNone || !_tree.Nodes.IsAlive(a) || !_tree.Nodes.IsAlive(b))
        {
            return default;
        }

        for (NodeHandle node = a; !node.IsNone; node = _tree.Nodes.GetRef(node).Parent)
        {
            if (IsSelfOrDescendant(b, node))
            {
                return node;
            }
        }

        return default;
    }

    // The center and the spread of the pinch's touches, in physical pixels.
    private (Vector2 Center, float Spread) Measure()
    {
        Vector2 sum = Vector2.Zero;
        for (int i = 0; i < _pinch.Count; i++)
        {
            PointerInput last = _pointers[_pinch.Ids[i]].Last;
            sum += new Vector2(last.X, last.Y);
        }

        Vector2 center = sum / _pinch.Count;
        float spread = 0;
        for (int i = 0; i < _pinch.Count; i++)
        {
            PointerInput last = _pointers[_pinch.Ids[i]].Last;
            spread += Vector2.Distance(new Vector2(last.X, last.Y), center);
        }

        return (center, spread / _pinch.Count);
    }

    // The angle of the line from the pinch's first touch to its second, in radians, growing clockwise on the screen.
    private float LineAngle()
    {
        PointerInput from = _pointers[_pinch.Ids[0]].Last;
        PointerInput to = _pointers[_pinch.Ids[1]].Last;
        return MathF.Atan2(to.Y - from.Y, to.X - from.X);
    }

    // The scale and the turn now: those kept from before the last change of the touches, times and plus those since (Flutter's
    // _scaleFactor and _computeRotationFactor, scale.dart lines 487 to 510).
    private void Count(Vector2 center, float spread)
    {
        _pinch.Center = center;
        _pinch.Scale = _pinch.KeptScale * (_pinch.StartSpread > 0 ? spread / _pinch.StartSpread : 1);
        float turn = LineAngle() - _pinch.StartAngle;
        turn = MathF.IEEERemainder(turn, MathF.Tau);
        _pinch.Rotation = _pinch.KeptRotation + (turn * (180 / MathF.PI));
    }

    // The touches changed: the spread, the center, and the line start again from where they are, and the counts so far are kept
    // (Flutter's _reconfigure, scale.dart lines 677 to 681).
    private void Reconfigure()
    {
        (Vector2 center, float spread) = Measure();
        _pinch.KeptScale = _pinch.Phase == PinchPhase.Active ? _pinch.Scale : 1;
        _pinch.KeptRotation = _pinch.Phase == PinchPhase.Active ? _pinch.Rotation : 0;
        _pinch.StartCenter = center;
        _pinch.StartSpread = spread;
        _pinch.StartAngle = LineAngle();
        _pinch.Center = center;

        // Flutter's _reconfigure starts the scale's velocity tracker again (scale.dart lines 727 and 732).
        _pinch.ScaleTracker.Reset();
    }

    // An event of the pinch at its center, with its scale and its turn (PointerEvent.PinchScale and PinchRotation).
    private void RoutePinch(PointerEventKind kind, Vector2 center, in PointerInput input)
    {
        if (!_tree.Nodes.IsAlive(_pinch.Target))
        {
            return;
        }

        PointerInput at = input with
        {
            X = (int)MathF.Round(center.X),
            Y = (int)MathF.Round(center.Y),
            Delta = new Vector2(_pinch.Scale, _pinch.Rotation),
        };
        Route(kind, _pinch.Target, at, bubbleOnly: false);
    }

    private enum PinchPhase : byte
    {
        // Fewer than two touches press.
        None,

        // Two or more press, and neither threshold was passed yet.
        Possible,

        // The touches scroll: their center moved first, the second joined a drag, or no node took the pinch.
        Scroll,

        // A pinch runs.
        Active,
    }

    private sealed class PinchState
    {
        // The touches the pinch is counted from, in the order they pressed; the line goes from the first to the second.
        public int[] Ids = new int[4];
        public PinchPhase Phase;
        public NodeHandle Target;
        public Vector2 StartCenter;
        public float StartSpread;
        public float StartAngle;
        public float KeptScale = 1;
        public float KeptRotation;
        public Vector2 Center;
        public float Scale = 1;
        public float Rotation;

        // The box the pinch zooms, none when no box at or above its node zooms; the box's factor at the start, and the point of its
        // content under the center (WindowInput.Zoom.cs).
        public NodeHandle ZoomBox;
        public float ZoomStart = 1;
        public Vector2 ZoomPoint;

        // The last center, in logical pixels from the start of the box's viewport, and the pinch's scale over time.
        public Vector2 ZoomCenter;
        public VelocityTracker ScaleTracker = new();

        // The number of the touchpad whose pinch runs, -1 when none does: the pinch is then the touchpad's, and has no touches.
        public int Touchpad = -1;

        public int Count { get; private set; }

        public void Add(int id)
        {
            if (Count == Ids.Length)
            {
                Array.Resize(ref Ids, Count * 2);
            }

            Ids[Count++] = id;
        }

        public void Remove(int id)
        {
            int at = Array.IndexOf(Ids, id, 0, Count);
            if (at < 0)
            {
                return;
            }

            Array.Copy(Ids, at + 1, Ids, at, Count - at - 1);
            Count--;
        }
    }
}
