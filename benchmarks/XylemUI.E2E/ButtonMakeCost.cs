using System.Diagnostics;
using XylemUI.Platform.Windows;
using XylemUI.Text;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.E2E;

// The cost of making buttons (the review of row B7's first PR, #1107): 1,000 headless buttons of an empty box in a column, made in a
// scope of their own and put under a root, then taken out with the scope disposed. Since row B7, a button that takes Enter itself
// puts its node in its window's table of such buttons when it is made (design §13.1, "The dialog and flyout group", A1), also in an
// app that opens no dialog; the table drops the nodes that were freed when it grows. For the making and for the taking out, the
// median microseconds of 31 passes after 10, and the bytes of one pass.
internal static class ButtonMakeCost
{
    private const int Buttons = 1_000;
    private const int Warmup = 10;
    private const int Samples = 31;

    public static int Run()
    {
        UiThread.Initialize();
        using var report = new Report("button-make");
        using var fonts = new DirectWriteFontProvider();
        using var context = new TextContext(fonts);
        var tree = new UiTree(context);
        NodeHandle root = tree.CreateNode(new LayoutStyle());

        // The clock's first read runs Stopwatch's static constructor: before any counted window (.cursor/rules/bench.mdc).
        _ = Stopwatch.GetTimestamp();
        var make = new double[Samples];
        var remove = new double[Samples];
        long makeBytes = 0;
        long removeBytes = 0;
        for (int pass = 0; pass < Warmup + Samples; pass++)
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            long start = Stopwatch.GetTimestamp();
            (ScopeHandle scope, NodeHandle column) = Make(tree, root);
            double made = Stopwatch.GetElapsedTime(start).TotalMicroseconds;
            long between = GC.GetAllocatedBytesForCurrentThread();
            start = Stopwatch.GetTimestamp();
            tree.Remove(column);
            Scope.Dispose(scope);
            double removed = Stopwatch.GetElapsedTime(start).TotalMicroseconds;
            long after = GC.GetAllocatedBytesForCurrentThread();
            if (pass >= Warmup)
            {
                make[pass - Warmup] = made;
                remove[pass - Warmup] = removed;
                (makeBytes, removeBytes) = (between - before, after - between);
            }
        }

        report.Number("make_1000_us_p50", Median(make));
        report.Number("make_1000_bytes", makeBytes);
        report.Number("remove_1000_us_p50", Median(remove));
        report.Number("remove_1000_bytes", removeBytes);
        return 0;
    }

    // The buttons, made in a new scope with the tree as the current one, in a column put under the root.
    private static (ScopeHandle Scope, NodeHandle Column) Make(UiTree tree, NodeHandle root)
    {
        NodeHandle column = default;
        UiWindow.Current = tree.MainWindow;
        try
        {
            ScopeHandle scope = Scope.Create(() =>
            {
                var buttons = new Element[Buttons];
                for (int i = 0; i < Buttons; i++)
                {
                    buttons[i] = Button(Box().Width(80).Height(24), static () => { });
                }

                column = Column(buttons).Node;
                tree.AppendChild(root, column);
            });
            return (scope, column);
        }
        finally
        {
            UiWindow.Current = null;
        }
    }

    private static double Median(double[] values)
    {
        Array.Sort(values);
        return values[values.Length / 2];
    }
}
