using System.Diagnostics;
using System.Numerics;
using TerraFX.Interop.DirectX;

namespace NativeViews;

/// <summary>
/// Part follow (row NV1, design §5.0.6, "スクロールの間の遅れ"): a visual of one color moves with a line in the window's picture, by the
/// same step in each frame, as a native view moves with what is around it in a scrolling area. The picture shows by the swap chain's
/// Present and the visual by the device's Commit; the capture of the window tells how far apart the two are in each composed frame.
/// </summary>
/// <remarks>
/// Two orders are run, one window each: "present-first", as XylemUI's renderer does it, and "commit-first". The swap chain waits for the
/// compositor as a XylemUI window does (one frame at a time, on the waitable object). The line is the two rows right above the visual,
/// wider than it, so the capture reads the line beside the visual and the visual under the line.
/// </remarks>
internal static unsafe class FollowPart
{
    private const int Width = 640;
    private const int Height = 480;
    private const int Side = 100;
    private const int Step = 7;
    private const int LineColumn = 150;
    private const int ViewColumn = 300;

    public static void Run(TimeSpan until)
    {
        TimeSpan each = until / 4;
        RunOrder("present-first", each);
        RunOrder("commit-first", each);
        RunOrder("commit-first", each);
        RunOrder("present-first", each);
    }

    private static void RunOrder(string order, TimeSpan time)
    {
        using var gpu = new Gpu();
        using var window = new Window("NV1 follow " + order, Width, Height);
        window.Show();
        using var composition = new Composition(window.Handle);
        IDCompositionVisual3* picture = composition.NewVisual();
        IDCompositionVisual3* view = composition.NewVisual();
        using var frame = SwapChain.ForComposition(gpu, Width, Height, waitable: true);
        using var content = SwapChain.ForComposition(gpu, Side, Side);
        content.Clear(1, 0, 0, 1);
        _ = content.Present();
        Composition.SetContent(picture, frame);
        Composition.SetContent(view, content);
        Composition.Add(composition.Root, picture);
        Composition.Add(composition.Root, view);
        composition.Commit();
        using var capture = new Capture(gpu, window.Handle);

        var apart = new SortedDictionary<int, int>();
        int read = 0;
        int unread = 0;
        int presented = 0;
        int top = Side;
        int step = Step;
        long end = Stopwatch.GetTimestamp() + (long)(time.TotalSeconds * Stopwatch.Frequency);
        while (Stopwatch.GetTimestamp() < end && window.Pump())
        {
            frame.WaitForFrame();
            top += step;
            if (top < 20 || top > Height - Side - 20)
            {
                step = -step;
                top += 2 * step;
            }

            frame.Clear(0.25f, 0.25f, 0.25f, 1);
            frame.Fill(LineColumn - 50, top - 2, ViewColumn + 200, top, 0, 0, 1, 1);
            Composition.SetTransform(view, Matrix3x2.CreateTranslation(ViewColumn - (Side / 2), top));
            if (order == "commit-first")
            {
                composition.CommitOnly();
                _ = frame.Present();
            }
            else
            {
                _ = frame.Present();
                composition.CommitOnly();
            }

            presented++;
            _ = capture.Poll(ReadFrame);
        }

        // The frames taken while the window opened are in the count: the first of them have no line yet.
        Report.Line(
            "follow",
            ("order", order),
            ("step", Step),
            ("presented", presented),
            ("read", read),
            ("unread", unread),
            ("apart", string.Join(' ', apart.Select(static pair => $"{pair.Key}:{pair.Value}")))
        );
        Composition.SetContent(picture, null);
        Composition.SetContent(view, null);
        _ = picture->Release();
        _ = view->Release();

        // How far the visual's top is below the line's bottom, in pixels: 0 when they touch.
        void ReadFrame(CapturedFrame shown)
        {
            (int X, int Y) client = window.ClientOriginInCapture();
            int line = FirstRow(shown, client, LineColumn, static color => (color & 0xFF) > 200 && (color >> 16 & 0xFF) < 100);
            int visual = FirstRow(shown, client, ViewColumn, static color => (color >> 16 & 0xFF) > 150 && (color & 0xFF) < 100);
            if (line < 0 || visual < 0)
            {
                unread++;
                return;
            }

            read++;
            int gap = visual - (line + 2);
            apart[gap] = apart.GetValueOrDefault(gap) + 1;
        }
    }

    private static int FirstRow(CapturedFrame frame, (int X, int Y) client, int column, Func<uint, bool> found)
    {
        for (int y = 0; y < Height; y++)
        {
            if (found(frame.Pixel(client.X + column, client.Y + y)))
            {
                return y;
            }
        }

        return -1;
    }
}
