using System.Text;
using TerraFX.Interop.Windows;
using static TerraFX.Interop.Windows.Windows;

namespace XylemUI.Platform.Windows;

/// <summary>
/// Receives the keyboard's input of a window (design §7, "Keys and the focus").
/// </summary>
/// <param name="input">The input.</param>
/// <returns>Whether the key was handled; the window returns 0 for it and does not pass it to the OS.</returns>
internal delegate bool KeyInputHandler(in KeyInput input);

/// <summary>
/// Receives the text typed into a window (design §4.9, "Text input on Windows").
/// </summary>
/// <param name="input">The input.</param>
/// <returns>Whether a handler stopped the text.</returns>
internal delegate bool TextInputReceiver(in TextInput input);

/// <content>
/// The keyboard part of the window (design §7, "Keys and the focus"): turns the key messages into <see cref="KeyInput"/>, keeps the
/// window menu from opening on Alt, and reports the window's activation.
/// </content>
public sealed unsafe partial class Win32Window
{
    private const uint WmKeyDown = WM.WM_KEYDOWN;
    private const uint WmKeyUp = WM.WM_KEYUP;
    private const uint WmSysKeyDown = WM.WM_SYSKEYDOWN;
    private const uint WmSysKeyUp = WM.WM_SYSKEYUP;
    private const uint WmSysCommand = WM.WM_SYSCOMMAND;
    private const uint WmMenuChar = WM.WM_MENUCHAR;
    private const uint WmActivate = WM.WM_ACTIVATE;
    private const uint WmChar = WM.WM_CHAR;

    // The scan code of the right Shift, which Windows does not mark as extended (Avalonia's KeyInterop reads it with MapVirtualKey).
    private const uint RightShiftScanCode = 0x36;

    // ToUnicodeEx's flag that leaves the keyboard's state as it is (every Windows 11), so that a dead key still combines.
    private const uint KeepKeyboardState = 1 << 2;

    /// <summary>
    /// Gets or sets what receives the window's keyboard input; <see langword="null"/> for nothing, and every key goes to the OS.
    /// </summary>
    internal KeyInputHandler? KeyInputReceived { get; set; }

    // Set when the message loop delivered a key down before TranslateMessage and no handler stopped it, so that the dispatch of the
    // same message passes it to DefWindowProc and does not deliver it again.
    private bool _keyDeliveredBeforeTranslate;

    // Set when a handler stopped a key down while Alt was held, until Alt is pressed again or released: the release then takes the
    // character of an Alt code Windows makes of the keys under Alt (ForgetAltCode), which the stopped key is one of (Issue #2549).
    private bool _stoppedUnderAlt;

    // The high surrogate of a WM_CHAR whose low half has not come yet.
    private TypedText _characters;

    /// <summary>
    /// Gets or sets what receives the text typed into the window (<c>WM_CHAR</c>); <see langword="null"/> for nothing.
    /// </summary>
    internal TextInputReceiver? TextInputReceived { get; set; }

    /// <summary>
    /// Gets or sets what receives whether the window is active (<c>WM_ACTIVATE</c>); <see langword="null"/> for nothing.
    /// </summary>
    internal Action<bool>? ActivationChanged { get; set; }

    /// <summary>
    /// Gets a value indicating whether the window is the developer tools', whose messages are no work of the app's (design §12.6).
    /// </summary>
    internal bool IsTool { get; init; }

    /// <summary>
    /// Gets or sets what is told that the OS gave the keyboard to the window itself (<c>WM_SETFOCUS</c>); <see langword="null"/> for
    /// nothing.
    /// </summary>
    internal Action? KeyboardTaken { get; set; }

    private Action? _raiseKeyboardTaken;
    private Action? _raiseActivated;
    private Action? _raiseDeactivated;

    /// <summary>
    /// Gets a value indicating whether the window is the active window of its thread (<c>GetActiveWindow</c>): for a host that
    /// starts to listen to <see cref="ActivationChanged"/> after the window was shown, whose first <c>WM_ACTIVATE</c> it missed.
    /// </summary>
    internal bool IsActive => _hwnd != HWND.NULL && GetActiveWindow() == _hwnd;

    /// <summary>
    /// Gives the OS's keyboard focus to the window itself, from a native view's window (<c>SetFocus</c>). A window that is not active does
    /// nothing, since <c>SetFocus</c> would activate it.
    /// </summary>
    internal void TakeKeyboard()
    {
        if (IsActive && GetFocus() != _hwnd)
        {
            _ = SetFocus(_hwnd);
        }
    }

    /// <summary>
    /// Delivers a key down of a XylemUI window before the message loop translates it (design §4.9, "Text input on Windows"; GPUI's
    /// <c>translate_accelerator</c>, <c>platform.rs</c> lines 501 to 515 and 604 to 610). A stopped key is neither translated nor
    /// dispatched, so no <c>WM_CHAR</c> comes from it; the others are, and their dispatch passes them to <c>DefWindowProc</c>.
    /// </summary>
    /// <param name="message">The message the loop took from the queue.</param>
    /// <returns>Whether a handler stopped the key: the loop then neither translates nor dispatches it.</returns>
    internal static bool DeliverKeyBeforeTranslate(MSG* message)
    {
        if (message->message is not (WmKeyDown or WmSysKeyDown))
        {
            return false;
        }

        bool timed = UiWork.Begin(WorkKind.Key);
        try
        {
            nint id = GetWindowLongPtrW(message->hwnd, GWLP.GWLP_USERDATA);
            if (id == 0 || !NativeHandleTable.TryResolve(id, out Win32Window? window))
            {
                return false;
            }

            UiWork.LeaveOut(window.IsTool);
            bool alt = (ushort)message->wParam == VK.VK_MENU;
            if (alt && ((nuint)message->lParam & (1u << 30)) == 0)
            {
                window._stoppedUnderAlt = false;
            }

            LRESULT result = 0;
            if (window.HandleKeyMessage(message->message, message->wParam, message->lParam, ref result))
            {
                window._stoppedUnderAlt |= !alt && message->message == WmSysKeyDown;
                return true;
            }

            window._keyDeliveredBeforeTranslate = true;
        }
        catch (Exception exception)
        {
            ErrorReporting.Report(exception, ExceptionSource.Window);
        }
        finally
        {
            if (timed)
            {
                UiWork.End();
            }
        }

        return false;
    }

    /// <summary>
    /// Takes away the character of the Alt code that a release of Alt makes after a key a handler stopped while Alt was held, right
    /// after the message loop translated the release (design §4.9, "Windows の文字の入力"; Issue #2549). Windows makes an Alt code of
    /// the keys under Alt whose scan codes are the numeric keypad's, the arrow keys too: Alt+Down, which opens a list, types U+263B
    /// at the release with the OEM code page 437. Only that one <c>WM_CHAR</c> goes: an Alt code typed with no stopped key between
    /// still arrives, and so does every character after it.
    /// </summary>
    /// <param name="message">The message the loop translated.</param>
    internal static void ForgetAltCode(MSG* message)
    {
        if (message->message is not (WmKeyUp or WmSysKeyUp) || (ushort)message->wParam != VK.VK_MENU)
        {
            return;
        }

        nint id = GetWindowLongPtrW(message->hwnd, GWLP.GWLP_USERDATA);
        if (id == 0 || !NativeHandleTable.TryResolve(id, out Win32Window? window) || !window._stoppedUnderAlt)
        {
            return;
        }

        window._stoppedUnderAlt = false;
        MSG character;
        _ = PeekMessageW(&character, message->hwnd, WmChar, WmChar, PM.PM_REMOVE);
    }

    /// <summary>
    /// Returns the input a key message reports, or <see langword="null"/> for a message that is not a key message and for the keys
    /// that go to the OS alone: the IME's <c>VK_PROCESSKEY</c> and the characters of <c>SendInput</c>'s <c>VK_PACKET</c>. The state the
    /// message does not carry comes in the arguments, so that a test gives it (design §7, "Keys and the focus").
    /// </summary>
    /// <param name="message">The message: <c>WM_KEYDOWN</c>, <c>WM_SYSKEYDOWN</c>, <c>WM_KEYUP</c>, or <c>WM_SYSKEYUP</c>.</param>
    /// <param name="wParam">The message's <c>wParam</c>: the virtual-key code.</param>
    /// <param name="lParam">The message's <c>lParam</c>: the scan code in bits 16 to 23, the extended key in bit 24, and whether the
    /// key was down before in bit 30.</param>
    /// <param name="modifiers">The modifier keys held down (<c>GetKeyState</c>).</param>
    /// <param name="keyChar">For a down, the character the key types (<see cref="TypedCharacter"/>); <see langword="default"/> for
    /// none.</param>
    /// <param name="timestamp">When the message was received.</param>
    /// <returns>The input.</returns>
    internal static KeyInput? DecodeKey(uint message, nuint wParam, nint lParam, KeyModifiers modifiers, Rune keyChar, TimeSpan timestamp)
    {
        KeyEventKind kind;
        switch (message)
        {
            case WmKeyDown or WmSysKeyDown:
                kind = KeyEventKind.Down;
                break;
            case WmKeyUp or WmSysKeyUp:
                kind = KeyEventKind.Up;
                break;
            default:
                return null;
        }

        uint virtualKey = (uint)wParam & 0xFFFF;
        if (virtualKey is VK.VK_PROCESSKEY or VK.VK_PACKET)
        {
            return null;
        }

        uint data = (uint)lParam;
        uint scanCode = (data >> 16) & 0xFF;
        bool extended = (data & (1u << 24)) != 0;
        bool repeat = kind == KeyEventKind.Down && (data & (1u << 30)) != 0;
        Key key = Win32Keys.FromVirtualKey(Side(virtualKey, scanCode, extended));
        PhysicalKey physical = Win32Keys.FromScanCode(extended ? scanCode | 0xE000 : scanCode);
        return new KeyInput(kind, key, physical, kind == KeyEventKind.Down ? keyChar : default, modifiers, repeat, timestamp);
    }

    /// <summary>
    /// Returns the character of what <c>ToUnicodeEx</c> wrote: <see langword="default"/> for a dead key (a negative count), for
    /// nothing written, for more than one character, and for a control character (U+0000 to U+001F and U+007F, Control+A's U+0001).
    /// </summary>
    /// <param name="written">What <c>ToUnicodeEx</c> returned.</param>
    /// <param name="buffer">The characters it wrote.</param>
    /// <returns>The character.</returns>
    internal static Rune TypedCharacter(int written, ReadOnlySpan<char> buffer)
    {
        if (written <= 0 || written > buffer.Length)
        {
            return default;
        }

        if (Rune.DecodeFromUtf16(buffer[..written], out Rune rune, out int used) != System.Buffers.OperationStatus.Done || used != written)
        {
            return default;
        }

        return rune.Value is < 0x20 or 0x7F ? default : rune;
    }

    /// <summary>
    /// Returns whether a key prefers to type its character over being a command (design §4.9, "Text input on Windows"; GPUI's
    /// <c>process_key</c>, <c>events.rs</c> lines 1641 to 1688): a dead key does, and a key that types a character with Control, Alt,
    /// or Windows held does when the character without them differs, as AltGr's does.
    /// </summary>
    /// <param name="written">What <c>ToUnicodeEx</c> returned with the keyboard's state.</param>
    /// <param name="buffer">The characters it wrote.</param>
    /// <param name="writtenWithout">What it returned with Control, Alt, and Windows taken off the state.</param>
    /// <param name="bufferWithout">The characters it wrote then.</param>
    /// <param name="modifiersHeld">Whether Control, Alt, or Windows is held.</param>
    /// <returns>Whether the key prefers its character.</returns>
    internal static bool PrefersCharacter(
        int written,
        ReadOnlySpan<char> buffer,
        int writtenWithout,
        ReadOnlySpan<char> bufferWithout,
        bool modifiersHeld
    )
    {
        if (written < 0)
        {
            return true;
        }

        if (TypedCharacter(written, buffer) == default || !modifiersHeld)
        {
            return false;
        }

        int count = Math.Min(written, buffer.Length);
        int countWithout = Math.Min(Math.Abs(writtenWithout), bufferWithout.Length);
        return written != writtenWithout || !buffer[..count].SequenceEqual(bufferWithout[..countWithout]);
    }

    // The virtual-key code that names the side of Shift, Control, and Alt: Shift by its scan code, the others by the extended bit,
    // which the right Control and Alt have (WM_KEYDOWN's documentation).
    private static uint Side(uint virtualKey, uint scanCode, bool extended) =>
        (uint)(
            virtualKey switch
            {
                VK.VK_SHIFT => scanCode == RightShiftScanCode ? VK.VK_RSHIFT : VK.VK_LSHIFT,
                VK.VK_CONTROL => extended ? VK.VK_RCONTROL : VK.VK_LCONTROL,
                VK.VK_MENU => extended ? VK.VK_RMENU : VK.VK_LMENU,
                _ => (int)virtualKey,
            }
        );

    private static bool IsDown(int virtualKey) => GetKeyState(virtualKey) < 0;

    private static bool IsMetaDown() => IsDown(VK.VK_LWIN) || IsDown(VK.VK_RWIN);

    // The modifiers held down: no key message carries them.
    private static KeyModifiers ReadModifiers() =>
        (IsDown(VK.VK_CONTROL) ? KeyModifiers.Control : 0)
        | (IsDown(VK.VK_SHIFT) ? KeyModifiers.Shift : 0)
        | (IsDown(VK.VK_MENU) ? KeyModifiers.Alt : 0)
        | (IsMetaDown() ? KeyModifiers.Meta : 0);

    // The keys PrefersCharacter takes off the keyboard's state.
    private static ReadOnlySpan<int> ModifierKeys =>
        [VK.VK_CONTROL, VK.VK_LCONTROL, VK.VK_RCONTROL, VK.VK_MENU, VK.VK_LMENU, VK.VK_RMENU, VK.VK_LWIN, VK.VK_RWIN];

    // The character a key types with the keyboard's state, whether it prefers to type it (PrefersCharacter), and, when it types none
    // while Control, Alt, or Windows is held, the character it types without them (KeyInput.CharWithoutModifiers); a dead key's is the
    // accent alone, which ToUnicodeEx writes with its negative count: with Control it composes with no letter. Both calls of
    // ToUnicodeEx keep the keyboard's state: one that changed it would break a dead key's composition (GPUI's events.rs calls
    // ToUnicode with the same flag both times, lines 1613 to 1688).
    private static (Rune KeyChar, bool PrefersCharacter, Rune CharWithoutModifiers) ReadTypedCharacter(uint virtualKey, uint scanCode)
    {
        byte* state = stackalloc byte[256];
        if (GetKeyboardState(state) == BOOL.FALSE)
        {
            return (default, false, default);
        }

        HKL layout = GetKeyboardLayout(0);
        char* buffer = stackalloc char[8];
        int written = ToUnicodeEx(virtualKey, scanCode, state, buffer, 8, KeepKeyboardState, layout);
        bool held =
            (state[VK.VK_CONTROL] & 0x80) != 0
            || (state[VK.VK_MENU] & 0x80) != 0
            || (state[VK.VK_LWIN] & 0x80) != 0
            || (state[VK.VK_RWIN] & 0x80) != 0;
        int writtenWithout = 0;
        char* bufferWithout = stackalloc char[8];
        if (held && written >= 0)
        {
            foreach (int key in ModifierKeys)
            {
                state[key] = 0;
            }

            writtenWithout = ToUnicodeEx(virtualKey, scanCode, state, bufferWithout, 8, KeepKeyboardState, layout);
        }

        var typed = new ReadOnlySpan<char>(buffer, 8);
        var without = new ReadOnlySpan<char>(bufferWithout, 8);
        Rune keyChar = TypedCharacter(written, typed);
        return (
            keyChar,
            PrefersCharacter(written, typed, writtenWithout, without, held),
            keyChar.Value == 0 ? TypedCharacter(Math.Abs(writtenWithout), without) : default
        );
    }

    // A key message's lParam with a scan code: one that has none (a key SendInput gave by its virtual-key code alone) takes the scan
    // code the layout maps the key to, as Avalonia's KeyInterop does (lines 475 to 491), and its extended bit, which such a message
    // does not set either (PR #356's review). MAPVK_VK_TO_VSC_EX gave VK_LEFT 0x4B with no 0xE0 on Windows 11 26300, so the bit also
    // comes from the keys that exist only as extended keys: the list of "About Keyboard Input" ("Extended-Key Flag") less the number
    // pad's Enter, whose VK_RETURN the main Enter shares, and Break (Control+Pause); and the Windows and Application keys, whose scan
    // codes are 0xE05B to 0xE05D.
    private static LPARAM WithScanCode(uint virtualKey, LPARAM lParam)
    {
        uint data = (uint)(nint)lParam;
        if (((data >> 16) & 0xFF) != 0)
        {
            return lParam;
        }

        uint mapped = MapVirtualKeyW(virtualKey, MAPVK_VK_TO_VSC_EX);
        if ((mapped & 0xFF) == 0)
        {
            return lParam;
        }

        data |= (mapped & 0xFF) << 16;
        if ((mapped & 0xFF00) == 0xE000 || IsExtendedOnly(virtualKey))
        {
            data |= 1u << 24;
        }

        return (nint)(int)data;
    }

    private static bool IsExtendedOnly(uint virtualKey) =>
        (int)virtualKey
            is VK.VK_INSERT
                or VK.VK_DELETE
                or VK.VK_HOME
                or VK.VK_END
                or VK.VK_PRIOR
                or VK.VK_NEXT
                or VK.VK_LEFT
                or VK.VK_UP
                or VK.VK_RIGHT
                or VK.VK_DOWN
                or VK.VK_NUMLOCK
                or VK.VK_SNAPSHOT
                or VK.VK_DIVIDE
                or VK.VK_RCONTROL
                or VK.VK_RMENU
                or VK.VK_LWIN
                or VK.VK_RWIN
                or VK.VK_APPS;

    /// <summary>
    /// Returns the input a key message reports, with the modifiers held and the character the key types now: for the window's own messages,
    /// and for a key that a native view reports with a message's values, as WebView2's <c>AcceleratorKeyPressed</c> does.
    /// </summary>
    /// <param name="message">The message (<see cref="DecodeKey"/>).</param>
    /// <param name="wParam">The message's <c>wParam</c>.</param>
    /// <param name="lParam">The message's <c>lParam</c>.</param>
    /// <param name="timestamp">When the key was received (<see cref="Now"/>).</param>
    /// <returns>The input; <see langword="null"/> for a key that goes to the OS alone.</returns>
    internal static KeyInput? ReadKey(uint message, WPARAM wParam, LPARAM lParam, TimeSpan timestamp)
    {
        uint virtualKey = (uint)(nuint)wParam & 0xFFFF;
        lParam = WithScanCode(virtualKey, lParam);
        if (DecodeKey(message, wParam, lParam, ReadModifiers(), default, timestamp) is not { } input)
        {
            return null;
        }

        if (input.Kind == KeyEventKind.Down)
        {
            (Rune keyChar, bool prefers, Rune without) = ReadTypedCharacter(virtualKey, ((uint)(nint)lParam >> 16) & 0xFF);
            input = input with { KeyChar = keyChar, PrefersCharacter = prefers, CharWithoutModifiers = without };
        }

        return input;
    }

    /// <summary>
    /// Returns the input of a key that a native view reports with a message's values (<see cref="ReadKey"/>), received now.
    /// </summary>
    /// <param name="message">The message.</param>
    /// <param name="wParam">The message's <c>wParam</c>, the virtual key.</param>
    /// <param name="lParam">The message's <c>lParam</c>.</param>
    /// <returns>The input; <see langword="null"/> for a key that goes to the OS alone.</returns>
    internal KeyInput? ReadNativeViewKey(uint message, nint wParam, nint lParam) => ReadKey(message, (WPARAM)(nuint)wParam, lParam, Now());

    // The keyboard's messages and the window's activation. Returns whether the message was handled, with the result it returns.
    private bool HandleKeyMessage(uint message, WPARAM wParam, LPARAM lParam, ref LRESULT result)
    {
        switch (message)
        {
            case WmKeyDown or WmSysKeyDown when _keyDeliveredBeforeTranslate:
                // The message loop delivered this down before TranslateMessage, and no handler stopped it (DeliverKeyBeforeTranslate).
                _keyDeliveredBeforeTranslate = false;
                return false;
            case WmChar:
                if (_characters.Next((char)(nuint)wParam) is { } text && TextInputReceived?.Invoke(new TextInput(text, Now())) == true)
                {
                    return true;
                }

                return false;
            case WmKeyDown or WmSysKeyDown or WmKeyUp or WmSysKeyUp:
                if (ReadKey(message, wParam, lParam, Now()) is not { } input)
                {
                    return false;
                }

                // A key a handler stopped returns 0, "if an application processes this message" (WM_KEYDOWN's documentation); the
                // others go to DefWindowProc, which closes the window on Alt+F4 (Avalonia's AppWndProc.cs lines 987 to 993).
                if (KeyInputReceived?.Invoke(in input) == true)
                {
                    return true;
                }

                return false;
            case WmSysCommand when ((uint)(nuint)wParam & 0xFFF0) == SC.SC_MAXIMIZE && SizeLimits.IsFixed:
                // A window whose size the user cannot change is not maximized (design §6.0.1, "窓の大きさの範囲").
                return true;
            case WmSysCommand:
                // The window has no menu bar: Alt, F10, and Alt and a character open none (design §7, "Alt and the menu key"). Alt+Space,
                // whose lParam is the space, opens the system menu in DefWindowProc, as an OS title bar's window does (design §6.0.2,
                // decided in PR #1012's question 23). The low four bits are the system's. The menu a mouse opens (SC_MOUSEMENU) still
                // opens.
                if (((uint)(nuint)wParam & 0xFFF0) == SC.SC_KEYMENU && (nint)lParam != ' ')
                {
                    return true;
                }

                return false;
            case WmMenuChar:
                // Alt and a character that no menu has: close, with no beep (Avalonia's AppWndProc.cs lines 245 to 249).
                result = MNC_CLOSE << 16;
                return true;
            case WmSetFocus:
                // After the notice of the activation, which waits for a synchronous render too.
                SynchronousRenderGuard.RunOrDefer(_raiseKeyboardTaken ??= () => KeyboardTaken?.Invoke());
                return false;
            case WmActivate:
                // The low word is WA_INACTIVE, WA_ACTIVE, or WA_CLICKACTIVE. DefWindowProc still runs: it gives the window the
                // keyboard's focus when it is not minimized. During a synchronous render the core is in a frame, and the notice
                // writes signals (WindowControls.IsActive) and closes popups, so it waits for the render's end (design §6.0.2,
                // "状態の値"). Each value has its own cached callback: an inactive and an active notice that both wait arrive in
                // order, each with its value, and nothing is allocated.
                SynchronousRenderGuard.RunOrDefer(
                    ((uint)(nuint)wParam & 0xFFFF) != WA_INACTIVE
                        ? _raiseActivated ??= () => ActivationChanged?.Invoke(true)
                        : _raiseDeactivated ??= () => ActivationChanged?.Invoke(false)
                );
                return false;
            default:
                return false;
        }
    }
}

/// <summary>
/// Turns the UTF-16 units of <c>WM_CHAR</c> into text (design §4.9, "Text input on Windows"): a surrogate pair comes as two messages
/// and is one text; a control character, a Tab included, is none. GPUI joins the pairs the same way (<c>events.rs</c> lines 1375 to
/// 1404).
/// </summary>
internal struct TypedText
{
    private char _high;

    /// <summary>
    /// Returns the text a unit completes.
    /// </summary>
    /// <param name="unit">The unit of one <c>WM_CHAR</c>.</param>
    /// <returns>The text; <see langword="null"/> for a high surrogate, which waits for its low half, a lone low surrogate, and a
    /// control character (below U+0020, and U+007F).</returns>
    public string? Next(char unit)
    {
        if (char.IsHighSurrogate(unit))
        {
            _high = unit;
            return null;
        }

        char high = _high;
        _high = default;
        if (char.IsLowSurrogate(unit))
        {
            return high == default ? null : new string([high, unit]);
        }

        return unit is < (char)0x20 or (char)0x7F ? null : unit.ToString();
    }
}
