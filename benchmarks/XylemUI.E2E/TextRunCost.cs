using System.Diagnostics;
using System.Runtime.InteropServices;
using XylemUI.Platform.Windows;
using XylemUI.Primitives;
using XylemUI.Text;
using XylemUI.Text.LineBreak;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.E2E;

// The costs of a text field's text runs (row P02g2, design §4.4.1, "The shape P02g2 adds"): a field of many lines, 300 wide and 10
// lines high, holding 10,000 lines (or --lines N) of 40 characters, focused, with DirectWrite's fonts and no GPU, the caret's blink off.
// The tree is a hidden window's (never shown), whose UIA provider is AccessKit's adapter, made by the WM_GETOBJECT UIA sends first, as
// in A11yCost; no UIA client listens, so AccessKit raises no event. With --a11y-tree, the tree alone, handed to no adapter, which tells
// the tree's own work from AccessKit's.
// With --mixed, each line has two Hebrew words and a number among the English ones (as many characters), so that it is laid and given
// to assistive technology in parts of both directions.
//
// Figures:
// - first_us: the making of the whole tree, once a process.
// - caret, character, enter, scroll: the accessibility stage after the caret moves by one character; after "x" is typed in the middle
//   line; after Enter there; and after the field scrolls by one line. The Backspace after a character and after an Enter, and its frame,
//   are not timed. *_us_p50, *_us_mean, and *_us_max of 101 (or --samples N, an odd number, for a long text, whose every edit lays the
//   whole of it out) after 10 unmeasured; *_bytes, the managed bytes the stage allocates in all of them; *_nodes, the nodes the last update handed AccessKit (0 with --a11y-tree); *_layout_us_p50, the layout pass before the
//   stage, for comparison.
//   With --no-edits, the character, the Enter, and the parts of the layout below are left out: each lays the whole text out.
//   With --character-only, the character alone is timed, and its samples are written in their order (character_samples).
//   With --native-padding N, N bytes of native memory are allocated, and kept, before the tree is made, which moves what AccessKit
//   allocates after them: a time that changes with N comes from where the memory is, not from the work (Issue #2291).
// - first_gc_us, first_gcs, first_bytes: the pauses and the number of the collections, and the bytes allocated, in first_us.
// - first_full_gcs: how many of those collections are of generation 2.
// - setup_us, setup_gcs, setup_full_gcs, setup_gc_us, setup_bytes: the same for what comes before: the field made, laid out, and drawn in
//   two frames. The arrays of both decide together when a collection starts, so one that leaves the setup can show up in first_us.
// - text_font_matches: the calls to the font provider that text_fonts makes.
// - text_fonts, text_shape, text_widths, text_wrap, text_lay: the parts of the layout of the field's whole text, which each edit does
//   again (LayoutEngine.Text.cs), each called alone on that text after the steps: the split into fonts, the shaping, the widest word and
//   line, the lines at the field's width, and the lines' glyphs. *_us_p50 of as many samples.
internal static class TextRunCost
{
    private const int Warm = 10;

    // UIA's object id of the provider of a window's root (UiaRootObjectId, UIAutomationCoreApi.h).
    private const int UiaRootObjectId = -25;

    public static int Run(int lines, int samples, bool treeOnly, bool edits, bool characterOnly, int nativePadding, bool mixed)
    {
        UiThread.Initialize();
        _ = Stopwatch.GetTimestamp();
        using var report = new Report("textruns");
        report.Text("accesskit", treeOnly ? "no" : "yes");
        report.Number("lines", lines);
        report.Number("mixed", mixed ? 1 : 0);
        report.Number("samples", samples);

        using var fonts = new DirectWriteFontProvider();
        var tree = new UiTree(new TextContext(fonts));
        tree.SetTextEditing(TextEditingSettings.Default with { CaretBlink = null });
        NodeHandle root = tree.CreateNode(new LayoutStyle());
        using var atlas = new GlyphAtlas(static () => new DirectWriteGlyphRasterizer());
        var frames = new WindowFrames(tree, root, new NoTarget(), atlas, new NoScheduler(), default);
        var input = new WindowInput(tree, frames, new NoPlatform());
        string words = mixed ? "the \u05E9\u05D5\u05E2\u05DC brown 12 \u05DB\u05DC\u05D1\u05D9\u05DD jump" : "the quick brown fox jumps ok";
        Signal<string> text = Signal.Create(string.Join('\n', Enumerable.Range(0, lines).Select(i => $"line {i:D5}: {words}")));
        NodeHandle field = default;
        var setup = Mark.Now();
        UiWindow.Current = tree.MainWindow;
        ScopeHandle scope;
        try
        {
            scope = Scope.Create(() =>
            {
                Element view = Localization.Provide(Signal.Create(CldrLocales.En), () =>
                    Primitive.TextField(text, new TextFieldOptions { Multiline = true, MaxLines = 10 }).Width(300)
                );
                field = view.Node;
                tree.AppendChild(root, field);
            });
        }
        finally
        {
            UiWindow.Current = null;
        }

        input.SetActive(true);
        frames.Resize(new Size(800, 600), 1);
        frames.RunFrame();
        if (!tree.MainWindow.Focus.Focus(field))
        {
            throw new InvalidOperationException("The text field did not take the focus.");
        }

        tree.TextInputClientOf(field)!.Select(TextSelection.Collapsed((lines / 2 * 41) + 10));
        frames.RunFrame();

        setup.Write(report, "setup");
        using Win32Window? window = treeOnly ? null : new Win32Window("textruns", 800, 600);
        using Win32Accessibility? provider = window is null ? null : new Win32Accessibility(window, tree.MainWindow);
        report.Number("native_padding", nativePadding);
        unsafe
        {
            _ = nativePadding > 0 ? NativeMemory.AllocZeroed((nuint)nativePadding) : null;
        }

        var first = Mark.Now();
        if (window is null)
        {
            tree.MainWindow.Accessibility.Start();
        }
        else
        {
            window.Accessibility = provider;
            _ = TerraFX.Interop.Windows.Windows.SendMessageW(window.Hwnd, TerraFX.Interop.Windows.WM.WM_GETOBJECT, 0, UiaRootObjectId);
        }

        first.Write(report, "first");
        if (!tree.MainWindow.AccessibilityActive)
        {
            throw new InvalidOperationException("The window's WM_GETOBJECT did not make the accessibility tree.");
        }

        frames.RunFrame();
        TimeSpan now = TimeSpan.FromSeconds(1);

        // A second between inputs, so that no two edits are one group of the undo.
        TimeSpan Next() => now += TimeSpan.FromSeconds(1);
        void Press(Key key)
        {
            _ = input.Handle(new KeyInput(KeyEventKind.Down, key, PhysicalKey.None, default, KeyModifiers.None, false, Next()));
            _ = input.Handle(new KeyInput(KeyEventKind.Up, key, PhysicalKey.None, default, KeyModifiers.None, false, Next()));
        }

        // Runs one step and its stages after the unmeasured ones; `undo` and its frame follow each, untimed.
        void Measure(string name, Action<int> step, Action? undo)
        {
            var stage = new double[samples];
            var layout = new double[samples];
            long bytes = 0;
            for (int i = -Warm; i < samples; i++)
            {
                step(i + Warm);
                long t0 = Stopwatch.GetTimestamp();
                LayoutEngine.RunLayoutPass(tree);
                long t1 = Stopwatch.GetTimestamp();
                long before = GC.GetAllocatedBytesForCurrentThread();
                long t2 = Stopwatch.GetTimestamp();
                tree.MainWindow.Accessibility.Update();
                long t3 = Stopwatch.GetTimestamp();
                long after = GC.GetAllocatedBytesForCurrentThread();
                if (i >= 0)
                {
                    layout[i] = Stopwatch.GetElapsedTime(t0, t1).TotalMicroseconds;
                    stage[i] = Stopwatch.GetElapsedTime(t2, t3).TotalMicroseconds;
                    bytes += after - before;
                }

                if (i == samples - 1)
                {
                    report.Number(name + "_nodes", provider?.LastUpdateNodes ?? 0);
                }

                frames.RunFrame();
                if (undo is not null)
                {
                    undo();
                    frames.RunFrame();
                }
            }

            double mean = stage.Average();
            if (characterOnly)
            {
                report.Values(name + "_samples", stage);
            }

            Array.Sort(stage);
            Array.Sort(layout);
            report.Number(name + "_us_p50", stage[samples / 2]);
            report.Number(name + "_us_mean", mean);
            report.Number(name + "_us_max", stage[^1]);
            report.Number(name + "_bytes", bytes);
            report.Number(name + "_layout_us_p50", layout[samples / 2]);
        }

        if (characterOnly)
        {
            MeasureCharacter();
            Scope.Dispose(scope);
            return 0;
        }

        ScrollState scroll = tree.ScrollStateOf(field)!;
        float line = scroll.MaxOffsetValue.Y / Math.Max(1, lines - 10);
        Measure("scroll", i => scroll.ScrollTo(new System.Numerics.Vector2(0, (5 + (i % 80)) * line)), null);
        Measure("caret", i => Press(i % 10 < 5 ? Key.Right : Key.Left), null);
        if (!edits)
        {
            Scope.Dispose(scope);
            return 0;
        }

        MeasureCharacter();
        Measure("enter", i => Press(Key.Enter), () => Press(Key.Back));
        MeasureLayout(report, tree, fonts, field, samples);
        Scope.Dispose(scope);
        return 0;

        void MeasureCharacter() => Measure("character", _ => input.Handle(new TextInput("x", Next())), () => Press(Key.Back));
    }

    // The parts of the layout that a changed text needs, as LayoutEngine.Text.cs does them for a leaf of one style.
    private static void MeasureLayout(Report report, UiTree tree, IFontProvider fonts, NodeHandle field, int samples)
    {
        TextLeaf leaf = tree.Nodes.GetRef(tree.TextInputClientOf(field)!.ShownText).Text!;
        TextStyleKey style = leaf.Style;
        using var shaper = new TextShaper();
        var breaker = new LineBreaker();
        var runs = new List<FontRun>();
        var styles = new List<RunStyle>();
        var shaped = new ShapingResult();
        var lines = new LineBreakResult();
        var laid = new LineLayoutResult();
        string[] names = ["text_fonts", "text_shape", "text_widths", "text_wrap", "text_lay"];
        double[][] times = [.. names.Select(_ => new double[samples])];
        for (int i = -1; i < samples; i++)
        {
            runs.Clear();
            styles.Clear();
            long t0 = Stopwatch.GetTimestamp();
            FontFallback.SplitRange(fonts, leaf.Text, 0, leaf.Length, style.Language, style.Font, runs);
            long t1 = Stopwatch.GetTimestamp();
            styles.AddRange(Enumerable.Repeat(new RunStyle(style.Size, style.Language, 0, null), runs.Count));
            long t2 = Stopwatch.GetTimestamp();
            shaped.Shape(leaf.Text, CollectionsMarshal.AsSpan(runs), CollectionsMarshal.AsSpan(styles), shaper, breaker);
            long t3 = Stopwatch.GetTimestamp();
            _ = shaped.IntrinsicWidths(shaper);
            long t4 = Stopwatch.GetTimestamp();
            shaped.Wrap(300, shaper, lines);
            long t5 = Stopwatch.GetTimestamp();
            shaped.Lay(lines, shaper, laid);
            long t6 = Stopwatch.GetTimestamp();
            if (i >= 0)
            {
                (times[0][i], times[1][i], times[2][i], times[3][i], times[4][i]) = (Us(t0, t1), Us(t2, t3), Us(t3, t4), Us(t4, t5), Us(t5, t6));
            }
        }

        // How often the split asks the font provider: SplitRange's own loop, counted.
        int matches = 0;
        for (int at = 0; at < leaf.Length; matches++)
        {
            at += FontFallback.ResolveWithFallback(fonts, leaf.Text, at, style.Language, style.Font).Length;
        }

        report.Number("text_font_matches", matches);
        for (int part = 0; part < names.Length; part++)
        {
            Array.Sort(times[part]);
            report.Number(names[part] + "_us_p50", times[part][samples / 2]);
        }

        static double Us(long from, long to) => Stopwatch.GetElapsedTime(from, to).TotalMicroseconds;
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

    // A moment that a span is counted from: its time, the collections and their pauses, and the bytes of this thread.
    private readonly record struct Mark(long Bytes, int Collections, int Full, TimeSpan Pause, long Started)
    {
        public static Mark Now() =>
            new(
                GC.GetAllocatedBytesForCurrentThread(),
                GC.CollectionCount(0),
                GC.CollectionCount(2),
                GC.GetTotalPauseDuration(),
                Stopwatch.GetTimestamp()
            );

        public void Write(Report report, string name)
        {
            TimeSpan taken = Stopwatch.GetElapsedTime(Started);
            report.Number(name + "_us", taken.TotalMicroseconds);
            report.Number(name + "_gc_us", (GC.GetTotalPauseDuration() - Pause).TotalMicroseconds);
            report.Number(name + "_gcs", GC.CollectionCount(0) - Collections);
            report.Number(name + "_full_gcs", GC.CollectionCount(2) - Full);
            report.Number(name + "_bytes", GC.GetAllocatedBytesForCurrentThread() - Bytes);
        }
    }
}
