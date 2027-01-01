// The comparison scene in Avalonia (roadmap row M1a; the same as benchmarks/XylemUI.E2E/Scene.cs): an 800 x 600 window cleared
// to #2A2A2A, the marker #3366CC at (0, 0, 40, 40), 1,000 rectangles that move with the frame, and one line of Japanese text at
// 24 px at (60, 30) in the test font. Animated through RequestAnimationFrame; with --static it draws once and stays idle. The
// space key switches the marker to #CC6633 and back (the input measurement, row R3).
// With --redirection it composes through a DXGI swap chain on the window (Win32CompositionMode.RedirectionSurface) instead of the
// default Windows.UI.Composition, whose updates PresentMon does not record for the app (M1a): only the frame measurements use it.
// With --layout <file> it shows no window: it times the layout of XylemUI's layout scene (row L1a, LayoutScene below) in a window
// of Avalonia's headless platform, and writes one JSON line to the file. With --text [--dark] it shows the text scene of the
// rendering comparison instead (row T4, TextSceneControl below). With --buttons or --texts it shows a widget window of row M1b
// instead (WidgetWindows.cs).
using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Headless;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using Avalonia.Themes.Fluent;

internal static class Program
{
    public static bool Static { get; private set; }

    public static bool Text { get; private set; }

    public static bool Dark { get; private set; }

    public static bool Buttons { get; private set; }

    public static bool Texts { get; private set; }

    [STAThread]
    public static int Main(string[] args)
    {
        int layout = Array.IndexOf(args, "--layout");
        if (layout >= 0)
        {
            AppBuilder.Configure<App>().UseHeadless(new AvaloniaHeadlessPlatformOptions()).SetupWithoutStarting();
            LayoutScene.Run(args[layout + 1]);
            return 0;
        }

        Static = args.Contains("--static");
        Text = args.Contains("--text");
        Dark = args.Contains("--dark");
        Buttons = args.Contains("--buttons");
        Texts = args.Contains("--texts");
        AppBuilder builder = AppBuilder.Configure<App>().UsePlatformDetect();
        if (args.Contains("--redirection"))
        {
            builder = builder.With(new Win32PlatformOptions { CompositionMode = [Win32CompositionMode.RedirectionSurface] });
        }

        return builder.StartWithClassicDesktopLifetime(args);
    }
}

internal sealed class App : Application
{
    public override void Initialize() => Styles.Add(new FluentTheme());

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime widgets && (Program.Buttons || Program.Texts))
        {
            widgets.MainWindow = Program.Buttons ? WidgetWindows.Buttons() : WidgetWindows.Texts();
        }
        else if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var scene = new SceneControl();
            var window = new Window
            {
                Title = "Avalonia compare",
                Width = 800,
                Height = 600,
                Content = Program.Text ? new TextSceneControl() : scene,
            };

            // The space key switches the marker's color (the input measurement, XylemUI roadmap row R3).
            window.KeyDown += (_, e) =>
            {
                if (e.Key == Avalonia.Input.Key.Space)
                {
                    scene.Toggle();
                }
            };
            desktop.MainWindow = window;
        }

        base.OnFrameworkInitializationCompleted();
    }
}

internal sealed class SceneControl : Control
{
    private static readonly IBrush Clear = new ImmutableSolidColorBrush(Color.FromRgb(0x2A, 0x2A, 0x2A));
    private static readonly IBrush Marker = new ImmutableSolidColorBrush(Color.FromRgb(0x33, 0x66, 0xCC));
    private static readonly IBrush PressedMarker = new ImmutableSolidColorBrush(Color.FromRgb(0xCC, 0x66, 0x33));
    private static readonly IBrush Red = new ImmutableSolidColorBrush(Color.FromRgb(0xCC, 0x33, 0x33));
    private static readonly IBrush Green = new ImmutableSolidColorBrush(Color.FromRgb(0x33, 0xAA, 0x66));
    private static readonly IBrush Ink = new ImmutableSolidColorBrush(Color.FromRgb(0xE8, 0xE8, 0xE8));
    private static readonly Typeface Font = new(new FontFamily("avares://CompareAvalonia/Assets#Noto Sans JP Thin"));
    private int _frame;
    private bool _pressed;

    // Switches the marker between #3366CC and #CC6633 and draws again.
    public void Toggle()
    {
        _pressed = !_pressed;
        InvalidateVisual();
    }

    public override void Render(DrawingContext context)
    {
        double width = Bounds.Width;
        double height = Bounds.Height;
        context.FillRectangle(Clear, new Rect(0, 0, width, height));
        context.FillRectangle(_pressed ? PressedMarker : Marker, new Rect(0, 0, 40, 40));
        for (int i = 0; i < 1_000; i++)
        {
            double x = ((i * 37) + (_frame * 3)) % Math.Max(1, width - 20);
            double y = 50 + ((i * 11) % Math.Max(1, height - 70));
            context.FillRectangle((i & 1) == 0 ? Red : Green, new Rect(x, y, 16, 16));
        }

        var text = new FormattedText("Hello, World! 日本語のテキスト", CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Font, 24, Ink);
        context.DrawText(text, new Point(60, 30 - text.Baseline));
        if (!Program.Static)
        {
            _frame++;
            TopLevel.GetTopLevel(this)?.RequestAnimationFrame(_ => InvalidateVisual());
        }
    }
}

// The layout scenes of XylemUI's `layout` scenario (benchmarks/XylemUI.E2E/LayoutCost.cs, roadmap rows L1a and L1b) in Avalonia's
// layout, in a 2,000 x 2,000 window, timed as one pass of the window's layout manager (UpdateLayout): a vertical StackPanel of
// 100 horizontal StackPanels of 100 controls that measure 10 x 10, and a WrapPanel of 10,000 of them (the `wrap_` figures). The
// window is in place before the scene is set, so its own layout is not timed. A control outside a window has no layout manager,
// so a change inside it would not reach its parent. The four times of the comparison: the first layout, a layout after one
// control's width changes, a layout after one control is measured again at the same size (InvalidateMeasure, as a change of
// its content that keeps its size; row L5), and a layout at a new width.
internal static class LayoutScene
{
    public static void Run(string output)
    {
        (double First, double Change, double Content, double Width) stack = Measure(BuildStacks);
        (double First, double Change, double Content, double Width) wrap = Measure(BuildWrap);
        (double First, double Change) absolute = MeasureAbsolute();
        (double First, double Change, double Content, double Width) grid = Measure(BuildGrid);
        (double First, double Change, double Content, double Width) shared = Measure(BuildSharedSize);
        File.WriteAllText(
            output,
            string.Create(
                CultureInfo.InvariantCulture,
                $"{{\"name\":\"Avalonia\",\"first_us_p50\":{stack.First:F1},\"change_us_p50\":{stack.Change:F1},\"content_us_p50\":{stack.Content:F1},\"width_us_p50\":{stack.Width:F1},\"wrap_first_us_p50\":{wrap.First:F1},\"wrap_change_us_p50\":{wrap.Change:F1},\"wrap_content_us_p50\":{wrap.Content:F1},\"wrap_width_us_p50\":{wrap.Width:F1},\"absolute_first_us_p50\":{absolute.First:F1},\"absolute_change_us_p50\":{absolute.Change:F1},\"grid_first_us_p50\":{grid.First:F1},\"grid_change_us_p50\":{grid.Change:F1},\"grid_width_us_p50\":{grid.Width:F1},\"sharedsize_first_us_p50\":{shared.First:F1},\"sharedsize_change_us_p50\":{shared.Change:F1},\"sharedsize_width_us_p50\":{shared.Width:F1}}}{Environment.NewLine}"
            )
        );
    }

    private static (double First, double Change, double Content, double Width) Measure(Func<(Panel Root, Leaf Target)> build)
    {
        var first = new List<double>();
        var change = new List<double>();
        var content = new List<double>();
        var width = new List<double>();
        for (int s = 0; s < 18; s++)
        {
            (Panel root, Leaf target) = build();
            var window = new Window { Width = 2_000, Height = 2_000 };
            window.Show();
            window.UpdateLayout();
            window.Content = root;
            long start = System.Diagnostics.Stopwatch.GetTimestamp();
            window.UpdateLayout();
            double firstUs = System.Diagnostics.Stopwatch.GetElapsedTime(start).TotalMicroseconds;
            double changeUs = 0;
            for (int i = 0; i < 2; i++)
            {
                target.Width = i % 2 == 0 ? 20 : 10;
                start = System.Diagnostics.Stopwatch.GetTimestamp();
                window.UpdateLayout();
                changeUs = System.Diagnostics.Stopwatch.GetElapsedTime(start).TotalMicroseconds;
            }

            double contentUs = 0;
            for (int i = 0; i < 2; i++)
            {
                target.InvalidateMeasure();
                start = System.Diagnostics.Stopwatch.GetTimestamp();
                window.UpdateLayout();
                contentUs = System.Diagnostics.Stopwatch.GetElapsedTime(start).TotalMicroseconds;
            }

            double widthUs = 0;
            for (int i = 0; i < 2; i++)
            {
                window.Width = i % 2 == 0 ? 1_600 : 2_000;
                start = System.Diagnostics.Stopwatch.GetTimestamp();
                window.UpdateLayout();
                widthUs = System.Diagnostics.Stopwatch.GetElapsedTime(start).TotalMicroseconds;
            }

            // The width change reached the scene: it is as wide as the window.
            if (root.Bounds.Width != 2_000 || target.Bounds.Width != 10)
            {
                throw new InvalidOperationException($"The layout did not follow: root {root.Bounds}, target {target.Bounds}.");
            }

            window.Close();

            if (s >= 3)
            {
                first.Add(firstUs);
                change.Add(changeUs);
                content.Add(contentUs);
                width.Add(widthUs);
            }
        }

        return (Median(first), Median(change), Median(content), Median(width));
    }

    // The absolute scene (row L2): a vertical StackPanel of 100 Canvases of 2,000 x 20, each with 100 leaves of 10 x 10 at
    // Canvas.Left 20 each. The change is one leaf's width, 10 or 20 in turn.
    private static (double First, double Change) MeasureAbsolute()
    {
        var first = new List<double>();
        var change = new List<double>();
        for (int s = 0; s < 18; s++)
        {
            var root = new StackPanel { Orientation = Avalonia.Layout.Orientation.Vertical };
            Leaf? target = null;
            for (int r = 0; r < 100; r++)
            {
                var canvas = new Canvas { Width = 2_000, Height = 20 };
                for (int c = 0; c < 100; c++)
                {
                    var leaf = new Leaf();
                    Canvas.SetLeft(leaf, c * 20);
                    Canvas.SetTop(leaf, 0);
                    canvas.Children.Add(leaf);
                    if (r == 50 && c == 50)
                    {
                        target = leaf;
                    }
                }

                root.Children.Add(canvas);
            }

            var window = new Window { Width = 2_000, Height = 2_000 };
            window.Show();
            window.UpdateLayout();
            window.Content = root;
            long start = System.Diagnostics.Stopwatch.GetTimestamp();
            window.UpdateLayout();
            double firstUs = System.Diagnostics.Stopwatch.GetElapsedTime(start).TotalMicroseconds;
            double changeUs = 0;
            for (int i = 0; i < 2; i++)
            {
                target!.Width = i % 2 == 0 ? 20 : 10;
                start = System.Diagnostics.Stopwatch.GetTimestamp();
                window.UpdateLayout();
                changeUs = System.Diagnostics.Stopwatch.GetElapsedTime(start).TotalMicroseconds;
            }

            if (target!.Bounds.Width != 10)
            {
                throw new InvalidOperationException($"The absolute scene did not follow the change: target {target.Bounds}.");
            }

            window.Close();
            if (s >= 3)
            {
                first.Add(firstUs);
                change.Add(changeUs);
            }
        }

        return (Median(first), Median(change));
    }

    private static (Panel Root, Leaf Target) BuildStacks()
    {
        var root = new StackPanel { Orientation = Avalonia.Layout.Orientation.Vertical };
        Leaf? target = null;
        for (int r = 0; r < 100; r++)
        {
            var row = new StackPanel { Orientation = Avalonia.Layout.Orientation.Horizontal };
            for (int c = 0; c < 100; c++)
            {
                var leaf = new Leaf();
                row.Children.Add(leaf);
                if (r == 50 && c == 50)
                {
                    target = leaf;
                }
            }

            root.Children.Add(row);
        }

        return (root, target!);
    }

    // The grid scene (row P02f): Avalonia's Grid of the columns 120 px, Auto, *, and 2* with a minimum width of 80 (the scene's
    // minmax(80px, 2fr)), and 250 Auto rows, a leaf in each cell. The change is the width of the leaf in the Auto column of the
    // middle row.
    private static (Panel Root, Leaf Target) BuildGrid()
    {
        var root = new Grid();
        root.ColumnDefinitions.Add(new ColumnDefinition(120, GridUnitType.Pixel));
        root.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Auto));
        root.ColumnDefinitions.Add(new ColumnDefinition(1, GridUnitType.Star));
        root.ColumnDefinitions.Add(new ColumnDefinition(2, GridUnitType.Star) { MinWidth = 80 });
        Leaf? target = null;
        for (int r = 0; r < 250; r++)
        {
            root.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            for (int c = 0; c < 4; c++)
            {
                var leaf = new Leaf();
                Grid.SetRow(leaf, r);
                Grid.SetColumn(leaf, c);
                root.Children.Add(leaf);
                if (r == 125 && c == 1)
                {
                    target = leaf;
                }
            }
        }

        return (root, target!);
    }

    // The subgrid scene (row P02f2, XylemUI's `subgrid`): 250 Grids in a StackPanel that is a shared size scope, each of an Auto
    // column in the shared size group Key and a * column, with a key and a value leaf. The change is the key of the middle row.
    private static (Panel Root, Leaf Target) BuildSharedSize()
    {
        var root = new StackPanel { Orientation = Avalonia.Layout.Orientation.Vertical };
        Grid.SetIsSharedSizeScope(root, true);
        Leaf? target = null;
        for (int r = 0; r < 250; r++)
        {
            var pair = new Grid();
            pair.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Auto) { SharedSizeGroup = "Key" });
            pair.ColumnDefinitions.Add(new ColumnDefinition(1, GridUnitType.Star));
            for (int c = 0; c < 2; c++)
            {
                var leaf = new Leaf();
                Grid.SetColumn(leaf, c);
                pair.Children.Add(leaf);
                if (r == 125 && c == 0)
                {
                    target = leaf;
                }
            }

            root.Children.Add(pair);
        }

        return (root, target!);
    }

    private static (Panel Root, Leaf Target) BuildWrap()
    {
        var root = new WrapPanel { Orientation = Avalonia.Layout.Orientation.Horizontal };
        Leaf? target = null;
        for (int i = 0; i < 10_000; i++)
        {
            var leaf = new Leaf();
            root.Children.Add(leaf);
            if (i == 5_050)
            {
                target = leaf;
            }
        }

        return (root, target!);
    }

    private static double Median(List<double> values)
    {
        values.Sort();
        return values[values.Count / 2];
    }

    // A control whose content measures 10 x 10, like the leaves of XylemUI's scene.
    private sealed class Leaf : Control
    {
        protected override Size MeasureOverride(Size availableSize) => new(10, 10);
    }
}

// The text scene of the rendering comparison (XylemUI roadmap row T4; the same as benchmarks/XylemUI.E2E/TextQuality.cs). In
// logical pixels: the control filled with the background; for Segoe UI, then Yu Gothic UI, at 12, 14, 16, and 20 px, a sample
// line with its top at y and a probe line of 16 "l" with its top at y + 1.8 size, then y grows by 3.6 size, from y 12; every line
// starts at x 16. Black on white, or white on black with --dark. Characters a family lacks take Avalonia's fallback. Avalonia's
// own defaults for text (no TextOptions set). Under them, at y, the emoji line (row T6): the emoji in Segoe UI Emoji at 16, 24,
// 32, and 48 px, each with its top at y and its left at x 16, 120, 270, and 470.
internal sealed class TextSceneControl : Control
{
    private const string Sample = "Hamburgefonstiv 0123 日本語のテキスト、ひらがな";
    private const string Probe = "llllllllllllllll";
    private static readonly string[] Families = ["Segoe UI", "Yu Gothic UI"];
    private static readonly double[] Sizes = [12, 14, 16, 20];
    private const string Emoji = "😀🎉👍❤️🇯🇵";
    private static readonly double[] EmojiSizes = [16, 24, 32, 48];
    private static readonly double[] EmojiLefts = [16, 120, 270, 470];

    public override void Render(DrawingContext context)
    {
        IBrush background = Program.Dark ? Brushes.Black : Brushes.White;
        IBrush ink = Program.Dark ? Brushes.White : Brushes.Black;
        context.FillRectangle(background, new Rect(0, 0, Bounds.Width, Bounds.Height));
        double y = 12;
        foreach (string family in Families)
        {
            var typeface = new Typeface(new FontFamily(family));
            foreach (double size in Sizes)
            {
                context.DrawText(
                    new FormattedText(Sample, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, typeface, size, ink),
                    new Point(16, y)
                );
                context.DrawText(
                    new FormattedText(Probe, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, typeface, size, ink),
                    new Point(16, y + (1.8 * size))
                );
                y += 3.6 * size;
            }
        }

        var emoji = new Typeface(new FontFamily("Segoe UI Emoji"));
        for (int i = 0; i < EmojiSizes.Length; i++)
        {
            context.DrawText(
                new FormattedText(Emoji, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, emoji, EmojiSizes[i], ink),
                new Point(EmojiLefts[i], y)
            );
        }
    }
}
