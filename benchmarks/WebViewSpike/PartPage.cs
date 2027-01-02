using System.Globalization;
using TerraFX.Interop.Windows;
using XylemUI;
using XylemUI.WebView;
using static TerraFX.Interop.Windows.Windows;
using static XylemUI.Elements;

namespace WebViewSpike;

// The part variant: the same window as the page variant, with the page shown by XylemUI.WebView's own element (Web.WebView) in
// place of the spike's WebPage. With --report, it writes the controller's states and their times, the page's message, the end of its
// navigation, its title through a script, and two pixels of the screen, as the page variant does; then it closes.
internal static unsafe class PartPage
{
    public const string Title = "WebViewSpike part";

    private const string Html =
        "<!DOCTYPE html><html><head><title>spike page</title><style>html,body{margin:0;height:100%;background:#404040;color:#fff;"
        + "font:20px sans-serif}p{margin:24px}</style></head><body><p>A page of XylemUI.WebView, under XylemUI's line.</p><script>"
        + "window.chrome.webview.postMessage('loaded ' + document.readyState)</script></body></html>";

    private static readonly List<string> Lines = [];
    private static readonly long Start = TimeProvider.System.GetTimestamp();
    private static string? _report;
    private static WebViewController? _web;
    private static bool _message;
    private static bool _navigated;
    private static bool _done;

    public static Element Lower(string? report)
    {
        _report = report;
        WebViewController web = _web = new WebViewController();
        web.MessageReceived += message =>
        {
            Line("message", (message.Text ?? message.Json) + " " + Elapsed());
            _message = true;
            LookWhenDone();
        };
        web.NavigationCompleted += completed =>
        {
            Line("navigated", (completed.IsSuccess ? "yes" : "no " + completed.Error) + " " + Elapsed());
            _navigated = true;
            LookWhenDone();
        };
        _ = Effect.Create(() => Line("state", web.State.Get() + " " + Elapsed()));
        web.NavigateToString(Html);
        if (report is not null)
        {
            _ = SetTimer(HWND.NULL, 0, 30_000, &OnLimit);
        }

        return Web.WebView(web);
    }

    private static void LookWhenDone()
    {
        if (!_message || !_navigated || _report is null)
        {
            return;
        }

        _ = _web!
            .ExecuteScriptAsync("document.title")
            .ContinueWith(
                task =>
                {
                    Line("title", task.IsCompletedSuccessfully ? task.Result : "failed");
                    _ = SetTimer(HWND.NULL, 0, 1_500, &OnLook);
                },
                CancellationToken.None,
                TaskContinuationOptions.ExecuteSynchronously,
                TaskScheduler.Default
            );
    }

    [System.Runtime.InteropServices.UnmanagedCallersOnly]
    private static void OnLook(HWND window, uint message, nuint id, uint time)
    {
        _ = KillTimer(window, id);
        Look();
    }

    [System.Runtime.InteropServices.UnmanagedCallersOnly]
    private static void OnLimit(HWND window, uint message, nuint id, uint time)
    {
        _ = KillTimer(window, id);
        Line("timeout", "30 s");
        Finish(FindWindow());
    }

    private static HWND FindWindow()
    {
        fixed (char* title = Title)
        {
            return FindWindowW(null, title);
        }
    }

    private static void Look()
    {
        HWND window = FindWindow();
        RECT client;
        _ = GetClientRect(window, &client);
        var top = new POINT { x = client.right / 2, y = 8 };
        var page = new POINT { x = client.right / 2, y = client.bottom * 3 / 4 };
        _ = ClientToScreen(window, &top);
        _ = ClientToScreen(window, &page);
        HDC screen = GetDC(HWND.NULL);
        uint topColor = GetPixel(screen, top.x, top.y);
        uint pageColor = GetPixel(screen, page.x, page.y);
        _ = ReleaseDC(HWND.NULL, screen);

        // The pixels count only when the window is in front and both points are on it: another window over it reads as its own.
        bool front = GetForegroundWindow() == window;
        bool onWindow = GetAncestor(WindowFromPoint(top), GA.GA_ROOT) == window && GetAncestor(WindowFromPoint(page), GA.GA_ROOT) == window;
        Line("client", string.Create(CultureInfo.InvariantCulture, $"{client.right}x{client.bottom}"));
        Line("foreground", front ? "yes" : "no");
        Line("points_on_window", onWindow ? "yes" : "no");
        Line("pixel_line", Rgb(topColor));
        Line("pixel_page", Rgb(pageColor));
        Line("page_shown", front && onWindow && (pageColor & 0xFFFFFF) == 0x404040 && (topColor & 0xFFFFFF) != 0x404040 ? "yes" : "no");
        Finish(window);
    }

    private static void Finish(HWND window)
    {
        if (_done || _report is null)
        {
            return;
        }

        _done = true;
        Line("runtime", _web?.RuntimeVersion.Get() ?? "none");
        File.WriteAllLines(_report, Lines);
        _web?.Dispose();
        _ = PostMessageW(window, WM.WM_CLOSE, 0, 0);
    }

    private static string Rgb(uint colorref) =>
        string.Create(CultureInfo.InvariantCulture, $"#{colorref & 0xFF:X2}{(colorref >> 8) & 0xFF:X2}{(colorref >> 16) & 0xFF:X2}");

    private static string Elapsed() =>
        string.Create(CultureInfo.InvariantCulture, $"{TimeProvider.System.GetElapsedTime(Start).TotalMilliseconds:0} ms");

    private static void Line(string name, string value) => Lines.Add(name + " " + value);
}
