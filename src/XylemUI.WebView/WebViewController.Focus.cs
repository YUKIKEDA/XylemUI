using System.Diagnostics.CodeAnalysis;
using XylemUI.WebView.Native;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.WebView;

// The keyboard in the page (design §5.0.6, "フォーカスとキー", row WV1's second PR): the node of the element that shows the browser takes
// the focus, and the window gives the page the OS's keyboard through the part (INativeView.TakeKeyboard). The page hands the focus back
// with MoveFocusRequested, tells it took the keyboard with GotFocus, and asks the window about a key with AcceleratorKeyPressed, as WinUI 3
// does (microsoft-ui-xaml controls/dev/WebView2/WebView2.cpp, lines 632 to 694).
public sealed unsafe partial class WebViewController
{
    // COREWEBVIEW2_MOVE_FOCUS_REASON.
    private const int FocusProgrammatic = 0;
    private const int FocusNext = 1;
    private const int FocusPrevious = 2;

    // Where the focus goes into the page when the browser is made: the window gave the node the focus before it was.
    private NativeViewEntryPoint? _waitingEntry;

    /// <summary>
    /// Tells the controller that the page asks to hand the focus out of it, as Tab past its last element or Shift+Tab before its first
    /// (<c>MoveFocusRequested</c>): the focus goes to the node after the element's, or before it.
    /// </summary>
    /// <param name="reason"><c>COREWEBVIEW2_MOVE_FOCUS_REASON</c>: 1 for the next, 2 for the previous.</param>
    /// <returns>Whether the window took the focus, so that the page keeps it no more.</returns>
    internal bool PageAsksToLeave(int reason)
    {
        if (reason is not (FocusNext or FocusPrevious) || !KeyboardNode(out UiWindow? window, out NodeHandle node))
        {
            return false;
        }

        window.Focus.LeaveNativeView(node, backward: reason == FocusPrevious);
        return true;
    }

    /// <summary>
    /// Tells the controller that the page took the OS's keyboard (<c>GotFocus</c>), as after a press in it: the element's node takes the
    /// focus.
    /// </summary>
    internal void PageTookKeyboard()
    {
        if (KeyboardNode(out UiWindow? window, out NodeHandle node))
        {
            window.Focus.NativeViewTookKeyboard(node);
        }
    }

    /// <summary>
    /// Asks the window about a key the page got (<c>AcceleratorKeyPressed</c>; design §7, "WebView にフォーカスがある時"): the app's key
    /// bindings, the access keys, and the menu bar come before the page.
    /// </summary>
    /// <param name="kind"><c>COREWEBVIEW2_KEY_EVENT_KIND</c>: a key's down, its up, or the two of a system key.</param>
    /// <param name="virtualKey">The key's virtual key.</param>
    /// <param name="lParam">The <c>lParam</c> of the key's message.</param>
    /// <returns>Whether the window took the key, so that the page does not use it.</returns>
    internal bool PageKey(int kind, uint virtualKey, int lParam)
    {
        // WM_KEYDOWN, WM_KEYUP, WM_SYSKEYDOWN, and WM_SYSKEYUP.
        uint message = kind switch
        {
            0 => 0x0100,
            1 => 0x0101,
            2 => 0x0104,
            _ => 0x0105,
        };
        return KeyboardNode(out UiWindow? window, out _)
            && window.ReadNativeKey?.Invoke(message, (nint)virtualKey, lParam) is { } input
            && window.NativeViewKey?.Invoke(input) == true;
    }

    // Before the browser is made, the page takes the keyboard when it comes, if its node still has the focus then.
    private void TakeKeyboard(NativeViewEntryPoint entry)
    {
        if (Input is { } input)
        {
            input.MoveFocus(
                entry switch
                {
                    NativeViewEntryPoint.First => FocusNext,
                    NativeViewEntryPoint.End => FocusPrevious,
                    _ => FocusProgrammatic,
                }
            );
        }
        else
        {
            _waitingEntry = entry;
        }
    }

    private void GiveWaitingKeyboard()
    {
        if (_waitingEntry is not { } entry)
        {
            return;
        }

        _waitingEntry = null;
        if (KeyboardNode(out UiWindow? window, out NodeHandle node) && window.Focus.IsWindowActive && window.Focus.Focused == node)
        {
            TakeKeyboard(entry);
        }
    }

    // Before the OS's window is destroyed, with the browser in it (design §5.0.6, decision 12's "閉じる順"): the browser is closed, and
    // the page stays empty.
    private void WindowClosing()
    {
        _pending = null;
        _waitingEntry = null;
        Close();
    }

    // The node whose focus the page has: the node of the element that shows the browser.
    private bool KeyboardNode([NotNullWhen(true)] out UiWindow? window, out NodeHandle node)
    {
        if (_places.Count > 0 && _places[0] is { Tree: { } tree, Node: var shown } && tree.Nodes.IsAlive(shown))
        {
            (window, node) = (tree.WindowOf(shown), shown);
            return true;
        }

        (window, node) = (null, default);
        return false;
    }

    private void OnMoveFocusRequested(nint args)
    {
        if (PageAsksToLeave(Com.GetInt((void*)args, WebView2.Args.MoveFocusReason)))
        {
            _ = Com.PutBool((void*)args, WebView2.Args.MoveFocusPutHandled, true);
        }
    }

    private void OnAcceleratorKeyPressed(nint args)
    {
        var self = (void*)args;
        int kind = Com.GetInt(self, WebView2.Args.KeyKind);
        uint virtualKey = (uint)Com.GetInt(self, WebView2.Args.KeyVirtualKey);
        int lParam = Com.GetInt(self, WebView2.Args.KeyLParam);
        if (PageKey(kind, virtualKey, lParam))
        {
            _ = Com.PutBool(self, WebView2.Args.KeyPutHandled, true);
        }
    }
}
