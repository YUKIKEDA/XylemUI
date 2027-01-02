using System.Globalization;
using TerraFX.Interop.Windows;
using XylemUI;
using XylemUI.WebView;
using static TerraFX.Interop.Windows.Windows;
using static XylemUI.Elements;

namespace WebViewSpike;

// The part variant with --keys (row WV1's second PR, design §5.0.6 "フォーカスとキー"): a box of XylemUI that takes the focus, a page shown
// by Web.WebView with two fields, and another box, in a column. The keys come through SendInput, as a user's would: Tab to the box and
// into the page,
// letters into its first field, Tab to its second, Tab out of the page, Shift+Tab back in. Then the IME is turned on in the first field,
// a word is typed and converted, and the check writes where the caret and the windows that came up are, against the field's place on
// the screen. It writes what the page and the OS said after each step, then closes.
internal static unsafe class KeysCheck
{
    public const string Title = "WebViewSpike keys";

    private const string Html =
        "<!DOCTYPE html><html><head><title>keys page</title><style>html,body{margin:0;height:100%;background:#404040;color:#fff;"
        + "font:20px sans-serif}input{position:absolute;left:20px;width:300px;font:20px sans-serif}#a{top:20px}#b{top:80px}</style>"
        + "</head><body><input id=a><input id=b><script>var post=function(m){chrome.webview.postMessage(m)};"
        + "a.onfocus=function(){post('focus a')};b.onfocus=function(){post('focus b')};"
        + "window.onblur=function(){post('blur')};a.oninput=function(){post('a '+a.value)};"
        + "var r=a.getBoundingClientRect();post('rect '+Math.round(r.left)+' '+Math.round(r.top)+' '+Math.round(r.right)+' '"
        + "+Math.round(r.bottom))</script></body></html>";

    // The height of the box above the page, in pixels of 96 DPI.
    private const int Above = 40;

    private static readonly List<string> Lines = [];
    private static readonly List<string> Messages = [];
    private static readonly HashSet<nint> Before = [];
    private static string? _report;
    private static WebViewController? _web;
    private static int[] _rect = [];
    private static int _step;
    private static int _seen;

    public static Element Root(string? report)
    {
        _report = report;
        WebViewController web = _web = new WebViewController();
        web.MessageReceived += message =>
        {
            string text = message.Text ?? message.Json;
            Messages.Add(text);
            if (text.StartsWith("rect ", StringComparison.Ordinal) && _rect.Length == 0)
            {
                _rect = [.. text[5..].Split(' ').Select(s => int.Parse(s, CultureInfo.InvariantCulture))];
                Next(1500);
            }
        };
        web.NavigateToString(Html);
        _ = SetTimer(HWND.NULL, 0, 60_000, &OnLimit);
        return Column(
                Box().Height(Above).Focusable().Background(Color.FromRgb(0x2B2B2B)),
                Web.WebView(web).Height(300),
                Box().Height(Above).Focusable().Background(Color.FromRgb(0x2B2B2B))
            )
            .Width(800)
            .Height(600);
    }

    private static void Step()
    {
        HWND window = FindWindow();
        _step++;
        switch (_step)
        {
            case 1:
                Line("foreground", GetForegroundWindow() == window ? "yes" : "no");
                Line("keyboard_at_start", Owner(GetFocus(), window));

                // The first Tab goes to the box above the page.
                Key(VK.VK_TAB);
                Key(VK.VK_TAB);
                Next(800);
                break;
            case 2:
                Line("tab_into_page", Saw("focus a"));
                Line("keyboard_in_page", Owner(GetFocus(), window));
                Key('X');
                Key('Y');
                Next(800);
                break;
            case 3:
                Line("typed", Saw("a xy"));
                Key(VK.VK_TAB);
                Next(800);
                break;
            case 4:
                Line("tab_to_second_field", Saw("focus b"));
                Key(VK.VK_TAB);
                Next(800);
                break;
            case 5:
                Line("tab_out_of_page", Saw("blur"));
                Line("keyboard_after_out", Owner(GetFocus(), window));
                Key(VK.VK_TAB, shift: true);
                Next(800);
                break;
            case 6:
                Line("shift_tab_into_page", Saw("focus b"));
                Line("keyboard_after_back", Owner(GetFocus(), window));
                Key(VK.VK_TAB, shift: true);
                Next(800);
                break;
            case 7:
                Line("shift_tab_to_first_field", Saw("focus a"));
                Remember();
                Ime(true);
                foreach (ushort key in "NIHON")
                {
                    Key(key);
                }

                Key(VK.VK_SPACE);
                Key(VK.VK_SPACE);
                Next(1500);
                break;
            case 8:
                IntoScreen(window);
                Caret();
                _ = EnumWindows(&WriteNew, 0);
                Key(VK.VK_RETURN);
                Next(800);
                break;
            case 9:
                Line("ime_committed", Saw("a xy"));
                Line("ime_text", Messages.LastOrDefault(m => m.StartsWith("a ", StringComparison.Ordinal)) ?? "none");
                Ime(false);
                Finish(window);
                break;
            default:
                break;
        }
    }

    private static string Saw(string text)
    {
        bool saw = false;
        for (int i = _seen; i < Messages.Count; i++)
        {
            saw |= Messages[i].StartsWith(text, StringComparison.Ordinal);
        }

        return saw ? "yes" : "no";
    }

    // Whose window has the OS's keyboard: XylemUI's own, one of WebView2's in this process, or another.
    private static string Owner(HWND focus, HWND window)
    {
        if (focus == HWND.NULL)
        {
            return "none";
        }

        if (focus == window)
        {
            return "xylemui";
        }

        char* name = stackalloc char[64];
        int length = GetClassNameW(focus, name, 64);
        return new string(name, 0, length);
    }

    // The field's box on the screen, from the page's rectangle, the window's client area, and the box above the page.
    private static void IntoScreen(HWND window)
    {
        float scale = GetDpiForWindow(window) / 96f;
        var origin = new POINT { x = 0, y = 0 };
        _ = ClientToScreen(window, &origin);
        int left = origin.x + (int)(_rect[0] * scale);
        int top = origin.y + (int)((Above + _rect[1]) * scale);
        int right = origin.x + (int)(_rect[2] * scale);
        int bottom = origin.y + (int)((Above + _rect[3]) * scale);
        Line("field_on_screen", string.Create(CultureInfo.InvariantCulture, $"{left} {top} {right} {bottom}"));
    }

    // The caret the thread of the focused window reports, in the screen's pixels: what an IME places its windows by.
    private static void Caret()
    {
        var info = new GUITHREADINFO { cbSize = (uint)sizeof(GUITHREADINFO) };
        if (GetGUIThreadInfo(0, &info) == BOOL.FALSE || info.hwndCaret == HWND.NULL)
        {
            Line("caret", "none");
            return;
        }

        var at = new POINT { x = info.rcCaret.left, y = info.rcCaret.top };
        _ = ClientToScreen(info.hwndCaret, &at);
        Line("caret", string.Create(CultureInfo.InvariantCulture, $"{at.x} {at.y} height {info.rcCaret.bottom - info.rcCaret.top}"));
    }

    private static void Ime(bool open)
    {
        HWND focus = GetFocus();
        HIMC context = ImmGetContext(focus);
        if (context == HIMC.NULL)
        {
            Line("ime", "no context");
            return;
        }

        _ = ImmSetOpenStatus(context, open ? BOOL.TRUE : BOOL.FALSE);
        if (open)
        {
            // IME_CMODE_NATIVE | IME_CMODE_FULLSHAPE, and IME_SMODE_PHRASEPREDICT (imm.h).
            _ = ImmSetConversionStatus(context, 0x1 | 0x8, 0x8);
        }

        _ = ImmReleaseContext(focus, context);
    }

    // The visible windows before the IME step, so that the check writes only those that came up with it.
    private static void Remember()
    {
        Before.Clear();
        _ = EnumWindows(&Keep, 0);
    }

    [System.Runtime.InteropServices.UnmanagedCallersOnly]
    private static BOOL Keep(HWND window, LPARAM unused)
    {
        if (IsWindowVisible(window) != BOOL.FALSE)
        {
            _ = Before.Add((nint)window);
        }

        return BOOL.TRUE;
    }

    [System.Runtime.InteropServices.UnmanagedCallersOnly]
    private static BOOL WriteNew(HWND window, LPARAM unused)
    {
        if (IsWindowVisible(window) == BOOL.FALSE || Before.Contains((nint)window))
        {
            return BOOL.TRUE;
        }

        RECT rect;
        _ = GetWindowRect(window, &rect);
        char* name = stackalloc char[96];
        int length = GetClassNameW(window, name, 96);
        Line(
            "new_window",
            string.Create(CultureInfo.InvariantCulture, $"{new string(name, 0, length)} {rect.left} {rect.top} {rect.right} {rect.bottom}")
        );
        return BOOL.TRUE;
    }

    private static void Key(ushort key, bool shift = false)
    {
        INPUT* inputs = stackalloc INPUT[4];
        int count = 0;
        if (shift)
        {
            inputs[count] = new INPUT { type = INPUT.INPUT_KEYBOARD };
            inputs[count++].ki.wVk = VK.VK_SHIFT;
        }

        inputs[count] = new INPUT { type = INPUT.INPUT_KEYBOARD };
        inputs[count++].ki.wVk = key;
        inputs[count] = new INPUT { type = INPUT.INPUT_KEYBOARD };
        inputs[count].ki.wVk = key;
        inputs[count++].ki.dwFlags = KEYEVENTF_KEYUP;
        if (shift)
        {
            inputs[count] = new INPUT { type = INPUT.INPUT_KEYBOARD };
            inputs[count].ki.wVk = VK.VK_SHIFT;
            inputs[count++].ki.dwFlags = KEYEVENTF_KEYUP;
        }

        _ = SendInput((uint)count, inputs, sizeof(INPUT));
    }

    private static void Next(uint milliseconds)
    {
        _seen = Messages.Count;
        _ = SetTimer(HWND.NULL, 0, milliseconds, &OnStep);
    }

    [System.Runtime.InteropServices.UnmanagedCallersOnly]
    private static void OnStep(HWND window, uint message, nuint id, uint time)
    {
        _ = KillTimer(window, id);
        try
        {
            Step();
        }
        catch (Exception exception)
        {
            Line("failed", exception.Message);
            Finish(FindWindow());
        }
    }

    [System.Runtime.InteropServices.UnmanagedCallersOnly]
    private static void OnLimit(HWND window, uint message, nuint id, uint time)
    {
        _ = KillTimer(window, id);
        Line("timeout", "60 s");
        Finish(FindWindow());
    }

    private static HWND FindWindow()
    {
        fixed (char* title = Title)
        {
            return FindWindowW(null, title);
        }
    }

    private static void Finish(HWND window)
    {
        if (_report is null)
        {
            return;
        }

        Line("runtime", _web?.RuntimeVersion.Get() ?? "none");
        File.WriteAllLines(_report, Lines);
        _report = null;
        _web?.Dispose();
        _ = PostMessageW(window, WM.WM_CLOSE, 0, 0);
    }

    private static void Line(string name, string value) => Lines.Add(name + " " + value);
}
