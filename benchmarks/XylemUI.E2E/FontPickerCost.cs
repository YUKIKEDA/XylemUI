using System.Diagnostics;
using XylemUI.Platform.Windows;
using XylemUI.Text;
using XylemUI.Theme.Fluent;
using static XylemUI.Elements;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.E2E;

// The costs of Fluent.FontPicker over the fonts of the machine (row B2b, Issue #1595, design §13.1, "フォントの選択（FontPicker）"): each
// name drawn in its own font, or in the text's with a sample. A window of 420 x 600 in the light Fluent theme with no GPU: the glyphs
// are rasterized, and the target draws nothing. A run is one process, since a font is opened once in it: the frames of the first
// scroll have no second sample.
//
// The picker's value is the first family. Enter opens the list; then the focus goes to the end, a row a frame (Down), or a page a
// frame (--pages, PageDown). Each frame is timed whole, the input and the frame.
// - families, open_fonts_first, open_fonts_end: the rows of the list; the fonts open after the first open, and at the end. same_names:
//   the families left out of the list because one with the same name, whatever its case, is in it. list: the rows' names in order.
//   A key's frames are its own and those after it in which names take their turns (FontTurns): every one is timed by itself, and
//   key_frames_max is the most that one key had.
// - make_us: the picker made and its first frame, which reads the families; open_first_us, open_first_bytes: the first open's frame;
//   open_next_us_max, open_next_over_16_7: the longest of the frames after it, and how many took longer than a frame of 60 Hz.
// - new_us_p50, _p95, _max, new_frames: the frames in which a font was opened; kept_us_p50, _p95, _max, kept_frames: the others.
// - slowest: the five longest of the frames after the first open, as key/turn us, of them the time in the fonts' provider and
//   from the first call of the glyph rasterizers to the end of the last (on whichever threads), and the fonts it opened: key 1 is the first Down or PageDown, and turn 0 its own frame.
// - new_over_16_7: how many frames took longer than a frame of 60 Hz.
// - private_mb, working_mb, managed_mb: the process's memory after the end less that before the picker was made, with the window, the
//   theme, and the provider there (and "A" drawn).
// - back_*: a row a frame from the end to the start, with every font open: its times, and the bytes of all of it over the rows
//   (back_bytes_per_frame), which the rows that come into view allocate; still_bytes: 1,000 frames in which nothing changes; hover_bytes:
//   the pointer between two rows, 1,000 frames.
// - open_again_us_p50, open_again_bytes: 31 more opens, closed after each.
internal static class FontPickerCost
{
    private const int Frames = 1_000;
    private const int Opens = 31;

    public static int Run(bool pages)
    {
        UiThread.Initialize();

        // The clock's first read runs Stopwatch's static constructor: before any counted window (.cursor/rules/bench.mdc).
        _ = Stopwatch.GetTimestamp();
        _ = Stopwatch.Frequency;
        using var report = new Report(pages ? "font-picker-pages" : "font-picker");
        using var process = Process.GetCurrentProcess();
        using var scene = new PickerScene();
        (double privateBefore, double workingBefore, double managedBefore) = Memory(process);
        report.Number("make_us", PickerScene.Time(scene.Make).Us);
        report.Number("families", scene.Families);
        report.Number("same_names", scene.SameNames);

        // The atlas takes half of them for its threads, and a run pinned to one processor may read them before or after the pin.
        report.Number("processors", Environment.ProcessorCount);
        (double openUs, long openBytes) = PickerScene.Time(() => scene.Press(Key.Enter));
        scene.CheckOpen();
        report.Number("open_first_us", openUs);
        report.Number("open_first_bytes", openBytes);
        List<double> next = scene.Turns();
        report.Number("open_next_us_max", next.Count == 0 ? 0 : next.Max());
        report.Number("open_next_over_16_7", next.Count(us => us > 16_700));
        report.Number("open_fonts_first", scene.OpenFonts);

        var opened = new List<double>();
        var kept = new List<double>();
        var slow = new List<(double Us, string Text)>();
        int moved = 0;
        int frames = 0;
        while (true)
        {
            int fonts = scene.OpenFonts;
            scene.StartFrame();
            double us = PickerScene.Time(() => scene.Press(pages ? Key.PageDown : Key.Down)).Us;
            if (!scene.Moved)
            {
                break;
            }

            moved++;
            Note(0, us, scene.ResolveUs, scene.RasterUs, scene.OpenFonts - fonts);
            (scene.OpenFonts > fonts ? opened : kept).Add(us);
            List<double> turns = scene.Turns(Note);
            opened.AddRange(turns);
            frames = Math.Max(frames, turns.Count + 1);
        }

        void Note(int turn, double us, double resolveUs, double rasterUs, int fonts) =>
            slow.Add((us, FormattableString.Invariant($"{moved}/{turn} {us:0} {resolveUs:0} {rasterUs:0} {fonts}")));

        if (!pages && moved != scene.Families - 1)
        {
            throw new InvalidOperationException($"The keys moved over {moved} rows of {scene.Families}.");
        }

        report.Number("new_over_16_7", opened.Concat(kept).Count(us => us > 16_700));
        report.Number("key_frames_max", frames);
        report.Text("slowest", string.Join('|', slow.OrderByDescending(frame => frame.Us).Take(5).Select(frame => frame.Text)));
        Write(report, "new", opened);
        Write(report, "kept", kept);
        report.Number("open_fonts_end", scene.OpenFonts);
        (double privateAfter, double workingAfter, double managedAfter) = Memory(process);
        report.Number("private_mb", privateAfter - privateBefore);
        report.Number("working_mb", workingAfter - workingBefore);
        report.Number("managed_mb", managedAfter - managedBefore);

        // Back to the start and to the end once more, so that what the lists grow to is there; then the frames counted.
        scene.Press(Key.Up);
        while (scene.Moved)
        {
            scene.Press(Key.Up);
        }

        scene.Press(Key.End);
        var back = new List<double>();
        long bytes = 0;
        for (int i = 1; i < scene.Families; i++)
        {
            (double us, long frame) = PickerScene.Time(() => scene.Press(Key.Up));
            back.Add(us);
            bytes += frame;
        }

        Write(report, "back", back);
        report.Number("back_bytes_per_frame", (double)bytes / back.Count);
        report.Number("still_bytes", scene.Bytes(static () => { }));
        report.Number("hover_bytes", scene.Bytes(scene.Hover));

        var again = new List<double>();
        long againBytes = 0;
        for (int i = -3; i < Opens; i++)
        {
            scene.Press(Key.Escape);
            (double us, long frame) = PickerScene.Time(() => scene.Press(Key.Enter));
            scene.CheckOpen();
            if (i >= 0)
            {
                again.Add(us);
                againBytes = frame;
            }
        }

        Write(report, "open_again", again);
        report.Number("open_again_bytes", againBytes);
        report.Text("list", scene.List);
        return 0;
    }

    private static void Write(Report report, string name, List<double> values)
    {
        double[] sorted = [.. values.Order()];
        report.Number(name + "_frames", sorted.Length);
        report.Number(name + "_us_p50", sorted.Length == 0 ? -1 : sorted[sorted.Length / 2]);
        report.Number(name + "_us_p95", sorted.Length == 0 ? -1 : sorted[(int)(sorted.Length * 0.95)]);
        report.Number(name + "_us_max", sorted.Length == 0 ? -1 : sorted[^1]);
    }

    private static (double Private, double Working, double Managed) Memory(Process process)
    {
        double managed = GC.GetTotalMemory(forceFullCollection: true) / 1048576.0;
        process.Refresh();
        return (process.PrivateMemorySize64 / 1048576.0, process.WorkingSet64 / 1048576.0, managed);
    }

    private sealed class PickerScene : IDisposable
    {
        private readonly DirectWriteFontProvider _fonts = new();
        private readonly TimedFonts _timed;
        private readonly RasterClock _raster = new();
        private readonly GlyphAtlas _atlas;
        private readonly UiTree _tree;
        private readonly NodeHandle _root;
        private readonly WindowFrames _frames;
        private readonly WindowInput _input;
        private readonly Signal<string?> _value;
        private readonly Signal<bool> _shown = Signal.Create(false);
        private readonly ScopeHandle _scope;
        private NodeHandle _box;
        private bool _hovered;

        public PickerScene()
        {
            _timed = new TimedFonts(_fonts);
            _atlas = new GlyphAtlas(() => new TimedRasterizer(new DirectWriteGlyphRasterizer(), _raster));
            _tree = new UiTree(new TextContext(_timed));
            _root = _tree.CreateNode(new LayoutStyle());
            _frames = new WindowFrames(_tree, _root, new NoTarget(), _atlas, new NoScheduler(), default);
            _input = new WindowInput(_tree, _frames, new NoPlatform());
            _value = Signal.Create<string?>(null);
            var theme = Signal.Create(FluentTheme.Create(ThemeVariant.Light, Density.Standard, null));
            UiWindow.Current = _tree.MainWindow;
            try
            {
                _scope = Scope.Create(() =>
                {
                    Func<Element> picker = () =>
                    {
                        Element box = Fluent.FontPicker(_value);
                        _box = box.Node;
                        return box;
                    };
                    Func<Element> window = () => Column(Elements.Text("A"), Show(_shown, picker)).AlignItems(AlignItems.FlexStart);
                    _tree.AppendChild(
                        _root,
                        Localization.Provide(Signal.Create(CldrLocales.En), () => FluentTheme.Current.Provide(theme, window)).Node
                    );
                });
            }
            finally
            {
                UiWindow.Current = null;
            }

            // The window is active, so that the select's focus moves.
            _input.SetActive(true);
            _frames.Resize(new Size(420, 600), 1);
            _frames.RunFrame();
        }

        public int OpenFonts => _fonts.OpenFonts;

        // The time in the provider since the frame's start.
        public double ResolveUs => Stopwatch.GetElapsedTime(0, _timed.Ticks).TotalMicroseconds;

        // The time from the first call of the glyph rasterizers since the frame's start to the end of the last.
        public double RasterUs => _raster.Us;

        public void StartFrame()
        {
            _timed.Ticks = 0;
            _raster.Clear();
        }

        public int Families => Rows().Count();

        // The families whose name the list has already, in another case: the list has one row for both.
        public int SameNames => _fonts.FontFamilies(TextLanguage.FromTag("en")).Count - Families;

        // Whether the last key moved the focus to another row.
        public bool Moved { get; private set; }

        // The picker made, and its frame. The value is the first family, whose row the list opens at.
        public void Make()
        {
            _value.Set(Sorted().First().Name);
            _shown.Set(true);
            _frames.RunFrame();
            if (!_tree.MainWindow.Focus.Focus(_box))
            {
                throw new InvalidOperationException("The picker does not take the focus.");
            }

            _frames.RunFrame();
        }

        /// <summary>Gets the shown names of the list's rows, in its order.</summary>
        public string List => string.Join('|', Sorted().Select(family => family.DisplayName));

        // The list's rows, by the picker's rules (FontPicker.FontList): one for each name, whatever its case, sorted by the shown name.
        // "ADLaM Display" comes after "Abadi" in it, and before by the code points of the letters.
        private IEnumerable<FontFamilyName> Rows() =>
            _fonts.FontFamilies(TextLanguage.FromTag("en")).DistinctBy(family => family.Name, StringComparer.OrdinalIgnoreCase);

        private IOrderedEnumerable<FontFamilyName> Sorted() =>
            Rows().OrderBy(family => family.DisplayName, StringComparer.OrdinalIgnoreCase).ThenBy(family => family.Name, StringComparer.Ordinal);

        public void CheckOpen()
        {
            if (_tree.MainWindow.Popups.Count != 1)
            {
                throw new InvalidOperationException("Enter did not open the list.");
            }
        }

        public void Press(Key key)
        {
            NodeHandle focused = _tree.MainWindow.Focus.Focused;
            _ = _input.Handle(new KeyInput(KeyEventKind.Down, key, PhysicalKey.None, default, KeyModifiers.None, false, TimeSpan.Zero));
            _frames.RunFrame();
            Moved = _tree.MainWindow.Focus.Focused != focused;
        }

        // The times of the frames after a key's in which a font was opened, until four in a row open none.
        public List<double> Turns(Action<int, double, double, double, int>? note = null)
        {
            var times = new List<double>();
            for (int idle = 0; idle < 4; )
            {
                int fonts = OpenFonts;
                StartFrame();
                double us = Time(_frames.RunFrame).Us;
                if (OpenFonts > fonts)
                {
                    times.Add(us);
                    note?.Invoke(times.Count, us, ResolveUs, RasterUs, OpenFonts - fonts);
                    idle = 0;
                }
                else
                {
                    idle++;
                }
            }

            return times;
        }

        // The pointer between two rows in view.
        public void Hover()
        {
            _hovered = !_hovered;
            _input.Handle(
                new PointerInput(
                    PointerInputKind.Move,
                    60,
                    _hovered ? 120 : 200,
                    PointerButton.None,
                    PointerButtons.None,
                    KeyModifiers.None,
                    0,
                    TimeSpan.Zero,
                    PointerType.Mouse
                )
            );
            _frames.RunFrame();
        }

        public static (double Us, long Bytes) Time(Action frame)
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            long start = Stopwatch.GetTimestamp();
            frame();
            double us = Stopwatch.GetElapsedTime(start).TotalMicroseconds;
            return (us, GC.GetAllocatedBytesForCurrentThread() - before);
        }

        public long Bytes(Action input)
        {
            for (int i = 0; i < 100; i++)
            {
                input();
                _frames.RunFrame();
            }

            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < Frames; i++)
            {
                input();
                _frames.RunFrame();
            }

            return GC.GetAllocatedBytesForCurrentThread() - before;
        }

        public void Dispose()
        {
            Scope.Dispose(_scope);
            _atlas.Dispose();
            _fonts.Dispose();
        }
    }

    // The provider of the OS's fonts, with the time in it counted.
    private sealed class TimedFonts(DirectWriteFontProvider fonts) : IFontProvider
    {
        public event Action? FontsChanged
        {
            add => fonts.FontsChanged += value;
            remove => fonts.FontsChanged -= value;
        }

        public long Ticks { get; set; }

        public FontMatch ResolveFont(ReadOnlySpan<char> text, int start, TextLanguage language, in FontRequest request)
        {
            long from = Stopwatch.GetTimestamp();
            FontMatch match = fonts.ResolveFont(text, start, language, request);
            Ticks += Stopwatch.GetTimestamp() - from;
            return match;
        }

        public IReadOnlyList<FontFamilyName> FontFamilies(TextLanguage language) => fonts.FontFamilies(language);
    }

    // When the rasterizers of a frame were first called, and when the last call of theirs ended.
    private sealed class RasterClock
    {
        private readonly Lock _lock = new();
        private long _first = long.MaxValue;
        private long _last;

        public double Us => _last == 0 ? 0 : Stopwatch.GetElapsedTime(_first, _last).TotalMicroseconds;

        public void Clear() => (_first, _last) = (long.MaxValue, 0);

        public void Add(long from)
        {
            long to = Stopwatch.GetTimestamp();
            lock (_lock)
            {
                _first = Math.Min(_first, from);
                _last = Math.Max(_last, to);
            }
        }
    }

    private sealed class TimedRasterizer(DirectWriteGlyphRasterizer rasterizer, RasterClock clock)
        : IGlyphRasterizer,
            IFontForgettingRasterizer,
            IDisposable
    {
        public GlyphBox Measure(in GlyphKey glyph)
        {
            long from = Stopwatch.GetTimestamp();
            GlyphBox box = rasterizer.Measure(glyph);
            clock.Add(from);
            return box;
        }

        public void Rasterize(in GlyphKey glyph, Span<byte> destination, int stride)
        {
            long from = Stopwatch.GetTimestamp();
            rasterizer.Rasterize(glyph, destination, stride);
            clock.Add(from);
        }

        public void Forget(IReadOnlyCollection<Font> fonts) => ((IFontForgettingRasterizer)rasterizer).Forget(fonts);

        public void Dispose() => rasterizer.Dispose();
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
