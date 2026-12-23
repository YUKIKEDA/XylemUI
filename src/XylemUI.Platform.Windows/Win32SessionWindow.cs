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
internal sealed unsafe class Win32SessionWindow : IDisposable
{
    private const string ClassName = "XylemUI.Session";

    [ThreadStatic]
    private static Win32SessionWindow? _current;

    private bool _blocking;

    /// <summary>
    /// Initializes a new instance of the <see cref="Win32SessionWindow"/> class: registers its class and makes the window on the
    /// calling thread, which is the UI thread.
    /// </summary>
    /// <exception cref="InvalidOperationException">The class could not be registered or the window could not be made.</exception>
    [UiThreadOnly]
    public Win32SessionWindow()
    {
        UiThread.VerifyAccess();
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

        _current = this;
    }

    /// <summary>Gets the window's handle.</summary>
    public HWND Hwnd { get; private set; }

    /// <summary>
    /// Gets or sets what answers <c>WM_QUERYENDSESSION</c>: it receives the message's <c>lParam</c> (the <c>ENDSESSION_*</c> bits)
    /// and returns whether the session may end. When it returns <see langword="false"/>, it may set the reason to show through
    /// <see cref="BlockShutdown"/>. Null answers that the session may end.
    /// </summary>
    public Func<uint, bool>? QueryEndSession { get; set; }

    /// <summary>
    /// Gets or sets what <c>WM_ENDSESSION</c> calls with its <c>wParam</c>: <see langword="true"/> when the session ends, which may
    /// happen at any time after it returns (Microsoft Learn, <c>WM_ENDSESSION</c>).
    /// </summary>
    public Action<bool>? EndSession { get; set; }

    /// <summary>
    /// Shows <paramref name="reason"/> in Windows' screen that lists the apps that stop the session from ending
    /// (<c>ShutdownBlockReasonCreate</c>, which must be called on the thread that made the window, and cuts a long text at
    /// <c>MAX_STR_BLOCKREASON</c> characters when it shows it). The reason is removed at the next query, at
    /// <c>WM_ENDSESSION</c>, and when the window is disposed (design §6.0.3, "止める理由").
    /// </summary>
    /// <param name="reason">The text to show.</param>
    /// <returns><see langword="true"/> when Windows took the reason.</returns>
    [UiThreadOnly]
    public bool BlockShutdown(string reason)
    {
        ArgumentNullException.ThrowIfNull(reason);
        UiThread.VerifyAccess();
        fixed (char* text = reason)
        {
            _blocking = ShutdownBlockReasonCreate(Hwnd, text) != BOOL.FALSE;
        }

        return _blocking;
    }

    /// <summary>Removes the reason <see cref="BlockShutdown"/> gave, when there is one.</summary>
    [UiThreadOnly]
    public void Unblock()
    {
        UiThread.VerifyAccess();
        if (_blocking)
        {
            _blocking = false;
            _ = ShutdownBlockReasonDestroy(Hwnd);
        }
    }

    /// <summary>Removes the reason and destroys the window. A second call does nothing.</summary>
    [UiThreadOnly]
    public void Dispose()
    {
        UiThread.VerifyAccess();
        if (Hwnd == HWND.NULL)
        {
            return;
        }

        Unblock();
        _ = DestroyWindow(Hwnd);
        Hwnd = HWND.NULL;
        if (_current == this)
        {
            _current = null;
        }
    }

    [UnmanagedCallersOnly]
    private static LRESULT Procedure(HWND hwnd, uint message, WPARAM wParam, LPARAM lParam)
    {
        Win32SessionWindow? window = _current;
        if (window is null || window.Hwnd != hwnd)
        {
            return DefWindowProcW(hwnd, message, wParam, lParam);
        }

        try
        {
            switch (message)
            {
                case WM.WM_QUERYENDSESSION:
                    window.Unblock();
                    return window.QueryEndSession is { } query && !query((uint)(nint)lParam) ? 0 : 1;
                case WM.WM_ENDSESSION:
                    window.Unblock();
                    window.EndSession?.Invoke(wParam != 0);
                    return 0;
                default:
                    break;
            }
        }
        catch (Exception exception)
        {
            // A handler that throws lets the session end: an app cannot rely on stopping it (Microsoft Learn, "Shutdown Changes
            // for Windows Vista").
            ErrorReporting.Report(exception, ExceptionSource.Window);
            return message == WM.WM_QUERYENDSESSION ? 1 : 0;
        }

        return DefWindowProcW(hwnd, message, wParam, lParam);
    }
}
