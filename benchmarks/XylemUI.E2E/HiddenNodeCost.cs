using System.Diagnostics;
using XylemUI.Platform.Windows;
using XylemUI.Primitives;
using XylemUI.Text;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.E2E;

// The accessibility stage of a frame that hides or shows a box with the tree made (Issue #1279, design §4.4.1, "A hidden node"), with
// no window and no GPU: a root of 800 x 600 holding a button "b0" and a box that holds, by the kind, 1 button, 100 buttons, a heading
// with a side object and a relation, or a text field. Each frame sets the box's visibility, Hidden on an even frame and Visible on
// an odd one, runs the layout pass, and then the accessibility update, which is timed and whose bytes are counted. 2,000 frames
// for each kind after 200 unmeasured.
internal static class HiddenNodeCost
{
    private const int Frames = 2_000;
    private const int Warm = 200;

    public static int Run()
    {
        UiThread.Initialize();
        using var report = new Report("a11y-hide-show");
        using var fonts = new DirectWriteFontProvider();
        foreach (string kind in new[] { "button", "buttons_100", "side_object", "text_field" })
        {
            var tree = new UiTree(new TextContext(fonts));
            NodeHandle root = tree.CreateNode(new LayoutStyle());
            NodeHandle box = default;
            UiWindow.Current = tree.MainWindow;
            ScopeHandle scope;
            try
            {
                scope = Scope.Create(() =>
                {
                    Element title = Elements.Text("Title");
                    Element hidden = kind switch
                    {
                        "button" => Primitive.Button("x", static () => { }),
                        "buttons_100" => Elements.Column([.. Enumerable.Range(0, 100).Select(i => Primitive.Button($"x{i}", static () => { }))]),
                        "side_object" => Elements.Column(
                            title,
                            Elements
                                .Box()
                                .Width(20)
                                .Height(20)
                                .Accessible(
                                    new AccessibilityInfo
                                    {
                                        Role = SemanticsRole.Heading,
                                        Name = "h",
                                        Level = 2,
                                        Live = SemanticsLive.Polite,
                                    }
                                )
                                .LabelledBy(title)
                        ),
                        _ => Primitive.TextField(Signal.Create("hello world")).Width(200),
                    };
                    Element holder = Elements.Box(hidden);
                    box = holder.Node;
                    tree.AppendChild(root, Elements.Column(Primitive.Button("b0", static () => { }), holder).Node);
                });
            }
            finally
            {
                UiWindow.Current = null;
            }

            Invalidation.NotifyWindowResized(tree, root, new Size(800, 600));
            LayoutEngine.RunLayoutPass(tree);
            tree.MainWindow.Accessibility.Start();
            var hide = new List<double>();
            var show = new List<double>();
            long bytes = 0;
            for (int i = -Warm; i < Frames; i++)
            {
                bool hiding = (i & 1) == 0;
                tree.SetVisibility(box, hiding ? Visibility.Hidden : Visibility.Visible);
                LayoutEngine.RunLayoutPass(tree);
                long allocated = GC.GetAllocatedBytesForCurrentThread();
                long start = Stopwatch.GetTimestamp();
                tree.MainWindow.Accessibility.Update();
                double us = Stopwatch.GetElapsedTime(start).TotalMicroseconds;
                if (i >= 0)
                {
                    bytes += GC.GetAllocatedBytesForCurrentThread() - allocated;
                    (hiding ? hide : show).Add(us);
                }
            }

            report.Series($"hide_us_{kind}", hide);
            report.Series($"show_us_{kind}", show);
            report.Number($"bytes_per_frame_{kind}", bytes / Frames);
            Scope.Dispose(scope);
        }

        return 0;
    }
}
