using System.Diagnostics;
using System.Globalization;
using TerraFX.Interop.Windows;
using XylemUI;
using XylemUI.WebView;
using static TerraFX.Interop.Windows.Windows;
using static XylemUI.Elements;

namespace WebViewSpike;

// The part variant with --keys (row WV1's second PR, design §5.0.6 "フォーカスとキー"): a box of XylemUI that takes the focus, a page shown
// by Web.WebView with two fields, and another box, in a column. The keys come through SendInput with their scan codes, as a user's
// would. Each step sends its keys and waits for what it expects (a message of the page, the keyboard's window, a new window) up to a
// limit, then writes what it saw and how long it waited:
// - Tab to the box and into the page, letters into its first field, Tab to its second, Tab out of the page, Shift+Tab back in twice.
// - The IME on in the first field, N I H O N one key at a time, a space to convert, a second space for the candidates, Enter.
// - The same IME steps in Edge, in a window of its own, on the same page, for where a windowed browser puts the candidates.
// Every key the page reports to the window (AcceleratorKeyPressed) is written with the window's answer, so that a key taken out of the
// IME's composition shows. The system caret is not written: Chromium draws its own and creates none (the first run read "none").
internal static unsafe class KeysCheck
{
    public const string Title = "WebViewSpike keys";

    private const string Page =
        "<!DOCTYPE html><html><head><title>keys page</title><style>html,body{margin:0;height:100%;background:#404040;color:#fff;"
        + "font:20px sans-serif}input{position:absolute;left:20px;width:300px;font:20px sans-serif}#a{top:20px}#b{top:80px}</style>"
        + "</head><body><input id=a AUTOFOCUS><input id=b><script>var post=function(m){if(window.chrome&&chrome.webview)"
        + "chrome.webview.postMessage(m)};a.onfocus=function(){post('focus a')};b.onfocus=function(){post('focus b')};"
        + "window.onblur=function(){post('blur')};a.oninput=function(){post('a '+a.value)};"
        + "a.addEventListener('compositionend',function(e){post('end '+e.data)});"
        + "var r=a.getBoundingClientRect();post('rect '+Math.round(r.left)+' '+Math.round(r.top)+' '+Math.round(r.right)+' '"
        + "+Math.round(r.bottom))</script></body></html>";

    // The height of the box above the page, in pixels of 96 DPI.
    private const int Above = 40;

    // The first field's box in the page, in CSS pixels, as the page's style places it (left 20, top 20, about 300 wide and 42 high).
    private const int FieldLeft = 20;
    private const int FieldTop = 20;

    private static readonly List<string> Lines = [];
    private static readonly List<string> Messages = [];
    private static readonly List<string> Keys = [];
    private static readonly HashSet<nint> Before = [];
    private static readonly List<Step> Steps = [];
    private static readonly long Start = Stopwatch.GetTimestamp();
    private static string? _report;
    private static WebViewController? _web;
    private static UiWindow? _window;
    private static int[] _rect = [];
    private static int _at = -1;
    private static int _seen;
    private static long _sent;
    private static Process? _edge;
    private static string? _edgePage;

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
                Line("page_ready", Elapsed());
                Plan();
                _ = SetTimer(HWND.NULL, 0, 50, &OnTick);
            }
        };
        web.NavigateToString(Page.Replace(" AUTOFOCUS", string.Empty, StringComparison.Ordinal));
        _ = SetTimer(HWND.NULL, 0, 90_000, &OnLimit);
        Element column = Column(
                Box().Height(Above).Focusable().Background(Color.FromRgb(0x2B2B2B)),
                Web.WebView(web).Height(300),
                Box().Height(Above).Focusable().Background(Color.FromRgb(0x2B2B2B))
            )
            .Width(800)
            .Height(600);
        _window = column.Tree!.MainWindow;
        return column;
    }

    private static void Plan()
    {
        HWND window = FindWindow();
        Add("tab_into_page", () => Press(VK.VK_TAB, VK.VK_TAB), () => Saw("focus a"));
        Add("typed", () => Press('X', 'Y'), () => Saw("a xy"));
        Add("tab_to_second_field", () => Press(VK.VK_TAB), () => Saw("focus b"));
        Add("tab_out_of_page", () => Press(VK.VK_TAB), () => Saw("blur") && GetFocus() == window);
        Add("shift_tab_into_page", () => Shifted(VK.VK_TAB), () => Saw("focus b"));
        Add("shift_tab_to_first_field", () => Shifted(VK.VK_TAB), () => Saw("focus a"));
        Add("field_on_screen", () => Line("field_rect", FieldOnScreen(window)), () => true);
        AddIme("page", ime: () => Ime(GetFocus(), open: true), page: true);
        Add("ime_off", () => Ime(GetFocus(), open: false), () => true);
        Add("edge_open", OpenEdge, () => EdgeWindow() != HWND.NULL, limit: 15_000);
        Add("edge_field", () => Line("field_rect", EdgeField()), () => true, limit: 3000);
        AddIme("edge", ime: () => Press(0x16), page: false);
        Add("edge_close", CloseEdge, () => true);
    }

    // The IME steps of one browser. In the page, each key waits for the text to change; in Edge, which does not tell, each waits 400 ms.
    // The second space waits for the candidates' window. VK_IME_ON (0x16) turns Edge's IME on, as ImmSetOpenStatus does not reach
    // another process.
    private static void AddIme(string browser, Action ime, bool page)
    {
        Func<bool> changed = page ? TextChanged : static () => false;
        int limit = page ? 1500 : 400;
        Add(
            browser + "_ime_on",
            () =>
            {
                Remember();
                ime();
            },
            () => false,
            limit: 800
        );
        foreach (char key in "NIHON")
        {
            Add(browser + "_key_" + key, () => Press(key), changed, limit);
        }

        Add(browser + "_space_convert", () => Press(VK.VK_SPACE), changed, limit);
        Add(browser + "_space_candidates", () => Press(VK.VK_SPACE), () => NewWindows(write: false) > 0, limit: 3000);
        Add(browser + "_windows", () => NewWindows(write: true), () => true);
        Add(browser + "_enter", () => Press(VK.VK_RETURN), page ? () => Saw("end ") : static () => false, page ? 2000 : 400);
    }

    private static void Add(string name, Action send, Func<bool> done, int limit = 2000) => Steps.Add(new Step(name, send, done, limit));

    [System.Runtime.InteropServices.UnmanagedCallersOnly]
    private static void OnTick(HWND window, uint message, nuint id, uint time)
    {
        try
        {
            Tick();
        }
        catch (Exception exception)
        {
            Line("failed", exception.Message);
            _ = KillTimer(window, id);
            Finish(FindWindow());
        }
    }

    private static void Tick()
    {
        if (_at >= 0)
        {
            Step step = Steps[_at];
            double waited = Stopwatch.GetElapsedTime(_sent).TotalMilliseconds;
            bool done = step.Done();
            if (!done && waited < step.Limit)
            {
                return;
            }

            Line(step.Name, string.Create(CultureInfo.InvariantCulture, $"{(done ? "yes" : "no")} after {waited:0} ms"));
            for (int i = _seen; i < Messages.Count; i++)
            {
                Line("  page", Messages[i]);
            }

            foreach (string key in Keys)
            {
                Line("  reported", key);
            }
        }

        _at++;
        if (_at == Steps.Count)
        {
            _at = int.MinValue;
            Finish(FindWindow());
            return;
        }

        _seen = Messages.Count;
        Keys.Clear();
        Watch();
        _sent = Stopwatch.GetTimestamp();
        Steps[_at].Send();
    }

    // Records each key the page reports to the window and the window's answer, around the window's own reading and asking.
    private static void Watch()
    {
        if (_window is not { } window || window.NativeViewKey is not { } ask || ask.Target is Watcher)
        {
            return;
        }

        Func<uint, nint, nint, KeyInput?>? read = window.ReadNativeKey;
        window.ReadNativeKey = (message, virtualKey, lParam) =>
        {
            KeyInput? input = read?.Invoke(message, virtualKey, lParam);
            Keys.Add(string.Create(CultureInfo.InvariantCulture, $"0x{message:X} vk 0x{virtualKey:X} lParam 0x{lParam:X} read {input?.Key.ToString() ?? "none"}"));
            return input;
        };
        window.NativeViewKey = new Watcher(ask).Ask;
    }

    private static bool Saw(string text)
    {
        for (int i = _seen; i < Messages.Count; i++)
        {
            if (Messages[i].StartsWith(text, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    private static bool TextChanged() => Saw("a ");

    private static string FieldOnScreen(HWND window)
    {
        float scale = GetDpiForWindow(window) / 96f;
        var origin = new POINT { x = 0, y = 0 };
        _ = ClientToScreen(window, &origin);
        return Rect(origin.x + (int)(_rect[0] * scale), origin.y + (int)((Above + _rect[1]) * scale), origin.x + (int)(_rect[2] * scale), origin.y + (int)((Above + _rect[3]) * scale));
    }

    private static void OpenEdge()
    {
        _edgePage = Path.Combine(Path.GetTempPath(), "webviewspike-keys-" + Environment.ProcessId + ".html");
        File.WriteAllText(_edgePage, Page.Replace("if(window.chrome&&chrome.webview)", "if(false)", StringComparison.Ordinal));
        string edge = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Microsoft", "Edge", "Application", "msedge.exe");
        string profile = Path.Combine(Path.GetTempPath(), "webviewspike-edge-" + Environment.ProcessId);
        _edge = Process.Start(
            new ProcessStartInfo(edge)
            {
                ArgumentList =
                {
                    "--user-data-dir=" + profile,
                    "--no-first-run",
                    "--window-position=60,60",
                    "--window-size=800,400",
                    "--app=" + new Uri(_edgePage).AbsoluteUri,
                },
                UseShellExecute = false,
            }
        );
    }

    // Edge's window of the page, once it is in front with the page's title.
    private static HWND EdgeWindow()
    {
        HWND front = GetForegroundWindow();
        char* title = stackalloc char[64];
        int length = GetWindowTextW(front, title, 64);
        return new ReadOnlySpan<char>(title, length).StartsWith("keys page", StringComparison.Ordinal) ? front : HWND.NULL;
    }

    // The field in Edge: the page's client area is the render widget's window, at Edge's scale.
    private static string EdgeField()
    {
        HWND edge = EdgeWindow();
        if (edge == HWND.NULL)
        {
            return "no window";
        }

        // The render widget is Edge's child, or a child of one of its children.
        HWND render;
        fixed (char* name = "Chrome_RenderWidgetHostHWND")
        {
            render = FindWindowExW(edge, HWND.NULL, name, null);
            for (HWND child = FindWindowExW(edge, HWND.NULL, null, null); child != HWND.NULL && render == HWND.NULL; child = FindWindowExW(edge, child, null, null))
            {
                render = FindWindowExW(child, HWND.NULL, name, null);
            }
        }

        RECT box;
        _ = GetWindowRect(render != HWND.NULL ? render : edge, &box);
        float scale = GetDpiForWindow(edge) / 96f;
        return (render != HWND.NULL ? "render " : "window ")
            + Rect(box.left + (int)(FieldLeft * scale), box.top + (int)(FieldTop * scale), box.left + (int)((FieldLeft + _rect[2] - _rect[0]) * scale), box.top + (int)((FieldTop + _rect[3] - _rect[1]) * scale));
    }

    private static void CloseEdge()
    {
        HWND edge = EdgeWindow();
        if (edge != HWND.NULL)
        {
            _ = PostMessageW(edge, WM.WM_CLOSE, 0, 0);
        }

        _edge?.Dispose();
        if (_edgePage is not null)
        {
            File.Delete(_edgePage);
        }

        _ = SetForegroundWindow(FindWindow());
    }

    private static void Ime(HWND focus, bool open)
    {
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

    // The visible windows before the IME's steps, so that the check writes only those that came up with them.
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

    private static int NewWindows(bool write)
    {
        var found = new Found { Write = write };
        _ = EnumWindows(&CountNew, (LPARAM)(nint)(&found));
        return found.Count;
    }

    [System.Runtime.InteropServices.UnmanagedCallersOnly]
    private static BOOL CountNew(HWND window, LPARAM state)
    {
        var found = (Found*)(nint)state;
        char* name = stackalloc char[96];
        int length = GetClassNameW(window, name, 96);
        var type = new ReadOnlySpan<char>(name, length);
        if (IsWindowVisible(window) == BOOL.FALSE || Before.Contains((nint)window) || type.StartsWith("Chrome_WidgetWin", StringComparison.Ordinal))
        {
            return BOOL.TRUE;
        }

        found->Count++;
        if (found->Write)
        {
            RECT rect;
            _ = GetWindowRect(window, &rect);
            Line("  new_window", type.ToString() + " " + Rect(rect.left, rect.top, rect.right, rect.bottom));
        }

        return BOOL.TRUE;
    }

    private static void Press(params ReadOnlySpan<ushort> keys)
    {
        foreach (ushort key in keys)
        {
            Send(key, up: false);
            Send(key, up: true);
        }
    }

    private static void Shifted(ushort key)
    {
        Send(VK.VK_SHIFT, up: false);
        Press(key);
        Send(VK.VK_SHIFT, up: true);
    }

    // One key, with its scan code: an IME reads the scan code of a key, and a key of SendInput has none unless it is given.
    private static void Send(ushort key, bool up)
    {
        var input = new INPUT { type = INPUT.INPUT_KEYBOARD };
        input.ki.wVk = key;
        input.ki.wScan = (ushort)MapVirtualKeyW(key, MAPVK_VK_TO_VSC);
        input.ki.dwFlags = up ? (uint)KEYEVENTF_KEYUP : 0;
        _ = SendInput(1, &input, sizeof(INPUT));
    }

    [System.Runtime.InteropServices.UnmanagedCallersOnly]
    private static void OnLimit(HWND window, uint message, nuint id, uint time)
    {
        _ = KillTimer(window, id);
        Line("timeout", "90 s");
        CloseEdge();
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

    private static string Rect(int left, int top, int right, int bottom) =>
        string.Create(CultureInfo.InvariantCulture, $"{left} {top} {right} {bottom}");

    private static string Elapsed() =>
        string.Create(CultureInfo.InvariantCulture, $"{Stopwatch.GetElapsedTime(Start).TotalMilliseconds:0} ms");

    // Each line also goes to the console, so that the runner's log shows the steps as they come.
    private static void Line(string name, string value)
    {
        string line = name + " " + value;
        Lines.Add(line);
        Console.WriteLine(line);
    }

    private struct Found
    {
        public int Count;
        public bool Write;
    }

    private sealed record Step(string Name, Action Send, Func<bool> Done, int Limit);

    private sealed class Watcher(Func<KeyInput, bool> ask)
    {
        public bool Ask(KeyInput input)
        {
            bool taken = ask(input);
            Keys.Add(string.Create(CultureInfo.InvariantCulture, $"  {input.Kind} {input.Key} {input.Modifiers} taken {taken}"));
            return taken;
        }
    }
}
