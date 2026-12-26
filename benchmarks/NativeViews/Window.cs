using System.Diagnostics;
using System.Runtime.InteropServices;
using TerraFX.Interop.Windows;
using static TerraFX.Interop.Windows.CS;
using static TerraFX.Interop.Windows.IDC;
using static TerraFX.Interop.Windows.PM;
using static TerraFX.Interop.Windows.QS;
using static TerraFX.Interop.Windows.SW;
using static TerraFX.Interop.Windows.VK;
using static TerraFX.Interop.Windows.Windows;
using static TerraFX.Interop.Windows.WM;
using static TerraFX.Interop.Windows.WS;

namespace NativeViews;

/// <summary>
/// One top-level window of the spike: WS_OVERLAPPEDWINDOW like XylemUI's windows, topmost so that the capture of the
/// window's own content is not covered, with a fixed client size in physical pixels. One window at a time per process.
/// </summary>
internal sealed unsafe class Window : IDisposable
{
    private static Window? s_current;
    private static ushort s_class;

    public Window(string title, int clientWidth, int clientHeight, bool noRedirectionBitmap = false)
    {
        ClientWidth = clientWidth;
        ClientHeight = clientHeight;
        if (s_class == 0)
        {
            fixed (char* name = "XylemUI.NV0")
            {
                var wc = new WNDCLASSEXW
                {
                    cbSize = (uint)sizeof(WNDCLASSEXW),
                    style = (uint)(CS_HREDRAW | CS_VREDRAW),
                    lpfnWndProc = &WndProc,
                    hInstance = GetModuleHandleW(null),
                    hCursor = LoadCursorW(HINSTANCE.NULL, IDC_ARROW),
                    lpszClassName = name,
                };
                s_class = RegisterClassExW(&wc);
            }
        }

        var rect = new RECT
        {
            left = 0,
            top = 0,
            right = clientWidth,
            bottom = clientHeight,
        };
        uint style = (uint)WS_OVERLAPPEDWINDOW & ~((uint)WS_THICKFRAME | (uint)WS_MAXIMIZEBOX);
        uint exStyle = (uint)WS_EX_TOPMOST | (noRedirectionBitmap ? (uint)WS_EX_NOREDIRECTIONBITMAP : 0u);
        AdjustWindowRectExForDpi(&rect, style, BOOL.FALSE, exStyle, GetDpiForSystem());
        s_current = this;
        fixed (char* text = title)
        {
            Handle = CreateWindowExW(
                exStyle,
                (char*)(nuint)s_class,
                text,
                style,
                120,
                120,
                rect.right - rect.left,
                rect.bottom - rect.top,
                HWND.NULL,
                HMENU.NULL,
                GetModuleHandleW(null),
                null
            );
        }

        if (Handle == HWND.NULL)
        {
            throw new InvalidOperationException($"CreateWindowExW failed: {Marshal.GetLastPInvokeError()}");
        }
    }

    public HWND Handle { get; }

    public int ClientWidth { get; }

    public int ClientHeight { get; }

    /// <summary>The number of WM_KEYDOWN, WM_SYSKEYDOWN and WM_CHAR messages this window received (part keys).</summary>
    public int KeyMessages { get; private set; }

    /// <summary>Called on a Tab key press that reaches this window (part uia, NV0_TABIN); null leaves Tab alone.</summary>
    public Action? OnTab { get; set; }

    /// <summary>Answers WM_GETOBJECT when set (part uia); returns null to leave it to DefWindowProc.</summary>
    public Func<WPARAM, LPARAM, LRESULT?>? GetObject { get; set; }

    public void Show()
    {
        ShowWindow(Handle, SW_SHOW);
        UpdateWindow(Handle);
    }

    /// <summary>Brings the window to the foreground, as a press of Alt lets a process do; returns whether it is.</summary>
    public bool Activate()
    {
        var inputs = stackalloc INPUT[2];
        inputs[0] = new INPUT { type = (uint)INPUT.INPUT_KEYBOARD };
        inputs[0].ki.wVk = VK_MENU;
        inputs[1] = inputs[0];
        inputs[1].ki.dwFlags = (uint)KEYEVENTF_KEYUP;
        _ = SendInput(2, inputs, sizeof(INPUT));
        SetForegroundWindow(Handle);
        return GetForegroundWindow() == Handle;
    }

    /// <summary>The window's client origin in the capture of the window (the DWM's extended frame bounds).</summary>
    public (int X, int Y) ClientOriginInCapture()
    {
        RECT frame;
        _ = DwmGetWindowAttribute(Handle, (uint)DWMWINDOWATTRIBUTE.DWMWA_EXTENDED_FRAME_BOUNDS, &frame, (uint)sizeof(RECT));
        var origin = new POINT();
        ClientToScreen(Handle, &origin);
        return (origin.x - frame.left, origin.y - frame.top);
    }

    /// <summary>Pumps the messages that are waiting; returns false once the window is gone.</summary>
    public bool Pump()
    {
        MSG msg;
        while (PeekMessageW(&msg, HWND.NULL, 0, 0, (uint)PM_REMOVE))
        {
            if (msg.message == WM_QUIT)
            {
                return false;
            }

            TranslateMessage(&msg);
            DispatchMessageW(&msg);
        }

        return IsWindow(Handle);
    }

    /// <summary>Pumps messages for a while without presenting (parts that wait for WebView2).</summary>
    public void PumpFor(TimeSpan time)
    {
        long end = Stopwatch.GetTimestamp() + (long)(time.TotalSeconds * Stopwatch.Frequency);
        while (Stopwatch.GetTimestamp() < end && Pump())
        {
            _ = MsgWaitForMultipleObjects(0, null, BOOL.FALSE, 5, (uint)QS_ALLINPUT);
        }
    }

    /// <summary>Pumps messages until <paramref name="done"/> is true or the time passes; returns <paramref name="done"/>.</summary>
    public bool PumpUntil(Func<bool> done, TimeSpan limit)
    {
        long end = Stopwatch.GetTimestamp() + (long)(limit.TotalSeconds * Stopwatch.Frequency);
        while (!done() && Stopwatch.GetTimestamp() < end && Pump())
        {
            _ = MsgWaitForMultipleObjects(0, null, BOOL.FALSE, 5, (uint)QS_ALLINPUT);
        }

        return done();
    }

    public void Dispose()
    {
        if (IsWindow(Handle))
        {
            DestroyWindow(Handle);
        }

        _ = Pump();
        s_current = null;
    }

    [UnmanagedCallersOnly]
    private static LRESULT WndProc(HWND hwnd, uint message, WPARAM wParam, LPARAM lParam)
    {
        Window? window = s_current;
        switch (message)
        {
            case WM_KEYDOWN or WM_SYSKEYDOWN or WM_CHAR:
                if (window != null)
                {
                    window.KeyMessages++;
                    if (message == WM_KEYDOWN && wParam.Value == 0x09 && window.OnTab != null)
                    {
                        // Tab while the focus is in the window's own content (part uia, NV0_TABIN): the host's step out.
                        window.OnTab();
                        return 0;
                    }
                }

                break;
            case WM_GETOBJECT:
                if (window?.GetObject?.Invoke(wParam, lParam) is LRESULT answer)
                {
                    return answer;
                }

                break;
        }

        // The class has no background brush, as XylemUI's (src/XylemUI.Platform.Windows/Win32Window.cs line 660), so
        // DefWindowProc's WM_ERASEBKGND fills nothing.

        return DefWindowProcW(hwnd, message, wParam, lParam);
    }
}
