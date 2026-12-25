using System.Numerics;

namespace XylemUI;

// The zoom of a scroll container with ElementExtensions.Zoom (row I2, design §7, "Gestures"): a pinch on it or inside it zooms it
// about the touches' center, which the content follows (decision 12); the wheel with Ctrl zooms it about the pointer by Flutter's
// e^(-Δy / 200) (decision 6); the keys of ScrollActions.ZoomIn, ZoomOut, and ZoomReset step it through Chromium's table of factors
// about the viewport's middle (decisions 10, 15, 22).
internal sealed partial class WindowInput
{
    // The distance under which a factor is taken to be on a zoom level (components/zoom/page_zoom.cc's kPageZoomEpsilon).
    private const float ZoomStepSlack = 0.001f;

    // Flutter's kDefaultMouseScrollToScaleFactor (gestures/scale.dart line 24): the wheel's logical pixels per e-fold of the factor.
    private const float WheelPerZoom = 200;

    // The factor's flow after a pinch (decision 14), with the numbers of Flutter's InteractiveViewer: _kDrag (line 392), the scale's
    // speed under which nothing flows (line 857), and the friction that moves the factor, _kDrag times scaleFactor (line 863).
    private const double ZoomDrag = 0.0000135;
    private const double ZoomFlingMinimum = 0.1;
    private const double ZoomFriction = ZoomDrag * WheelPerZoom;

    // Chromium's zoom levels (third_party/blink/common/page/page_zoom.cc lines 13 to 15).
    private static readonly float[] ZoomSteps = [0.25f, 1 / 3f, 0.5f, 2 / 3f, 0.75f, 0.8f, 0.9f, 1, 1.1f, 1.25f, 1.5f, 1.75f, 2, 2.5f, 3, 4, 5];

    private readonly ZoomFling _zoomFling = new();

    // The nearest node at or above a node whose content zooms; none when no box above zooms.
    private NodeHandle ZoomBoxAt(NodeHandle node)
    {
        if (!_tree.HasZoom)
        {
            return default;
        }

        for (NodeHandle at = node; !at.IsNone && _tree.Nodes.IsAlive(at); at = _tree.Nodes.GetRef(at).Parent)
        {
            if (_tree.ZoomRangeOf(at) is not null)
            {
                return at;
            }
        }

        return default;
    }

    // A point of the window in physical pixels, in logical pixels from the start of a box's viewport (its padding box).
    private Vector2 ViewportPoint(NodeHandle box, Vector2 physical)
    {
        Rect rect = _tree.WindowBoxOf(box);
        Edges border = _tree.Nodes.GetRef(box).Layout.Border;
        return (physical / _frames.Scale) - new Vector2(rect.X + border.Left, rect.Y + border.Top);
    }

    // A pinch that starts on a box that zooms, or inside one: the factor at the start, and the point of the content under the center.
    private void StartPinchZoom(Vector2 center, TimeSpan time)
    {
        NodeHandle box = ZoomBoxAt(_pinch.Target);
        _pinch.ZoomBox = box;
        if (box.IsNone)
        {
            return;
        }

        ScrollState state = _tree.ScrollStateFor(box);
        StopFling(box);
        _pinch.ZoomStart = state.ZoomValue;
        _pinch.ZoomPoint = state.ContentPointAt(ViewportPoint(box, center));
        PinchZoom(center, time);
    }

    // A step of a pinch that zooms: the factor at the start times the pinch's scale, with the point of the content under the center;
    // where the range stops it, the point now under the center is the next step's (Flutter's InteractiveViewer, lines 757 to 771).
    // The pinch's scale goes into a velocity tracker at each step, as Flutter's _scaleVelocityTracker (scale.dart line 762).
    private void PinchZoom(Vector2 center, TimeSpan time)
    {
        NodeHandle box = _pinch.ZoomBox;
        if (box.IsNone || !_tree.Nodes.IsAlive(box) || _tree.ScrollStateOf(box) is not { } state)
        {
            return;
        }

        Vector2 at = ViewportPoint(box, center);
        _ = state.ZoomKeeping(_pinch.ZoomStart * _pinch.Scale, _pinch.ZoomPoint, at, ScrollSource.Pan);
        _pinch.ZoomPoint = state.ContentPointAt(at);
        _pinch.ZoomCenter = at;
        _pinch.ScaleTracker.Add(time, _pinch.Scale, 0);
    }

    // The end of a pinch that zoomed (decision 14): with the scale's speed at the release at 0.1 a second or more, the factor flows
    // on about the last center, as Flutter's _onScaleEnd (interactive_viewer.dart lines 857 to 878): from the factor now to the
    // friction's position at the time the speed falls under 0.1, through Curves.decelerate. The position does not flow (decision 21).
    private void EndPinchZoom(TimeSpan time)
    {
        NodeHandle box = _pinch.ZoomBox;
        if (box.IsNone || !_tree.Nodes.IsAlive(box) || _tree.ScrollStateOf(box) is not { } state)
        {
            return;
        }

        double velocity = _pinch.ScaleTracker.Estimate(time).VelocityX;
        if (Math.Abs(velocity) < ZoomFlingMinimum)
        {
            return;
        }

        // _getFinalTime (line 1209), with the drag without scaleFactor, as line 869 passes it.
        double seconds = Math.Log(ZoomFlingMinimum / Math.Abs(velocity)) / Math.Log(ZoomDrag / 100);
        _zoomFling.Box = box;
        _zoomFling.Center = _pinch.ZoomCenter;
        _zoomFling.Begin = state.ZoomValue;
        _zoomFling.End = (float)FrictionAt(state.ZoomValue, velocity / 10, seconds);
        _zoomFling.Last = state.ZoomValue;
        _zoomFling.Seconds = seconds;
        _zoomFling.Started = false;
        _frames.RequestFrame();
    }

    // Flutter's FrictionSimulation.x with no constant deceleration (physics/friction_simulation.dart lines 118 to 141): its final
    // time is the one ten steps of Newton's method from 0 reach, 10 / -ln(drag), after which the position stays at its end.
    private static double FrictionAt(double position, double velocity, double seconds)
    {
        double log = Math.Log(ZoomFriction);
        double end = -10 / log;
        return seconds > end ? position - (velocity / log) : position + (velocity * Math.Pow(ZoomFriction, seconds) / log) - (velocity / log);
    }

    // One frame of the factor's flow: the factor at the frame's time, counted from the flow's first frame, about the last center.
    // The flow ends at its time, when the box goes, or when something else changed the factor. Returns whether it goes on.
    private bool AdvanceZoomFling(TimeSpan frameTime)
    {
        NodeHandle box = _zoomFling.Box;
        if (box.IsNone)
        {
            return false;
        }

        if (!_tree.Nodes.IsAlive(box) || _tree.ScrollStateOf(box) is not { } state || state.ZoomValue != _zoomFling.Last)
        {
            _zoomFling.Box = default;
            return false;
        }

        if (!_zoomFling.Started)
        {
            _zoomFling.Started = true;
            _zoomFling.Start = frameTime;
        }

        double t = _zoomFling.Seconds > 0 ? Math.Min(1, (frameTime - _zoomFling.Start).TotalSeconds / _zoomFling.Seconds) : 1;

        // Curves.decelerate (animation/curves.dart lines 1264 to 1270).
        double eased = 1 - ((1 - t) * (1 - t));
        float factor = _zoomFling.Begin + (float)((_zoomFling.End - _zoomFling.Begin) * eased);
        _ = state.ZoomAt(factor, _zoomFling.Center, ScrollSource.Pan);
        _zoomFling.Last = state.ZoomValue;
        if (t >= 1)
        {
            _zoomFling.Box = default;
            return false;
        }

        return true;
    }

    // A press, a wheel, a key, or a drag of a box stops the factor's flow there (Flutter's _onScaleStart stops it, line 712).
    private void StopZoomFling(NodeHandle box)
    {
        if (_zoomFling.Box == box)
        {
            _zoomFling.Box = default;
        }
    }

    // A touch that presses inside the box whose factor flows stops the flow.
    private void StopZoomFlingUnder(PointerState pointer)
    {
        NodeHandle box = _zoomFling.Box;
        if (!box.IsNone && IsSelfOrDescendant(LiveHit(pointer), box))
        {
            _zoomFling.Box = default;
        }
    }

    // The wheel with Ctrl over a box that zooms (decision 6): the factor times e^(-Δy / 200), about the pointer. Returns whether the
    // box took the wheel, which then scrolls nothing.
    private bool WheelZoom(NodeHandle node, in PointerInput input)
    {
        if ((input.Modifiers & KeyModifiers.Control) == 0 || _tree.ZoomRangeOf(node) is null || input.Delta.Y == 0)
        {
            return false;
        }

        ScrollState state = _tree.ScrollStateFor(node);
        StopFling(node);
        float factor = state.ZoomValue * MathF.Exp(-input.Delta.Y / WheelPerZoom);
        _ = state.ZoomAt(factor, ViewportPoint(node, new Vector2(input.X, input.Y)), ScrollSource.Wheel);
        return true;
    }

    /// <summary>
    /// Zooms the nearest box on the route from a node whose factor the step changes (design §7, "Gestures", decisions 10, 15, 22):
    /// in, to the next of Chromium's factors above, or the box's largest factor past the last one; out, to the next below, or the
    /// smallest; reset, to 1 kept in the range. The middle of the viewport stays.
    /// </summary>
    /// <param name="target">The node the route starts from.</param>
    /// <param name="direction">1 in, -1 out, 0 back to 1.</param>
    /// <returns>Whether a box's factor changed.</returns>
    internal bool ZoomFrom(NodeHandle target, int direction)
    {
        for (NodeHandle node = target; !node.IsNone && _tree.Nodes.IsAlive(node); node = _tree.KeyParent(node))
        {
            if (_tree.ZoomRangeOf(node) is { } range)
            {
                ScrollState state = _tree.ScrollStateFor(node);
                float next = NextZoom(state.ZoomValue, direction, range);
                if (next != state.ZoomValue)
                {
                    StopFling(node);
                    Size viewport = state.ViewportValue;
                    return state.ZoomAt(next, new Vector2(viewport.Width * 0.5f, viewport.Height * 0.5f), ScrollSource.Key);
                }
            }
        }

        return false;
    }

    /// <summary>
    /// Returns whether <see cref="ZoomFrom"/> would change a box's factor.
    /// </summary>
    /// <param name="target">The node the route starts from.</param>
    /// <param name="direction">1 in, -1 out, 0 back to 1.</param>
    /// <returns>Whether a box's factor would change.</returns>
    internal bool CanZoomFrom(NodeHandle target, int direction)
    {
        for (NodeHandle node = target; !node.IsNone && _tree.Nodes.IsAlive(node); node = _tree.KeyParent(node))
        {
            if (_tree.ZoomRangeOf(node) is { } range)
            {
                float zoom = _tree.ScrollStateOf(node)?.ZoomValue ?? 1;
                if (NextZoom(zoom, direction, range) != zoom)
                {
                    return true;
                }
            }
        }

        return false;
    }

    // The factor a key's step goes to from a factor: the next of the table on the step's side that is in the range and not within
    // the slack of the factor (decision 22), else the range's end; 1 kept in the range for a reset.
    private static float NextZoom(float zoom, int direction, ZoomRange range)
    {
        if (direction == 0)
        {
            return Math.Clamp(1, range.Minimum, range.Maximum);
        }

        if (direction > 0)
        {
            foreach (float step in ZoomSteps)
            {
                if (step > zoom + ZoomStepSlack && step <= range.Maximum)
                {
                    return Math.Max(step, range.Minimum);
                }
            }

            return range.Maximum;
        }

        for (int i = ZoomSteps.Length - 1; i >= 0; i--)
        {
            float step = ZoomSteps[i];
            if (step < zoom - ZoomStepSlack && step >= range.Minimum)
            {
                return Math.Min(step, range.Maximum);
            }
        }

        return range.Minimum;
    }

    private sealed class ZoomFling
    {
        // The box whose factor flows; none when no factor flows.
        public NodeHandle Box;

        // The last center of the pinch, in logical pixels from the start of the box's viewport.
        public Vector2 Center;
        public float Begin;
        public float End;

        // The factor the last frame set, which tells another change of the factor.
        public float Last;
        public double Seconds;
        public bool Started;
        public TimeSpan Start;
    }
}
