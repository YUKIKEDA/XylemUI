using System.Diagnostics;
using System.Numerics;
using XylemUI.Platform.Windows;
using XylemUI.Text;
using static XylemUI.Elements;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.E2E;

// Scratch scenes of row B4's design PR (Issue #1095): the measurements the Grill's rounds 1 and 2 left to the design PR.
//   b4-select [set|model]: 100,000 items in a virtualized list; select all, clear, and toggle one after all, with the selection as a
//     Signal<IReadOnlySet<int>> or as a model that keeps "all but these" (round 1 Q2).
//   b4-tree: 1,000 roots flattened into one virtualized list; the third root opens and closes its 10,000 children.
//   b4-table [both|nested] [columns] [hidden]: 100,000 rows of fixed-width cells; one box that scrolls both axes (round 1 Q15 (a),
//     a scratch change in Core) or a vertical list inside a horizontal box (Q15 (b)); horizontal and vertical scrolls.
internal static class B4DesignCost
{
    private const int Samples = 61;
    private const int Frames = 1_000;
    private const int Warmup = 200;

    public static int Run(string[] args)
    {
        UiThread.Initialize();
        _ = Stopwatch.GetTimestamp();
        string scene = args[0];
        string variant = args.Length > 1 ? args[1] : string.Empty;
        using var report = new Report(scene + "-" + string.Join("-", args.Skip(1)));
        using var s = new Scene();
        switch (scene)
        {
            case "b4-select":
                s.BuildSelect(report, variant == "model");
                s.Measure(report, "all_", s.SelectAll, s.ClearSelection, s.CheckAll);
                s.Measure(report, "clear_", s.ClearSelection, s.SelectAll, s.CheckNone);
                s.SelectAll();
                s.RunFrame();
                s.Measure(report, "toggle_", s.ToggleOne, s.ToggleOne, s.CheckToggled);
                break;
            case "b4-tree":
                s.BuildTree(report, variant == "far" ? 991 : 3);
                s.Measure(report, "open_", s.Open, s.Close, s.CheckOpen);
                s.Measure(report, "close_", s.Close, s.Open, s.CheckClosed);
                break;
            default:
                int columns = args.Length > 2 ? int.Parse(args[2], System.Globalization.CultureInfo.InvariantCulture) : 100;
                bool hidden = args.Length > 3 && args[3] == "hidden";
                s.BuildTable(report, variant == "both", columns, hidden);
                if (!hidden && columns > 12)
                {
                    s.Measure(report, "hscroll_", s.ScrollX, null, s.CheckScrollX);
                }

                s.Measure(report, "vsmall_", s.ScrollYSmall, null, s.CheckScrollY);
                s.Measure(report, "vdeep_", s.ScrollYSmallDeep, null, s.CheckScrollY);
                s.Measure(report, "vscroll_", s.ScrollY, null, s.CheckScrollY);
                break;
        }

        return 0;
    }

    private static double Median(double[] values)
    {
        double[] sorted = [.. values];
        Array.Sort(sorted);
        return sorted[sorted.Length / 2];
    }

    private readonly record struct Entry(int Key, int Level);

    // The two forms of a selection that rows read.
    private interface ISelection
    {
        bool IsSelected(int key);

        int Count(int items);

        void SelectAll(IReadOnlyList<int> items);

        void Clear();

        void Toggle(int key);
    }

    // Round 1 Q2 (a): the precedent's set; select all writes a new set of every key.
    private sealed class SetSelection : ISelection
    {
        private static readonly HashSet<int> Empty = [];
        private readonly Signal<IReadOnlySet<int>> _set = Signal.Create<IReadOnlySet<int>>(Empty);

        public bool IsSelected(int key) => _set.Get().Contains(key);

        public int Count(int items) => _set.Peek().Count;

        public void SelectAll(IReadOnlyList<int> items)
        {
            var all = new HashSet<int>(items.Count);
            for (int i = 0; i < items.Count; i++)
            {
                _ = all.Add(items[i]);
            }

            _set.Set(all);
        }

        public void Clear() => _set.Set(Empty);

        public void Toggle(int key)
        {
            var next = new HashSet<int>(_set.Peek());
            if (!next.Remove(key))
            {
                _ = next.Add(key);
            }

            _set.Set(next);
        }
    }

    // Round 1 Q2 (b): explicit keys, or "all but these"; one version signal that the readers depend on.
    private sealed class ModelSelection : ISelection
    {
        private readonly Signal<int> _version = Signal.Create(0);
        private readonly HashSet<int> _explicit = [];
        private readonly HashSet<int> _excluded = [];
        private bool _all;

        public bool IsSelected(int key)
        {
            _ = _version.Get();
            return _all ? !_excluded.Contains(key) : _explicit.Contains(key);
        }

        public int Count(int items) => _all ? items - _excluded.Count : _explicit.Count;

        public void SelectAll(IReadOnlyList<int> items)
        {
            _explicit.Clear();
            _excluded.Clear();
            _all = true;
            _version.Set(_version.Peek() + 1);
        }

        public void Clear()
        {
            _explicit.Clear();
            _excluded.Clear();
            _all = false;
            _version.Set(_version.Peek() + 1);
        }

        public void Toggle(int key)
        {
            HashSet<int> set = _all ? _excluded : _explicit;
            if (!set.Remove(key))
            {
                _ = set.Add(key);
            }

            _version.Set(_version.Peek() + 1);
        }
    }

    private sealed class Scene : IDisposable
    {
        private readonly DirectWriteFontProvider _fonts = new();
        private readonly GlyphAtlas _atlas = new(static () => new DirectWriteGlyphRasterizer());
        private readonly UiTree _tree;
        private readonly WindowFrames _frames;
        private readonly NodeHandle _root;
        private ScopeHandle _scope;
        private ISelection _selection = null!;
        private List<int> _keys = null!;
        private int _effects;
        private int _selectedSeen;
        private int _rowsMade;
        private bool _toggled;
        private Signal<IReadOnlyList<Entry>> _flat = null!;
        private Entry[] _closed = null!;
        private Entry[] _children = null!;
        private VirtualListState _list = null!;
        private ScrollState _body = null!;
        private ScrollState? _header;
        private ScrollState? _outer;
        private float _maxX;
        private int _step;
        private int _at;
        private Vector2 _last;

        public Scene()
        {
            _tree = new UiTree(new TextContext(_fonts));
            _root = _tree.CreateNode(new LayoutStyle());
            _frames = new WindowFrames(_tree, _root, new NoTarget(), _atlas, new NoScheduler(), default);
        }

        public void RunFrame() => _frames.RunFrame();

        // 100,000 rows of a text and a box, 24 logical pixels each; each row has an effect that reads whether its key is selected.
        public void BuildSelect(Report report, bool model)
        {
            _selection = model ? new ModelSelection() : new SetSelection();
            _keys = [.. Enumerable.Range(0, 100_000)];
            IReadOnlySignal<IReadOnlyList<int>> items = Signal.Create<IReadOnlyList<int>>(_keys);
            _list = new VirtualListState();
            Build(() =>
                Box()
                    .Width(1200)
                    .Height(800)
                    .Overflow(Overflow.Visible, Overflow.Scroll)
                    .VirtualFor(
                        items,
                        static k => k,
                        item =>
                        {
                            int key = item.Get();
                            _ = Effect.Create(() =>
                            {
                                _effects++;
                                if (_selection.IsSelected(item.Get()))
                                {
                                    _selectedSeen++;
                                }
                            });
                            return Row(Elements.Text($"Item {key}"), Box().Width(8).Height(8).Background(Color.FromRgb(0x3F4A66)));
                        },
                        _list,
                        new VirtualOptions { FixedExtent = 24 }
                    )
            );
            _frames.Resize(new Size(1200, 800), 1);
            _frames.RunFrame();
            report.Number("nodes", Count(_root));
        }

        public void SelectAll()
        {
            ResetCounts();
            _selection.SelectAll(_keys);
        }

        public void ClearSelection()
        {
            ResetCounts();
            _selection.Clear();
        }

        public void ToggleOne()
        {
            ResetCounts();
            _selection.Toggle(5);
            _toggled = !_toggled;
        }

        public bool CheckAll() => _effects > 0 && _selectedSeen == _effects && _selection.Count(_keys.Count) == _keys.Count;

        public bool CheckNone() => _effects > 0 && _selectedSeen == 0 && _selection.Count(_keys.Count) == 0;

        public bool CheckToggled() => _effects > 0 && _selection.IsSelected(5) == !_toggled && _selection.Count(_keys.Count) == (_toggled ? 99_999 : 100_000);

        // 1,000 roots; the third has 10,000 children, flattened after it when it is open.
        public void BuildTree(Report report, int at)
        {
            _at = at;
            _closed = new Entry[1_000];
            for (int i = 0; i < _closed.Length; i++)
            {
                _closed[i] = new Entry(i, 0);
            }

            _children = new Entry[10_000];
            for (int i = 0; i < _children.Length; i++)
            {
                _children[i] = new Entry(1_000_000 + i, 1);
            }

            _flat = Signal.Create<IReadOnlyList<Entry>>(_closed);
            _list = new VirtualListState();
            Build(() =>
                Box()
                    .Width(1200)
                    .Height(800)
                    .Overflow(Overflow.Visible, Overflow.Scroll)
                    .VirtualFor(
                        _flat,
                        static e => e.Key,
                        item =>
                        {
                            _rowsMade++;
                            Entry e = item.Get();
                            return Row(Box().Width(8 + (16 * e.Level)).Height(8), Elements.Text(e.Level == 0 ? $"Folder {e.Key}" : $"File {e.Key}"));
                        },
                        _list,
                        new VirtualOptions { FixedExtent = 24 }
                    )
            );
            _frames.Resize(new Size(1200, 800), 1);
            _frames.RunFrame();
            report.Number("nodes", Count(_root));
        }

        // The flattening a tree does when a node opens: a new list with the node's children after it.
        public void Open()
        {
            ResetCounts();
            var flat = new Entry[_closed.Length + _children.Length];
            Array.Copy(_closed, 0, flat, 0, _at);
            Array.Copy(_children, 0, flat, _at, _children.Length);
            Array.Copy(_closed, _at, flat, _at + _children.Length, _closed.Length - _at);
            _flat.Set(flat);
        }

        public void Close()
        {
            ResetCounts();
            _flat.Set(_closed);
        }

        public bool CheckOpen() => _flat.Peek().Count == 11_000 && (_at > 100 || _rowsMade > 0);

        public bool CheckClosed() => _flat.Peek().Count == 1_000 && (_at > 100 || _rowsMade > 0);

        // 100,000 rows of fixed-width cells (100 logical pixels, a text each) and a header row of the same columns.
        public void BuildTable(Report report, bool both, int columns, bool hidden)
        {
            IReadOnlySignal<IReadOnlyList<int>> items = Signal.Create<IReadOnlyList<int>>([.. Enumerable.Range(0, 100_000)]);
            _list = new VirtualListState();
            _body = _list.Scroll;
            Element Cells(Func<int, string> text)
            {
                var cells = new Element[columns];
                for (int c = 0; c < columns; c++)
                {
                    cells[c] = Box(Elements.Text(text(c))).Width(100).Height(24);
                    if (hidden && c >= 12)
                    {
                        _ = cells[c].Visibility(Visibility.Hidden);
                    }
                }

                return Row(cells).Width(columns * 100);
            }

            Element Body(float width) =>
                Box()
                    .Width(width)
                    .Height(776)
                    .Overflow(both ? Overflow.Scroll : Overflow.Visible, Overflow.Scroll)
                    .VirtualFor(
                        items,
                        static k => k,
                        item =>
                        {
                            _rowsMade++;
                            int r = item.Get();
                            return Cells(c => $"{r}.{c}");
                        },
                        _list,
                        new VirtualOptions { FixedExtent = 24 }
                    );

            Build(() =>
            {
                if (both)
                {
                    _header = new ScrollState();
                    Element header = Box(Cells(c => $"Column {c}")).Width(1200).Height(24).Overflow(Overflow.Hidden, Overflow.Visible).ScrollState(_header);
                    return Column(header, Body(1200));
                }

                _outer = new ScrollState();
                return Box(Column(Cells(c => $"Column {c}"), Body(columns * 100)))
                    .Width(1200)
                    .Height(800)
                    .Overflow(Overflow.Scroll, Overflow.Clip)
                    .ScrollState(_outer);
            });
            _maxX = (columns * 100) - 1200;
            _frames.Resize(new Size(1200, 800), 1);
            _frames.RunFrame();
            report.Number("nodes", Count(_root));
            report.Number("rows_made_first", _rowsMade);
        }

        // 7 logical pixels a frame, across the columns and back.
        public void ScrollX()
        {
            ResetCounts();
            _step++;
            int span = (int)(_maxX / 7);
            float x = 7 * Math.Abs((_step % (2 * span)) - span);
            if (_header is { } header)
            {
                _body.ScrollTo(new Vector2(x, _body.OffsetValue.Y));
                header.ScrollTo(new Vector2(x, 0));
            }
            else
            {
                _outer!.ScrollTo(new Vector2(x, 0));
            }
        }

        // 2 logical pixels a frame inside the made range: no row is made.
        // The same small steps 1,000,008 logical pixels down, where the rows' texts have five digits as most of ScrollY's do.
        public void ScrollYSmallDeep()
        {
            ResetCounts();
            _step++;
            float y = 1_000_008 + (2 * Math.Abs((_step % 20) - 10));
            _body.ScrollTo(new Vector2(_body.OffsetValue.X, y));
        }

        public void ScrollYSmall()
        {
            ResetCounts();
            _step++;
            float y = 2 * Math.Abs((_step % 20) - 10);
            _body.ScrollTo(new Vector2(_body.OffsetValue.X, y));
        }

        // 37 logical pixels a frame down the list: one or two rows are made and released each frame.
        public void ScrollY()
        {
            ResetCounts();
            _step++;
            _body.ScrollTo(new Vector2(_body.OffsetValue.X, 37 * (_step % 50_000)));
        }

        public bool CheckScrollX() => Moved();

        public bool CheckScrollY() => Moved();

        private bool Moved()
        {
            Vector2 now = _outer is { } outer ? outer.OffsetValue + _body.OffsetValue : _body.OffsetValue;
            bool moved = now != _last;
            _last = now;
            return moved;
        }

        private void ResetCounts()
        {
            _effects = 0;
            _selectedSeen = 0;
            _rowsMade = 0;
        }

        // Times the input, the layout pass, and the frame after it over the samples; then the bytes of 1,000 frames, the input's and
        // the frame's apart. A reset, when given, runs between the measured inputs with its own frame, untimed and uncounted.
        public void Measure(Report report, string prefix, Action input, Action? reset, Func<bool> check)
        {
            for (int i = 0; i < Warmup; i++)
            {
                input();
                _frames.RunFrame();
                if (reset is not null)
                {
                    reset();
                    _frames.RunFrame();
                }
            }

            var change = new double[Samples];
            var layout = new double[Samples];
            var draw = new double[Samples];
            int failed = 0;
            int made = 0;
            long faults = PageFaults();
            int gen0 = GC.CollectionCount(0);
            int gen1 = GC.CollectionCount(1);
            int gen2 = GC.CollectionCount(2);
            var sampleFaults = new long[Samples];
            var sampleGen2 = new int[Samples];
            for (int i = 0; i < Samples; i++)
            {
                long faultsBefore = PageFaults();
                int gen2Before = GC.CollectionCount(2);
                long start = Stopwatch.GetTimestamp();
                input();
                long changed = Stopwatch.GetTimestamp();
                sampleFaults[i] = PageFaults() - faultsBefore;
                sampleGen2[i] = GC.CollectionCount(2) - gen2Before;
                LayoutEngine.RunLayoutPass(_tree);
                long laidOut = Stopwatch.GetTimestamp();
                _frames.RunFrame();
                long drawn = Stopwatch.GetTimestamp();
                change[i] = Stopwatch.GetElapsedTime(start, changed).TotalMicroseconds;
                layout[i] = Stopwatch.GetElapsedTime(changed, laidOut).TotalMicroseconds;
                draw[i] = Stopwatch.GetElapsedTime(laidOut, drawn).TotalMicroseconds;
                made += _rowsMade;
                if (!check())
                {
                    failed++;
                }

                if (reset is not null)
                {
                    reset();
                    _frames.RunFrame();
                }
            }

            report.Number(prefix + "page_faults_per_sample", (double)(PageFaults() - faults) / Samples);
            report.Number(prefix + "gen0_in_samples", GC.CollectionCount(0) - gen0);
            report.Number(prefix + "gen1_in_samples", GC.CollectionCount(1) - gen1);
            report.Number(prefix + "gen2_in_samples", GC.CollectionCount(2) - gen2);
            double[] sorted = [.. change.Order()];

            // The input's samples split by what ran inside them: a gen 2 collection, page faults without one, or neither.
            double[] withGc = [.. change.Where((_, i) => sampleGen2[i] > 0)];
            double[] faultsOnly = [.. change.Where((_, i) => sampleGen2[i] == 0 && sampleFaults[i] > 0)];
            double[] neither = [.. change.Where((_, i) => sampleGen2[i] == 0 && sampleFaults[i] == 0)];
            report.Number(prefix + "samples_with_gen2", withGc.Length);
            report.Number(prefix + "samples_faults_only", faultsOnly.Length);
            report.Number(prefix + "samples_neither", neither.Length);
            report.Number(prefix + "input_us_p50_with_gen2", withGc.Length > 0 ? Median(withGc) : -1);
            report.Number(prefix + "input_us_p50_faults_only", faultsOnly.Length > 0 ? Median(faultsOnly) : -1);
            report.Number(prefix + "input_us_p50_neither", neither.Length > 0 ? Median(neither) : -1);
            report.Number(prefix + "faults_p50_faults_only", faultsOnly.Length > 0 ? Median([.. sampleFaults.Where((f, i) => sampleGen2[i] == 0 && f > 0).Select(f => (double)f)]) : -1);
            report.Number(prefix + "input_us_min", sorted[0]);
            report.Number(prefix + "input_us_p90", sorted[Samples * 9 / 10]);
            report.Number(prefix + "input_us_p50", Median(change));
            report.Number(prefix + "layout_us_p50", Median(layout));
            report.Number(prefix + "layout_us_max", layout.Max());
            report.Number(prefix + "frame_us_p50", Median(draw));
            report.Number(prefix + "frame_us_max", draw.Max());
            report.Number(prefix + "total_us_p50", Median([.. change.Select((c, i) => c + layout[i] + draw[i])]));
            report.Number(prefix + "failed_checks", failed);
            report.Number(prefix + "rows_made_per_sample", (double)made / Samples);
            long inputBytes = 0;
            long frameBytes = 0;
            int madeCounted = 0;
            for (int i = 0; i < Frames; i++)
            {
                long before = GC.GetAllocatedBytesForCurrentThread();
                input();
                long between = GC.GetAllocatedBytesForCurrentThread();
                _frames.RunFrame();
                long after = GC.GetAllocatedBytesForCurrentThread();
                inputBytes += between - before;
                frameBytes += after - between;
                madeCounted += _rowsMade;
                if (reset is not null)
                {
                    reset();
                    _frames.RunFrame();
                }
            }

            report.Number(prefix + "input_bytes_per_1000", inputBytes);
            report.Number(prefix + "frame_bytes_per_1000", frameBytes);
            report.Number(prefix + "rows_made_in_1000", madeCounted);
        }

        // The page faults of the process since it started, soft ones included (as KeymapCost reads them).
        private static unsafe long PageFaults()
        {
            TerraFX.Interop.Windows.PROCESS_MEMORY_COUNTERS counters;
            TerraFX.Interop.Windows.HANDLE process = TerraFX.Interop.Windows.Windows.GetCurrentProcess();
            uint size = (uint)sizeof(TerraFX.Interop.Windows.PROCESS_MEMORY_COUNTERS);
            if (TerraFX.Interop.Windows.Windows.K32GetProcessMemoryInfo(process, &counters, size).Value == 0)
            {
                throw new InvalidOperationException("GetProcessMemoryInfo did not return the page faults of the process.");
            }

            return counters.PageFaultCount;
        }

        public void Dispose()
        {
            Scope.Dispose(_scope);
            _atlas.Dispose();
            _fonts.Dispose();
        }

        private void Build(Func<Element> content)
        {
            UiTree.Current = _tree;
            try
            {
                _scope = Scope.Create(() => _tree.AppendChild(_root, content().Node));
            }
            finally
            {
                UiTree.Current = null;
            }
        }

        private int Count(NodeHandle node)
        {
            int count = 1;
            for (NodeHandle c = _tree.Nodes.GetRef(node).FirstChild; !c.IsNone; c = _tree.Nodes.GetRef(c).NextSibling)
            {
                count += Count(c);
            }

            return count;
        }
    }

    private sealed class NoTarget : IRenderTarget
    {
        public void Draw(ReadOnlySpan<DisplayList> lists, Color clearColor, GlyphAtlas atlas, TextureCache images) { }

        public void Present() { }
    }

    private sealed class NoScheduler : IFrameScheduler
    {
        public void RequestFrame(Action callback) { }

        public void CancelFrame() { }
    }
}
