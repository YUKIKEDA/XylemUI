using System.Runtime.CompilerServices;

namespace XylemUI;

// The OS's keyboard focus between the window and its native views (row NV1, design §5.0.6, "フォーカスとキー", and §7.1). A view has a window of
// its own for the keyboard, so while its node has the focus, the keys go to the view and not to XylemUI's window.
internal sealed partial class FocusManager
{
    /// <summary>
    /// Gets a value indicating whether the window has the keyboard in the place of the focused node's native view
    /// (<see cref="HoldKeyboard"/>).
    /// </summary>
    internal bool HoldsKeyboard { get; private set; }

    /// <summary>
    /// Gives the window the keyboard while the focus stays on the native view's node: the view got the first key of a longer binding, and the
    /// next one may be a letter, which WebView2 does not ask about (design §7, "WebView にフォーカスがある時").
    /// </summary>
    internal void HoldKeyboard()
    {
        if (!HoldsKeyboard && IsWindowActive && _keyboardView is not null)
        {
            // Set first: the OS tells the window at once that it has the keyboard (WindowTookKeyboard).
            HoldsKeyboard = true;
            _window.TakeKeyboard?.Invoke();
        }
    }

    /// <summary>
    /// Ends a <see cref="HoldKeyboard"/>, if one lasts: the view gets the keyboard where it had it.
    /// </summary>
    internal void GiveKeyboardBack()
    {
        if (HoldsKeyboard)
        {
            HoldsKeyboard = false;
            WindowTookKeyboard();
        }
    }

    /// <summary>
    /// Gives the keyboard to the native view of the focused node, or takes it back to the window, when that changed. While the window is not
    /// active it does nothing: a focus set then would activate the window.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void SyncNativeView()
    {
        NativeViewEntryPoint entry = _entry;
        _entry = NativeViewEntryPoint.Last;

        // Each move of the focus comes here, and most windows have no native view: two tests and no call.
        if (_keyboardView is not null || Tree.HasNativeViews)
        {
            SyncNativeView(entry);
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private void SyncNativeView(NativeViewEntryPoint entry)
    {
        if (!IsWindowActive)
        {
            return;
        }

        INativeView? view = Tree.NativeViewOf(Focused);
        if (ReferenceEquals(view, _keyboardView))
        {
            return;
        }

        // Set first: the view and the OS may call back.
        HoldsKeyboard = false;
        _keyboardView = view;
        if (view is null)
        {
            _window.TakeKeyboard?.Invoke();
        }
        else
        {
            view.TakeKeyboard(entry);
        }
    }

    /// <summary>
    /// Tells the focus that the OS gave the keyboard to the window itself (<c>WM_SETFOCUS</c>), as it does when the window is active again:
    /// the native view of the focused node gets it (design §5.0.6, decision 12).
    /// </summary>
    internal void WindowTookKeyboard()
    {
        if (IsWindowActive && !HoldsKeyboard && Tree.NativeViewOf(Focused) is { } view)
        {
            _keyboardView = view;
            view.TakeKeyboard(NativeViewEntryPoint.Last);
        }
    }

    /// <summary>
    /// Tells the focus that a native view has the keyboard, which the view may have taken by itself: its node takes the focus. When the node
    /// cannot, as behind a modal popup, the keyboard goes back to where the focus is.
    /// </summary>
    /// <param name="node">The view's node.</param>
    internal void NativeViewTookKeyboard(NodeHandle node)
    {
        if (!IsWindowActive || !Tree.Nodes.IsAlive(node))
        {
            return;
        }

        HoldsKeyboard = false;
        if (node == Focused)
        {
            _keyboardView = Tree.NativeViewOf(node);
            return;
        }

        if (CanFocus(node))
        {
            _keyboardView = Tree.NativeViewOf(node);
            Request(node);
            return;
        }

        _keyboardView = Tree.NativeViewOf(Focused);
        if (_keyboardView is { } view)
        {
            view.TakeKeyboard(NativeViewEntryPoint.Last);
        }
        else
        {
            _window.TakeKeyboard?.Invoke();
        }
    }

    /// <summary>
    /// Moves the focus out of a native view, where Tab went past its last element or Shift+Tab before its first: to the node after the view's
    /// in the order of Tab, or before it, past the end to the other end. When no other node takes the focus, the view gets it again at its
    /// other end (design §5.0.6, "フォーカスとキー").
    /// </summary>
    /// <param name="node">The view's node.</param>
    /// <param name="backward">Whether Shift+Tab was pressed.</param>
    internal void LeaveNativeView(NodeHandle node, bool backward)
    {
        // A notice that comes after the focus went elsewhere moves nothing.
        if (node != Focused || !IsWindowActive)
        {
            return;
        }

        SetLastInputWasKeyboard(true);
        if ((!MoveInTabOrder(backward) || Focused == node) && Tree.NativeViewOf(node) is { } view)
        {
            view.TakeKeyboard(backward ? NativeViewEntryPoint.End : NativeViewEntryPoint.First);
        }
    }
}
