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
//    first_show_ is told apart in two ways. first_build_ is its part up to the end of the signal's change, which makes the picker's nodes
//    when the change runs its effects, and first_gcs the shows a collection ran in. In first_after_text_show_ the window has shown a
//    letter before the picker, so that the UI's font is loaded, as in an app; in first_after_emoji_show_ also an emoji. _lookups, _cells,
//    _glyphs, and _bytes are what one such show does: the fonts asked for, the cells made, the glyphs drawn into the atlas, and the bytes.
//    _lookup_mcycles and _glyph_mcycles are the millions of cycles the UI thread ran in the first and the third of them, of _all_mcycles in
//    the show (QueryThreadCycleTime, which a wait for a busy processor adds nothing to), and _gc_pause_us the collections' pauses.
// 2. The frames of a scroll through the whole list, 40 a frame (a line of cells), down and back up: the first pass makes the strings of
//    the emoji it shows and their names, and the pass after it makes none; the median and the greatest time, and the bytes of a frame.
// 3. The frames of a scroll of 4 back and forth inside a line, which make no cell: the median and the greatest time, and the bytes.
// 4. The frame of a letter typed or taken back in the search field, over "c", "ca", "cat", and back to nothing.
// 5. What a cell allocates: the cells the passes of 2 and the letters of 4 make, by the picker's Cell, and the bytes for each. The same
//    second pass runs over the same emoji in Primitive.EmojiPicker (primitive_), and in a GridView in groups whose tile is a text
//    alone (grid_) and a text with a flyout (grid_flyout_), so that what the picker adds to a grid's tile can be told apart.
// 6. What each part of a cell allocates: the pass of 5 over a GridView whose tile is the text with one part more each time, in the order
//    of TilePart (grid_part_<name>_). A part's bytes are the difference from the pass before it. The parts are the calls the picker's cell
//    and its Fluent dress make; the mark of a cell with skin tones is not one of them, as it needs the picker's flyout.
internal static class EmojiPickerCost
{
    private const int Samples = 31;
    private static readonly string[] Letters = ["c", "a", "t"];
    private static readonly UiDispatcher Ui = new(static () => { });
    private static Size _size = new(400, 500);

    // The size of the window and the picker is 400 x 500, or the one given.
    public static int Run(int width, int height)
    {
        _size = new Size(width, height);
        UiThread.Initialize();

        // The clock's first read runs Stopwatch's static constructor: before any counted window (.cursor/rules/bench.mdc).
        _ = Stopwatch.GetTimestamp();
        _ = Stopwatch.Frequency;
        using var report = new Report("emoji-picker");
        var first = new List<double>();
        var again = new List<double>();
        var turns = new List<double>();
        var lists = new List<double>();
        var builds = new List<double>();
        int gcs = 0;
        SynchronizationContext.SetSynchronizationContext(Ui.SynchronizationContext);
        for (int i = -3; i < Samples; i++)
        {
            using var scene = new PickerScene();
            int collections = GC.CollectionCount(0);
            double cold = scene.TimeShow();
            collections = GC.CollectionCount(0) - collections;
            double build = scene.LastBuild;
            double list = scene.TimeRest(i >= 0 ? turns : null);
            scene.Hide();
            double kept = scene.TimeShow();
            if (i >= 0)
            {
                first.Add(cold);
                builds.Add(build);
                gcs += collections > 0 ? 1 : 0;
                again.Add(kept);
                lists.Add(list);
            }
        }

        report.Series("first_show_us", first);
        report.Series("first_build_us", builds);
        report.Number("first_gcs", gcs);
        WriteShowCounts(report);
        WriteShowAfter(report, "first_after_nothing_", string.Empty);
        WriteShowAfter(report, "first_after_text_", "a");
        WriteShowAfter(report, "first_after_emoji_", "a\U0001F600");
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
        for (TilePart part = TilePart.Box; part <= TilePart.Focus; part++)
        {
            _ = WriteCells(report, $"grid_part_{part.ToString().ToLowerInvariant()}_", GridKind.Parts, emoji, part);
        }

        return 0;
    }

    // The first show of a process, in a window that has shown a letter, as an app's: the emoji font is opened, and the atlas makes its
    // page of colors. One show for each run of the program (emoji-picker-once).
    public static int Once(int width, int height)
    {
        _size = new Size(width, height);
        UiThread.Initialize();
        _ = Stopwatch.GetTimestamp();
        _ = Stopwatch.Frequency;
        using var report = new Report("emoji-picker-once");
        SynchronizationContext.SetSynchronizationContext(Ui.SynchronizationContext);
        using var scene = new PickerScene();
        scene.ShowText("a");
        int collections = GC.CollectionCount(0);
        (ulong lookups, ulong glyphs, ulong all) = scene.Cycles;
        report.Number("show_us", scene.TimeShow());
        (ulong lookupsAfter, ulong glyphsAfter, ulong allAfter) = scene.Cycles;
        report.Number("lookup_mcycles", (lookupsAfter - lookups) / 1e6);
        report.Number("glyph_mcycles", (glyphsAfter - glyphs) / 1e6);
        report.Number("all_mcycles", (allAfter - all) / 1e6);
        report.Number("gcs", GC.CollectionCount(0) - collections);
        report.Number("gc_pause_us", GC.GetTotalPauseDuration().TotalMicroseconds);
        return 0;
    }

    // What the shows do that needs no clock, in a window that has shown a letter and an emoji: the font lookups, the cells made, and the
    // bytes of the first show, of the turns after it with their frames, and of the second show.
    private static void WriteShowCounts(Report report)
    {
        using var scene = new PickerScene();
        scene.ShowText("a\U0001F600");
        Write("first_show_", () => scene.TimeShow());
        Write("first_turns_", () => scene.TimeRest(null));
        scene.Hide();
        Write("again_show_", () => scene.TimeShow());

        void Write(string prefix, Func<double> step)
        {
            (int lookups, int cells, int glyphs) = scene.Counts;
            long before = GC.GetAllocatedBytesForCurrentThread();
            _ = step();
            long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
            report.Number(prefix + "lookups", scene.Counts.Lookups - lookups);
            report.Number(prefix + "cells", scene.Counts.Cells - cells);
            report.Number(prefix + "glyphs", scene.Counts.Glyphs - glyphs);
            report.Number(prefix + "bytes", bytes);
        }
    }

    // The first show of the picker in windows that have shown a text before it.
    private static void WriteShowAfter(Report report, string prefix, string text)
    {
        var shows = new List<double>();
        var builds = new List<double>();
        var pauses = new List<double>();
        List<double>[] parts =
        [
            [],
            [],
            [],
        ];
        int gcs = 0;
        for (int i = -3; i < Samples; i++)
        {
            using var scene = new PickerScene();
            scene.ShowText(text);
            int collections = GC.CollectionCount(0);
            TimeSpan paused = GC.GetTotalPauseDuration();
            (ulong lookups, ulong glyphs, ulong all) = scene.Cycles;
            double show = scene.TimeShow();
            if (i >= 0)
            {
                (ulong lookupsAfter, ulong glyphsAfter, ulong allAfter) = scene.Cycles;
                parts[0].Add((lookupsAfter - lookups) / 1e6);
                parts[1].Add((glyphsAfter - glyphs) / 1e6);
                parts[2].Add((allAfter - all) / 1e6);
                pauses.Add((GC.GetTotalPauseDuration() - paused).TotalMicroseconds);
                gcs += GC.CollectionCount(0) > collections ? 1 : 0;
                shows.Add(show);
                builds.Add(scene.LastBuild);
            }

            _ = scene.TimeRest(null);
        }

        report.Series(prefix + "show_us", shows);
        report.Series(prefix + "build_us", builds);
        report.Number(prefix + "gcs", gcs);
        report.Series(prefix + "gc_pause_us", pauses);
        report.Series(prefix + "lookup_mcycles", parts[0]);
        report.Series(prefix + "glyph_mcycles", parts[1]);
        report.Series(prefix + "all_mcycles", parts[2]);
    }

    // Scrolls a grid through once and then measures the second pass. Returns the emoji the first pass showed on its way down.
    private static List<string> WriteCells(Report report, string prefix, GridKind kind, List<string> emoji, TilePart part = TilePart.None)
    {
        using var scene = new PickerScene(kind, emoji, part);
        _ = scene.TimeShow();
        _ = scene.TimeRest(null);
        List<string> seen = scene.Walk();
        scene.WriteScroll(report, prefix + "scroll_");
        return seen;
    }

    // The cycles this thread has run since it started: a wait, and another thread on the same processor, add nothing.
    private static ulong ThreadCycles() =>
        ThreadCycleTime.Query(-2, out ulong cycles)
            ? cycles
            : throw new InvalidOperationException("QueryThreadCycleTime did not return the thread's cycles.");

    private enum GridKind
    {
        Fluent,
        Primitive,
        Texts,
        Flyouts,
        Parts,
    }

    // The parts of a cell, each with the ones before it.
    private enum TilePart
    {
        None,
        Box,
        Hidden,
        Name,
        Theme,
        States,
        Focus,
    }

    private sealed class PickerScene : IDisposable
    {
        private static readonly AccessibilityInfo Excluded = new() { Excluded = true };
        private static readonly SystemAppearance Os = new(ColorScheme.Light, false, Color.FromRgb(0x0078D4), null);

        private readonly CountedFonts _fonts = new();
        private readonly GlyphCounts _glyphs = new();
        private readonly TextContext _text;
        private readonly ThemeFollowCost.FlagScheduler _scheduler = new();
        private readonly ThemeFollowCost.NoWindow _window;
        private readonly WindowCore _core;
        private readonly GlyphAtlas _atlas;
        private readonly UiTree _tree;
        private readonly StepClock _time = new();
        private readonly Signal<string> _before = Signal.Create(string.Empty);
        private readonly Signal<bool> _shown = Signal.Create(false);
        private readonly Signal<string> _language = Signal.Create("en");
        private readonly GridKind _kind;
        private readonly TilePart _part;
        private readonly List<string> _emoji;
        private readonly HashSet<string> _seen = [];
        private readonly List<string> _order = [];
        private Element _picker;
        private int _made;

        public PickerScene(GridKind kind = GridKind.Fluent, List<string>? emoji = null, TilePart part = TilePart.None)
        {
            _kind = kind;
            _part = part;
            _emoji = emoji ?? [];
            _text = new TextContext(_fonts);
            _window = new ThemeFollowCost.NoWindow(_scheduler);
            _core = new WindowCore(new UiTree(_text), new ThemeFollowCost.SceneSettings(Os), null, null, null, null);
            _tree = _core.Tree;
            _atlas = new GlyphAtlas(() => new CountedGlyphs(_glyphs));
            _core.Connect(_window, _atlas, Color.FromRgb(0xFFFFFF), _time);
            _window.Attach();
            _core.Mount(Root, null, Os, "emoji-picker", _size, 1);
            _window.RootMounted();
            _core.Input.SetActive(true);
            _core.Frames.RunFrame();
        }

        // The microseconds of the change of the signal in the last TimeShow.
        public double LastBuild { get; private set; }

        // How many times the scene asked for a font, how many cells the picker made, and how many glyphs were drawn.
        public (int Lookups, int Cells, int Glyphs) Counts => (_fonts.Lookups, _made, _glyphs.Drawn);

        // The cycles of the UI thread in the font lookups and in the drawing of glyphs, and all it has run.
        public (ulong Lookups, ulong Glyphs, ulong All) Cycles => (_fonts.Cycles, _glyphs.Cycles, ThreadCycles());

        // Shows a text above the picker's place, in a frame of its own.
        public void ShowText(string text)
        {
            Step();
            _before.Set(text);
            _core.Frames.RunFrame();
        }

        // The microseconds of the frame that shows the picker, with the change that asks for it.
        public double TimeShow()
        {
            Step();
            long start = Stopwatch.GetTimestamp();
            _shown.Set(true);
            LastBuild = Stopwatch.GetElapsedTime(start).TotalMicroseconds;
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
            if (!_tree.MainWindow.Focus.MoveToTabEnd(last: false))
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
            _atlas.Dispose();
            _text.Dispose();
            _fonts.Dispose();
        }

        // The grid is the picker's part before the row of groups, its last; a grid alone is the whole.
        private ScrollState Grid()
        {
            if (_kind is GridKind.Texts or GridKind.Flyouts or GridKind.Parts)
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
                Elements.Column(Elements.Text(_before.Get), Elements.Show(_shown, () => _picker = Shown().Width(_size.Width).Height(_size.Height)))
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
                    look => Tile(_emoji[look.Item.Get()]),
                    static i => i / 200,
                    static _ => Elements.Box().Height(32),
                    new TileLayout { MinTileExtent = 40, TileExtent = 40 }
                ),
            };
        }

        private Element Tile(string emoji) =>
            _kind switch
            {
                GridKind.Flyouts => Opening(Glyph(emoji)),
                GridKind.Parts => Built(emoji, FluentTheme.Current.Use()),
                _ => Glyph(emoji),
            };

        // The picker's cell and its Fluent dress, up to _part.
        private Element Built(string emoji, IReadOnlySignal<FluentTheme> theme)
        {
            Element text = Glyph(emoji);
            if (_part >= TilePart.Hidden)
            {
                _tree.SetPartAccessibility(text.Node, Excluded);
            }

            Element cell = Elements.Row(text).AlignItems(AlignItems.Center).JustifyContent(JustifyContent.Center);
            NodeHandle node = cell.Node;
            if (_part >= TilePart.Name)
            {
                _ = Effect.Create(() =>
                {
                    _ = _language.Get();
                    _tree.SetAccessibility(node, new AccessibilityInfo { Name = emoji });
                });
            }

            if (_part >= TilePart.Theme)
            {
                _ = cell.FontSize(24).LineHeight(32).Border(1, default(Color));
                _ = Effect.Create(() =>
                {
                    FluentColors c = theme.Get().Colors;
                    _ = cell.Background(c.ColorSubtleBackground)
                        .BorderPaint(c.ColorTransparentStroke)
                        .Foreground(c.ColorNeutralForeground2)
                        .CornerRadius(4);
                    if (_part >= TilePart.States)
                    {
                        var look = new PaintStyle { Background = c.ColorSubtleBackgroundHover, Foreground = c.ColorNeutralForeground2Hover };
                        _ = cell.Hovered(look).Pressed(look);
                    }

                    if (_part >= TilePart.Focus)
                    {
                        _ = cell.FocusVisible(new PaintStyle { BorderPaint = c.ColorStrokeFocus2 });
                    }
                });
            }

            return cell;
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

    // DirectWrite's fonts, and how many times the scene asked them.
    private sealed class CountedFonts : IFontProvider, IDisposable
    {
        private readonly DirectWriteFontProvider _fonts = new();

        // Its fonts never change.
        public event Action? FontsChanged
        {
            add { }
            remove { }
        }

        public int Lookups { get; private set; }

        public ulong Cycles { get; private set; }

        public FontMatch ResolveFont(ReadOnlySpan<char> text, int start, TextLanguage language, in FontRequest request)
        {
            Lookups++;
            ulong before = ThreadCycles();
            FontMatch match = _fonts.ResolveFont(text, start, language, request);
            Cycles += ThreadCycles() - before;
            return match;
        }

        public IReadOnlyList<FontFamilyName> FontFamilies(TextLanguage language) => _fonts.FontFamilies(language);

        public void Dispose() => _fonts.Dispose();
    }

    // How many glyphs the atlas asked its rasterizers for, on any thread, and the UI thread's cycles in them.
    private sealed class GlyphCounts
    {
        private int _drawn;

        public int Drawn => _drawn;

        public ulong Cycles { get; private set; }

        public void Add(ulong cycles, bool drawn)
        {
            if (drawn)
            {
                _ = Interlocked.Increment(ref _drawn);
            }

            if (UiThread.CheckAccess())
            {
                Cycles += cycles;
            }
        }
    }

    // DirectWrite's rasterizer, one for each thread of the atlas.
    private sealed class CountedGlyphs(GlyphCounts counts) : IGlyphRasterizer, IDisposable
    {
        private readonly DirectWriteGlyphRasterizer _glyphs = new();

        public GlyphBox Measure(in GlyphKey glyph)
        {
            ulong before = ThreadCycles();
            GlyphBox box = _glyphs.Measure(glyph);
            counts.Add(ThreadCycles() - before, drawn: false);
            return box;
        }

        public void Rasterize(in GlyphKey glyph, Span<byte> destination, int stride)
        {
            ulong before = ThreadCycles();
            _glyphs.Rasterize(glyph, destination, stride);
            counts.Add(ThreadCycles() - before, drawn: true);
        }

        public void Dispose() => _glyphs.Dispose();
    }

    private sealed class StepClock : TimeProvider
    {
        public TimeSpan Now { get; set; }

        public override long TimestampFrequency => TimeSpan.TicksPerSecond;

        public override long GetTimestamp() => Now.Ticks;
    }
}
