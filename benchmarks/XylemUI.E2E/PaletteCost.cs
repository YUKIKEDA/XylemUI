using System.Diagnostics;
using XylemUI.Platform.Windows;
using XylemUI.Primitives;
using XylemUI.Text;
using XylemUI.Theme.Fluent;
using static XylemUI.Elements;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.E2E;

// The costs of the command palette (row B8, design §13.1, "The command palette"): a window of 1,280 x 800, with text by DirectWrite and
// no GPU, the caret's blink off, motions reduced, and a focused box that takes 500 registered actions (8 namespaces x 8 verbs x 8 nouns
// less the last 12), each with a title that is not its English name ("Close file in the editor" for "editor: close file"), so that a
// keystroke searches 1,000 texts. The palette lists those 500 alone. In the scene palette_ its field is 32 high, and each row a box 32
// high over the title, with a selected look, whose highlight reads the matched positions as an app's does; in fluent_ it is
// Fluent.CommandPalette, in the light theme; in plain_ the window holds a field alone, focused.
//
// Figures, each sample the input's delivery (the search, the sort, and the rows' signals are in it) and the frame it asks for, timed in
// three stages (*_input_us_p50, *_layout_us_p50, *_draw_us_p50) after 20 unmeasured, of 400 samples, with the 95th percentile and the
// longest of the sums; *_bytes are the bytes of 1,000 such samples, each counted around its delivery and frame. Read once, in scenes of their own, since the
// counters and the accessibility tree add their upkeep to each frame: *_matches, the actions listed after the input; *_layouts, the nodes
// the layout algorithm runs for; and in palette_ *_rows_made and *_titles_written, the rows made and the titles written into rows:
// - type_first: "e" typed in the empty field; type_more: "o" after "cl"; type_word: "f" after "close "; type_none: "z" after "close",
//   which no action matches. An untimed Backspace follows each.
// - erase_last: the Backspace back to the empty field, every action listed again.
// - down / up, end / home: the keys that move the selection (Ctrl+End and Ctrl+Home for the last two), in the empty field.
// - open / close: from the closed palette (palette_ and fluent_), the frame that opens it (every action made, asked for a handler, titled, and sorted) and the
//   frame of Esc. 31 after 3 unmeasured; *_first are of the first open of the process.
internal static class PaletteCost
{
    private const int Actions = 500;
    private const int Samples = 400;
    private const int Warm = 20;
    private const int Frames = 1_000;
    private const int Pairs = 31;
    private const int PairWarm = 3;

    public static int Run()
    {
        UiThread.Initialize();

        // The clock's first read runs Stopwatch's static constructor: before any counted window (.cursor/rules/bench.mdc).
        _ = Stopwatch.GetTimestamp();
        _ = Stopwatch.Frequency;
        BenchActions.Register(Actions);
        using var report = new Report("palette");
        report.Number("actions", Actions);
        foreach ((Kind kind, string prefix) in new[] { (Kind.Primitive, "palette_"), (Kind.Fluent, "fluent_") })
        {
            using var scene = new PaletteScene(kind);
            OpenClose(report, scene, prefix);
            scene.Open();
            Keystrokes(report, scene, prefix);
            Moves(report, scene, prefix);
        }

        using (var scene = new PaletteScene(Kind.Plain))
        {
            Keystrokes(report, scene, "plain_");
        }

        foreach ((Kind kind, string prefix) in new[] { (Kind.Primitive, "palette_"), (Kind.Fluent, "fluent_") })
        {
            using var scene = new PaletteScene(kind, counts: true);
            Counts(report, scene, prefix);
        }

        return 0;
    }

    // What an input makes the engine do, in a scene whose counters no timed scene has: no clock is read, so the load of the machine
    // changes nothing.
    private static void Counts(Report report, PaletteScene scene, string prefix)
    {
        Write("open", scene.OpenIt);
        report.Number(prefix + "open_matches", scene.Matches());
        foreach (
            (string name, string before, string typed) in new[]
            {
                ("type_first", string.Empty, "e"),
                ("type_more", "cl", "o"),
                ("type_word", "close ", "f"),
                ("type_none", "close", "z"),
            }
        )
        {
            scene.TypeAll(before);
            Write(name, () => scene.Type(typed));
            report.Number(prefix + name + "_matches", scene.Matches());
        }

        scene.TypeAll("e");
        Write("erase_last", scene.Back);
        Write("down", () => scene.Press(Key.Down));
        Write("end", () => scene.Press(Key.End, KeyModifiers.Control));

        void Write(string name, Action deliver)
        {
            (int layouts, int rows, int titles) = scene.Count(deliver);
            report.Number(prefix + name + "_layouts", layouts);
            if (prefix == "palette_")
            {
                report.Number(prefix + name + "_rows_made", rows);
                report.Number(prefix + name + "_titles_written", titles);
            }
        }
    }

    private static void Keystrokes(Report report, PaletteScene scene, string prefix)
    {
        Write(report, scene, prefix + "type_first", string.Empty, "e");
        Write(report, scene, prefix + "type_more", "cl", "o");
        Write(report, scene, prefix + "type_word", "close ", "f");
        Write(report, scene, prefix + "type_none", "close", "z");
        scene.TypeAll(string.Empty);
        Write(report, prefix + "erase_last", scene.Time(scene.Back, () => scene.Type("e"), undoFirst: true));
    }

    private static void Write(Report report, PaletteScene scene, string name, string before, string typed)
    {
        scene.TypeAll(before);
        Write(report, name, scene.Time(() => scene.Type(typed), scene.Back));
    }

    private static void Moves(Report report, PaletteScene scene, string prefix)
    {
        scene.TypeAll(string.Empty);
        Action down = () => scene.Press(Key.Down);
        Action up = () => scene.Press(Key.Up);
        Action end = () => scene.Press(Key.End, KeyModifiers.Control);
        Action home = () => scene.Press(Key.Home, KeyModifiers.Control);
        Write(report, prefix + "down", scene.Time(down, up));
        Write(report, prefix + "up", scene.Time(up, down, undoFirst: true));
        Write(report, prefix + "end", scene.Time(end, home));
        Write(report, prefix + "home", scene.Time(home, end, undoFirst: true));
    }

    private static void OpenClose(Report report, PaletteScene scene, string prefix)
    {
        var open = new List<Sample>();
        var close = new List<Sample>();
        for (int i = -PairWarm; i < Pairs; i++)
        {
            Sample opened = scene.Stages(scene.OpenIt);
            scene.RequireOpen(true);
            Sample closed = scene.Stages(() => scene.Press(Key.Escape));
            scene.RequireOpen(false);
            if (i == -PairWarm)
            {
                report.Number(prefix + "open_first_us", opened.Total);
                report.Number(prefix + "open_first_bytes", opened.Bytes);
            }

            if (i >= 0)
            {
                open.Add(opened);
                close.Add(closed);
            }
        }

        WriteStages(report, prefix + "open", open);
        report.Number(prefix + "open_bytes", open[^1].Bytes);
        WriteStages(report, prefix + "close", close);
        report.Number(prefix + "close_bytes", close[^1].Bytes);
    }

    private static void Write(Report report, string name, (List<Sample> Samples, long Bytes) timed)
    {
        WriteStages(report, name, timed.Samples);
        report.Number(name + "_bytes", timed.Bytes);
    }

    private static void WriteStages(Report report, string name, List<Sample> samples)
    {
        double[] total = Sorted(samples, static s => s.Total);
        report.Number(name + "_us_p50", total[total.Length / 2]);
        report.Number(name + "_us_p95", total[total.Length * 95 / 100]);
        report.Number(name + "_us_max", total[^1]);
        report.Number(name + "_input_us_p50", Sorted(samples, static s => s.Input)[samples.Count / 2]);
        report.Number(name + "_layout_us_p50", Sorted(samples, static s => s.Layout)[samples.Count / 2]);
        report.Number(name + "_draw_us_p50", Sorted(samples, static s => s.Draw)[samples.Count / 2]);
    }

    private static double[] Sorted(List<Sample> samples, Func<Sample, double> value)
    {
        double[] values = [.. samples.Select(value)];
        Array.Sort(values);
        return values;
    }

    // What the window holds: a field alone, a palette with looks of its own, or the Fluent palette.
    private enum Kind
    {
        Plain,
        Primitive,
        Fluent,
    }

    // The microseconds of a delivery, of the layout pass after it, and of the rest of its frame, and the bytes of the three.
    private readonly struct Sample(double input, double layout, double draw, long bytes)
    {
        public double Input => input;

        public double Layout => layout;

        public double Draw => draw;

        public double Total => input + layout + draw;

        public long Bytes => bytes;
    }

    private sealed class PaletteScene : IDisposable
    {
        private static readonly PaintStyle Look = new() { Background = new Paint(Color.FromRgb(0x336699)) };

        private readonly DirectWriteFontProvider _fonts = new();
        private readonly GlyphAtlas _atlas = new(static () => new DirectWriteGlyphRasterizer());
        private readonly TextContext _context;
        private readonly UiTree _tree;
        private readonly WindowFrames _frames;
        private readonly WindowInput _input;
        private readonly ScopeHandle _scope;
        private readonly Signal<bool> _open = Signal.Create(false);
        private readonly NodeHandle _target;
        private readonly bool _counts;
        private TimeSpan _now = TimeSpan.FromSeconds(1);
        private int _typed;
        private int _highlighted;
        private int _layouts;
        private int _rowsMade;
        private int _titles;

        public PaletteScene(Kind kind, bool counts = false)
        {
            _counts = counts;
            _context = new TextContext(_fonts);
            _tree = new UiTree(_context);
            _tree.SetTextEditing(TextEditingSettings.Default with { CaretBlink = null });
            _tree.MainWindow.Animations.ReduceMotion = true;
            NodeHandle root = _tree.CreateNode(new LayoutStyle());
            _frames = new WindowFrames(_tree, root, new NoTarget(), _atlas, new NoScheduler(), default);
            _input = new WindowInput(_tree, _frames, new NoPlatform());
            Element target = default;
            UiWindow.Current = _tree.MainWindow;
            try
            {
                _scope = Scope.Create(() =>
                {
                    Func<Element> view = () =>
                    {
                        if (kind == Kind.Plain)
                        {
                            target = Primitive.TextField(Signal.Create(string.Empty)).Height(32);
                            return Column(target);
                        }

                        target = Box()
                            .Height(40)
                            .Focusable()
                            .OnActionsOf<BenchAction>(static (in ActionEvent<BenchAction> _) => { }, static _ => true);
                        return Column(
                            target,
                            kind == Kind.Fluent ? Fluent.CommandPalette(_open, Hidden()) : Primitive.CommandPalette(_open, Looks())
                        );
                    };
                    Signal<FluentTheme> theme = Signal.Create(FluentTheme.Create(ThemeVariant.Light, Density.Standard, null));
                    Element Themed() => FluentTheme.Current.Provide(theme, view);
                    _tree.AppendChild(root, Localization.Provide(Signal.Create(CldrLocales.En), Themed).Node);
                });
            }
            finally
            {
                UiWindow.Current = null;
            }

            _target = target.Node;
            _input.SetActive(true);
            _frames.Resize(new Size(1_280, 800), 1);
            _frames.RunFrame();
            if (!_tree.MainWindow.Focus.Focus(_target))
            {
                throw new InvalidOperationException("The node did not take the focus.");
            }

            _frames.RunFrame();
        }

        public void OpenIt() => _open.Set(true);

        public void Open()
        {
            OpenIt();
            _frames.RunFrame();
            RequireOpen(true);
        }

        public void RequireOpen(bool open)
        {
            if (_open.Get() != open || _tree.MainWindow.Popups.Count > 0 != open)
            {
                throw new InvalidOperationException(open ? "The palette did not open." : "Esc did not close the palette.");
            }
        }

        // Makes the field's text the given one, a character at a time, each with its frame.
        public void TypeAll(string text)
        {
            while (_typed > 0)
            {
                Back();
                _frames.RunFrame();
            }

            foreach (char c in text)
            {
                Type(c.ToString());
                _frames.RunFrame();
            }
        }

        // Delivers a character typed at the caret.
        public void Type(string text)
        {
            _ = _input.Handle(new TextInput(text, Next()));
            _typed += text.Length;
        }

        // Delivers a Backspace, down and up.
        public void Back()
        {
            Press(Key.Back);
            _typed--;
        }

        // Delivers a key, down and up.
        public void Press(Key key, KeyModifiers modifiers = KeyModifiers.None)
        {
            _ = _input.Handle(new KeyInput(KeyEventKind.Down, key, PhysicalKey.None, default, modifiers, false, Next()));
            _ = _input.Handle(new KeyInput(KeyEventKind.Up, key, PhysicalKey.None, default, modifiers, false, Next()));
        }

        public Sample Stages(Action deliver)
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            long start = Stopwatch.GetTimestamp();
            deliver();
            long delivered = Stopwatch.GetTimestamp();
            LayoutEngine.RunLayoutPass(_tree);
            long laidOut = Stopwatch.GetTimestamp();
            _frames.RunFrame();
            long end = Stopwatch.GetTimestamp();
            long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
            return new Sample(Us(start, delivered), Us(delivered, laidOut), Us(laidOut, end), bytes);
        }

        // Each run of a delivery, after the unmeasured ones; then the bytes of 1,000 runs. An untimed undo, with its frame, follows
        // each run, or comes before it with undoFirst.
        public (List<Sample> Samples, long Bytes) Time(Action deliver, Action undo, bool undoFirst = false)
        {
            var samples = new List<Sample>(Samples);
            long bytes = 0;
            for (int i = 0; i < Warm + Samples + Frames; i++)
            {
                if (undoFirst)
                {
                    undo();
                    _frames.RunFrame();
                }

                Sample sample = Stages(deliver);
                if (!undoFirst)
                {
                    undo();
                    _frames.RunFrame();
                }

                if (i >= Warm && i < Warm + Samples)
                {
                    samples.Add(sample);
                }
                else if (i >= Warm + Samples)
                {
                    bytes += sample.Bytes;
                }
            }

            return (samples, bytes);
        }

        // The layouts the algorithm runs for a delivery and its frame, the rows it makes, and the titles it writes into rows.
        public (int Layouts, int RowsMade, int Titles) Count(Action deliver)
        {
            (_layouts, _rowsMade, _titles) = (0, 0, 0);
            _tree.LayoutRunHook = _ => _layouts++;
            deliver();
            _frames.RunFrame();
            _tree.LayoutRunHook = null;
            return (_layouts, _rowsMade, _titles);
        }

        // The actions listed: the rows Down selects from the first, which an edit of the text selects, until the selection stays, by the
        // names assistive technology reads; 0 when the palette shows that nothing matches.
        public int Matches()
        {
            _tree.MainWindow.Accessibility.Start();
            int count = 0;
            string? last = null;
            while (SelectedName() is { } name && name != last)
            {
                count++;
                last = name;
                Press(Key.Down);
                _frames.RunFrame();
            }

            return count;
        }

        private string? SelectedName()
        {
            _tree.MainWindow.Accessibility.Update();
            return Find(_tree.MainWindow.Accessibility.Root!);

            static string? Find(AccessibilityNode node)
            {
                if (node.Role == SemanticsRole.ListBoxItem && (node.States & AccessibilityStates.Selected) != 0)
                {
                    return node.Name;
                }

                foreach (AccessibilityNode child in node.Children)
                {
                    if (Find(child) is { } name)
                    {
                        return name;
                    }
                }

                return null;
            }
        }

        public void Dispose()
        {
            Scope.Dispose(_scope);
            _context.Dispose();
            _atlas.Dispose();
            _fonts.Dispose();
        }

        private static double Us(long from, long to) => Stopwatch.GetElapsedTime(from, to).TotalMicroseconds;

        private static CommandPaletteOptions Hidden() =>
            new()
            {
                HiddenNamespaces = [.. ActionRegistry.Names.Select(BenchActions.NamespaceOf).Where(static n => !BenchActions.IsBench(n)).Distinct()],
            };

        private CommandPaletteOptions Looks() =>
            Hidden() with
            {
                Field = static field => field.Height(32),
                Panel = static column => Box(column).Width(560).Padding(8),
                Row = row =>
                {
                    // A highlight reads the positions when they change.
                    _ = Effect.Create(() => _highlighted += row.Matches.Get().Count);
                    if (_counts)
                    {
                        _rowsMade++;
                        _ = Effect.Create(() =>
                        {
                            _ = row.Title.Get();
                            _titles++;
                        });
                    }

                    return Box(Elements.Text(row.Title.Get)).Height(32).Selected(Look);
                },
            };

        // A second between inputs, so that no two edits are one group of the undo.
        private TimeSpan Next() => _now += TimeSpan.FromSeconds(1);
    }

    // The 500 actions: a type for each namespace, verb, and noun, so that each has a name of its own as an app's actions do.
    private static class BenchActions
    {
        private static readonly string[] Namespaces = ["editor", "workspace", "project", "terminal", "search", "debugger", "git", "window"];
        private static readonly string[] Verbs = ["Close", "Open", "Move", "Copy", "Rename", "Reload", "Toggle", "Focus"];
        private static readonly string[] Nouns = ["File", "Panel", "Selection", "Breakpoint", "Branch", "Tab", "Symbol", "Folder"];
        private static int _left;

        public static void Register(int count)
        {
            _left = count;
            InNamespace<I0>(0);
            InNamespace<I1>(1);
            InNamespace<I2>(2);
            InNamespace<I3>(3);
            InNamespace<I4>(4);
            InNamespace<I5>(5);
            InNamespace<I6>(6);
            InNamespace<I7>(7);
        }

        public static string NamespaceOf(string name) => name[..Math.Max(0, name.IndexOf("::", StringComparison.Ordinal))];

        public static bool IsBench(string name) => Array.IndexOf(Namespaces, name) >= 0;

        private static void InNamespace<TNamespace>(int n)
        {
            WithVerb<TNamespace, I0>(n, 0);
            WithVerb<TNamespace, I1>(n, 1);
            WithVerb<TNamespace, I2>(n, 2);
            WithVerb<TNamespace, I3>(n, 3);
            WithVerb<TNamespace, I4>(n, 4);
            WithVerb<TNamespace, I5>(n, 5);
            WithVerb<TNamespace, I6>(n, 6);
            WithVerb<TNamespace, I7>(n, 7);
        }

        private static void WithVerb<TNamespace, TVerb>(int n, int v)
        {
            Add<Act<TNamespace, TVerb, I0>>(n, v, 0);
            Add<Act<TNamespace, TVerb, I1>>(n, v, 1);
            Add<Act<TNamespace, TVerb, I2>>(n, v, 2);
            Add<Act<TNamespace, TVerb, I3>>(n, v, 3);
            Add<Act<TNamespace, TVerb, I4>>(n, v, 4);
            Add<Act<TNamespace, TVerb, I5>>(n, v, 5);
            Add<Act<TNamespace, TVerb, I6>>(n, v, 6);
            Add<Act<TNamespace, TVerb, I7>>(n, v, 7);
        }

        private static void Add<TAction>(int n, int v, int noun)
            where TAction : BenchAction, new()
        {
            if (_left-- > 0)
            {
                string title = $"{Verbs[v]} {Nouns[noun].ToLowerInvariant()} in the {Namespaces[n]}";
                ActionRegistry.Register($"{Namespaces[n]}::{Verbs[v]}{Nouns[noun]}", typeof(TAction), static () => new TAction());
                ActionRegistry.Title(typeof(TAction), () => title);
            }
        }

        private sealed class Act<TNamespace, TVerb, TNoun> : BenchAction;

        private sealed class I0;

        private sealed class I1;

        private sealed class I2;

        private sealed class I3;

        private sealed class I4;

        private sealed class I5;

        private sealed class I6;

        private sealed class I7;
    }

    private abstract class BenchAction : IAction;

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
