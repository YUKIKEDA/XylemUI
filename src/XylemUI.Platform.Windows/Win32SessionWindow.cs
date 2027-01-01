using System.Runtime.InteropServices;
using TerraFX.Interop.Windows;
using static TerraFX.Interop.Windows.Windows;

namespace XylemUI.Platform.Windows;

/// <summary>
/// The host's hidden top-level window (design §6.0.3, "OS の終了", "受ける窓"): a <c>WS_POPUP</c> window that is never shown, which
/// receives what Windows sends to top-level windows only. A message-only window, as the loop's wake window is, takes no broadcast
/// (Microsoft Learn, "Window Features": a message-only window "does not receive broadcast messages"), and
/// <c>WM_QUERYENDSESSION</c> and <c>WM_ENDSESSION</c> go to the top-level windows. GPUI makes such a window for the same reason
/// (<c>crates/gpui_windows/src/platform.rs</c> lines 220 to 222).
/// </summary>
/// <remarks>
/// The app's windows receive the two messages too, and pass them here (<see cref="HandleMessage"/>): whichever window receives a
/// query first, the app's windows are asked once, and every window gives that answer until <c>WM_ENDSESSION</c>.
/// </remarks>
internal sealed unsafe class Win32SessionWindow : IDisposable
{
    /// <summary>The message the tray icons' callbacks come as (<c>uCallbackMessage</c>, design §6.0.3, "トレイ").</summary>
    public const uint TrayMessage = WM.WM_APP + 1;

    private const string ClassName = "XylemUI.Session";

    [ThreadStatic]
    private static Win32SessionWindow? _current;

    private readonly Win32SessionAnswer _answer;
    private readonly Win32Clipboard? _clipboard;

    /// <summary>
    /// Initializes a new instance of the <see cref="Win32SessionWindow"/> class: registers its class and makes the window on the
    /// calling thread, which is the UI thread.
    /// </summary>
    /// <param name="sessionEnd">What gives the app's answer to the session's end; it may give <see langword="null"/>, which lets the
    /// session end and closes nothing. <see langword="null"/> for a window that serves the tray only.</param>
    /// <param name="clipboard">The clipboard whose clear is done when the session ends and checked again when the PC wakes (design
    /// §6.0, "時間で消す（行 PL6）"); <see langword="null"/> for none.</param>
    /// <exception cref="InvalidOperationException">The calling thread is not the UI thread, or the class could not be registered or
    /// the window could not be made.</exception>
    [UiThreadOnly]
    public Win32SessionWindow(Func<ISessionEnd?>? sessionEnd = null, Win32Clipboard? clipboard = null)
    {
        UiThread.VerifyAccess();
        _clipboard = clipboard;
        _answer = new Win32SessionAnswer(sessionEnd ?? (static () => null), TimeProvider.System, Win32SessionAnswer.Win32Reasons.Instance);
        HINSTANCE instance = GetModuleHandleW(null);
        fixed (char* name = ClassName)
        {
            var windowClass = new WNDCLASSEXW
            {
                cbSize = (uint)sizeof(WNDCLASSEXW),
                lpfnWndProc = &Procedure,
                hInstance = instance,
                lpszClassName = name,
            };

            if (RegisterClassExW(&windowClass) == 0)
            {
                int error = Marshal.GetLastSystemError();
                if (error != TerraFX.Interop.Windows.ERROR.ERROR_CLASS_ALREADY_EXISTS)
                {
                    throw new InvalidOperationException($"RegisterClassExW failed for the session window (error {error}).");
                }
            }

            // WS_POPUP with no WS_VISIBLE: a top-level window that is never shown and has no taskbar button.
            Hwnd = CreateWindowExW(0, name, null, WS.WS_POPUP, 0, 0, 0, 0, HWND.NULL, HMENU.NULL, instance, null);
        }

        if (Hwnd == HWND.NULL)
        {
            throw new InvalidOperationException($"CreateWindowExW failed for the session window (error {Marshal.GetLastSystemError()}).");
        }

        fixed (char* name = "TaskbarCreated")
        {
            TaskbarCreatedMessage = RegisterWindowMessageW(name);
        }

        // Explorer runs at medium integrity; an app run as administrator lets its message through, as Avalonia does
        // (src/Windows/Avalonia.Win32/TrayIconImpl.cs lines 32 to 37).
        _ = ChangeWindowMessageFilterEx(Hwnd, TaskbarCreatedMessage, MSGFLT_ALLOW, null);
        _current = this;
    }

    /// <summary>Gets the window that the UI thread's loop runs with, or <see langword="null"/> outside the loop.</summary>
    public static Win32SessionWindow? Current => _current;

    /// <summary>Gets the window's handle.</summary>
    public HWND Hwnd { get; private set; }

    /// <summary>Gets the message <c>TaskbarCreated</c> comes as (<c>RegisterWindowMessageW</c>).</summary>
    public uint TaskbarCreatedMessage { get; }

    /// <summary>
    /// Gets or sets what <c>TaskbarCreated</c> calls: Explorer made the taskbar again, or on Windows 10 the primary monitor's DPI
    /// changed, and every tray icon is to be added again (Microsoft Learn, "The Taskbar").
    /// </summary>
    public Action? TaskbarCreated { get; set; }

    /// <summary>
    /// Gets or sets what a tray icon's callback calls, with version 4's parts: the icon's ID (the high word of <c>lParam</c>), the
    /// event (its low word: <c>NIN_SELECT</c>, <c>NIN_KEYSELECT</c>, <c>WM_CONTEXTMENU</c>, and the mouse messages), and the
    /// point in screen coordinates (<c>wParam</c>), which is the icon's top-left corner when the keyboard opened the menu
    /// (Microsoft Learn, <c>NOTIFYICONDATAW</c>).
    /// </summary>
    public Action<ushort, uint, int, int>? TrayCallback { get; set; }

    /// <summary>
    /// Answers <c>WM_QUERYENDSESSION</c> and handles <c>WM_ENDSESSION</c> for a window of the UI thread, the app's or this one; does
    /// nothing for another message, or when no session window is open.
    /// </summary>
    /// <param name="message">The message.</param>
    /// <param name="wParam">Its <c>wParam</c>.</param>
    /// <param name="lParam">Its <c>lParam</c>.</param>
    /// <param name="result">The answer: 1 when the session may end, 0 when the app keeps it open; 0 for <c>WM_ENDSESSION</c>.</param>
    /// <returns>Whether the message was handled.</returns>
    public static bool HandleMessage(uint message, WPARAM wParam, LPARAM lParam, out LRESULT result)
    {
        result = 0;
        if (_current is not { } window || (message != WM.WM_QUERYENDSESSION && message != WM.WM_ENDSESSION))
        {
            return false;
        }

        if (message == WM.WM_QUERYENDSESSION)
        {
            result = window._answer.Query((uint)(nint)lParam, window.Hwnd) ? 1 : 0;
        }
        else
        {
            window._answer.End(wParam != 0);

            // After the app's end, before the answer: the process may end at any time after it (design §6.0, "サインアウトとシャットダウン").
            if (wParam != 0)
            {
                window._clipboard?.End();
            }
        }

        return true;
    }

    /// <summary>
    /// Removes the reason to block the session's end that was given with <paramref name="hwnd"/>, which is being destroyed (design
    /// §6.0.3, "止める理由").
    /// </summary>
    /// <param name="hwnd">The window.</param>
    public static void WindowDestroyed(HWND hwnd)
    {
        _current?._answer.WindowDestroyed(hwnd);
    }

    /// <summary>Removes the reason and destroys the window. A second call does nothing.</summary>
    /// <exception cref="InvalidOperationException">The calling thread is not the UI thread.</exception>
    [UiThreadOnly]
    public void Dispose()
    {
        UiThread.VerifyAccess();
        if (Hwnd == HWND.NULL)
        {
            return;
        }

        _answer.Unblock();
        if (_current == this)
        {
            _current = null;
        }

        _ = DestroyWindow(Hwnd);
        Hwnd = HWND.NULL;
    }

    [UnmanagedCallersOnly]
    private static LRESULT Procedure(HWND hwnd, uint message, WPARAM wParam, LPARAM lParam)
    {
        bool timed = UiWork.Begin(WorkKind.Window);
        try
        {
            if (_current is { } window && window.Hwnd == hwnd)
            {
                if (HandleMessage(message, wParam, lParam, out LRESULT result))
                {
                    return result;
                }

                // Broadcast to the top-level windows, as this one is; the answer is DefWindowProcW's.
                if (message == WM.WM_POWERBROADCAST && wParam == PBT.PBT_APMRESUMEAUTOMATIC)
                {
                    window._clipboard?.Resumed();
                }

                if (message == TrayMessage)
                {
                    window.TrayCallback?.Invoke(
                        (ushort)((nuint)lParam >> 16),
                        (uint)((nuint)lParam & 0xFFFF),
                        (short)((nuint)wParam & 0xFFFF),
                        (short)(((nuint)wParam >> 16) & 0xFFFF)
                    );
                    return 0;
                }

                if (message == window.TaskbarCreatedMessage && message != 0)
                {
                    window.TaskbarCreated?.Invoke();
                    return 0;
                }
            }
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

        return DefWindowProcW(hwnd, message, wParam, lParam);
    }
}
