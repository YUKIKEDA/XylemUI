using System.Numerics;
using System.Runtime.CompilerServices;

namespace XylemUI;

// The pointer over a native view (row NV1, design §5.0.6, "ポインタ"). The view's node is hit as any node is, before what the window draws,
// and captures the pointer at a press. An input goes down the capture phase to the node and then to the view, which ends its route: nothing
// around the view scrolls, drags, clicks, or opens a menu by it. A capture handler that stops the event keeps it from the view, as from every
// node inside.
internal sealed partial class WindowInput
{
    /// <summary>
    /// Returns whether a native view takes the pointer at a point, as the last frame drew the window and its popups: the platform then leaves
    /// a touchpad's contact to the wheel's messages, which the view scrolls and zooms by.
    /// </summary>
    /// <param name="x">The x, in physical pixels of the client area.</param>
    /// <param name="y">The y.</param>
    /// <returns>Whether one does.</returns>
    internal bool IsOverNativeView(int x, int y)
    {
        NodeHandle hit = _frames.IsBuilding ? default : FrontNodeAt(x, y);
        return !hit.IsNone && (_tree.Nodes.GetRef(hit).Pseudo & PseudoState.Disabled) == 0 && IsNativeView(hit);
    }

    /// <summary>
    /// Takes a key that a native view got and asks about (<see cref="UiWindow.NativeViewKey"/>, design §7, "WebView にフォーカスがある時"): it
    /// goes to the keymap, without the rows left to the view (<see cref="KeyBinding.IsLeftToNativeView"/>), then Alt and a letter to the access
    /// keys, and Alt alone and F10 to the menu bar. Nothing else of the window gets it: the view uses a key that is not taken. After the first
    /// key of a longer binding the window takes the keyboard until the binding ends.
    /// </summary>
    /// <param name="input">The key.</param>
    /// <returns>Whether the key was taken, so that the view does not use it.</returns>
    internal bool HandleNativeViewKey(KeyInput input)
    {
        ReactiveRuntime.EnterBatch();
        try
        {
            bool taken = TakeViewKey(input);
            if (_pendingCount > 0 && _pendingFromNativeView)
            {
                _window.Focus.HoldKeyboard();
            }

            return taken;
        }
        finally
        {
            ReactiveRuntime.ExitBatch();
        }
    }

    // A key the window got in a native view's place, as it waits for the next key of a binding: one that is none goes to nothing, since the
    // view cannot be given it. Once the binding is finished or given up, the view has the keyboard again.
    private bool HandleHeldKey(in KeyInput input)
    {
        bool taken = TakeViewKey(input);
        if (_pendingCount == 0)
        {
            _window.Focus.GiveKeyboardBack();
        }

        // The OS still gets its own keys, such as Alt+F4; of the others it would make text.
        return taken || (input.Modifiers & (KeyModifiers.Alt | KeyModifiers.Control)) != KeyModifiers.Alt;
    }

    private bool TakeViewKey(in KeyInput input)
    {
        bool before = _fromNativeView;
        _fromNativeView = true;
        try
        {
            if (DragKey(input))
            {
                return true;
            }

            if (input.Kind == KeyEventKind.Down && input.Key is Key.LeftAlt or Key.RightAlt)
            {
                _window.ShowAccessKeyCues();
            }

            bool altUpAlone = NoteAlt(input);
            if (TryKeymap(input))
            {
                return true;
            }

            bool access = IsAccessKey(input);
            if (!access && !altUpAlone && input.Key is not (Key.F10 or Key.LeftAlt or Key.RightAlt))
            {
                return false;
            }

            // What they open or focus was asked for with the keyboard; a key that did nothing leaves the rings as they were.
            FocusManager focus = _window.Focus;
            bool keyboard = focus.LastInputWasKeyboard;
            focus.SetLastInputWasKeyboard(true);
            bool taken = access ? AccessKeyTakes(input) : MenuBarTakes(input, altUpAlone);
            if (!taken)
            {
                focus.SetLastInputWasKeyboard(keyboard);
            }

            return taken;
        }
        finally
        {
            _fromNativeView = before;
        }
    }

    // Whether a node shows a native view.
    private bool IsNativeView(NodeHandle node) => _frames.MayShowNativeViews && ShowsNativeView(node);

    // Apart from the check above, so that the matrix it finds takes no room in the callers' frames, which each input would clear.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private bool ShowsNativeView(NodeHandle node) => !node.IsNone && _frames.FindNativeView(node, out _) is not null;

    // The cursor the native view of a node shows, or 0.
    private nint NativeCursorOf(NodeHandle node) => !_frames.MayShowNativeViews || node.IsNone ? 0 : _frames.FindNativeView(node, out _)?.Cursor ?? 0;

    // Gives the view of a route's target an event that went down the capture phase. Returns whether the target is a view, which ends the route.
    // The pointer still has one that scrolled out of the window during a press.
    private bool TellNativeView(PointerEventKind kind, NodeHandle target, in PointerInput input) =>
        (_frames.MayShowNativeViews || _pointers[input.PointerId].View is not null) && TellView(kind, target, input);

    [MethodImpl(MethodImplOptions.NoInlining)]
    private bool TellView(PointerEventKind kind, NodeHandle target, in PointerInput input)
    {
        PointerState pointer = _pointers[input.PointerId];
        INativeView? view = _frames.FindNativeView(target, out Matrix3x2 toBox);
        if (view is null)
        {
            // A view that scrolled out of the window during a press keeps the pointer until the release, where its box was last.
            if (pointer.View is null || pointer.ViewNode != target)
            {
                return false;
            }

            view = pointer.View;
            toBox = pointer.ViewToBox;
        }

        GiveToNativeView(pointer, view, toBox, kind, target, input);
        return true;
    }

    // After a capture handler stopped an event on its way to a node: a view that was told of the press hears that the capture is lost when what was
    // stopped is the press's end, or it would stay pressed.
    private void EndStoppedPress(PointerEventKind kind, NodeHandle target, in PointerInput input)
    {
        if (kind is not (PointerEventKind.Up or PointerEventKind.Cancel))
        {
            return;
        }

        PointerState pointer = _pointers[input.PointerId];
        bool ends = kind == PointerEventKind.Cancel || (pointer.ViewButtons & ButtonsOf(input.Button)) != 0;
        if (ends && pointer.View is { } view && pointer.ViewNode == target)
        {
            GiveToNativeView(pointer, view, pointer.ViewToBox, PointerEventKind.Cancel, target, input);
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private void GiveToNativeView(
        PointerState pointer,
        INativeView view,
        in Matrix3x2 toBox,
        PointerEventKind kind,
        NodeHandle target,
        in PointerInput input
    )
    {
        PointerInputKind told;
        PointerButtons button = ButtonsOf(input.Button);
        switch (kind)
        {
            case PointerEventKind.Move:
                told = PointerInputKind.Move;
                break;
            case PointerEventKind.Down:
                told = PointerInputKind.Down;
                break;
            case PointerEventKind.Up when (pointer.ViewButtons & button) != 0:
                told = PointerInputKind.Up;
                break;
            case PointerEventKind.Cancel when pointer.ViewButtons != 0:
                told = PointerInputKind.CaptureLost;
                break;
            case PointerEventKind.Wheel:
                told = PointerInputKind.Wheel;
                break;
            default:
                // An up whose down the view was not told of, and the gestures, which the view makes from the moves itself.
                return;
        }

        // A wheel goes to the view under a pointer that another node has captured: the view is not the one the pointer is over then.
        if (told == PointerInputKind.Wheel && Target(pointer) != target)
        {
            view.Pointer(new NativeViewPointer(told, InBox(input, toBox), toBox, input, _platform.WheelDelta));
            return;
        }

        if (pointer.View != view || pointer.ViewNode != target)
        {
            LeaveNativeView(pointer);
            pointer.View = view;
            pointer.ViewNode = target;
        }

        pointer.ViewToBox = toBox;
        pointer.ViewButtons = told switch
        {
            PointerInputKind.Down => pointer.ViewButtons | button,
            PointerInputKind.Up => pointer.ViewButtons & ~button,
            PointerInputKind.CaptureLost => PointerButtons.None,
            _ => pointer.ViewButtons,
        };
        PointerInput at = told == PointerInputKind.CaptureLost ? pointer.Last : input;
        view.Pointer(new NativeViewPointer(told, InBox(at, toBox), toBox, at, told == PointerInputKind.Wheel ? _platform.WheelDelta : 0));
    }

    // After an input, a lost capture, or a frame: the view that had the pointer hears that it left, once the pointer is over another node and no
    // press holds it.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void CheckNativeView(PointerState pointer)
    {
        if (pointer.View is not null)
        {
            LeaveUnlessOver(pointer);
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private void LeaveUnlessOver(PointerState pointer)
    {
        if (Target(pointer) != pointer.ViewNode)
        {
            LeaveNativeView(pointer);
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void LeaveNativeView(PointerState pointer)
    {
        if (pointer.View is not { } view)
        {
            return;
        }

        // Cleared first: the view may pump messages.
        pointer.View = null;
        pointer.ViewNode = default;
        bool pressed = pointer.ViewButtons != PointerButtons.None;
        pointer.ViewButtons = PointerButtons.None;
        Vector2 position = InBox(pointer.Last, pointer.ViewToBox);
        if (pressed)
        {
            view.Pointer(new NativeViewPointer(PointerInputKind.CaptureLost, position, pointer.ViewToBox, pointer.Last, 0));
        }

        view.Pointer(new NativeViewPointer(PointerInputKind.Leave, position, pointer.ViewToBox, pointer.Last, 0));
    }

    private static Vector2 InBox(in PointerInput input, in Matrix3x2 toBox) => Vector2.Transform(new Vector2(input.X + 0.5f, input.Y + 0.5f), toBox);

    private static PointerButtons ButtonsOf(PointerButton button) =>
        button switch
        {
            PointerButton.Left => PointerButtons.Left,
            PointerButton.Right => PointerButtons.Right,
            PointerButton.Middle => PointerButtons.Middle,
            PointerButton.XButton1 => PointerButtons.XButton1,
            PointerButton.XButton2 => PointerButtons.XButton2,
            _ => PointerButtons.None,
        };
}
