using System.Diagnostics;
using System.Globalization;
using XylemUI.Platform.Windows;
using XylemUI.Text;
using XylemUI.Theme.Fluent;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.E2E;

// The costs of 1,000 real Fluent.Buttons following the theme (row TH1, step 6; design §13.2, "確かめ方", 費用). The spike of the
// same name (branch spike/th1-theme-follow, docs/benchmarks/th1-theme-follow.md) measured four ways with a theme of its own; this
// scene measures the way the row took, with Theme.Fluent's own parts. No window opens: a window core (WindowCore) is connected to
// a window tier of the scene's (no GPU, a target that draws nothing, a scheduler that only notes a request) and mounted with
// FluentRoot.Wrap as the root wrapper, as HeadlessApp mounts an app with HeadlessOptions.RootWrapper = FluentRoot.Wrap. The window
// is 1,920 x 1,600 at scale 1, with text by DirectWrite. The OS's settings are the scene's: light, high contrast off, the accent
// color #0078D4 (Windows' default blue); a change of the OS's appearance goes through their Changed event to the core, as the
// Windows host's reading of WM_SETTINGCHANGE does.
//
// The buttons are Fluent.Button over a text of their number (000 to 999), in 50 rows of 20 in a column, built in a box that the
// root function returns: each button is 96 wide (the smallest width) and 32 high (Body1Strong's line of 20, the padding of 5, the
// border of 1), so the buttons fill the window. Every fifth is Primary and every tenth is disabled, as in the spike. The app's
// themes are FluentTheme.Create with no accent color (Fluent's own brand steps), made once before they are timed; the themes the
// OS's appearance makes are made by FluentRoot.Wrap, each time the appearance changes.
//
// Figures:
// - build: the 1,000 buttons made in a scope under the root function's (Scope.Run, then Scope.Create of the rows and buttons and
//   the append to the box), time and bytes, 31 builds after 3 unmeasured, each disposed after its first frame; and that first
//   frame (layout, text shaped, display list).
// - the build that stays: the live scopes it added (Scope.LiveCount, the buttons' effects included), the managed heap it kept
//   (GC.GetTotalMemory(true) before and after, approximate), and the right and bottom edges of the last button, which must lie
//   inside the window.
// - each change below, 31 pairs after 3 unmeasured, timed in four stages: the change (a signal set, whose effects write the
//   buttons' looks), the layout pass, the frame that follows, and the frames after it until the frames ask for none (settle); the
//   bytes of the four counted in one window; the frames run and presented. After each, the theme the window provides and the
//   first button's background and hovered background are checked against the theme's tokens.
//   - switch_dark / switch_light: the app's theme (FluentTheme.RequestForWindow of a signal) set from light to dark and back.
//   - density_compact / density_standard: the app's light theme set to Density.Compact and back. Compact takes Standard's spacing
//     and sizes, and buttons keep theirs in it (design §13.1, "Compact の値"), so no padding changes and no layout runs;
//     density_same_size reads it back.
//   - os_dark / os_light: the window follows the OS (no theme asked for), and the OS's appearance changes from light to dark and
//     back: FluentRoot.Wrap makes a new theme each time, with its brand steps from the accent color.
//   - os_return: the window shows the app's dark theme (asked for untimed), and the app asks for none again
//     (RequestForWindow(null)) while the OS's appearance has not changed: the theme made before is found again, not made (PR #950's
//     review). The theme found again equals the OS's light theme; Computed keeps its old value on an equal one, so the bytes, not
//     the instance, tell whether a theme was made.
// - hover: a frame of the pointer moved between the first two buttons (input and frame), 31 timed after 100 unmeasured, and the
//   bytes of 1,000 such frames, each counted around its input and frame; frames whose button did not take the hover are counted.
// - focus: a frame of the focus moved between the first two buttons by Tab and Shift+Tab (the key's down and up, and the frame),
//   which draws the focus-visible look, its inner ring included (design §13.1, "focus-visible"), timed and counted as the hover's;
//   a key after which the button it aims at does not show the visible focus throws.
// - toggle_ / split_: row B1's other buttons (design §13.1, "測ること" 6), built after the rest in place of the buttons: 1,000
//   Fluent.ToggleButtons (every other one on, each with a signal of its own) and 1,000 Fluent.SplitButtons (each with a signal and
//   an empty popup never opened), with the same labels and appearances; the build, its bytes, the first frame, and the live
//   scopes of one build, as above. The split buttons are wider than 96 and overflow the window's width; no edge is checked.
// - checkbox_ / slider_: row B2a's parts (design §13.1, "選ぶ組", "測ること" 4), measured as the toggle buttons: 1,000
//   Fluent.Checkboxes (every other one checked, with the number as the label) and 1,000 Fluent.Sliders (96 wide, 0 to 100 at the
//   index modulo 101, each with a signal of its own). Every tenth is disabled, as the buttons.
// - expander_ / groupbox_: row B3's containers (design §13.1, "入れ物の組", "測ること" 8), measured as the toggle buttons: 1,000
//   closed Fluent.Expanders (160 wide, the number as the header, a content that is never made) and 1,000 Fluent.GroupBoxes (160
//   wide, the number as the header, an empty box as the content). Every tenth is disabled, as the buttons.
// - breadcrumb_: row B5's bar (design §13.1, "ナビゲーションの組", "測ること" 8), measured as the toggle buttons: 1,000
//   Fluent.BreadcrumbBars 160 wide, each with a signal of its own of three items, "A", "B", and the number, which is the current page.
//   Every tenth is disabled, as the buttons.
// - pips_: row B5's Fluent.PipsPager, measured as the breadcrumb bars: 1,000 of five pages with the two buttons,
//   each with a selected page of its own. Every tenth is disabled, as the buttons.
internal static class ThemeFollowCost
{
    private const int Samples = 31;
    private const int Warmup = 3;
    private const int HoverFrames = 1_000;
    private const int Buttons = 1_000;
    private const int PerRow = 20;
    private const int Width = 1_920;
    private const int Height = 1_600;
    private const int MaxSettleFrames = 10;

    private static readonly Color Accent = Color.FromRgb(0x0078D4);
    private static readonly SystemAppearance OsLight = new(ColorScheme.Light, false, Accent, null);
    private static readonly SystemAppearance OsDark = new(ColorScheme.Dark, false, Accent, null);
    private static readonly string[] Labels = MakeLabels();

    // The kinds built after the buttons: row B1's other buttons, row B2a's parts, row B3's containers, and row B5's bar.
    private static readonly ButtonKind[] Kinds =
    [
        ButtonKind.Toggle,
        ButtonKind.Split,
        ButtonKind.Checkbox,
        ButtonKind.Slider,
        ButtonKind.Expander,
        ButtonKind.GroupBox,
        ButtonKind.Breadcrumb,
        ButtonKind.Pips,
    ];

    public static int Run()
    {
        UiThread.Initialize();

        // The clock's first read runs Stopwatch's static constructor: before any counted window (.cursor/rules/bench.mdc).
        _ = Stopwatch.GetTimestamp();
        _ = Stopwatch.Frequency;
        using var report = new Report("theme-follow");
        report.Number("buttons", Buttons);
        report.Number("window_width", Width);
        report.Number("window_height", Height);
        report.Text("os_accent", "#0078D4");
        using var scene = new ThemeScene();

        var build = new double[Samples];
        var buildBytes = new long[Samples];
        var first = new double[Samples];
        for (int i = -Warmup; i < Samples; i++)
        {
            (double us, long bytes) = scene.Build();
            double frame = scene.Frame();
            scene.Clear();
            if (i >= 0)
            {
                (build[i], buildBytes[i], first[i]) = (us, bytes, frame);
            }
        }

        report.Series("build_us", [.. build]);
        WriteBytes(report, "build_bytes", buildBytes, total: false);
        report.Number("build_bytes_per_button", (double)Sorted(buildBytes)[Samples / 2] / Buttons);
        report.Series("first_frame_us", [.. first]);

        // The build that stays: the scopes it added, and the heap before and after it, collected.
        long heap = GC.GetTotalMemory(true);
        int scopes = Scope.LiveCount;
        _ = scene.Build();
        int built = Scope.LiveCount;
        long heapBuilt = GC.GetTotalMemory(true);
        _ = scene.Frame();
        long heapFramed = GC.GetTotalMemory(true);
        report.Number("live_scopes", built - scopes);
        report.Number("retained_bytes_per_button_build", (double)(heapBuilt - heap) / Buttons);
        report.Number("retained_bytes_per_button_frame", (double)(heapFramed - heap) / Buttons);
        (float right, float bottom) = scene.LastCorner();
        report.Number("last_right", right);
        report.Number("last_bottom", bottom);
        if (right > Width || bottom > Height)
        {
            throw new InvalidOperationException("The last button lies outside the window.");
        }

        scene.TakePoints();

        // The app's theme: light to dark and back, then Standard to Compact and back.
        scene.AskForAppTheme();
        Pairs(report, scene, "switch_dark_", scene.ToDark, scene.CheckDark, "switch_light_", scene.ToLight, scene.CheckLight);
        (float width, float height) = scene.FirstSize();
        Pairs(report, scene, "density_compact_", scene.ToCompact, scene.CheckCompact, "density_standard_", scene.ToLight, scene.CheckLight);
        _ = scene.Switch(scene.ToCompact);
        scene.CheckCompact();
        report.Number("density_same_size", scene.FirstSize() == (width, height) ? 1 : 0);
        _ = scene.Switch(scene.ToLight);
        scene.CheckLight();

        (List<double> hoverUs, long hoverBytes, int missed) = scene.TimeHover();
        report.Series("hover_frame_us", hoverUs);
        report.Number("hover_bytes", hoverBytes);
        report.Number("hover_bytes_per_frame", (double)hoverBytes / HoverFrames);
        report.Number("hover_missed", missed);

        (List<double> focusUs, long focusBytes) = scene.TimeFocus();
        report.Series("focus_frame_us", focusUs);
        report.Number("focus_bytes", focusBytes);
        report.Number("focus_bytes_per_frame", (double)focusBytes / HoverFrames);

        // The OS's appearance while the window follows it, then the way back to it from the app's theme.
        _ = scene.Switch(scene.ToOs);
        scene.CheckOs(ThemeVariant.Light);
        Pairs(report, scene, "os_dark_", scene.ToOsDark, scene.CheckOsDark, "os_light_", scene.ToOsLight, scene.CheckOsLight);
        var back = new SwitchTimes();
        for (int i = -Warmup; i < Samples; i++)
        {
            _ = scene.Switch(scene.ToAppDarkFromOs);
            scene.CheckDark();
            back.Take(i, scene.Switch(scene.ToOs));
            scene.CheckOs(ThemeVariant.Light);
        }

        back.Write(report, "os_return_");

        // The other buttons of row B1 (design §13.1, "測ること" 6): the same build of 1,000 toggle buttons and of 1,000 split
        // buttons, in place of the buttons, after the staying build is disposed.
        scene.Clear();

        // Row B2a's check boxes and sliders (design §13.1, "選ぶ組", "測ること" 4), and row B3's closed expanders and group boxes
        // (design §13.1, "入れ物の組", "測ること" 8), the same way.
        foreach (ButtonKind kind in Kinds)
        {
            scene.Kind = kind;
            BuildKind(
                report,
                scene,
                kind switch
                {
                    ButtonKind.Toggle => "toggle_",
                    ButtonKind.Split => "split_",
                    ButtonKind.Checkbox => "checkbox_",
                    ButtonKind.Slider => "slider_",
                    ButtonKind.Expander => "expander_",
                    ButtonKind.GroupBox => "groupbox_",
                    ButtonKind.Breadcrumb => "breadcrumb_",
                    _ => "pips_",
                }
            );
        }

        return 0;
    }

    // The build of one kind of button: time, bytes, and the first frame, as the buttons' build above, and the live scopes of a
    // build that stays until it is measured.
    private static void BuildKind(Report report, ThemeScene scene, string prefix)
    {
        var build = new double[Samples];
        var bytes = new long[Samples];
        var first = new double[Samples];
        for (int i = -Warmup; i < Samples; i++)
        {
            (double us, long allocated) = scene.Build();
            double frame = scene.Frame();
            scene.Clear();
            if (i >= 0)
            {
                (build[i], bytes[i], first[i]) = (us, allocated, frame);
            }
        }

        report.Series(prefix + "build_us", [.. build]);
        WriteBytes(report, prefix + "build_bytes", bytes, total: false);
        report.Number(prefix + "build_bytes_per_button", (double)Sorted(bytes)[Samples / 2] / Buttons);
        report.Series(prefix + "first_frame_us", [.. first]);
        int scopes = Scope.LiveCount;
        _ = scene.Build();
        report.Number(prefix + "live_scopes", Scope.LiveCount - scopes);
        scene.Clear();
    }

    // Alternates two changes, each timed, checked after it, and written under its prefix.
    private static void Pairs(
        Report report,
        ThemeScene scene,
        string firstPrefix,
        Action toFirst,
        Action checkFirst,
        string secondPrefix,
        Action toSecond,
        Action checkSecond
    )
    {
        var firstTimes = new SwitchTimes();
        var secondTimes = new SwitchTimes();
        for (int i = -Warmup; i < Samples; i++)
        {
            firstTimes.Take(i, scene.Switch(toFirst));
            checkFirst();
            secondTimes.Take(i, scene.Switch(toSecond));
            checkSecond();
        }

        firstTimes.Write(report, firstPrefix);
        secondTimes.Write(report, secondPrefix);
    }

    // The bytes of the windows: their median and largest, and with total their sum (a claim of zero reads the sum, bench.mdc).
    private static void WriteBytes(Report report, string name, long[] values, bool total)
    {
        long[] sorted = Sorted(values);
        if (total)
        {
            long sum = 0;
            foreach (long value in values)
            {
                sum += value;
            }

            report.Number(name, sum);
        }

        report.Number(name + "_p50", sorted[sorted.Length / 2]);
        report.Number(name + "_max", sorted[^1]);
    }

    private static long[] Sorted(long[] values)
    {
        long[] sorted = [.. values];
        Array.Sort(sorted);
        return sorted;
    }

    private static double Median(double[] values)
    {
        double[] sorted = [.. values];
        Array.Sort(sorted);
        return sorted[sorted.Length / 2];
    }

    private static string[] MakeLabels()
    {
        var labels = new string[Buttons];
        for (int i = 0; i < labels.Length; i++)
        {
            labels[i] = i.ToString("D3", CultureInfo.InvariantCulture);
        }

        return labels;
    }

    // One timed change: its four stages in microseconds, the bytes of all four, the frames run, and the frames presented.
    private readonly record struct SwitchSample(double Change, double Layout, double Draw, double Settle, long Bytes, int Frames, int Presents);

    // The samples of one change.
    private sealed class SwitchTimes
    {
        private readonly double[] _change = new double[Samples];
        private readonly double[] _layout = new double[Samples];
        private readonly double[] _draw = new double[Samples];
        private readonly double[] _settle = new double[Samples];
        private readonly double[] _total = new double[Samples];
        private readonly long[] _bytes = new long[Samples];
        private int _frames;
        private int _presents;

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
            _bytes[sample] = times.Bytes;
            _frames = Math.Max(_frames, times.Frames);
            _presents = Math.Max(_presents, times.Presents);
        }

        public void Write(Report report, string prefix)
        {
            report.Series(prefix + "us", [.. _total]);
            report.Number(prefix + "change_us_p50", Median(_change));
            report.Number(prefix + "layout_us_p50", Median(_layout));
            report.Number(prefix + "draw_us_p50", Median(_draw));
            report.Number(prefix + "settle_us_p50", Median(_settle));
            WriteBytes(report, prefix + "bytes", _bytes, total: true);
            report.Number(prefix + "frames_max", _frames);
            report.Number(prefix + "presents_max", _presents);
        }
    }

    // The window core, mounted with FluentRoot.Wrap around a root function that returns the box the buttons are built in.
    private sealed class ThemeScene : IDisposable
    {
        private readonly DirectWriteFontProvider _fonts = new();
        private readonly TextContext _text;
        private readonly FlagScheduler _scheduler = new();
        private readonly NoWindow _window;
        private readonly SceneSettings _settings = new(OsLight);
        private readonly WindowCore _core;
        private readonly GlyphAtlas _atlas;
        private readonly UiTree _tree;
        private readonly FluentTheme _appLight = FluentTheme.Create(ThemeVariant.Light, Density.Standard, null);
        private readonly FluentTheme _appDark = FluentTheme.Create(ThemeVariant.Dark, Density.Standard, null);
        private readonly FluentTheme _appCompact = FluentTheme.Create(ThemeVariant.Light, Density.Compact, null);
        private readonly Signal<FluentTheme> _app;
        private readonly NodeHandle[] _buttons = new NodeHandle[Buttons];
        private readonly (int X, int Y)[] _points = new (int X, int Y)[2];
        private readonly Action _build;
        private readonly Action _body;
        private readonly Action _askForApp;
        private readonly Action _askForNone;
        private readonly Func<Element> _popup = static () => Elements.Box();
        private readonly Signal<int> _five = Signal.Create(5);
        private ScopeHandle _owner;
        private ScopeHandle _scope;
        private IReadOnlySignal<FluentTheme>? _theme;
        private Element _holder;
        private int _hover;
        private int _focus = -1;

        public ThemeScene()
        {
            _text = new TextContext(_fonts);
            _window = new NoWindow(_scheduler);
            _app = Signal.Create(_appLight);
            _askForApp = () => FluentTheme.RequestForWindow(_app);
            _askForNone = static () => FluentTheme.RequestForWindow(null);
            ToDark = () => _app.Set(_appDark);
            ToLight = () => _app.Set(_appLight);
            ToCompact = () => _app.Set(_appCompact);
            ToOsDark = () => _settings.SetAppearance(OsDark);
            ToOsLight = () => _settings.SetAppearance(OsLight);
            ToOs = () => RunInRoot(_askForNone);
            ToAppDarkFromOs = () =>
            {
                _app.Set(_appDark);
                RunInRoot(_askForApp);
            };

            // The core owns the window and the atlas from Connect on, and disposes them with itself.
            _core = new WindowCore(new UiTree(_text), _settings, null, null, null, null);
            _tree = _core.Tree;
            _body = () => _tree.AppendChild(_holder.Node, MakeGrid().Node);

            // In one batch, as an app's parts are made by its root function, a Show, a For, or a handler (Issue #1614).
            Action make = () => _scope = Scope.Create(_body);
            _build = () => ReactiveRuntime.Batch(make);
            _atlas = new GlyphAtlas(static () => new DirectWriteGlyphRasterizer());
            _core.Connect(_window, _atlas, Color.FromRgb(0xFFFFFF));
            _window.Attach();
            _core.Mount(Root, FluentRoot.Wrap, OsLight, "theme-follow", new Size(Width, Height), 1);
            _window.RootMounted();
        }

        // The kind of button the build makes.
        public ButtonKind Kind { get; set; }

        public Action ToDark { get; }

        public Action ToLight { get; }

        public Action ToCompact { get; }

        public Action ToOsDark { get; }

        public Action ToOsLight { get; }

        // The app asks for no theme: the window follows the OS's appearance.
        public Action ToOs { get; }

        // The app's dark theme set, and asked for from a window that follows the OS.
        public Action ToAppDarkFromOs { get; }

        // The microseconds and the bytes of one build of the buttons, put in the box.
        public (double Us, long Bytes) Build()
        {
            UiWindow? previous = UiWindow.Current;
            UiWindow.Current = _tree.MainWindow;
            try
            {
                long before = GC.GetAllocatedBytesForCurrentThread();
                long start = Stopwatch.GetTimestamp();
                bool ran = Scope.Run(_owner, _build);
                long end = Stopwatch.GetTimestamp();
                long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
                if (!ran)
                {
                    throw new InvalidOperationException("The root function's scope was disposed before the build.");
                }

                return (Stopwatch.GetElapsedTime(start, end).TotalMicroseconds, bytes);
            }
            finally
            {
                UiWindow.Current = previous;
            }
        }

        // The microseconds of one frame.
        public double Frame()
        {
            long start = Stopwatch.GetTimestamp();
            _core.Frames.RunFrame();
            return Stopwatch.GetElapsedTime(start).TotalMicroseconds;
        }

        // Disposes the buttons and draws the empty box.
        public void Clear()
        {
            Scope.Dispose(_scope);
            _scope = default;
            _core.Frames.RunFrame();
        }

        // The right and bottom edges of the last button in the window.
        public (float Right, float Bottom) LastCorner()
        {
            (float x, float y, float width, float height) = WindowRect(_buttons[^1]);
            return (x + width, y + height);
        }

        // The size of the first button.
        public (float Width, float Height) FirstSize()
        {
            (_, _, float width, float height) = WindowRect(_buttons[0]);
            return (width, height);
        }

        // The centers of the first two buttons in the window.
        public void TakePoints()
        {
            for (int i = 0; i < _points.Length; i++)
            {
                (float x, float y, float width, float height) = WindowRect(_buttons[i]);
                _points[i] = ((int)(x + (width / 2)), (int)(y + (height / 2)));
            }
        }

        // The window shows the app's light theme, from the signal the switches set.
        public void AskForAppTheme()
        {
            _app.Set(_appLight);
            _ = Switch(() => RunInRoot(_askForApp));
            CheckLight();
        }

        // One change: the microseconds of the change, of the layout pass after it, of the frame after that, and of the frames after
        // it until the frames ask for none; the bytes of the four; the frames run and presented.
        public SwitchSample Switch(Action change)
        {
            WindowFrames frames = _core.Frames;
            int presents = frames.PresentCount;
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
                run,
                frames.PresentCount - presents
            );
        }

        public void CheckDark() => CheckApp(_appDark);

        public void CheckLight() => CheckApp(_appLight);

        public void CheckCompact() => CheckApp(_appCompact);

        public void CheckOsDark() => CheckOs(ThemeVariant.Dark);

        public void CheckOsLight() => CheckOs(ThemeVariant.Light);

        // The window shows a theme made from the OS's appearance, of the variant, with the OS's accent color: on the first button,
        // the color behind the tree, and the title bar.
        public void CheckOs(ThemeVariant variant)
        {
            FluentTheme theme = Theme();
            if (theme.Variant != variant || theme.Accent != Accent || theme.Density != Density.Standard)
            {
                throw new InvalidOperationException("The window does not show the theme made from the OS's appearance.");
            }

            CheckLooks(theme);
            if (_core.Frames.ClearColor != theme.Colors.ColorNeutralBackground1 || _window.DarkTitleBar != (variant == ThemeVariant.Dark))
            {
                throw new InvalidOperationException("The color behind the tree or the title bar does not follow the OS's theme.");
            }
        }

        // The median microseconds of a frame of the pointer moved to the other of the first two buttons, the bytes of 1,000 such
        // frames after a warm-up, counted around each frame, and the frames whose button did not take the hover.
        public (List<double> Us, long Bytes, int Missed) TimeHover()
        {
            for (int i = 0; i < 100; i++)
            {
                HoverFrame();
            }

            var times = new double[Samples];
            for (int i = 0; i < Samples; i++)
            {
                long start = Stopwatch.GetTimestamp();
                HoverFrame();
                times[i] = Stopwatch.GetElapsedTime(start).TotalMicroseconds;
                if (!Hovered())
                {
                    throw new InvalidOperationException("The pointer's move did not hover the button under it.");
                }
            }

            long bytes = 0;
            int missed = 0;
            for (int i = 0; i < HoverFrames; i++)
            {
                long before = GC.GetAllocatedBytesForCurrentThread();
                HoverFrame();
                bytes += GC.GetAllocatedBytesForCurrentThread() - before;
                if (!Hovered())
                {
                    missed++;
                }
            }

            return (new List<double>(times), bytes, missed);
        }

        // The median microseconds of a frame of the focus moved to the other of the first two buttons by Tab or Shift+Tab, and the bytes
        // of 1,000 such frames after a warm-up, counted around each frame. The first Tab focuses the first button.
        public (List<double> Us, long Bytes) TimeFocus()
        {
            for (int i = 0; i < 100; i++)
            {
                FocusFrame();
            }

            var times = new double[Samples];
            for (int i = 0; i < Samples; i++)
            {
                long start = Stopwatch.GetTimestamp();
                FocusFrame();
                times[i] = Stopwatch.GetElapsedTime(start).TotalMicroseconds;
                CheckFocus();
            }

            long bytes = 0;
            for (int i = 0; i < HoverFrames; i++)
            {
                long before = GC.GetAllocatedBytesForCurrentThread();
                FocusFrame();
                bytes += GC.GetAllocatedBytesForCurrentThread() - before;
                CheckFocus();
            }

            return (new List<double>(times), bytes);
        }

        public void Dispose()
        {
            // The core disposes the root scope, which owns the buttons, then the window and the atlas; the text tools go after it.
            _core.Dispose();
            _atlas.Dispose();
            _text.Dispose();
            _fonts.Dispose();
        }

        // The root function: the scope that builds run in (under the theme's key and the wrapper's request), the theme it provides,
        // and the box.
        private Element Root()
        {
            _owner = Scope.Current;
            _theme = FluentTheme.Current.Use();
            _holder = Elements.Box();
            return _holder;
        }

        private void RunInRoot(Action body)
        {
            if (!Scope.Run(_owner, body))
            {
                throw new InvalidOperationException("The root function's scope was disposed.");
            }
        }

        private FluentTheme Theme() => _theme!.Get();

        // The window shows the app's theme: the one the signal holds, on the first button.
        private void CheckApp(FluentTheme expected)
        {
            if (!ReferenceEquals(Theme(), expected))
            {
                throw new InvalidOperationException("The window does not show the app's theme.");
            }

            CheckLooks(expected);
        }

        // Three buttons of the three kinds have the theme's looks: the first (Standard) its background and hovered background, the
        // fifth (Primary) the brand background, and the last (Primary and disabled) the disabled background. Outside the timed
        // windows, so the checks cost nothing measured.
        private void CheckLooks(FluentTheme theme)
        {
            NodeVisual? standard = _tree.Nodes.GetRef(_buttons[0]).Visual;
            NodeVisual? primary = _tree.Nodes.GetRef(_buttons[4]).Visual;
            NodeVisual? disabled = _tree.Nodes.GetRef(_buttons[Buttons - 1]).Visual;
            if (
                standard is null
                || standard.Background?.Color != theme.Colors.ColorNeutralBackground1
                || standard.States?.Hovered?.Background?.Color != theme.Colors.ColorNeutralBackground1Hover
                || primary?.Background?.Color != theme.Colors.ColorBrandBackground
                || disabled?.States?.Disabled?.Background?.Color != theme.Colors.ColorNeutralBackgroundDisabled
            )
            {
                throw new InvalidOperationException("The change did not write the theme's looks to the standard, primary, and last buttons.");
            }
        }

        // 50 rows of 20 buttons in a column.
        private Element MakeGrid()
        {
            var rows = new Element[Buttons / PerRow];
            var cells = new Element[PerRow];
            for (int row = 0; row < rows.Length; row++)
            {
                for (int cell = 0; cell < PerRow; cell++)
                {
                    cells[cell] = MakeButton((row * PerRow) + cell);
                }

                rows[row] = Elements.Row(cells);
            }

            return Elements.Column(rows);
        }

        private Element MakeButton(int index)
        {
            ButtonAppearance appearance = index % 5 == 4 ? ButtonAppearance.Primary : ButtonAppearance.Standard;
            Element label = Kind is ButtonKind.Slider or ButtonKind.Breadcrumb or ButtonKind.Pips ? default : Elements.Text(Labels[index]);
            Element button = Kind switch
            {
                ButtonKind.Toggle => Fluent.ToggleButton(label, Signal.Create(index % 2 == 0), appearance: appearance),
                ButtonKind.Split => Fluent.SplitButton(label, static () => { }, Signal.Create(false), _popup, appearance: appearance),
                ButtonKind.Checkbox => Fluent.Checkbox(label, Signal.Create(index % 2 == 0)),
                ButtonKind.Slider => Fluent.Slider(Signal.Create((double)(index % 101))).Width(96),
                ButtonKind.Expander => Fluent.Expander(Signal.Create(false), label, static () => Elements.Text("Content")).Width(160),
                ButtonKind.GroupBox => Fluent.GroupBox(label, Elements.Box()).Width(160),
                ButtonKind.Breadcrumb => Fluent
                    .BreadcrumbBar(
                        Signal.Create<IReadOnlyList<string>>(["A", "B", Labels[index]]),
                        static look => Elements.Text(() => look.Item.Get()),
                        static (_, _) => { }
                    )
                    .Width(160),
                ButtonKind.Pips => Fluent.PipsPager(_five, Signal.Create(index % 5)),
                _ => Fluent.Button(label, static () => { }, appearance),
            };
            if (index % 10 == 9)
            {
                _ = button.Disabled();
            }

            _buttons[index] = button.Node;
            return button;
        }

        // A node's rectangle in the window: its own, moved by each of its ancestors'.
        private (float X, float Y, float Width, float Height) WindowRect(NodeHandle node)
        {
            Rect rect = _tree.Nodes.GetRef(node).Layout.Rect;
            float x = rect.X;
            float y = rect.Y;
            for (NodeHandle parent = _tree.Nodes.GetRef(node).Parent; !parent.IsNone; parent = _tree.Nodes.GetRef(parent).Parent)
            {
                Rect box = _tree.Nodes.GetRef(parent).Layout.Rect;
                x += box.X;
                y += box.Y;
            }

            return (x, y, rect.Width, rect.Height);
        }

        private void HoverFrame()
        {
            _hover ^= 1;
            (int x, int y) = _points[_hover];
            _core.Input.Handle(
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
            _core.Frames.RunFrame();
        }

        // Tab from the first button (or from none) to the second, Shift+Tab back to the first, and the frame.
        private void FocusFrame()
        {
            _focus = _focus == 0 ? 1 : 0;
            KeyModifiers modifiers = _focus == 0 && !_tree.MainWindow.Focus.Focused.IsNone ? KeyModifiers.Shift : KeyModifiers.None;
            _ = _core.Input.Handle(new KeyInput(KeyEventKind.Down, Key.Tab, PhysicalKey.Tab, default, modifiers, false, TimeSpan.Zero));
            _ = _core.Input.Handle(new KeyInput(KeyEventKind.Up, Key.Tab, PhysicalKey.Tab, default, modifiers, false, TimeSpan.Zero));
            _core.Frames.RunFrame();
        }

        private void CheckFocus()
        {
            if ((_tree.Nodes.GetRef(_buttons[_focus]).Pseudo & PseudoState.FocusVisible) == 0)
            {
                throw new InvalidOperationException("The key did not move the visible focus to the button it aims at.");
            }
        }

        private bool Hovered() => (_tree.Nodes.GetRef(_buttons[_hover]).Pseudo & PseudoState.Hovered) != 0;
    }

    // A scheduler that runs nothing and notes whether a frame was asked for since the scene cleared the note.
    internal sealed class FlagScheduler : IFrameScheduler
    {
        public bool Requested { get; set; }

        public void RequestFrame(Action callback) => Requested = true;

        public void CancelFrame() => Requested = false;
    }

    // The window tier of the scene: shown and active from the start, the default text rendering, no input method, and the title
    // bar's value kept as the headless window keeps it.
    internal sealed class NoWindow(FlagScheduler scheduler) : IPlatformWindow
    {
        public (int Width, int Height) ClientSize => (Width, Height);

        public float ScaleFactor => 1;

        public bool IsShowing => true;

        public bool IsActive => true;

        public string Title => "theme-follow";

        public TitleBarKind TitleBar => TitleBarKind.System;

        public bool UsesMica => false;

        public bool IsMaximized => false;

        public WindowPlacement Placement => default;

        public void SetState(WindowState state) { }

        public WindowSizeLimits SizeLimits => default;

        public void SetSizeLimits(WindowSizeLimits limits) { }

        public TextRenderingParameters TextRendering => TextRenderingParameters.Default;

        public IRenderTarget Target { get; } = new NoTarget();

        public IFrameScheduler FrameScheduler => scheduler;

        public IFileDialogHost FileDialogs { get; } = new NoFileDialogs();

        public IPointerPlatform Pointer { get; } = new NoPlatform();

        public ITextInputPlatform? TextInput => null;

        public bool? DarkTitleBar { get; private set; }

        public void Attach() { }

        public void RootMounted() { }

        public void Show() { }

        public void Detach() { }

        public void Activate() { }

        public System.Numerics.Vector2 ClientToScreen(System.Numerics.Vector2 clientPoint) => clientPoint;

        public System.Numerics.Vector2 ScreenToClient(System.Numerics.Vector2 screenPoint) => screenPoint;

        public void SetEnabled(bool enabled) { }

        public void SetOwner(IPlatformWindow owner) { }

        public bool HearsAnnouncements => false;

        public void Announce(string message, AnnouncePriority priority) { }

        public void RequestClose() { }

        public void Minimize() { }

        public void ToggleMaximize() { }

        public void SetDarkTitleBar(bool dark) => DarkTitleBar = dark;

        public void Dispose() { }
    }

    // The scene's file dialogs: the scene opens none, and one asked for closes at once without a choice.
    internal sealed class NoFileDialogs : IFileDialogHost
    {
        public Task<string[]?> ShowAsync(FileDialogRequest request, CancellationToken close) => Task.FromResult<string[]?>(null);
    }

    // The OS's settings of the scene: a change of the appearance that differs from the one before raises Changed, as the Windows
    // host's reading does (HeadlessSettings.SetAppearance has the same shape).
    internal sealed class SceneSettings(SystemAppearance appearance) : IPlatformSettings
    {
        public event Action<PlatformSettingsChanges>? Changed;

        public bool ReducesMotion => false;

        public TextEditingSettings TextEditing => TextEditingSettings.Default;

        public IReadOnlyList<string> UiLanguages { get; } = ["en-US"];

        public bool Use24HourFormat => false;

        public SystemAppearance Appearance { get; private set; } = appearance;

        public KeyboardRepeat KeyboardRepeat => KeyboardRepeat.Default;

        public TimeSpan MessageDuration => IPlatformSettings.DefaultMessageDuration;

        public bool AutoHideScrollBars => true;

        public bool PasswordRevealDisabled => false;

        public void SetAppearance(SystemAppearance value)
        {
            if (value != Appearance)
            {
                Appearance = value;
                Changed?.Invoke(PlatformSettingsChanges.Appearance);
            }
        }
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

    // The parts a build makes: Fluent.Button, Fluent.ToggleButton (every other one on), Fluent.SplitButton (with an empty popup that
    // is never opened), Fluent.Checkbox (every other one checked, over the same label), or Fluent.Slider (0 to 100 at the index
    // modulo 101, 96 wide, with no label), a closed Fluent.Expander (160 wide, the label as the header), a Fluent.GroupBox (160
    // wide, the label as the header, an empty box as the content), a Fluent.BreadcrumbBar (160 wide, of three items), or a
    // Fluent.PipsPager (of five pages).
    private enum ButtonKind
    {
        Button,
        Toggle,
        Split,
        Checkbox,
        Slider,
        Expander,
        GroupBox,
        Breadcrumb,
        Pips,
    }
}
