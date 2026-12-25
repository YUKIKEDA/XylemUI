using System.Numerics;

namespace XylemUI;

// A touchpad's pinch (row I2, design §7, "Gestures", "Touchpad pinch"): the platform hands DirectManipulation's scale over as a
// pinch's start, updates, and end inside the touchpad's pan, once the scale passed 5 %, with the cursor moved by the pan as the
// position and the scale in the input's delta. The pinch goes to the node the pan started on, with the events of a touches' pinch
// (decision 4), and zooms the box there as a touches' pinch does. The first threshold passed decides (decision 1): a pan that a
// scroll container which does not zoom took first goes on scrolling it, with the pinch's moves as the pan's; a pan that a box which
// zooms took gives way to the pinch with no fling (decision 12).
internal sealed partial class WindowInput
{
    // The pinch starts on the pan's node, unless a pinch of touches runs or may start, or the pan drags a box that does not zoom.
    private void TouchpadPinchStart(PointerState pointer, in PointerInput input)
    {
        if (pointer.Type != PointerType.Touchpad)
        {
            return;
        }

        Vector2 center = new(input.X, input.Y);
        pointer.PinchAt = center;
        if (_pinch.Phase != PinchPhase.None || (pointer.Drag is { } drag && _tree.ZoomRangeOf(drag.Container) is null))
        {
            pointer.PinchScrolls = true;
            return;
        }

        if (pointer.Drag is not null)
        {
            EndDrag(pointer, input, fling: false);
        }

        _pinch.Touchpad = input.PointerId;
        _pinch.Phase = PinchPhase.Active;
        _pinch.Target = Target(pointer);
        _pinch.Scale = input.Delta.X;
        _pinch.Rotation = 0;
        _pinch.Center = center;
        _pinch.ScaleTracker.Reset();
        if (_tree.Nodes.IsAlive(_pinch.Target))
        {
            StartPinchZoom(center, input.Timestamp);
            RoutePinch(PointerEventKind.PinchStart, center, input);
        }
    }

    // A pinch left to the pan moves the pan by its position's change, in logical pixels; a pinch that runs takes the scale and the
    // position, and zooms about it.
    private void TouchpadPinchUpdate(PointerState pointer, in PointerInput input)
    {
        Vector2 center = new(input.X, input.Y);
        if (pointer.PinchScrolls)
        {
            Vector2 moved = (center - pointer.PinchAt) / _frames.Scale;
            pointer.PinchAt = center;
            if (moved != Vector2.Zero)
            {
                PanUpdate(pointer, pointer.Last with { Kind = PointerInputKind.PanUpdate, Delta = moved, Timestamp = input.Timestamp });
            }

            return;
        }

        if (_pinch.Touchpad != input.PointerId)
        {
            return;
        }

        _pinch.Scale = input.Delta.X;
        _pinch.Center = center;
        PinchZoom(center, input.Timestamp);
        RoutePinch(PointerEventKind.PinchUpdate, center, input);
    }

    // The pinch ends where its last update was, and the factor may flow on (decision 14); the pan's end follows.
    private void TouchpadPinchEnd(PointerState pointer, in PointerInput input)
    {
        pointer.PinchScrolls = false;
        if (_pinch.Touchpad != input.PointerId)
        {
            return;
        }

        EndPinchZoom(input.Timestamp);
        RoutePinch(PointerEventKind.PinchEnd, _pinch.Center, input);
        _pinch.Touchpad = -1;
        _pinch.Phase = PinchPhase.None;
        _pinch.Target = default;
        _pinch.ZoomBox = default;
    }
}
