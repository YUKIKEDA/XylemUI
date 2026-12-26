using System.Diagnostics;
using System.Numerics;

namespace NativeViews;

/// <summary>
/// Part webview (question 3 of row NV0): a WebView2 in visual hosting shows a page of one color; the visual it is in
/// gets an opacity, a clip with rounded corners and a transform, as an image does (design §5.0.6, decision 4). Each step
/// commits, waits, and reads the window's capture at points whose color the step decides. Also reports the UI-thread
/// time to make the WebView, and the memory of this process and of the WebView2 browser process.
/// </summary>
internal static unsafe class WebViewPart
{
    // The browser converts the page's colors from sRGB to the monitor's profile, and the window's frame is not converted, so the page
    // on the screen has another color than its #2060E0: the steps compare with the color read before the first of them.
    private const string Page =
        "<!doctype html><html><head><style>html,body{margin:0;height:100%;background:#2060E0;overflow:hidden}</style></head><body></body></html>";

    public static void Run(TimeSpan until, string loader)
    {
        long privateBefore = Gpu.PrivateBytes();
        long start = Stopwatch.GetTimestamp();
        using var host = new WebViewHost("NV0 webview", loader, Page);
        Report.Line(
            "webview_made",
            ("ui_ms_with_navigation", (Stopwatch.GetTimestamp() - start) * 1000.0 / Stopwatch.Frequency),
            ("private_before", privateBefore),
            ("private_after", Gpu.PrivateBytes()),
            ("gpu_local", host.Gpu.LocalMemory()),
            ("browser_private", BrowserPrivateBytes(host.View.BrowserProcessId())),
            ("dpi", TerraFX.Interop.Windows.Windows.GetDpiForWindow(host.Window.Handle))
        );
        using var capture = new Capture(host.Gpu, host.Window.Handle);
        TimeSpan settle = until / 8;

        float g = Marker.Gray;
        uint gray = Marker.Rgb(g, g, g);
        const int cx = (WebViewHost.ViewLeft + WebViewHost.ViewRight) / 2;
        const int cy = (WebViewHost.ViewTop + WebViewHost.ViewBottom) / 2;
        const float w = WebViewHost.ViewRight - WebViewHost.ViewLeft;
        const float h = WebViewHost.ViewBottom - WebViewHost.ViewTop;
        var center = new Vector2(w / 2, h / 2);
        uint page = 0;
        host.Composition.Commit();
        host.Window.PumpFor(settle);
        _ = capture.Poll(frame =>
        {
            (int X, int Y) client = host.Window.ClientOriginInCapture();
            page = frame.Pixel(client.X + cx, client.Y + cy);
        });
        Report.Line("webview_page", ("srgb", "#2060E0"), ("shown", Marker.Hex(page)), ("over_the_frame", page != 0 && !Marker.Near(page, gray, 8)));
        float Half(int shift) => ((((page >> shift) & 0xFF) / 255f) + g) / 2;
        uint half = Marker.Rgb(Half(16), Half(8), Half(0));

        Step(
            host,
            capture,
            settle,
            "identity",
            [(cx, cy, page), (WebViewHost.ViewLeft - 20, cy, gray), (WebViewHost.ViewLeft + 3, WebViewHost.ViewTop + 3, page)]
        );

        Composition.SetOpacity(host.Container, 0.5f);
        Step(host, capture, settle, "opacity_0.5", [(cx, cy, half), (WebViewHost.ViewLeft - 20, cy, gray)]);
        Composition.SetOpacity(host.Container, 1);

        host.Composition.SetRoundedClip(host.Container, 0, 0, w, h, 48);
        Step(
            host,
            capture,
            settle,
            "rounded_clip_48",
            [
                (cx, cy, page),
                (WebViewHost.ViewLeft + 4, WebViewHost.ViewTop + 4, gray),
                (WebViewHost.ViewRight - 5, WebViewHost.ViewBottom - 5, gray),
                (WebViewHost.ViewLeft + 48, WebViewHost.ViewTop + 2, page),
            ]
        );
        Composition.ClearClip(host.Container);

        // A rotation of 45° about the view's center: the top left corner leaves, a point above the top edge comes in.
        Composition.SetTransform(host.Container, Matrix3x2.CreateRotation(MathF.PI / 4, center));
        Step(
            host,
            capture,
            settle,
            "rotate_45",
            [(cx, cy, page), (WebViewHost.ViewLeft + 8, WebViewHost.ViewTop + 8, gray), (cx, WebViewHost.ViewTop - 10, page)]
        );

        // A scale of 0.5 about the center: the view keeps the middle half.
        Composition.SetTransform(host.Container, Matrix3x2.CreateScale(0.5f, center));
        Step(host, capture, settle, "scale_0.5", [(cx, cy, page), (WebViewHost.ViewLeft + 20, cy, gray), (cx - 70, cy, page)]);

        // All three at once, as an image in a rounded, half-transparent, rotated card.
        host.Composition.SetRoundedClip(host.Container, 0, 0, w, h, 48);
        Composition.SetOpacity(host.Container, 0.5f);
        Composition.SetTransform(host.Container, Matrix3x2.CreateRotation(MathF.PI / 12, center));
        Step(host, capture, settle, "all_three", [(cx, cy, half), (WebViewHost.ViewLeft - 20, cy, gray)]);
        Composition.SetTransform(host.Container, Matrix3x2.Identity);
        Composition.SetOpacity(host.Container, 1);
        Composition.ClearClip(host.Container);
        host.Composition.Commit();
    }

    private static void Step(WebViewHost host, Capture capture, TimeSpan settle, string name, (int X, int Y, uint Expect)[] points)
    {
        host.Composition.Commit();
        host.Window.PumpFor(settle);
        bool any = false;
        string got = "";
        bool right = true;
        _ = capture.Poll(frame =>
        {
            any = true;
            right = true;
            got = "";
            (int X, int Y) client = host.Window.ClientOriginInCapture();
            foreach ((int x, int y, uint expect) in points)
            {
                uint pixel = frame.Pixel(client.X + x, client.Y + y);
                bool near = Marker.Near(pixel, expect, 8);
                right &= near;
                got += $"{x},{y}:{Marker.Hex(pixel)}{(near ? "" : "!=" + Marker.Hex(expect))};";
            }
        });
        Report.Line("webview_step", ("step", name), ("captured", any), ("right", any && right), ("points", got));
    }

    private static long BrowserPrivateBytes(uint id)
    {
        try
        {
            using var process = Process.GetProcessById((int)id);
            return process.PrivateMemorySize64;
        }
        catch (ArgumentException)
        {
            return -1;
        }
    }
}
