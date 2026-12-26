using TerraFX.Interop.Windows;
using static TerraFX.Interop.Windows.VK;
using static TerraFX.Interop.Windows.Windows;

namespace NativeViews;

/// <summary>
/// Part keys (question 4 of row NV0): where keys and Japanese input go while a WebView2 in visual hosting has the focus.
/// The page has one text field; it posts each keydown, composition event and input back to the host. The part sends
/// keys with SendInput only while its own window is the foreground window, and reports for each: the window that has the
/// focus (class and process), the key messages the host's window procedure got, the AcceleratorKeyPressed events
/// (design §5.0.6, decision 5: the host marks Ctrl+S handled), the page's messages, and the field's value.
/// </summary>
internal static unsafe class KeysPart
{
    private const ushort VK_A = 0x41;
    private const ushort VK_B = 0x42;
    private const ushort VK_S = 0x53;
    private const ushort VK_N = 0x4E;
    private const ushort VK_I = 0x49;
    private const ushort VK_H = 0x48;
    private const ushort VK_O = 0x4F;

    private const string Page =
        "<!doctype html><html><body style='margin:0;background:#fff'>"
        + "<input id='f' style='font-size:24px;width:90%' autofocus>"
        + "<script>const f=document.getElementById('f');const p=m=>chrome.webview.postMessage(m);"
        + "f.addEventListener('keydown',e=>p('keydown:'+e.key+(e.ctrlKey?'+ctrl':'')+(e.isComposing?':composing':'')));"
        + "f.addEventListener('compositionstart',()=>p('compositionstart'));"
        + "f.addEventListener('compositionend',e=>p('compositionend:'+e.data));"
        + "f.addEventListener('input',()=>p('input:'+f.value));"
        + "window.addEventListener('focus',()=>p('window_focus'));window.addEventListener('blur',()=>p('window_blur'));"
        + "</script></body></html>";

    public static void Run(TimeSpan until, string loader)
    {
        using var host = new WebViewHost("NV0 keys", loader, Page);
        var messages = new List<string>();
        var accelerators = new List<string>();
        host.View.OnMessage(messages.Add);
        host.View.OnAcceleratorKey(
            (kind, key) =>
            {
                bool ctrl = GetKeyState(VK_CONTROL) < 0;
                accelerators.Add($"{kind}:{key:X2}{(ctrl ? "+ctrl" : "")}");
                // Ctrl+S is the app's shortcut: the host takes it, the page must not see it.
                return ctrl && key == VK_S;
            }
        );
        host.View.OnMoveFocusRequested(reason => messages.Add("host:move_focus_requested:" + reason));
        TimeSpan settle = until / 10;

        if (!host.Window.Activate())
        {
            Report.Line("keys_skipped", ("reason", "the window is not the foreground window; no key is sent"));
            return;
        }

        Report.Line("keys_focus", ("step", "before_move_focus"), ("focus", Focus()));
        host.View.MoveFocus(0);
        host.Window.PumpFor(settle);
        Report.Line("keys_focus", ("step", "after_move_focus"), ("focus", Focus()));

        Step(host, messages, accelerators, settle, "letters_ab", [Key(VK_A), Key(VK_B)]);
        Step(host, messages, accelerators, settle, "ctrl_s", [.. Chord(VK_CONTROL, VK_S)]);
        Step(host, messages, accelerators, settle, "alt", [Key(VK_MENU)]);

        // Japanese input: the IME is opened with the Kanji key, "nihon" is typed, Space converts, Enter commits, and the
        // Kanji key closes the IME again.
        Step(host, messages, accelerators, settle, "ime_open", [Key(VK_KANJI)]);
        Step(host, messages, accelerators, settle, "ime_type", [Key(VK_N), Key(VK_I), Key(VK_H), Key(VK_O), Key(VK_N), Key(VK_N)]);
        Step(host, messages, accelerators, settle, "ime_convert", [Key(VK_SPACE)]);
        Step(host, messages, accelerators, settle, "ime_commit", [Key(VK_RETURN)]);
        Step(host, messages, accelerators, settle, "ime_close", [Key(VK_KANJI)]);

        // Tab out of the page's last field: WebView2 asks the host to move the focus (MoveFocusRequested, reason 1 next).
        Step(host, messages, accelerators, settle, "tab_out", [Key(VK_TAB)]);
        Report.Line("keys_focus", ("step", "end"), ("focus", Focus()));
    }

    private static void Step(
        WebViewHost host,
        List<string> messages,
        List<string> accelerators,
        TimeSpan settle,
        string name,
        (ushort Key, bool Up)[][] keys
    )
    {
        int before = host.Window.KeyMessages;
        messages.Clear();
        accelerators.Clear();
        foreach ((ushort Key, bool Up)[] group in keys)
        {
            foreach ((ushort key, bool up) in group)
            {
                if (GetForegroundWindow() != host.Window.Handle)
                {
                    Report.Line("keys_stopped", ("step", name), ("reason", "the window lost the foreground; no more keys are sent"));
                    return;
                }

                var input = new INPUT { type = (uint)INPUT.INPUT_KEYBOARD };
                input.ki.wVk = key;
                input.ki.dwFlags = up ? (uint)KEYEVENTF_KEYUP : 0u;
                _ = SendInput(1, &input, sizeof(INPUT));
                host.Window.PumpFor(TimeSpan.FromMilliseconds(30));
            }
        }

        host.Window.PumpFor(settle);
        string? value = host.View.Run("document.getElementById('f').value", TimeSpan.FromSeconds(2));
        Report.Line(
            "keys_step",
            ("step", name),
            ("focus", Focus()),
            ("host_wndproc_key_messages", host.Window.KeyMessages - before),
            ("accelerators", string.Join('|', accelerators)),
            ("page", string.Join('|', messages)),
            ("value", value)
        );
    }

    private static (ushort Key, bool Up)[] Key(ushort key) => [(key, false), (key, true)];

    private static (ushort Key, bool Up)[][] Chord(ushort modifier, ushort key) =>
        [
            [(modifier, false), (key, false), (key, true), (modifier, true)],
        ];

    /// <summary>The window with the keyboard focus of the foreground thread: its class and whether it is this process's.</summary>
    private static string Focus()
    {
        HWND foreground = GetForegroundWindow();
        uint thread = GetWindowThreadProcessId(foreground, null);
        var info = new GUITHREADINFO { cbSize = (uint)sizeof(GUITHREADINFO) };
        if (!GetGUIThreadInfo(thread, &info))
        {
            return "unknown";
        }

        HWND focus = info.hwndFocus;
        char* name = stackalloc char[128];
        int length = GetClassNameW(focus, name, 128);
        uint process;
        _ = GetWindowThreadProcessId(focus, &process);
        string owner = process == (uint)Environment.ProcessId ? "host" : "pid" + process;
        return $"{new string(name, 0, Math.Max(0, length))}({owner})";
    }
}
