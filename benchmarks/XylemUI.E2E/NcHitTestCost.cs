using System.Diagnostics;
using TerraFX.Interop.Windows;
using XylemUI.Platform.Windows;
using static TerraFX.Interop.Windows.Windows;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.E2E;

// The cost of the OS's hit test of a window whose tree draws its title bar (row TB1, design §6.0.2, "測ること" 1): a hosted window
// with TitleBarKind.Custom, whose tree holds a bar of bare marked boxes (a Drag box 32 high across the window, with Minimize,
// Maximize, and Close boxes 46 wide at its right end) and, after it, 10,000 boxes in 100 rows of 100 below it, each with a press
// handler, as the spike's 10,101 regions (docs/benchmarks/tb1-title-bar.md). The bar is first in the tree, so it is drawn first
// and its regions are tried last: every content region is tried before a point of the bar finds its box, the worst case of the
// display list's back-to-front test. WM_NCHITTEST is sent (SendMessage) to four points: the bar's Drag, the Close box, the first
// row of the content, and the last row; each call is timed alone (p50, p99, max), the bytes allocated over the calls are read, and
// each answer is checked (HTCAPTION, HTCLOSE, HTCLIENT, HTCLIENT). The walk to the marked ancestor is timed apart: the window
// input's whole answer (HitTestWindowControl) less the display list's test of the same point, each over the same calls.
internal static class NcHitTestCost
{
    private const int Columns = 100;
    private const int Rows = 100;
    private const float BarHeight = 32;
    private const float ButtonWidth = 46;
    private const float CellWidth = 8;
    private const float CellHeight = 5;

    public static unsafe int Run(int calls, bool warp)
    {
        UiThread.Initialize();
        using var scene = new Scene("XylemUI E2E nchittest", warp, hosted: true, titleBar: TitleBarKind.Custom);
        WindowCore core = scene.Core!;
        UiTree tree = core.Tree;
        float width = 800;
        NodeHandle bar = Absolute(tree, core.RootNode, 0, 0, width, BarHeight);
        tree.SetWindowControlArea(bar, WindowControlArea.Drag);
        WindowControlArea[] buttons = [WindowControlArea.Minimize, WindowControlArea.Maximize, WindowControlArea.Close];
        for (int i = 0; i < buttons.Length; i++)
        {
            NodeHandle button = Absolute(tree, bar, width - ((buttons.Length - i) * ButtonWidth), 0, ButtonWidth, BarHeight);
            tree.SetWindowControlArea(button, buttons[i]);
        }

        for (int row = 0; row < Rows; row++)
        {
            for (int column = 0; column < Columns; column++)
            {
                NodeHandle cell = Absolute(tree, core.RootNode, column * CellWidth, BarHeight + (row * CellHeight), CellWidth - 1, CellHeight - 1);
                tree.AddPointerHandler(cell, PointerEventKind.Down, EventPhase.Bubble, static (in PointerEvent _) => { });
            }
        }

        // The first frame on the synchronous resize path, as the tree scenes run it (TreeScene.FirstFrame).
        scene.HostWindow!.FrameScheduler.CancelFrame();
        float scale = scene.Window.ScaleFactor;
        core.Resize(new Size(scene.Renderer.Width / scale, scene.Renderer.Height / scale), scale);

        using var report = new Report("nchittest");
        report.Number("scale", scale);
        report.Number("regions", core.Frames.List.HitEntries.Length);
        report.Number("calls", calls);
        HWND hwnd = (HWND)scene.Window.Handle;
        (string Name, float X, float Y, nint Expected)[] points =
        [
            ("drag", 10, BarHeight / 2, HTCAPTION),
            ("close", width - (ButtonWidth / 2), BarHeight / 2, HTCLOSE),
            ("first_row", 3, BarHeight + 2, HTCLIENT),
            ("last_row", 3, BarHeight + ((Rows - 1) * CellHeight) + 2, HTCLIENT),
        ];
        double[] times = new double[calls];
        foreach ((string name, float x, float y, nint expected) in points)
        {
            int px = (int)(x * scale);
            int py = (int)(y * scale);
            var point = new POINT { x = px, y = py };
            _ = ClientToScreen(hwnd, &point);
            nint lParam = (nint)(((uint)(ushort)(short)point.y << 16) | (ushort)(short)point.x);
            for (int i = 0; i < 1_000; i++)
            {
                _ = SendMessageW(hwnd, WM.WM_NCHITTEST, 0, lParam);
            }

            long allocated = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < calls; i++)
            {
                long start = Stopwatch.GetTimestamp();
                nint answer = SendMessageW(hwnd, WM.WM_NCHITTEST, 0, lParam);
                times[i] = Stopwatch.GetElapsedTime(start).TotalMicroseconds;
                if (answer != expected)
                {
                    throw new InvalidOperationException($"WM_NCHITTEST at {name} answered {answer}, not {expected}.");
                }
            }

            // Read before the report's name is made: the interpolated name is a string, allocated before an argument after it.
            long bytes = GC.GetAllocatedBytesForCurrentThread() - allocated;
            report.Number($"bytes_{name}", bytes);
            Array.Sort(times);
            report.Number($"us_{name}_p50", times[calls / 2]);
            report.Number($"us_{name}_p99", times[(int)(calls * 0.99)]);
            report.Number($"us_{name}_max", times[^1]);

            // The walk apart: the window input's answer and the display list's test, each timed over the calls as a whole.
            DisplayList list = core.Frames.List;
            long listStart = Stopwatch.GetTimestamp();
            for (int i = 0; i < calls; i++)
            {
                _ = list.HitTest(px, py);
            }

            double listUs = Stopwatch.GetElapsedTime(listStart).TotalMicroseconds / calls;
            long answerStart = Stopwatch.GetTimestamp();
            for (int i = 0; i < calls; i++)
            {
                _ = core.HitTestWindowControl(px, py);
            }

            double answerUs = Stopwatch.GetElapsedTime(answerStart).TotalMicroseconds / calls;
            report.Number($"us_{name}_list_test_mean", listUs);
            report.Number($"us_{name}_answer_mean", answerUs);
            report.Number($"us_{name}_walk_mean", answerUs - listUs);
        }

        report.Number("hits_while_building", core.Input.WindowControlHitsWhileBuilding);
        return 0;
    }

    private static NodeHandle Absolute(UiTree tree, NodeHandle parent, float x, float y, float width, float height)
    {
        NodeHandle node = tree.CreateNode(
            new LayoutStyle
            {
                Position = Position.Absolute,
                Inset = new EdgeInsets<LengthPercentageAuto>(
                    LengthPercentageAuto.Px(x),
                    LengthPercentageAuto.Px(y),
                    LengthPercentageAuto.Auto,
                    LengthPercentageAuto.Auto
                ),
                Width = Length.Px(width),
                Height = Length.Px(height),
            }
        );
        tree.AppendChild(parent, node);
        return node;
    }
}
