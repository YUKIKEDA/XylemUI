using System.Diagnostics;
using System.Numerics;
using XylemUI.Platform.Windows;
using XylemUI.Primitives;
using XylemUI.Text;
using XylemUI.Theme.Fluent;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.E2E;

// The costs of the emoji picker (row B8, design §13.1, "絵文字の選択"): Fluent.EmojiPicker, light, in a window core with no window and no GPU,
// as CommandBarFlyoutCost's, 400 x 500 at scale 1, with text by DirectWrite and the English names. The clock steps 16 ms a frame.
//
// 1. Showing the picker, over 31 rounds: with a font provider made for the round, where which emoji the fonts draw is not known yet,
//    and again with the same provider, where its answer is kept (again_). first_show_ is the frame that shows it, from the change of
//    the signal that shows it to the end of the frame, with the first emoji checked; first_turn_ the turns of the UI thread after it,
//    each of which checks more; first_list_ the frame that lists them all; and first_turns the number of the turns of a round.
// 2. The frames of a scroll through the whole list, 40 a frame (a line of cells), down and back up: the first pass makes the strings of
//    the emoji it shows and their names, and the pass after it makes none; the median and the greatest time, and the bytes of a frame.
// 3. The frames of a scroll of 4 back and forth inside a line, which make no cell: the median and the greatest time, and the bytes.
// 4. The frame of a letter typed or taken back in the search field, over "c", "ca", "cat", and back to nothing.
// 5. What a cell allocates: the cells the passes of 2 and the letters of 4 make, by the picker's Cell, and the bytes for each. The same
//    second pass runs over the same emoji in Primitive.EmojiPicker (primitive_), and in a GridView in groups whose tile is a text
//    alone (grid_) and a text with a flyout (grid_flyout_), so that what the picker adds to a grid's tile can be told apart.
internal static class EmojiPickerCost
{
    private const int Samples = 31;
    private static readonly string[] Letters = ["c", "a", "t"];
    private static readonly UiDispatcher Ui = new(static () => { });

    public static int Run()
    {
        UiThread.Initialize();

        // The clock's first read runs Stopwatch's static constructor: before any counted window (.cursor/rules/bench.mdc).
        _ = Stopwatch.GetTimestamp();
        _ = Stopwatch.Frequency;
        using var report = new Report("emoji-picker");
        var first = new List<double>();
        var again = new List<double>();
        var turns = new List<double>();
        var lists = new List<double>();
        SynchronizationContext.SetSynchronizationContext(Ui.SynchronizationContext);
        for (int i = -3; i < Samples; i++)
        {
            using var scene = new PickerScene();
            double cold = scene.TimeShow();
            double list = scene.TimeRest(i >= 0 ? turns : null);
            scene.Hide();
            double kept = scene.TimeShow();
            if (i >= 0)
            {
                first.Add(cold);
                again.Add(kept);
                lists.Add(list);
            }
        }

        report.Series("first_show_us", first);
        report.Series("first_turn_us", turns);
        report.Number("first_turns", (double)turns.Count / Samples);
        report.Series("first_list_us", lists);
        report.Series("again_show_us", again);
        using (var scene = new PickerScene())
        {
            _ = scene.TimeShow();
            _ = scene.TimeRest(null);
            scene.WriteScroll(report, "scroll_first_");
            scene.WriteScroll(report, "scroll_again_");
            scene.WriteStill(report);
            scene.WriteTyping(report);
        }

        List<string> emoji = WriteCells(report, "primitive_", GridKind.Primitive, []);
        _ = WriteCells(report, "grid_", GridKind.Texts, emoji);
        _ = WriteCells(report, "grid_flyout_", GridKind.Flyouts, emoji);
        return 0;
    }

    // Scrolls a grid through once and then measures the second pass. Returns the emoji the first pass showed on its way down.
    private static List<string> WriteCells(Report report, string prefix, GridKind kind, List<string> emoji)
    {
        using var scene = new PickerScene(kind, emoji);
        _ = scene.TimeShow();
        _ = scene.TimeRest(null);
        List<string> seen = scene.Walk();
        scene.WriteScroll(report, prefix + "scroll_");
        return seen;
    }

    private enum GridKind
    {
        Fluent,
        Primitive,
        Texts,
        Flyouts,
    }

    private sealed class PickerScene : IDisposable
    {
        private static readonly SystemAppearance Os = new(ColorScheme.Light, false, Color.FromRgb(0x0078D4), null);

        private readonly DirectWriteFontProvider _fonts = new();
        private readonly TextContext _text;
        private readonly ThemeFollowCost.FlagScheduler _scheduler = new();
        private readonly ThemeFollowCost.NoWindow _window;
        private readonly WindowCore _core;
        private readonly UiTree _tree;
        private readonly StepClock _time = new();
        private readonly Signal<bool> _shown = Signal.Create(false);
        private readonly GridKind _kind;
        private readonly List<string> _emoji;
        private readonly HashSet<string> _seen = [];
        private readonly List<string> _order = [];
        private Element _picker;
        private int _made;

        public PickerScene(GridKind kind = GridKind.Fluent, List<string>? emoji = null)
        {
            _kind = kind;
            _emoji = emoji ?? [];
            _text = new TextContext(_fonts);
            _window = new ThemeFollowCost.NoWindow(_scheduler);
            _core = new WindowCore(_text, new ThemeFollowCost.SceneSettings(Os), null, null, null, null);
            _tree = _core.Tree;
            _core.Connect(_window, new GlyphAtlas(static () => new DirectWriteGlyphRasterizer()), Color.FromRgb(0xFFFFFF), _time);
            _window.Attach();
            _core.Mount(Root, null, Os, "emoji-picker", new Size(400, 500), 1);
            _window.RootMounted();
            _core.Input.SetActive(true);
            _core.Frames.RunFrame();
        }

        // The microseconds of the frame that shows the picker, with the change that asks for it.
        public double TimeShow()
        {
            Step();
            long start = Stopwatch.GetTimestamp();
            _shown.Set(true);
            _core.Frames.RunFrame();
            return Stopwatch.GetElapsedTime(start).TotalMicroseconds;
        }

        // Runs the turns of the UI thread that check the rest of the emoji, each with the frame after it, and returns the
        // microseconds of the longest of these frames, the one that lists them all.
        public double TimeRest(List<double>? turns)
        {
            double longest = 0;
            while (true)
            {
                long start = Stopwatch.GetTimestamp();
                int ran = Ui.Drain();
                double micros = Stopwatch.GetElapsedTime(start).TotalMicroseconds;
                if (ran == 0)
                {
                    break;
                }

                turns?.Add(micros);
                Step();
                start = Stopwatch.GetTimestamp();
                _core.Frames.RunFrame();
                longest = Math.Max(longest, Stopwatch.GetElapsedTime(start).TotalMicroseconds);
            }

            if (Grid().MaxOffset.Get().Y < 1_000)
            {
                throw new InvalidOperationException("The picker does not list the emoji.");
            }

            return longest;
        }

        public void Hide()
        {
            Step();
            _shown.Set(false);
            _core.Frames.RunFrame();
        }

        // The emoji of the list, in its order, from a pass down and up that is not measured.
        public List<string> Walk()
        {
            float end = Grid().MaxOffset.Get().Y;
            for (int direction = 1; direction >= -1; direction -= 2)
            {
                for (float at = 0; at < end; at += 40)
                {
                    Step();
                    Grid().ScrollTo(new Vector2(0, direction > 0 ? at : end - at));
                    _core.Frames.RunFrame();
                }
            }

            return _order;
        }

        // A pass down the list and up again, a line a frame.
        public void WriteScroll(Report report, string prefix)
        {
            float end = Grid().MaxOffset.Get().Y;
            var times = new List<double>();
            long bytes = 0;
            int made = _made;
            for (int direction = 1; direction >= -1; direction -= 2)
            {
                for (float at = 0; at < end; at += 40)
                {
                    Step();
                    long before = GC.GetAllocatedBytesForCurrentThread();
                    long start = Stopwatch.GetTimestamp();
                    Grid().ScrollTo(new Vector2(0, direction > 0 ? at : end - at));
                    _core.Frames.RunFrame();
                    double micros = Stopwatch.GetElapsedTime(start).TotalMicroseconds;
                    bytes += GC.GetAllocatedBytesForCurrentThread() - before;
                    times.Add(micros);
                }
            }

            report.Series(prefix + "frame_us", times);
            report.Number(prefix + "bytes_per_frame", (double)bytes / times.Count);
            report.Number(prefix + "cells_per_frame", (double)(_made - made) / times.Count);
            report.Number(prefix + "bytes_per_cell", (double)bytes / (_made - made));
        }

        // A scroll that keeps the cells: the lines in the range change at 90 and 130, and at each 40 after.
        public void WriteStill(Report report)
        {
            const int Frames = 1_000;
            var times = new List<double>(Frames);
            long bytes = 0;
            for (int i = -10; i < Frames; i++)
            {
                Step();
                long before = GC.GetAllocatedBytesForCurrentThread();
                long start = Stopwatch.GetTimestamp();
                Grid().ScrollTo(new Vector2(0, (i & 1) == 0 ? 104 : 108));
                _core.Frames.RunFrame();
                double micros = Stopwatch.GetElapsedTime(start).TotalMicroseconds;
                if (i >= 0)
                {
                    bytes += GC.GetAllocatedBytesForCurrentThread() - before;
                    times.Add(micros);
                }
            }

            report.Series("still_frame_us", times);
            report.Number("still_bytes_per_frame", (double)bytes / Frames);
        }

        public void WriteTyping(Report report)
        {
            Grid().ScrollTo(Vector2.Zero);
            _core.Frames.RunFrame();
            if (!_tree.Focus.MoveToTabEnd(last: false))
            {
                throw new InvalidOperationException("The search field takes no focus.");
            }

            _core.Frames.RunFrame();
            var times = new List<double>();
            long bytes = 0;
            int count = 0;
            int made = 0;
            for (int round = -2; round < Samples; round++)
            {
                for (int step = 0; step < 6; step++)
                {
                    Step();
                    int madeBefore = _made;
                    long before = GC.GetAllocatedBytesForCurrentThread();
                    long start = Stopwatch.GetTimestamp();
                    if (step < 3)
                    {
                        _ = _core.Input.Handle(new TextInput(Letters[step], TimeSpan.Zero));
                    }
                    else
                    {
                        _ = _core.Input.Handle(
                            new KeyInput(KeyEventKind.Down, Key.Back, PhysicalKey.None, default, KeyModifiers.None, false, TimeSpan.Zero)
                        );
                    }

                    _core.Frames.RunFrame();
                    double micros = Stopwatch.GetElapsedTime(start).TotalMicroseconds;
                    if (round >= 0)
                    {
                        bytes += GC.GetAllocatedBytesForCurrentThread() - before;
                        times.Add(micros);
                        made += _made - madeBefore;
                        count++;
                    }
                }
            }

            report.Series("type_frame_us", times);
            report.Number("type_bytes_per_frame", (double)bytes / count);
            report.Number("type_cells_per_frame", (double)made / count);
            report.Number("type_bytes_per_cell", (double)bytes / made);
        }

        public void Dispose()
        {
            _core.Dispose();
            _text.Dispose();
            _fonts.Dispose();
        }

        // The grid is the picker's part before the row of groups, its last; a grid alone is the whole.
        private ScrollState Grid()
        {
            if (_kind is GridKind.Texts or GridKind.Flyouts)
            {
                return _tree.ScrollStateOf(_picker.Node) ?? throw new InvalidOperationException("The grid does not scroll.");
            }

            NodeHandle row = _tree.Nodes.GetRef(_picker.Node).LastChild;
            NodeHandle grid = _tree.Nodes.GetRef(_picker.Node).FirstChild;
            while (_tree.Nodes.GetRef(grid).NextSibling != row)
            {
                grid = _tree.Nodes.GetRef(grid).NextSibling;
            }

            return _tree.ScrollStateOf(grid) ?? throw new InvalidOperationException("The picker's grid does not scroll.");
        }

        private void Step() => _time.Now += TimeSpan.FromMilliseconds(16);

        private Element Root() =>
            FluentTheme.Current.Provide(Signal.Create(FluentTheme.Create(ThemeVariant.Light, Density.Standard, null)), () =>
                Elements.Column(Elements.Show(_shown, () => _picker = Shown().Width(400).Height(500)))
            );

        private Element Shown()
        {
            var options = new EmojiPickerOptions { Cell = Glyph };
            return _kind switch
            {
                GridKind.Fluent => Fluent.EmojiPicker(static _ => { }, options),
                GridKind.Primitive => Primitive.EmojiPicker(static _ => { }, options),
                _ => Primitive.GridView(
                    Signal.Create<IReadOnlyList<int>>([.. Enumerable.Range(0, _emoji.Count)]),
                    static i => i,
                    new SelectionModel<int>(SelectionMode.None),
                    look => _kind == GridKind.Flyouts ? Opening(Glyph(_emoji[look.Item.Get()])) : Glyph(_emoji[look.Item.Get()]),
                    static i => i / 200,
                    static _ => Elements.Box().Height(32),
                    new TileLayout { MinTileExtent = 40, TileExtent = 40 }
                ),
            };
        }

        private static Element Opening(Element tile) => tile.Flyout(Signal.Create(false), static () => Elements.Box());

        private Element Glyph(string emoji)
        {
            _made++;
            if (_seen.Add(emoji))
            {
                _order.Add(emoji);
            }

            return Elements.Text(emoji);
        }
    }

    private sealed class StepClock : TimeProvider
    {
        public TimeSpan Now { get; set; }

        public override long TimestampFrequency => TimeSpan.TicksPerSecond;

        public override long GetTimestamp() => Now.Ticks;
    }
}
