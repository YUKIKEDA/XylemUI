using System.Diagnostics;
using XylemUI.Platform.Windows;
using XylemUI.Primitives;
using XylemUI.Text;
using static XylemUI.Elements;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.E2E;

// The costs of a popup that takes no focus (row PP1's first implementation PR, design §7.3, "The three kinds of popup", what to
// measure 1 to 3): 1,000 buttons (Primitive.Button over a text of their number, 96 x 32, with a hovered and a focused look) in 50
// rows of 20, in a window of 1,920 x 1,600 with text by DirectWrite and no GPU. The first button anchors two popups below it with the
// same content of 10 nodes (a column of two texts and a row of three focusable boxes over a text each, with a focused look): one of
// PopupShowMode.Standard and one of PopupShowMode.Transient, opened one at a time.
//
// Figures, each kind under its prefix (standard_, transient_):
// - open: the frame that opens the popup, timed in three stages as the menu scene does: the change (the signal set, whose effect
//   makes the popup's part), the layout pass, and the rest of the frame (the window's list and the popup's built, their glyphs
//   resolved). 31 after 3 unmeasured, each closed after it; the bytes of the three stages of one open, counted around them.
// - close: the frame that closes it, timed and counted the same way (the change, the layout pass, the rest).
// With the popup of Transient open (and, to compare, with no popup open: none_):
// - hover: a frame of the pointer moved between buttons 501 and 502 (input and frame), 31 timed after 100 unmeasured, the bytes of
//   1,000 such frames each counted around its input and frame, the builds of the window's list and of the popup's list in them.
// - focus: a frame of the focus moved between buttons 501 and 502 by Tab and Shift+Tab, timed and counted as the hover's.
// - tab_in / esc_out: from the first button, the frame of Tab into the popup of Transient and of Esc back out of it; f6_in / f6_out:
//   the frame of F6 into it and of F6 back. Each is checked to move the focus, timed and counted as the hover's.
internal static class PopupKindCost
{
    private const int Samples = 31;
    private const int Warmup = 3;
    private const int Frames = 1_000;
    private const int Buttons = 1_000;
    private const int PerRow = 20;

    public static int Run()
    {
        UiThread.Initialize();

        // The clock's first read runs Stopwatch's static constructor: before any counted window (.cursor/rules/bench.mdc).
        _ = Stopwatch.GetTimestamp();
        _ = Stopwatch.Frequency;
        using var report = new Report("popup-kinds");
        using var scene = new PopupKindScene();
        report.Number("buttons", Buttons);
        report.Number("content_nodes", PopupKindScene.ContentNodes);

        foreach (PopupShowMode kind in new[] { PopupShowMode.Standard, PopupShowMode.Transient })
        {
            string prefix = kind == PopupShowMode.Standard ? "standard_" : "transient_";
            var open = new double[3, Samples];
            var close = new double[3, Samples];
            long openBytes = 0;
            long closeBytes = 0;
            for (int i = -Warmup; i < Samples; i++)
            {
                (double c, double l, double d, long ob) = scene.TimeChange(kind, open: true);
                (double cc, double cl, double cd, long cb) = scene.TimeChange(kind, open: false);
                if (i >= 0)
                {
                    (open[0, i], open[1, i], open[2, i]) = (c, l, d);
                    (close[0, i], close[1, i], close[2, i]) = (cc, cl, cd);
                    openBytes = ob;
                    closeBytes = cb;
                }
            }

            report.Number(prefix + "open_change_us_p50", Median(open, 0));
            report.Number(prefix + "open_layout_us_p50", Median(open, 1));
            report.Number(prefix + "open_draw_stage_us_p50", Median(open, 2));
            report.Number(prefix + "open_bytes", openBytes);
            report.Number(prefix + "close_change_us_p50", Median(close, 0));
            report.Number(prefix + "close_layout_us_p50", Median(close, 1));
            report.Number(prefix + "close_draw_stage_us_p50", Median(close, 2));
            report.Number(prefix + "close_bytes", closeBytes);
        }

        Steady(report, scene, "none_");
        scene.Set(PopupShowMode.Transient, true);
        Steady(report, scene, "transient_");
        Frames4(report, "transient_tab_in_", scene.TimeKeys(PopupKindScene.Into.Tab));
        Frames4(report, "transient_esc_out_", scene.TimeKeys(PopupKindScene.Into.Esc));
        Frames4(report, "transient_f6_in_", scene.TimeKeys(PopupKindScene.Into.F6In));
        Frames4(report, "transient_f6_out_", scene.TimeKeys(PopupKindScene.Into.F6Out));
        scene.Set(PopupShowMode.Transient, false);
        return 0;
    }

    private static void Steady(Report report, PopupKindScene scene, string prefix)
    {
        Frames4(report, prefix + "hover_", scene.TimeFrames(scene.Hover));
        Frames4(report, prefix + "focus_", scene.TimeFrames(scene.FocusStep));
    }

    private static void Frames4(Report report, string prefix, (double Us, long Bytes, int MainBuilds, int PopupBuilds) figures)
    {
        report.Number(prefix + "frame_us_p50", figures.Us);
        report.Number(prefix + "bytes", figures.Bytes);
        report.Number(prefix + "window_builds", figures.MainBuilds);
        report.Number(prefix + "popup_builds", figures.PopupBuilds);
    }

    private static double Median(double[,] values, int stage)
    {
        var row = new double[Samples];
        for (int i = 0; i < Samples; i++)
        {
            row[i] = values[stage, i];
        }

        Array.Sort(row);
        return row[Samples / 2];
    }

    private static double Median(double[] values)
    {
        Array.Sort(values);
        return values[values.Length / 2];
    }

    private sealed class PopupKindScene : IDisposable
    {
        private static readonly PaintStyle Look = new() { Background = new Paint(Color.FromRgb(0x336699)) };

        private readonly DirectWriteFontProvider _fonts = new();
        private readonly GlyphAtlas _atlas = new(static () => new DirectWriteGlyphRasterizer());
        private readonly Signal<bool> _standard = Signal.Create(false);
        private readonly Signal<bool> _transient = Signal.Create(false);
        private readonly UiTree _tree;
        private readonly WindowFrames _frames;
        private readonly WindowInput _input;
        private readonly ScopeHandle _scope;
        private readonly Element[] _buttons = new Element[Buttons];
        private int _step;

        public PopupKindScene()
        {
            _tree = new UiTree(new TextContext(_fonts));
            NodeHandle root = _tree.CreateNode(new LayoutStyle());
            _frames = new WindowFrames(_tree, root, new NoTarget(), _atlas, new NoScheduler(), default);
            _input = new WindowInput(_tree, _frames, new NoPlatform());
            UiWindow.Current = _tree.MainWindow;
            try
            {
                _scope = Scope.Create(() =>
                {
                    var rows = new Element[Buttons / PerRow];
                    for (int row = 0; row < rows.Length; row++)
                    {
                        var line = new Element[PerRow];
                        for (int column = 0; column < PerRow; column++)
                        {
                            int index = (row * PerRow) + column;
                            line[column] = _buttons[index] = Primitive
                                .Button(index.ToString("D3", System.Globalization.CultureInfo.InvariantCulture), static () => { })
                                .Width(96)
                                .Height(32)
                                .Hovered(Look)
                                .Focused(Look);
                        }

                        rows[row] = Row(line);
                    }

                    _ = _buttons[0]
                        .Popup(_standard, Content, new PopupOptions())
                        .Popup(_transient, Content, new PopupOptions { ShowMode = PopupShowMode.Transient });
                    _tree.AppendChild(root, Column(rows).Node);
                });
            }
            finally
            {
                UiWindow.Current = null;
            }

            // The window is active, so that the keys move the focus.
            _input.SetActive(true);
            _frames.Resize(new Size(1_920, 1_600), 1);
            _frames.RunFrame();
        }

        // What the keys of TimeKeys do.
        public enum Into
        {
            // Tab from the first button into the popup.
            Tab,

            // Esc from the popup back to the first button.
            Esc,

            // F6 from the first button into the popup.
            F6In,

            // F6 from the popup back to the first button.
            F6Out,
        }

        // The nodes of the popup's content, its root and frame apart.
        public static int ContentNodes => 10;

        public void Set(PopupShowMode kind, bool open)
        {
            (kind == PopupShowMode.Standard ? _standard : _transient).Set(open);
            _frames.RunFrame();
            if (_tree.MainWindow.Popups.Count != (open ? 1 : 0))
            {
                throw new InvalidOperationException("The popup did not open or close.");
            }
        }

        // The microseconds of the signal set, of the layout pass after it, and of the rest of the frame, and the bytes of the three.
        public (double Change, double Layout, double Draw, long Bytes) TimeChange(PopupShowMode kind, bool open)
        {
            Signal<bool> signal = kind == PopupShowMode.Standard ? _standard : _transient;
            long before = GC.GetAllocatedBytesForCurrentThread();
            long start = Stopwatch.GetTimestamp();
            signal.Set(open);
            long changed = Stopwatch.GetTimestamp();
            LayoutEngine.RunLayoutPass(_tree);
            long laidOut = Stopwatch.GetTimestamp();
            _frames.RunFrame();
            long end = Stopwatch.GetTimestamp();
            long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
            if (_tree.MainWindow.Popups.Count != (open ? 1 : 0))
            {
                throw new InvalidOperationException("The popup did not open or close.");
            }

            return (Us(start, changed), Us(changed, laidOut), Us(laidOut, end), bytes);
        }

        // A frame of the pointer moved to the next of buttons 501 and 502.
        public void Hover()
        {
            Element target = _buttons[501 + (_step++ & 1)];
            (int x, int y) = Center(target);
            _input.Handle(
                new PointerInput(
                    PointerInputKind.Move,
                    x,
                    y,
                    PointerButton.None,
                    PointerButtons.None,
                    KeyModifiers.None,
                    0,
                    TimeSpan.Zero,
                    PointerType.Mouse
                )
            );
            _frames.RunFrame();
            if ((_tree.Nodes.GetRef(target.Node).Pseudo & PseudoState.Hovered) == 0)
            {
                throw new InvalidOperationException("The button did not take the hover.");
            }
        }

        // A frame of the focus moved to the next of buttons 501 and 502 by Tab or Shift+Tab.
        public void FocusStep()
        {
            if (_tree.MainWindow.Focus.Focused != _buttons[501].Node && _tree.MainWindow.Focus.Focused != _buttons[502].Node)
            {
                _ = _tree.MainWindow.Focus.Focus(_buttons[501].Node);
                _frames.RunFrame();
            }

            bool back = _tree.MainWindow.Focus.Focused == _buttons[502].Node;
            Press(Key.Tab, back ? KeyModifiers.Shift : KeyModifiers.None);
            _frames.RunFrame();
            if (_tree.MainWindow.Focus.Focused != _buttons[back ? 501 : 502].Node)
            {
                throw new InvalidOperationException("Tab did not move the focus to the next button.");
            }
        }

        // The median microseconds of a frame, the bytes of 1,000 such frames each counted around its frame, and the builds of the
        // window's list and of the popups' lists in them; after 100 unmeasured.
        public (double Us, long Bytes, int MainBuilds, int PopupBuilds) TimeFrames(Action frame)
        {
            for (int i = 0; i < 100; i++)
            {
                frame();
            }

            var times = new double[Samples];
            for (int i = 0; i < Samples; i++)
            {
                long start = Stopwatch.GetTimestamp();
                frame();
                times[i] = Stopwatch.GetElapsedTime(start).TotalMicroseconds;
            }

            double median = Median(times);
            int mainBuilds = _frames.MainBuilds;
            int builds = _frames.Builds;
            long bytes = 0;
            for (int i = 0; i < Frames; i++)
            {
                long before = GC.GetAllocatedBytesForCurrentThread();
                frame();
                bytes += GC.GetAllocatedBytesForCurrentThread() - before;
            }

            int main = _frames.MainBuilds - mainBuilds;
            return (median, bytes, main, _frames.Builds - builds - main);
        }

        // The frames of one way into the popup of Transient or out of it, each set up untimed: timed and counted as TimeFrames.
        public (double Us, long Bytes, int MainBuilds, int PopupBuilds) TimeKeys(Into into)
        {
            void Frame()
            {
                bool inside = into is Into.Esc or Into.F6Out;
                NodeHandle anchor = _buttons[0].Node;
                bool focusInside = _tree.MainWindow.Focus.Focused != anchor;
                if (focusInside != inside)
                {
                    // Set up untimed: the focus where the key starts from.
                    if (inside)
                    {
                        Press(Key.F6, KeyModifiers.None);
                    }
                    else
                    {
                        _ = _tree.MainWindow.Focus.Focus(anchor);
                    }

                    _frames.RunFrame();
                }
            }

            void Timed()
            {
                Press(
                    into switch
                    {
                        Into.Tab => Key.Tab,
                        Into.Esc => Key.Escape,
                        _ => Key.F6,
                    },
                    KeyModifiers.None
                );
                _frames.RunFrame();
                bool inPopup = _tree.MainWindow.Popups.PopupContaining(_tree.MainWindow.Focus.Focused) is not null;
                if (inPopup != (into is Into.Tab or Into.F6In))
                {
                    throw new InvalidOperationException("The key did not move the focus into the popup or out of it.");
                }
            }

            for (int i = 0; i < 100; i++)
            {
                Frame();
                Timed();
            }

            var times = new double[Samples];
            for (int i = 0; i < Samples; i++)
            {
                Frame();
                long start = Stopwatch.GetTimestamp();
                Timed();
                times[i] = Stopwatch.GetElapsedTime(start).TotalMicroseconds;
            }

            double median = Median(times);
            int mainBuilds = _frames.MainBuilds;
            int builds = _frames.Builds;
            int setupMain = 0;
            int setupBuilds = 0;
            long bytes = 0;
            for (int i = 0; i < Frames; i++)
            {
                int m = _frames.MainBuilds;
                int b = _frames.Builds;
                Frame();
                setupMain += _frames.MainBuilds - m;
                setupBuilds += _frames.Builds - b;
                long before = GC.GetAllocatedBytesForCurrentThread();
                Timed();
                bytes += GC.GetAllocatedBytesForCurrentThread() - before;
            }

            int main = _frames.MainBuilds - mainBuilds - setupMain;
            return (median, bytes, main, _frames.Builds - builds - setupBuilds - main);
        }

        public void Dispose()
        {
            Scope.Dispose(_scope);
            _atlas.Dispose();
            _fonts.Dispose();
        }

        private static double Us(long from, long to) => Stopwatch.GetElapsedTime(from, to).TotalMicroseconds;

        // The popup's content: 10 nodes, three of them focusable.
        private static Element Content() =>
            Column(Elements.Text("Saved"), Elements.Text("The file was saved."), Row(Button("Open"), Button("Undo"), Button("Close")));

        private static Element Button(string label) => Box(Elements.Text(label)).Focusable().Focused(Look);

        private (int X, int Y) Center(Element element)
        {
            Rect rect = _tree.GetRect(element.Node);
            float x = rect.X + (rect.Width / 2);
            float y = rect.Y + (rect.Height / 2);
            for (NodeHandle parent = _tree.Nodes.GetRef(element.Node).Parent; !parent.IsNone; parent = _tree.Nodes.GetRef(parent).Parent)
            {
                Rect box = _tree.GetRect(parent);
                x += box.X;
                y += box.Y;
            }

            return ((int)x, (int)y);
        }

        private void Press(Key key, KeyModifiers modifiers)
        {
            PhysicalKey physical = key switch
            {
                Key.Tab => PhysicalKey.Tab,
                Key.Escape => PhysicalKey.Escape,
                _ => PhysicalKey.F6,
            };
            _ = _input.Handle(new KeyInput(KeyEventKind.Down, key, physical, default, modifiers, false, TimeSpan.Zero));
            _ = _input.Handle(new KeyInput(KeyEventKind.Up, key, physical, default, modifiers, false, TimeSpan.Zero));
        }
    }

    private sealed class NoTarget : IRenderTarget
    {
        public void Draw(ReadOnlySpan<DisplayList> lists, Color clearColor, GlyphAtlas atlas, TextureCache images) { }

        public PresentResult Present() => PresentResult.Shown;
    }

    private sealed class NoScheduler : IFrameScheduler
    {
        public void RequestFrame(Action callback) { }

        public void CancelFrame() { }
    }

    private sealed class NoPlatform : IPointerPlatform
    {
        public void Capture() { }

        public void ReleaseCapture() { }

        public void SetCursor(CursorKind cursor) { }

        public int ReadHistory(int pointerId, Span<PointerHistoryPoint> destination) => 0;
    }
}
