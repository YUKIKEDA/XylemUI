using System.Globalization;
using System.Numerics;
using NativeViews;
using TerraFX.Interop.Windows;
using XylemUI;
using XylemUI.WebView;
using static TerraFX.Interop.Windows.Windows;
using static XylemUI.Elements;

namespace WebViewSpike;

// The check of row WV1's third PR that the page does not drift from the window's picture while it scrolls (design §5.0.6,
// "スクロールの間の遅れ"), as benchmarks/NativeViews measures it for a visual of one color: a red page of Web.WebView in a scroll view,
// with a blue line of XylemUI's right above it, moves by 7 pixels in each frame; a capture of the window (Windows.Graphics.Capture)
// tells, for each picture the compositor made, how far the page's top is from the line's bottom: 0 when the two move together.
// Each of `--seconds` has the page still, then `--heavy` makes the page paint all its box in each of its frames, and `--busy` keeps
// every core busy with threads of the process.
internal static unsafe class FollowCheck
{
    public const string Title = "WebViewSpike follow";
    private const int Side = 200;
    private const int Line = 4;
    private const int Lead = 500;
    private const int Step = 7;

    private const string Html =
        "<!DOCTYPE html><html><head><style>html,body{margin:0;height:100%;background:#f00;overflow:hidden}canvas{display:block}</style></head>"
        + "<body><script>if(HEAVY){var c=document.createElement('canvas');c.width=innerWidth*2;c.height=innerHeight*2;"
        + "c.style.width='100%';document.body.appendChild(c);var g=c.getContext('2d'),n=0;(function f(){n++;"
        + "for(var i=0;i<400;i++){g.fillStyle='rgb('+(200+(i+n)%56)+',0,0)';g.fillRect((i*37+n)%c.width,(i*53)%c.height,200,200)}"
        + "g.fillStyle='#f00';g.fillRect(0,0,c.width,40);requestAnimationFrame(f)})()}"
        + "chrome.webview.postMessage('loaded')</script></body></html>";

    private static readonly SortedDictionary<int, int> Apart = [];
    private static readonly List<string> Report = [];
    private static string? _report;
    private static WebViewController? _web;
    private static FrameCallback? _frames;
    private static float _scale = 1;
    private static int _seconds;
    private static int _moved;
    private static int _read;
    private static int _unread;
    private static volatile bool _stop;
    private static Thread? _reader;

    public static Element Root(string? report, int seconds, bool heavy, bool busy)
    {
        (_report, _seconds) = (report, seconds);
        Report.Add($"follow heavy {heavy} busy {busy} step {Step} seconds {seconds}");
        WebViewController web = _web = new WebViewController();
        var scroll = new ScrollState();
        int down = 0;
        int step = Step;
        _frames = new FrameCallback(_ =>
        {
            // The page's top goes between 20 and 320 pixels from the window's top.
            down += step;
            if (down is < 0 or > 300)
            {
                step = -step;
                down += 2 * step;
            }

            scroll.ScrollTo(new Vector2(0, ((Lead * _scale) - 20 - down) / _scale));
            _moved++;
        });
        web.MessageReceived += message => _ = SetTimer(HWND.NULL, 0, 1_500, &OnStart);
        web.NavigateToString(Html.Replace("HEAVY", heavy ? "true" : "false", StringComparison.Ordinal));
        _ = SetTimer(HWND.NULL, 0, (uint)(seconds + 30) * 1000, &OnEnd);
        if (busy)
        {
            for (int i = 0; i < Environment.ProcessorCount; i++)
            {
                new Thread(static () =>
                {
                    while (!_stop)
                    {
                        Thread.SpinWait(1000);
                    }
                })
                {
                    IsBackground = true,
                }.Start();
            }
        }

        return ScrollView(
                Column(
                    Box().Height(Lead - Line).FlexShrink(0),
                    Box().Width(Side * 2).Height(Line).FlexShrink(0).Background(Color.FromRgb(0x0000FF)),
                    Web.WebView(web).Width(Side).Height(Side).FlexShrink(0),
                    Box().Height(1000).FlexShrink(0)
                ),
                scroll
            )
            .Width(800)
            .Height(600);
    }

    private static HWND FindWindow()
    {
        fixed (char* title = Title)
        {
            return FindWindowW(null, title);
        }
    }

    [System.Runtime.InteropServices.UnmanagedCallersOnly]
    private static void OnStart(HWND window, uint message, nuint id, uint time)
    {
        _ = KillTimer(window, id);
        HWND shown = FindWindow();
        _scale = GetDpiForWindow(shown) / 96f;
        _frames!.Start();
        _reader = new Thread(() => Read(shown)) { IsBackground = true, Priority = ThreadPriority.Highest };
        _reader.Start();
        _ = SetTimer(HWND.NULL, 0, (uint)_seconds * 1000, &OnEnd);
    }

    [System.Runtime.InteropServices.UnmanagedCallersOnly]
    private static void OnEnd(HWND window, uint message, nuint id, uint time)
    {
        _ = KillTimer(window, id);
        if (_report is not { } report)
        {
            return;
        }

        _report = null;
        _stop = true;
        _ = _reader?.Join(3000);
        _frames!.Stop();
        Report.Add(
            string.Create(
                CultureInfo.InvariantCulture,
                $"frames {_moved} read {_read} unread {_unread} apart {string.Join(' ', Apart.Select(static pair => $"{pair.Key}:{pair.Value}"))}"
            )
        );
        Report.Add("runtime " + (_web?.RuntimeVersion.Get() ?? "none"));
        File.WriteAllLines(report, Report);
        _web?.Dispose();
        _ = PostMessageW(FindWindow(), WM.WM_CLOSE, 0, 0);
    }

    private static void Read(HWND window)
    {
        try
        {
            using var gpu = new Gpu();
            using var capture = new Capture(gpu, window);
            while (!_stop)
            {
                _ = capture.Poll(frame => ReadFrame(window, frame));
                Thread.Sleep(2);
            }
        }
        catch (Exception exception)
        {
            Report.Add("failed " + exception.Message);
        }
    }

    // The line beside the page, past its right edge, and the page's own column: the first row of each from the top of the window.
    private static void ReadFrame(HWND window, CapturedFrame frame)
    {
        RECT bounds;
        _ = DwmGetWindowAttribute(window, (uint)DWMWINDOWATTRIBUTE.DWMWA_EXTENDED_FRAME_BOUNDS, &bounds, (uint)sizeof(RECT));
        var corner = new POINT { x = 0, y = 0 };
        _ = ClientToScreen(window, &corner);
        int left = corner.x - bounds.left;
        int top = corner.y - bounds.top;
        int line = First(frame, left + (int)(Side * 1.5f * _scale), top, static color => (color & 0xFF) > 200 && ((color >> 16) & 0xFF) < 100);
        int page = First(frame, left + (int)(Side * 0.5f * _scale), top, static color => ((color >> 16) & 0xFF) > 150 && (color & 0xFF) < 100);
        if (line < 0 || page < 0)
        {
            _unread++;
            return;
        }

        _read++;
        int gap = page - line - (int)MathF.Round(Line * _scale);
        Apart[gap] = Apart.GetValueOrDefault(gap) + 1;
    }

    private static int First(CapturedFrame frame, int column, int top, Func<uint, bool> found)
    {
        for (int y = top; y < frame.Height; y++)
        {
            if (found(frame.Pixel(column, y)))
            {
                return y;
            }
        }

        return -1;
    }
}
