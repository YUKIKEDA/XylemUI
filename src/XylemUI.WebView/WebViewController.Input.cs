using System.Runtime.InteropServices;
using XylemUI.RecordTextSwitches.WebView;
using XylemUI.WebView.Native;

namespace XylemUI.WebView;

// The pointer over the page (design §5.0.6, "ポインタ", row WV1's first PR): the window gives the part each input over it, and the part
// hands it to WebView2 in the form a Win32 window's message has. The mouse goes through SendMouseInput, as WinUI 3 sends it
// (microsoft-ui-xaml controls/dev/WebView2/WebView2.cpp, OnXamlPointerMessage), and touch and pen through SendPointerInput, with
// the fields WinUI 3 fills (FillPointerInfo, FillPointerTouchInfo, FillPointerPenInfo). The page's cursor comes back through
// CursorChanged.
public sealed unsafe partial class WebViewController
{
    // The kinds of WebView2.h's COREWEBVIEW2_MOUSE_EVENT_KIND, which are Win32's message numbers.
    private const int MouseMove = 0x0200;
    private const int MouseLeftDown = 0x0201;
    private const int MouseLeftUp = 0x0202;
    private const int MouseRightDown = 0x0204;
    private const int MouseRightUp = 0x0205;
    private const int MouseMiddleDown = 0x0207;
    private const int MouseMiddleUp = 0x0208;
    private const int MouseWheel = 0x020A;
    private const int MouseXDown = 0x020B;
    private const int MouseXUp = 0x020C;
    private const int MouseHorizontalWheel = 0x020E;
    private const int MouseLeave = 0x02A3;

    // The kinds of COREWEBVIEW2_POINTER_EVENT_KIND, Win32's WM_POINTER numbers.
    private const int PointerUpdate = 0x0245;
    private const int PointerDown = 0x0246;
    private const int PointerUp = 0x0247;
    private const int PointerEnter = 0x0249;
    private const int PointerLeave = 0x024A;

    // Win32's POINTER_FLAGS.
    private const int New = 0x1;
    private const int InRange = 0x2;
    private const int InContact = 0x4;
    private const int FirstButton = 0x10;
    private const int SecondButton = 0x20;
    private const int Primary = 0x2000;
    private const int Confidence = 0x4000;
    private const int Canceled = 0x8000;
    private const int Down = 0x10000;
    private const int Update = 0x20000;
    private const int Up = 0x40000;

    private readonly HashSet<int> _entered = [];

    // The cursor the page wants over it (an HCURSOR), or 0 before the page set one.
    private nint _cursor;
    private uint _frame;

    // Whether the page has the OS's drag since its enter.
    private bool _dragged;

    /// <summary>
    /// What the browser takes of the pointer: WebView2's composition controller, or a test's fake.
    /// </summary>
    internal interface IBrowserInput
    {
        /// <summary>Gives the page a mouse's input (<c>SendMouseInput</c>).</summary>
        /// <param name="kind">The Win32 message of the input.</param>
        /// <param name="keys">The buttons and keys held, as the message's <c>MK_</c> flags.</param>
        /// <param name="data">The wheel's turn, or the X button (1 or 2); 0 for the others.</param>
        /// <param name="x">The column in the page, in physical pixels.</param>
        /// <param name="y">The row in the page, in physical pixels.</param>
        void SendMouse(int kind, int keys, int data, int x, int y);

        /// <summary>Gives the page a touch's or a pen's input (<c>SendPointerInput</c>).</summary>
        /// <param name="kind">The Win32 message of the input.</param>
        /// <param name="pointer">The input.</param>
        void SendPointer(int kind, in BrowserPointer pointer);

        /// <summary>Reads the cursor the page wants (<c>get_Cursor</c>).</summary>
        /// <returns>The cursor's handle; 0 when it has none.</returns>
        nint ReadCursor();

        /// <summary>Gives the page a drag of the OS (<c>ICoreWebView2CompositionController3</c>'s <c>DragEnter</c>, <c>DragOver</c>,
        /// <c>DragLeave</c>, and <c>Drop</c>).</summary>
        /// <param name="kind">What the drag did.</param>
        /// <param name="data">The OS's <c>IDataObject*</c> for the enter and the drop; 0 for the others.</param>
        /// <param name="keyState">The <c>MK_</c> flags of the keys and buttons.</param>
        /// <param name="x">The column in the page, in physical pixels.</param>
        /// <param name="y">The row in the page, in physical pixels.</param>
        /// <param name="allowed">The <c>DROPEFFECT_</c> flags the source allows.</param>
        /// <returns>The <c>DROPEFFECT_</c> flags the page chose; 0 for the leave, or when WebView2 takes no drag.</returns>
        int Drag(NativeViewDropKind kind, nint data, int keyState, int x, int y, int allowed);

        /// <summary>Gives the page the OS's keyboard focus (<c>MoveFocus</c>).</summary>
        /// <param name="reason">Where in the page it goes: <c>COREWEBVIEW2_MOVE_FOCUS_REASON</c>'s 0 for where it was, 1 for the first
        /// element, 2 for the last.</param>
        void MoveFocus(int reason);
    }

    private IBrowserInput? Input => _placement as IBrowserInput;

    /// <summary>
    /// Reads the page's cursor again and shows it, when WebView2 says it changed.
    /// </summary>
    internal void CursorChangedByPage()
    {
        if (Input is not { } input)
        {
            return;
        }

        _cursor = input.ReadCursor();
        _site?.CursorChanged();
    }

    // A drag of the OS over the part (design §5.0.6, "OS からのドロップ"): WebView2 takes the OS's data object as the window's drop target
    // got it, as WinUI 3 hands it (MUX WebView2.cpp, lines 1840 to 1850). A leave goes only to a page that the drag came over.
    private DragEffects Drop(in NativeViewDrop drop)
    {
        if (Input is not { } input || (drop.Kind != NativeViewDropKind.Enter && !_dragged))
        {
            return DragEffects.None;
        }

        _dragged = drop.Kind is NativeViewDropKind.Enter or NativeViewDropKind.Over;
        int x = (int)MathF.Floor(drop.Position.X);
        int y = (int)MathF.Floor(drop.Position.Y);
        return (DragEffects)(input.Drag(drop.Kind, drop.Data, drop.KeyState, x, y, (int)drop.Allowed) & 7);
    }

    private void Pointer(in NativeViewPointer pointer)
    {
        if (Input is not { } input)
        {
            return;
        }

        switch (pointer.Input.PointerType)
        {
            case PointerType.Mouse:
                Mouse(input, pointer);
                break;
            case PointerType.Touch:
            case PointerType.Pen:
                TouchOrPen(input, pointer);
                break;
            default:
                // A touchpad's pan is the OS's wheel over the part (design §5.0.6, "ポインタ"): its own inputs never come here.
                break;
        }
    }

    private static void Mouse(IBrowserInput input, in NativeViewPointer pointer)
    {
        PointerInput given = pointer.Input;
        (int x, int y) = Pixel(pointer);
        int keys = Keys(given.Buttons, given.Modifiers);
        switch (pointer.Kind)
        {
            case PointerInputKind.Move:
                input.SendMouse(MouseMove, keys, 0, x, y);
                break;
            case PointerInputKind.Down
            or PointerInputKind.Up when MouseButton(given.Button, pointer.Kind == PointerInputKind.Down) is (int kind, int data):
                input.SendMouse(kind, keys, data, x, y);
                break;
            case PointerInputKind.Wheel:
                bool horizontal = given.Delta.X != 0 && given.Delta.Y == 0;
                input.SendMouse(horizontal ? MouseHorizontalWheel : MouseWheel, keys, pointer.WheelDelta, x, y);
                break;

            // A press that ends with no up leaves the page's hover as a leave does, as WinUI 3 does on PointerCaptureLost
            // (ResetPointerHelper, SendMouseLeave).
            case PointerInputKind.Leave:
            case PointerInputKind.CaptureLost:
                input.SendMouse(MouseLeave, 0, 0, 0, 0);
                break;
            default:
                break;
        }
    }

    private void TouchOrPen(IBrowserInput input, in NativeViewPointer pointer)
    {
        PointerInput given = pointer.Input;
        int id = given.PointerId;
        if (pointer.Kind is PointerInputKind.Leave or PointerInputKind.CaptureLost)
        {
            if (_entered.Remove(id))
            {
                bool canceled = pointer.Kind == PointerInputKind.CaptureLost;
                input.SendPointer(PointerLeave, Describe(pointer, canceled ? Canceled : 0, ButtonChange.None));
            }

            return;
        }

        if (pointer.Kind is not (PointerInputKind.Move or PointerInputKind.Down or PointerInputKind.Up))
        {
            return;
        }

        if (_entered.Add(id))
        {
            input.SendPointer(PointerEnter, Describe(pointer, InRange, ButtonChange.None));
        }

        // A pen's barrel button is its second button (WinUI 3's GetPointerFlags): the one that changed at a press or a lift, and the one
        // held at a move.
        bool second =
            given.PointerType == PointerType.Pen
            && (
                pointer.Kind is PointerInputKind.Down or PointerInputKind.Up
                    ? given.Button == PointerButton.Right
                    : (given.Buttons & PointerButtons.Right) != 0
            );
        (int kind, int flags, ButtonChange change) = pointer.Kind switch
        {
            PointerInputKind.Down => (
                PointerDown,
                InRange | InContact | Down | (given.PointerType == PointerType.Touch ? New : 0),
                second ? ButtonChange.SecondDown : ButtonChange.FirstDown
            ),
            PointerInputKind.Up => (PointerUp, InRange | Up, second ? ButtonChange.SecondUp : ButtonChange.FirstUp),
            _ => (PointerUpdate, InRange | Update | (given.Buttons != PointerButtons.None ? InContact : 0), ButtonChange.None),
        };
        if ((flags & InContact) != 0)
        {
            flags |= second ? SecondButton : FirstButton;
        }

        input.SendPointer(kind, Describe(pointer, flags, change));

        // A touch's contact is the pointer: it is gone when it lifts. A pen stays in range and leaves when the window says it left.
        if (pointer.Kind == PointerInputKind.Up && given.PointerType == PointerType.Touch && _entered.Remove(id))
        {
            input.SendPointer(PointerLeave, Describe(pointer, 0, ButtonChange.None));
        }
    }

    private BrowserPointer Describe(in NativeViewPointer pointer, int flags, ButtonChange change)
    {
        PointerInput given = pointer.Input;
        (int x, int y) = Pixel(pointer);
        bool pen = given.PointerType == PointerType.Pen;
        if (given.IsPrimary)
        {
            flags |= Primary;
        }

        if (!pen)
        {
            flags |= Confidence;
        }

        int penFlags =
            (pen && (given.Buttons & PointerButtons.Right) != 0 ? 1 : 0)
            | ((given.PenFlags & PenFlags.Inverted) != 0 ? 2 : 0)
            | ((given.PenFlags & PenFlags.Eraser) != 0 ? 4 : 0);
        return new BrowserPointer(
            pen ? 3 : 2,
            given.PointerId,
            ++_frame,
            flags,
            x,
            y,
            (uint)given.Timestamp.TotalMilliseconds,
            (ulong)(given.Timestamp.TotalSeconds * TimeProvider.System.TimestampFrequency),
            (int)change,
            (uint)Math.Clamp(given.Pressure * 1024, 0, 1024),
            penFlags,
            (uint)given.Twist,
            (int)given.TiltX,
            (int)given.TiltY
        );
    }

    // The pixel of the input's point in the page: its center's floor (NativeViewPointer.Position).
    private static (int X, int Y) Pixel(in NativeViewPointer pointer) => ((int)MathF.Floor(pointer.Position.X), (int)MathF.Floor(pointer.Position.Y));

    // The MK_ flags of a mouse message: COREWEBVIEW2_MOUSE_EVENT_VIRTUAL_KEYS.
    private static int Keys(PointerButtons buttons, KeyModifiers modifiers) =>
        ((buttons & PointerButtons.Left) != 0 ? 0x01 : 0)
        | ((buttons & PointerButtons.Right) != 0 ? 0x02 : 0)
        | ((modifiers & KeyModifiers.Shift) != 0 ? 0x04 : 0)
        | ((modifiers & KeyModifiers.Control) != 0 ? 0x08 : 0)
        | ((buttons & PointerButtons.Middle) != 0 ? 0x10 : 0)
        | ((buttons & PointerButtons.XButton1) != 0 ? 0x20 : 0)
        | ((buttons & PointerButtons.XButton2) != 0 ? 0x40 : 0);

    private static (int Kind, int Data)? MouseButton(PointerButton button, bool down) =>
        button switch
        {
            PointerButton.Left => (down ? MouseLeftDown : MouseLeftUp, 0),
            PointerButton.Right => (down ? MouseRightDown : MouseRightUp, 0),
            PointerButton.Middle => (down ? MouseMiddleDown : MouseMiddleUp, 0),
            PointerButton.XButton1 => (down ? MouseXDown : MouseXUp, 1),
            PointerButton.XButton2 => (down ? MouseXDown : MouseXUp, 2),
            _ => null,
        };

    // Win32's POINTER_BUTTON_CHANGE_TYPE.
    private enum ButtonChange
    {
        None = 0,
        FirstDown = 1,
        FirstUp = 2,
        SecondDown = 3,
        SecondUp = 4,
    }

    /// <summary>
    /// A touch's or a pen's input as WebView2's <c>ICoreWebView2PointerInfo</c> takes it, with the fields WinUI 3 fills.
    /// </summary>
    /// <param name="Kind">Win32's <c>POINTER_INPUT_TYPE</c>: 2 for a touch, 3 for a pen.</param>
    /// <param name="PointerId">The pointer's number.</param>
    /// <param name="FrameId">A number of its own for each input.</param>
    /// <param name="Flags">Win32's <c>POINTER_FLAGS</c>.</param>
    /// <param name="X">The column in the page, in physical pixels.</param>
    /// <param name="Y">The row in the page, in physical pixels.</param>
    /// <param name="Time">The input's time in milliseconds.</param>
    /// <param name="PerformanceCount">The input's time in the performance counter's ticks.</param>
    /// <param name="ButtonChange">Win32's <c>POINTER_BUTTON_CHANGE_TYPE</c>.</param>
    /// <param name="Pressure">The pressure, 0 to 1024.</param>
    /// <param name="PenFlags">A pen's <c>PEN_FLAG_</c> flags: barrel, inverted, eraser.</param>
    /// <param name="Rotation">A pen's twist in degrees.</param>
    /// <param name="TiltX">A pen's tilt along x in degrees.</param>
    /// <param name="TiltY">A pen's tilt along y in degrees.</param>
    [StructLayout(LayoutKind.Auto)]
    internal readonly record struct BrowserPointer(
        int Kind,
        int PointerId,
        uint FrameId,
        int Flags,
        int X,
        int Y,
        uint Time,
        ulong PerformanceCount,
        int ButtonChange,
        uint Pressure,
        int PenFlags,
        uint Rotation,
        int TiltX,
        int TiltY
    )
    {
        /// <inheritdoc/>
        public override string ToString()
        {
            if (!RecordText.IsEnabled)
            {
                return "BrowserPointer";
            }

            var text = RecordText.Begin("BrowserPointer");
            return RecordText.End(text, PrintMembers(text));
        }
    }
}
