using System.Diagnostics;
using XylemUI.Platform.Windows;
using XylemUI.Primitives;
using XylemUI.Text;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.E2E;

// The frames of Tab in a document view (row DV4, design §13.1, "文書の表示", "キーボード", "フォーカスの輪"), in a window of
// 800 x 600 with text and no GPU. Each frame is a down and an up of Tab or of Shift+Tab, in turn, timed in three stages (the input,
// the layout pass, and the rest of the frame, which builds and draws the list) as the median of 31 after 100 to warm up, and its
// bytes counted over 1,000 more. Each input is checked to have moved the focus where the scene expects.
//
// 1. "past": a button, a document of 10,000 paragraphs with no link, and a button: Tab and Shift+Tab between the two buttons, past
//    the document, which is no stop. It runs on a build without the links' focus too, as the side before.
// 2. "in_text": a document of 200 paragraphs whose first is "aa bb cc" with "aa" and "cc" links: Tab and Shift+Tab between the two
//    links of one text, which moves the ring and repaints the text alone.
// 3. "next_text": the same document with the second paragraph a link: Tab and Shift+Tab between "cc" and it, which moves the focus
//    from one text to another.
// 4. "wrapped": a document of 200 paragraphs whose first is a link and whose second is a link of 40 words, the view 200 wide so
//    that it takes many lines: Tab and Shift+Tab between the two, the second drawing a ring on each of its lines.
internal static class DocumentLinkCost
{
    private const int Samples = 31;
    private const int Frames = 1_000;

    public static int Run()
    {
        UiThread.Initialize();
        using var report = new Report("document-links");
        using (var scene = new LinkScene(Past, 800))
        {
            scene.FocusFirstButton();
            scene.Write(report, "past", Expect.Buttons);
        }

        // Link focus: begin (the side before has none of this; its build cuts these lines)
        using (var scene = new LinkScene(static () => DocumentView(Document(second: null)).Height(600), 800))
        {
            scene.Tab();
            scene.Write(report, "in_text", Expect.LinksOfOneText);
        }

        using (var scene = new LinkScene(static () => DocumentView(Document(second: "ee")).Height(600), 800))
        {
            scene.Tab();
            scene.Tab();
            scene.Write(report, "next_text", Expect.TwoTexts);
        }

        using (var scene = new LinkScene(static () => DocumentView(Wrapped()).Height(600), 200))
        {
            scene.Tab();
            report.Number("wrapped_lines", scene.LinesOfSecond());
            scene.Write(report, "wrapped", Expect.TwoTexts);
        }

        // Link focus: end
        return 0;
    }

    private enum Expect
    {
        Buttons,
        LinksOfOneText,
        TwoTexts,
    }

    // A button, a document of 10,000 paragraphs with no link, and a button.
    private static Element Past() =>
        Column(
            Button("before", static () => { }),
            DocumentView(new Document([.. Enumerable.Range(0, 10_000).Select(static i => Plain($"paragraph {i}"))])).Height(400),
            Button("after", static () => { })
        );

    // "aa bb cc" with "aa" and "cc" links, a second paragraph that is a link when it has a text, and 198 paragraphs with none.
    private static Document Document(string? second) =>
        new([
            new ParagraphBlock(
                new InlineText(
                    "aa bb cc",
                    new InlineRun(0, 2, InlineMarks.None, "https://example.com/a"),
                    new InlineRun(6, 2, InlineMarks.None, "https://example.com/c")
                )
            ),
            second is null ? Plain("dd") : Link(second),
            .. Enumerable.Range(2, 198).Select(static i => Plain($"paragraph {i}")),
        ]);

    // A link, a link of 40 words, and 198 paragraphs with none.
    private static Document Wrapped() =>
        new([
            Link("first"),
            Link(string.Join(' ', Enumerable.Repeat("word", 40))),
            .. Enumerable.Range(2, 198).Select(static i => Plain($"paragraph {i}")),
        ]);

    private static ParagraphBlock Plain(string text) => new(new InlineText(text));

    private static ParagraphBlock Link(string text) =>
        new(new InlineText(text, new InlineRun(0, text.Length, InlineMarks.None, "https://example.com/" + text.Length)));

    private static double Median(double[] values)
    {
        double[] sorted = [.. values];
        Array.Sort(sorted);
        return sorted[sorted.Length / 2];
    }

    private sealed class LinkScene : IDisposable
    {
        private readonly DirectWriteFontProvider _fonts = new();
        private readonly GlyphAtlas _atlas = new(static () => new DirectWriteGlyphRasterizer());
        private readonly HeldFrames _scheduler = new();
        private readonly UiTree _tree;
        private readonly WindowFrames _frames;
        private readonly WindowInput _input;
        private readonly ScopeHandle _scope;
        private readonly NodeHandle _root;
        private int _presses;

        public LinkScene(Func<Element> content, float width)
        {
            _tree = new UiTree(new TextContext(_fonts));
            NodeHandle root = _root = _tree.CreateNode(new LayoutStyle());
            _frames = new WindowFrames(_tree, root, new NoTarget(), _atlas, _scheduler, default);
            _input = new WindowInput(_tree, _frames, new NoPlatform());
            UiTree.Current = _tree;
            try
            {
                _scope = Scope.Create(() =>
                    _tree.AppendChild(root, Localization.Provide(Signal.Create(CldrLocales.En), () => Box(content()).Width(width).Height(600)).Node)
                );
            }
            finally
            {
                UiTree.Current = null;
            }

            _input.SetActive(true);
            _frames.Resize(new Size(800, 600), 1);

            // A few frames, so that the document view has made its rows before the first key (a virtual list makes them after a
            // layout).
            for (int i = 0; i < 4; i++)
            {
                LayoutEngine.RunLayoutPass(_tree);
                _frames.RunFrame();
            }
        }

        public void FocusFirstButton()
        {
            Tab();
            if (Text(_tree.MainWindow.Focus.Focused) != "before")
            {
                throw new InvalidOperationException("Tab did not focus the button before the document.");
            }
        }

        // A down and an up of Tab, and a frame.
        public void Tab()
        {
            Press(Key.Tab, KeyModifiers.None);
            LayoutEngine.RunLayoutPass(_tree);
            _frames.RunFrame();
        }

        // Link focus: begin
        // The lines of the second paragraph's text.
        public int LinesOfSecond()
        {
            NodeHandle leaf = Leaf(1);
            LineBreakCache cache = _tree.Nodes.GetRef(leaf).Text!.LineBreaks!;
            return cache[cache.Committed].Layout.Lines.Length;
        }

        // Link focus: end

        // The three stages of Tab and Shift+Tab in turn and their bytes; each frame's focus checked.
        public void Write(Report report, string name, Expect expect)
        {
            for (int i = 0; i < 100; i++)
            {
                _ = TimeOnce(expect);
            }

            var inputs = new double[Samples];
            var layouts = new double[Samples];
            var draws = new double[Samples];
            for (int i = 0; i < Samples; i++)
            {
                (inputs[i], layouts[i], draws[i]) = TimeOnce(expect);
            }

            // The medians first: their sorts allocate the first time, and are not a frame's.
            (double a, double b, double c) = (Median(inputs), Median(layouts), Median(draws));
            long bytes = 0;
            for (int i = 0; i < Frames; i++)
            {
                bool forward = _presses++ % 2 == 0;
                long before = GC.GetAllocatedBytesForCurrentThread();
                Press(Key.Tab, forward ? KeyModifiers.None : KeyModifiers.Shift);
                LayoutEngine.RunLayoutPass(_tree);
                _frames.RunFrame();
                bytes += GC.GetAllocatedBytesForCurrentThread() - before;
                Check(expect, forward);
            }

            report.Number($"{name}_input_us_p50", a);
            report.Number($"{name}_layout_us_p50", b);
            report.Number($"{name}_draw_stage_us_p50", c);
            report.Number($"{name}_frame_us_p50", Median([.. inputs.Select((v, i) => v + layouts[i] + draws[i])]));
            report.Number($"{name}_bytes_per_frame", (double)bytes / Frames);
        }

        public void Dispose()
        {
            Scope.Dispose(_scope);
            _atlas.Dispose();
            _fonts.Dispose();
        }

        private (double Input, double Layout, double Draw) TimeOnce(Expect expect)
        {
            bool forward = _presses++ % 2 == 0;
            long start = Stopwatch.GetTimestamp();
            Press(Key.Tab, forward ? KeyModifiers.None : KeyModifiers.Shift);
            long changed = Stopwatch.GetTimestamp();
            LayoutEngine.RunLayoutPass(_tree);
            long laidOut = Stopwatch.GetTimestamp();
            _frames.RunFrame();
            long drawn = Stopwatch.GetTimestamp();
            Check(expect, forward);
            return (
                Stopwatch.GetElapsedTime(start, changed).TotalMicroseconds,
                Stopwatch.GetElapsedTime(changed, laidOut).TotalMicroseconds,
                Stopwatch.GetElapsedTime(laidOut, drawn).TotalMicroseconds
            );
        }

        // Where a Tab (forward) or a Shift+Tab leaves the focus: the buttons "after" and "before"; the links 1 and 0 of the first
        // text; the second text's link and the first text's last link.
        private void Check(Expect expect, bool forward)
        {
            NodeHandle focused = _tree.MainWindow.Focus.Focused;
            string at = Text(focused);
            bool right = expect switch
            {
                Expect.Buttons => at == (forward ? "after" : "before"),

                // Link focus: begin
                Expect.LinksOfOneText => focused == Leaf(0) && _tree.MainWindow.Focus.FocusedLink == (forward ? 1 : 0),
                Expect.TwoTexts => focused == Leaf(forward ? 1 : 0) && _tree.MainWindow.Focus.FocusedLink == (forward ? 0 : LastLink()),

                // Link focus: end
                _ => false,
            };
            if (!right)
            {
                throw new InvalidOperationException(
                    $"After {(forward ? "Tab" : "Shift+Tab")} the focus is on \"{at}\" (none: {focused.IsNone}, link {_tree.MainWindow.Focus.FocusedLink}, key {_presses}, DEBUG {Dump()}), not where {expect} expects."
                );
            }
        }

        private string Dump()
        {
            var sb = new System.Text.StringBuilder();
            int n = 0;
            void Walk(NodeHandle node, int depth)
            {
                ref UiNode at = ref _tree.Nodes.GetRef(node);
                if (n++ < 60)
                {
                    sb.Append($"|{depth}:{(at.Text is { } t ? "T'" + t.Text.ToString() + "'" + (t.Ranges?.IsLinkStop == true ? "L" : string.Empty) : "n")}{(at.Input is { Focusable: true } ? "F" : string.Empty)} {at.Layout.Rect.Width}x{at.Layout.Rect.Height}");
                }

                for (NodeHandle c = at.FirstChild; !c.IsNone; c = _tree.Nodes.GetRef(c).NextSibling)
                {
                    Walk(c, depth + 1);
                }
            }

            Walk(_root, 0);
            return $"nodes {n} {sb}";
        }

        // Link focus: begin
        private int LastLink() => _tree.Nodes.GetRef(Leaf(0)).Text!.Ranges!.Links.Length - 1;

        // Link focus: end

        // The text leaf of the made paragraph at an index, in the tree's order.
        private NodeHandle Leaf(int index)
        {
            int seen = 0;
            return Find(_root, index, ref seen);
        }

        private NodeHandle Find(NodeHandle node, int index, ref int seen)
        {
            if (_tree.Nodes.GetRef(node).Text is not null && seen++ == index)
            {
                return node;
            }

            for (NodeHandle child = _tree.Nodes.GetRef(node).FirstChild; !child.IsNone; child = _tree.Nodes.GetRef(child).NextSibling)
            {
                if (Find(child, index, ref seen) is { IsNone: false } found)
                {
                    return found;
                }
            }

            return default;
        }

        // The text of a node or of its first text leaf.
        private string Text(NodeHandle node)
        {
            if (node.IsNone || !_tree.Nodes.IsAlive(node))
            {
                return string.Empty;
            }

            if (_tree.Nodes.GetRef(node).Text is { } leaf)
            {
                return leaf.Text.ToString();
            }

            for (NodeHandle child = _tree.Nodes.GetRef(node).FirstChild; !child.IsNone; child = _tree.Nodes.GetRef(child).NextSibling)
            {
                if (Text(child) is { Length: > 0 } text)
                {
                    return text;
                }
            }

            return string.Empty;
        }

        private void Press(Key key, KeyModifiers modifiers)
        {
            _ = _input.Handle(new KeyInput(KeyEventKind.Down, key, PhysicalKey.None, default, modifiers, false, TimeSpan.Zero));
            _ = _input.Handle(new KeyInput(KeyEventKind.Up, key, PhysicalKey.None, default, modifiers, false, TimeSpan.Zero));
        }
    }

    // The scene runs each frame itself.
    private sealed class HeldFrames : IFrameScheduler
    {
        public void RequestFrame(Action callback) { }

        public void CancelFrame() { }
    }

    private sealed class NoTarget : IRenderTarget
    {
        public void Draw(ReadOnlySpan<DisplayList> lists, Color clearColor, GlyphAtlas atlas, TextureCache images) { }

        public PresentResult Present() => PresentResult.Shown;
    }

    private sealed class NoPlatform : IPointerPlatform
    {
        public void Capture() { }

        public void ReleaseCapture() { }

        public void SetCursor(CursorKind cursor) { }

        public int ReadHistory(int pointerId, Span<PointerHistoryPoint> destination) => 0;
    }
}
