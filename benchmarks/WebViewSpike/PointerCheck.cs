using System.Globalization;
using System.Numerics;
using TerraFX.Interop.Windows;
using XylemUI;
using XylemUI.WebView;
using static TerraFX.Interop.Windows.Windows;

namespace WebViewSpike;

// The part variant with --pointer (row WV1's first PR, design §5.0.6 "ポインタ"): a page shown by Web.WebView at the window's top
// left, and input the OS gets through SendInput and InjectSyntheticPointerInput, as a user's would come. For each step it writes
// whether the page saw it, from the page's messages: the hand cursor over a link, a click of the mouse, a word a double click
// selects, a turn of the wheel that scrolls a box, a right click and WebView2's own menu, a select's list, a touch's tap, and a
// pen's tap. WebView2's menu and list are windows of the browser's process, which the check counts. Then it closes.
internal static unsafe class PointerCheck
{
    public const string Title = "WebViewSpike pointer";
    public const int Width = 800;
    public const int Height = 600;

    private const string Html =
        "<!DOCTYPE html><html><head><title>pointer page</title><style>html,body{margin:0;height:100%;background:#404040;color:#fff;"
        + "font:20px sans-serif}#link{position:absolute;left:20px;top:20px;color:#9cf}#button{position:absolute;left:20px;top:60px;"
        + "width:160px;height:40px}#words{position:absolute;left:20px;top:120px;margin:0}#box{position:absolute;left:260px;top:20px;"
        + "width:200px;height:150px;overflow:auto;background:#555}#select{position:absolute;left:20px;top:200px;font:20px sans-serif}"
        + "</style></head><body><a id=link href='#x'>a link</a><button id=button>a button</button><p id=words>quick brown fox</p>"
        + "<div id=box><div style='height:2000px'>a box to scroll</div></div><select id=select><option>one<option>two<option>three"
        + "</select><script>var post=function(m){chrome.webview.postMessage(m)},last='';"
        + "function c(e){var r=e.getBoundingClientRect();return Math.round(r.left+r.width/2)+' '+Math.round(r.top+r.height/2)}"
        + "link.onmouseover=function(){post('over link')};document.addEventListener('pointerdown',function(e){last=e.pointerType;"
        + "post('down '+e.pointerType)});button.onclick=function(){post('click '+last)};words.ondblclick=function(){"
        + "post('selected '+getSelection().toString().trim())};box.onscroll=function(){post('scroll '+box.scrollTop)};"
        + "document.oncontextmenu=function(){post('contextmenu')};"
        + "var t=document.createRange();t.setStart(words.firstChild,0);t.setEnd(words.firstChild,5);var q=t.getBoundingClientRect();"
        + "matchMedia('(resolution:'+devicePixelRatio+'dppx)').addEventListener('change',function(){post('ratio '+devicePixelRatio)});"
        + "post('rects '+c(link)+' '+c(button)+' '+Math.round(q.left+q.width/2)+' '+Math.round(q.top+q.height/2)+' '+c(box)+' '"
        + "+c(select)+' '+Math.round(innerWidth/2)+' '+(innerHeight-20))</script></body></html>";

    private static readonly List<string> Lines = [];
    private static readonly List<string> Messages = [];
    private static readonly long Start = TimeProvider.System.GetTimestamp();
    private static string? _report;
    private static WebViewController? _web;
    private static int[] _rects = [];
    private static int _step;
    private static int _seen;
    private static int _popups;
    private static float _scale = 1;
    private static int _zoom = 1;
    private static bool _zoomed;
    private static Element _page;

    // `zoom` is how many times a transform enlarges the page after it loaded (`--zoom`, design §5.0.6, "拡大"): the page is drawn again at
    // it, and every input goes to the point the transform moved.
    public static Element Lower(string? report, int zoom)
    {
        _report = report;
        _zoom = zoom;
        WebViewController web = _web = new WebViewController();
        web.MessageReceived += message =>
        {
            string text = message.Text ?? message.Json;
            Messages.Add(text);
            if (text.StartsWith("rects ", StringComparison.Ordinal) && _rects.Length == 0)
            {
                _rects = [.. text[6..].Split(' ').Select(s => int.Parse(s, CultureInfo.InvariantCulture))];
                Line("rects", text[6..] + " " + Elapsed());
                Next(1500);
            }
        };
        _ = Effect.Create(() => Line("state", web.State.Get() + " " + Elapsed()));
        web.NavigateToString(Html);
        _ = SetTimer(HWND.NULL, 0, 60_000, &OnLimit);
        return _page = Web.WebView(web).Width(Width).Height(Height);
    }

    // The steps; each looks at what the step before it made the page say, and gives the next input.
    private static void Step()
    {
        HWND window = FindWindow();
        _scale = GetDpiForWindow(window) / 96f * _zoom;
        if (_zoom > 1 && !_zoomed)
        {
            // A transform is about the box's center: the move keeps the page's top left corner in its place.
            _zoomed = true;
            _ = _page.Transform(Matrix3x2.CreateScale(_zoom) * Matrix3x2.CreateTranslation((_zoom - 1) * Width / 2f, (_zoom - 1) * Height / 2f));
            Next(1500);
            return;
        }

        _step++;
        switch (_step)
        {
            case 1:
                Line("foreground", GetForegroundWindow() == window ? "yes" : "no");
                Line("cursor_at_start", CursorName());
                MoveTo(window, 6, 7);
                Next(500);
                break;
            case 2:
                Line("cursor_off_link", CursorName());
                MoveTo(window, 0, 1);
                Next(800);
                break;
            case 3:
                Line("over_link", Saw("over link"));
                Line("cursor_over_link", CursorName());
                MoveTo(window, 2, 3);
                Click(MOUSEEVENTF.MOUSEEVENTF_LEFTDOWN, MOUSEEVENTF.MOUSEEVENTF_LEFTUP);
                Next(800);
                break;
            case 4:
                Line("mouse_click", Saw("click mouse"));
                MoveTo(window, 4, 5);
                Click(MOUSEEVENTF.MOUSEEVENTF_LEFTDOWN, MOUSEEVENTF.MOUSEEVENTF_LEFTUP);
                Click(MOUSEEVENTF.MOUSEEVENTF_LEFTDOWN, MOUSEEVENTF.MOUSEEVENTF_LEFTUP);
                Next(800);
                break;
            case 5:
                Line("double_click", Saw("selected "));
                MoveTo(window, 6, 7);
                Wheel(-120);
                Next(800);
                break;
            case 6:
                Line("wheel", Saw("scroll "));
                _popups = Popups();
                MoveTo(window, 4, 5);
                Click(MOUSEEVENTF.MOUSEEVENTF_RIGHTDOWN, MOUSEEVENTF.MOUSEEVENTF_RIGHTUP);
                Next(1200);
                break;
            case 7:
                Line("contextmenu", Saw("contextmenu"));
                Line("menu_windows", (Popups() - _popups).ToString(CultureInfo.InvariantCulture));
                Key(VK.VK_ESCAPE);
                Next(800);
                break;
            case 8:
                _popups = Popups();
                MoveTo(window, 8, 9);
                Click(MOUSEEVENTF.MOUSEEVENTF_LEFTDOWN, MOUSEEVENTF.MOUSEEVENTF_LEFTUP);
                Next(1200);
                break;
            case 9:
                Line("select_windows", (Popups() - _popups).ToString(CultureInfo.InvariantCulture));
                Key(VK.VK_ESCAPE);
                Next(800);
                break;
            case 10:
                Line("touch_injected", Tap(window, (uint)POINTER_INPUT_TYPE.PT_TOUCH, 2, 3) ? "yes" : "no");
                Next(1000);
                break;
            case 11:
                Line("touch_down", Saw("down touch"));
                Line("touch_click", Saw("click touch"));
                Line("pen_injected", Tap(window, (uint)POINTER_INPUT_TYPE.PT_PEN, 2, 3) ? "yes" : "no");
                Next(1000);
                break;
            default:
                Line("pen_down", Saw("down pen"));
                Line("pen_click", Saw("click pen"));
                Line("messages", string.Join(" | ", Messages));
                Finish(window);
                break;
        }
    }

    // Whether the page said a message that starts with the text since the step before gave its input (Next). The first run on a PC
    // with a screen moved the mark at each look, so that a second look in the same step, for the click after a touch's down, found
    // nothing where the page had said it.
    private static string Saw(string start)
    {
        string? found = null;
        for (int i = _seen; i < Messages.Count; i++)
        {
            if (Messages[i].StartsWith(start, StringComparison.Ordinal))
            {
                found = Messages[i];
            }
        }

        return found is null ? "no" : "yes (" + found + ")";
    }

    private static POINT Screen(HWND window, int xAt, int yAt)
    {
        var point = new POINT { x = (int)MathF.Round(_rects[xAt] * _scale), y = (int)MathF.Round(_rects[yAt] * _scale) };
        _ = ClientToScreen(window, &point);
        return point;
    }

    private static void MoveTo(HWND window, int xAt, int yAt)
    {
        // A move of the mouse as SendInput gives it, not SetCursorPos: after a touch or a pen, Windows hides the cursor until the mouse
        // moves, and a cursor set in place does not show it again (the second run on a PC with a screen read no cursor).
        POINT point = Screen(window, xAt, yAt);
        int left = GetSystemMetrics(SM.SM_XVIRTUALSCREEN);
        int top = GetSystemMetrics(SM.SM_YVIRTUALSCREEN);
        int width = Math.Max(2, GetSystemMetrics(SM.SM_CXVIRTUALSCREEN));
        int height = Math.Max(2, GetSystemMetrics(SM.SM_CYVIRTUALSCREEN));
        var input = new INPUT { type = INPUT.INPUT_MOUSE };
        input.mi.dx = (int)Math.Round((point.x - left) * 65535.0 / (width - 1));
        input.mi.dy = (int)Math.Round((point.y - top) * 65535.0 / (height - 1));
        input.mi.dwFlags = MOUSEEVENTF.MOUSEEVENTF_MOVE | MOUSEEVENTF.MOUSEEVENTF_ABSOLUTE | MOUSEEVENTF.MOUSEEVENTF_VIRTUALDESK;
        _ = SendInput(1, &input, sizeof(INPUT));
    }

    private static void Click(uint down, uint up)
    {
        INPUT* inputs = stackalloc INPUT[2];
        inputs[0] = new INPUT { type = INPUT.INPUT_MOUSE };
        inputs[0].mi.dwFlags = down;
        inputs[1] = new INPUT { type = INPUT.INPUT_MOUSE };
        inputs[1].mi.dwFlags = up;
        _ = SendInput(2, inputs, sizeof(INPUT));
    }

    private static void Wheel(int delta)
    {
        var input = new INPUT { type = INPUT.INPUT_MOUSE };
        input.mi.dwFlags = MOUSEEVENTF.MOUSEEVENTF_WHEEL;
        input.mi.mouseData = unchecked((uint)delta);
        _ = SendInput(1, &input, sizeof(INPUT));
    }

    private static void Key(ushort key)
    {
        INPUT* inputs = stackalloc INPUT[2];
        inputs[0] = new INPUT { type = INPUT.INPUT_KEYBOARD };
        inputs[0].ki.wVk = key;
        inputs[1] = new INPUT { type = INPUT.INPUT_KEYBOARD };
        inputs[1].ki.wVk = key;
        inputs[1].ki.dwFlags = KEYEVENTF_KEYUP;
        _ = SendInput(2, inputs, sizeof(INPUT));
    }

    // A tap of a touch or a pen through a synthetic pointer device: a press and a lift at the point.
    private static bool Tap(HWND window, uint type, int xAt, int yAt)
    {
        HSYNTHETICPOINTERDEVICE device = CreateSyntheticPointerDevice(type, 1, POINTER_FEEDBACK_MODE.POINTER_FEEDBACK_DEFAULT);
        if (device == HSYNTHETICPOINTERDEVICE.NULL)
        {
            return false;
        }

        POINT point = Screen(window, xAt, yAt);
        bool sent =
            Inject(device, type, point, POINTER.POINTER_FLAG_DOWN | POINTER.POINTER_FLAG_INRANGE | POINTER.POINTER_FLAG_INCONTACT)
            && Inject(device, type, point, POINTER.POINTER_FLAG_UP);
        if (type == (uint)POINTER_INPUT_TYPE.PT_PEN)
        {
            sent &= Inject(device, type, point, POINTER.POINTER_FLAG_UPDATE);
        }

        DestroySyntheticPointerDevice(device);
        return sent;
    }

    private static bool Inject(HSYNTHETICPOINTERDEVICE device, uint type, POINT point, uint flags)
    {
        var info = new POINTER_TYPE_INFO { type = type };
        ref POINTER_INFO pointer = ref type == (uint)POINTER_INPUT_TYPE.PT_PEN ? ref info.penInfo.pointerInfo : ref info.touchInfo.pointerInfo;
        pointer.pointerType = type;
        pointer.pointerId = 0;
        pointer.pointerFlags = flags;
        pointer.ptPixelLocation = point;
        if (type == (uint)POINTER_INPUT_TYPE.PT_PEN)
        {
            info.penInfo.penMask = PEN_MASK_PRESSURE;
            info.penInfo.pressure = (flags & POINTER.POINTER_FLAG_INCONTACT) != 0 ? 512u : 0;
        }

        return InjectSyntheticPointerInput(device, &info, 1) != BOOL.FALSE;
    }

    private static string CursorName()
    {
        var info = new CURSORINFO { cbSize = (uint)sizeof(CURSORINFO) };
        _ = GetCursorInfo(&info);
        return info.hCursor == LoadCursorW(HINSTANCE.NULL, IDC.IDC_HAND) ? "hand"
            : info.hCursor == LoadCursorW(HINSTANCE.NULL, IDC.IDC_ARROW) ? "arrow"
            : info.hCursor == LoadCursorW(HINSTANCE.NULL, IDC.IDC_IBEAM) ? "ibeam"
            : string.Create(CultureInfo.InvariantCulture, $"0x{(nint)info.hCursor:X} flags {info.flags}");
    }

    // The visible windows of other processes: WebView2's menus and lists are windows of the browser's process.
    private static int Popups()
    {
        int count = 0;
        _ = EnumWindows(&CountOne, (LPARAM)(nint)(&count));
        return count;
    }

    [System.Runtime.InteropServices.UnmanagedCallersOnly]
    private static BOOL CountOne(HWND window, LPARAM count)
    {
        uint process;
        _ = GetWindowThreadProcessId(window, &process);
        if (IsWindowVisible(window) != BOOL.FALSE && process != (uint)Environment.ProcessId)
        {
            char* name = stackalloc char[64];
            int length = GetClassNameW(window, name, 64);
            if (new ReadOnlySpan<char>(name, length).StartsWith("Chrome_WidgetWin", StringComparison.Ordinal))
            {
                (*(int*)(nint)count)++;
            }
        }

        return BOOL.TRUE;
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

    private static string Elapsed() =>
        string.Create(CultureInfo.InvariantCulture, $"{TimeProvider.System.GetElapsedTime(Start).TotalMilliseconds:0} ms");

    private static void Line(string name, string value) => Lines.Add(name + " " + value);
}
