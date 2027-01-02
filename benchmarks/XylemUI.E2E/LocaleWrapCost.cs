using System.Diagnostics;
using System.Globalization;
using XylemUI.Platform.Windows;
using XylemUI.Text;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.E2E;

// What a part of the screen wrapped in Localization.Provide keeps, and what a change of its locale costs, when each row of a list has
// a locale signal of its own (design §4.11, "How text is shaped again"; Issue #1345, PR #859's optional finding 2). The tree keeps one
// effect, one entry of its language table, and the list of the leaves, for each locale signal that text of the default language was
// made under, in a scope under the window's root scope (UiTree.WatchLocale). Since row LC5 (Issue #1372) the scope goes when the
// signal's last leaf is freed, and a change walks the signal's leaves alone. Localization.Provide makes one locale signal for each
// signal of tables (Issue #906), so rows wrapped with one shared signal of tables keep one effect while they are shown, and rows
// wrapped with a signal each keep one effect a row while they are shown.
//
// No window opens: a window core is connected to the window tier of ThemeFollowCost (no GPU, a target that draws nothing, a scheduler
// that only notes a request) and mounted with no root wrapper. The window is 1,920 x 1,600 at scale 1, with text by DirectWrite. Each
// row is a text leaf of the default language ("Row 0000"), wrapped in Localization.Provide, in a column the root function returns.
//
// Two ways of wrapping, each at 10, 100, and 1,000 rows, each in a window core of its own:
// - own: each row wrapped with a signal of its own, holding the English tables (CldrLocales.En). A build makes new signals.
// - shared: every row wrapped with one signal of the scene, holding the English tables.
//
// Figures, each name prefixed with the way and the rows (own_1000_):
// - cycle<c>_build_bytes / cycle<c>_built_scopes / cycle<c>_kept_effects / cycle<c>_kept_bytes, for 5 cycles: the rows built in a
//   scope under the root function's, one frame drawn, then the scope disposed and one frame drawn. The build's bytes are counted
//   around the build alone, not its frame. The scopes are the live scopes over the count after the mount and its first frame
//   (Scope.LiveCount), with the rows built; after the rows' scope is disposed, the scopes left are those of the locales a leaf
//   still remembers (two each: the locale's and its effect's). The kept bytes are the managed heap after the rows are disposed
//   over the heap after the mount (GC.GetTotalMemory(true), approximate).
// - slots: the node slots of the tree (Nodes.SlotCount), which the effect walked when its locale changed before row LC5.
// - one_ja / one_en (own only): the first row's signal set to the Japanese tables (CldrLocales.Ja) and back, with every row built.
//   all_ja / all_en: every row's signal (own: in one batch) or the shared signal set to the Japanese tables and back. Each change is
//   timed in four stages as ThemeFollowCost's: the change (the set, whose effects run and mark the leaves), the layout pass, the frame
//   that follows, and the frames after it until the frames ask for none; 31 changes each after 3 unmeasured, and the bytes of the
//   four stages summed over the 31. After each change the first and the last row's leaves are read for the language, and a leaf that
//   does not have the expected one throws.
// - closed_effects / closed_bytes: the live scopes and the managed heap after the window core is disposed, over the counts before the
//   core was made.
// - again_own_1000_: own at 1,000 rows once more, last, in a window core of its own. The process's own arrays that grew to the
//   largest count of live scopes and cleanups (Scope's arenas, which do not shrink) are already that large, so its closed_bytes
//   tells such growth apart from what one window keeps after it closes.
// - third_own_1000_: own at 1,000 rows a third time, so that a growth of closed_bytes from one window to the next shows (row LC5).
// - again_shared_10_, again_own_10_, again_own_100_: the first scenes again, after every other, so that what the process makes the
//   first time (the Japanese tables, arrays that grow) is told apart from what the scene keeps.
// - scope_arena_growths / cleanup_arena_growths: how many times each of Scope's two arenas grew in the scene's window core.
internal static class LocaleWrapCost
{
    private const int Samples = 31;
    private const int Warmup = 3;
    private const int Cycles = 5;
    private const int Width = 1_920;
    private const int Height = 1_600;
    private const int MaxSettleFrames = 10;

    private static readonly SystemAppearance Os = new(ColorScheme.Light, false, Color.FromRgb(0x0078D4), null);
    private static readonly int[] RowCounts = [10, 100, 1_000];

    public static int Run()
    {
        UiThread.Initialize();

        // The clock's first read runs Stopwatch's static constructor: before any counted window (.cursor/rules/bench.mdc).
        _ = Stopwatch.GetTimestamp();
        _ = Stopwatch.Frequency;
        using var report = new Report("locale-wrap");
        report.Number("cycles", Cycles);
        TextLanguage en = TextLanguage.FromTag(CldrLocales.En.Locale.ToLanguageTag());
        TextLanguage ja = TextLanguage.FromTag(CldrLocales.Ja.Locale.ToLanguageTag());
        foreach (bool own in (ReadOnlySpan<bool>)[true, false])
        {
            foreach (int rows in RowCounts)
            {
                Measure(report, (own ? "own_" : "shared_") + rows.ToString(CultureInfo.InvariantCulture) + "_", own, rows, en, ja);
            }
        }

        Measure(report, "again_own_1000_", true, 1_000, en, ja);
        Measure(report, "third_own_1000_", true, 1_000, en, ja);
        Measure(report, "again_shared_10_", false, 10, en, ja);
        Measure(report, "again_own_10_", true, 10, en, ja);
        Measure(report, "again_own_100_", true, 100, en, ja);
        return 0;
    }

    private static void Measure(Report report, string prefix, bool own, int rows, TextLanguage en, TextLanguage ja)
    {
        int scopesBefore = Scope.LiveCount;
        (int scopeGrowths, int cleanupGrowths) = Scope.ArenaGrowths;
        long heapBefore = GC.GetTotalMemory(true);
        using (var scene = new WrapScene(rows, own))
        {
            int scopes = Scope.LiveCount;
            long heap = GC.GetTotalMemory(true);
            for (int cycle = 1; cycle <= Cycles; cycle++)
            {
                long buildBytes = scene.Build();
                int built = Scope.LiveCount;
                scene.Clear();
                int kept = Scope.LiveCount;
                long keptHeap = GC.GetTotalMemory(true);
                string name = prefix + "cycle" + cycle.ToString(CultureInfo.InvariantCulture) + "_";
                report.Number(name + "build_bytes", buildBytes);
                report.Number(name + "built_scopes", built - scopes);
                report.Number(name + "kept_effects", kept - scopes);
                report.Number(name + "kept_bytes", keptHeap - heap);
            }

            _ = scene.Build();
            report.Number(prefix + "slots", scene.Slots);
            if (own)
            {
                Pairs(report, scene, prefix + "one_ja_", scene.OneTo(ja), ja, en, prefix + "one_en_", scene.OneTo(en), en, en);
            }

            Pairs(report, scene, prefix + "all_ja_", scene.AllTo(ja), ja, ja, prefix + "all_en_", scene.AllTo(en), en, en);
            scene.Clear();
        }

        report.Number(prefix + "closed_effects", Scope.LiveCount - scopesBefore);
        report.Number(prefix + "closed_bytes", GC.GetTotalMemory(true) - heapBefore);
        report.Number(prefix + "scope_arena_growths", Scope.ArenaGrowths.Scopes - scopeGrowths);
        report.Number(prefix + "cleanup_arena_growths", Scope.ArenaGrowths.Cleanups - cleanupGrowths);
    }

    // Alternates two changes, each timed, checked after it (the first and the last row's languages), and written under its prefix.
    private static void Pairs(
        Report report,
        WrapScene scene,
        string firstPrefix,
        Action toFirst,
        TextLanguage firstRow,
        TextLanguage lastRow,
        string secondPrefix,
        Action toSecond,
        TextLanguage secondFirstRow,
        TextLanguage secondLastRow
    )
    {
        var firstTimes = new SwitchTimes();
        var secondTimes = new SwitchTimes();
        for (int i = -Warmup; i < Samples; i++)
        {
            firstTimes.Take(i, scene.Switch(toFirst));
            scene.Check(firstRow, lastRow);
            secondTimes.Take(i, scene.Switch(toSecond));
            scene.Check(secondFirstRow, secondLastRow);
        }

        firstTimes.Write(report, firstPrefix);
        secondTimes.Write(report, secondPrefix);
    }

    private static double Median(double[] values)
    {
        double[] sorted = [.. values];
        Array.Sort(sorted);
        return sorted[sorted.Length / 2];
    }

    // One timed change: its four stages in microseconds, the bytes of all four, and the frames run.
    private readonly record struct SwitchSample(double Change, double Layout, double Draw, double Settle, long Bytes, int Frames);

    // The samples of one change.
    private sealed class SwitchTimes
    {
        private readonly double[] _change = new double[Samples];
        private readonly double[] _layout = new double[Samples];
        private readonly double[] _draw = new double[Samples];
        private readonly double[] _settle = new double[Samples];
        private readonly double[] _total = new double[Samples];
        private long _bytes;
        private int _frames;

        public void Take(int sample, SwitchSample times)
        {
            if (sample < 0)
            {
                return;
            }

            _change[sample] = times.Change;
            _layout[sample] = times.Layout;
            _draw[sample] = times.Draw;
            _settle[sample] = times.Settle;
            _total[sample] = times.Change + times.Layout + times.Draw + times.Settle;
            _bytes += times.Bytes;
            _frames = Math.Max(_frames, times.Frames);
        }

        public void Write(Report report, string prefix)
        {
            report.Series(prefix + "us", [.. _total]);
            report.Number(prefix + "change_us_p50", Median(_change));
            report.Number(prefix + "layout_us_p50", Median(_layout));
            report.Number(prefix + "draw_us_p50", Median(_draw));
            report.Number(prefix + "settle_us_p50", Median(_settle));
            report.Number(prefix + "bytes", _bytes);
            report.Number(prefix + "frames_max", _frames);
        }
    }

    // The window core, mounted with a root function that returns the column the rows are built in.
    private sealed class WrapScene : IDisposable
    {
        private readonly DirectWriteFontProvider _fonts = new();
        private readonly TextContext _text;
        private readonly ThemeFollowCost.FlagScheduler _scheduler = new();
        private readonly ThemeFollowCost.NoWindow _window;
        private readonly WindowCore _core;
        private readonly GlyphAtlas _atlas;
        private readonly UiTree _tree;
        private readonly bool _own;
        private readonly string[] _labels;
        private readonly NodeHandle[] _leaves;
        private readonly Signal<LocaleData>[] _signals;
        private readonly Signal<LocaleData> _shared = Signal.Create(CldrLocales.En);
        private readonly Action _build;
        private ScopeHandle _owner;
        private ScopeHandle _scope;
        private Element _holder;

        public WrapScene(int rows, bool own)
        {
            _own = own;
            _labels = new string[rows];
            for (int i = 0; i < rows; i++)
            {
                _labels[i] = "Row " + i.ToString("D4", CultureInfo.InvariantCulture);
            }

            _leaves = new NodeHandle[rows];
            _signals = new Signal<LocaleData>[rows];
            _text = new TextContext(_fonts);
            _window = new ThemeFollowCost.NoWindow(_scheduler);
            _core = new WindowCore(new UiTree(_text), new ThemeFollowCost.SceneSettings(Os), null, null, null, null);
            _tree = _core.Tree;
            _build = () => _scope = Scope.Create(() => _tree.AppendChild(_holder.Node, MakeRows().Node));
            _atlas = new GlyphAtlas(static () => new DirectWriteGlyphRasterizer());
            _core.Connect(_window, _atlas, Color.FromRgb(0xFFFFFF));
            _window.Attach();
            _core.Mount(Root, null, Os, "locale-wrap", new Size(Width, Height), 1);
            _window.RootMounted();
            _core.Frames.RunFrame();
        }

        public int Slots => _tree.Nodes.SlotCount;

        // The rows built in a scope under the root function's, and their first frame; returns the bytes of the build alone.
        public long Build()
        {
            UiWindow? previous = UiWindow.Current;
            UiWindow.Current = _tree.MainWindow;
            long bytes;
            try
            {
                long before = GC.GetAllocatedBytesForCurrentThread();
                bool ran = Scope.Run(_owner, _build);
                bytes = GC.GetAllocatedBytesForCurrentThread() - before;
                if (!ran)
                {
                    throw new InvalidOperationException("The root function's scope was disposed before the build.");
                }
            }
            finally
            {
                UiWindow.Current = previous;
            }

            _core.Frames.RunFrame();
            return bytes;
        }

        // Disposes the rows and draws the empty column.
        public void Clear()
        {
            Scope.Dispose(_scope);
            _scope = default;
            _core.Frames.RunFrame();
        }

        // The first row's signal set to the tables of the language's locale.
        public Action OneTo(TextLanguage language)
        {
            LocaleData tables = TablesOf(language);
            return () => _signals[0].Set(tables);
        }

        // Every row's signal set in one batch, or the shared signal set.
        public Action AllTo(TextLanguage language)
        {
            LocaleData tables = TablesOf(language);
            if (!_own)
            {
                return () => _shared.Set(tables);
            }

            Action setAll = () =>
            {
                foreach (Signal<LocaleData> signal in _signals)
                {
                    signal.Set(tables);
                }
            };
            return () => ReactiveRuntime.Batch(setAll);
        }

        // One change: the microseconds of the change, of the layout pass after it, of the frame after that, and of the frames after
        // it until the frames ask for none; the bytes of the four; the frames run.
        public SwitchSample Switch(Action change)
        {
            WindowFrames frames = _core.Frames;
            _scheduler.Requested = false;
            long before = GC.GetAllocatedBytesForCurrentThread();
            long start = Stopwatch.GetTimestamp();
            change();
            long changed = Stopwatch.GetTimestamp();
            LayoutEngine.RunLayoutPass(_tree);
            long laidOut = Stopwatch.GetTimestamp();
            _scheduler.Requested = false;
            frames.RunFrame();
            long drawn = Stopwatch.GetTimestamp();
            int run = 1;
            while (_scheduler.Requested && run <= MaxSettleFrames)
            {
                _scheduler.Requested = false;
                frames.RunFrame();
                run++;
            }

            long settled = Stopwatch.GetTimestamp();
            long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
            if (_scheduler.Requested)
            {
                throw new InvalidOperationException("The frames still asked for a frame after the change and 10 frames more.");
            }

            return new SwitchSample(
                Stopwatch.GetElapsedTime(start, changed).TotalMicroseconds,
                Stopwatch.GetElapsedTime(changed, laidOut).TotalMicroseconds,
                Stopwatch.GetElapsedTime(laidOut, drawn).TotalMicroseconds,
                Stopwatch.GetElapsedTime(drawn, settled).TotalMicroseconds,
                bytes,
                run
            );
        }

        // The first and the last row's leaves have the languages.
        public void Check(TextLanguage first, TextLanguage last)
        {
            if (_tree.TextStyleOf(_leaves[0]).Language != first || _tree.TextStyleOf(_leaves[^1]).Language != last)
            {
                throw new InvalidOperationException("The change did not give the first and the last row the languages expected.");
            }
        }

        public void Dispose()
        {
            // The core disposes the root scope, which owns the rows and the locale effects, then the window and the atlas.
            _core.Dispose();
            _atlas.Dispose();
            _text.Dispose();
            _fonts.Dispose();
        }

        private static LocaleData TablesOf(TextLanguage language) =>
            language == TextLanguage.FromTag(CldrLocales.Ja.Locale.ToLanguageTag()) ? CldrLocales.Ja : CldrLocales.En;

        private Element Root()
        {
            _owner = Scope.Current;
            _holder = Elements.Column();
            return _holder;
        }

        // The rows, each a text leaf wrapped in Localization.Provide: with a new signal each (own) or with the scene's (shared).
        private Element MakeRows()
        {
            var rows = new Element[_labels.Length];
            for (int i = 0; i < rows.Length; i++)
            {
                IReadOnlySignal<LocaleData> tables = _own ? _signals[i] = Signal.Create(CldrLocales.En) : _shared;
                string label = _labels[i];
                int index = i;
                rows[i] = Localization.Provide(tables, () =>
                {
                    Element leaf = Elements.Text(label);
                    _leaves[index] = leaf.Node;
                    return leaf;
                });
            }

            return Elements.Column(rows);
        }
    }
}
