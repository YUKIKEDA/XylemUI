using System.Diagnostics;
using XylemUI.Platform.Windows;
using XylemUI.Primitives;
using XylemUI.Text;
using static XylemUI.Elements;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.E2E;

// The cost of hiding a window's content from assistive technology while a modal dialog is open (design §4.4.1, "Behind a modal
// popup", Issue #1747): the accessibility stage of the frame that opens a dialog of one button over 1,000 and 10,000 named buttons,
// and of the one that closes it, the median microseconds of 101 rounds after 20 and the bytes of the last; and the stage after one of
// the buttons behind the open dialog is renamed. The tree alone, handed to no adapter; with --accesskit, the tree of a hidden window
// (never shown) whose UIA provider is AccessKit's adapter, as FormCost makes it. No UIA client listens, so AccessKit raises no event.
internal static class ModalA11yCost
{
    private const int Samples = 101;
    private const int Warm = 20;

    // UIA's object id of the provider of a window's root (UiaRootObjectId, UIAutomationCoreApi.h).
    private const int UiaRootObjectId = -25;

    public static int Run(bool accessKit)
    {
        UiThread.Initialize();

        // The clock's first read runs Stopwatch's static constructor: before any counted window (.cursor/rules/bench.mdc).
        _ = Stopwatch.GetTimestamp();
        _ = Stopwatch.Frequency;
        using var report = new Report(accessKit ? "modal-a11y-accesskit" : "modal-a11y");
        foreach (int buttons in new[] { 1_000, 10_000 })
        {
            using var scene = new ModalScene(buttons, accessKit);
            var open = new double[Samples];
            var rename = new double[Samples];
            var close = new double[Samples];
            long openBytes = 0;
            long renameBytes = 0;
            long closeBytes = 0;
            for (int i = -Warm; i < Samples; i++)
            {
                (double opened, openBytes) = scene.Open(true);
                (double renamed, renameBytes) = scene.Rename(i);
                (double closed, closeBytes) = scene.Open(false);
                if (i >= 0)
                {
                    (open[i], rename[i], close[i]) = (opened, renamed, closed);
                }
            }

            string prefix = $"buttons_{buttons}_";
            report.Number(prefix + "open_a11y_us_p50", Median(open));
            report.Number(prefix + "open_a11y_bytes", openBytes);
            report.Number(prefix + "rename_a11y_us_p50", Median(rename));
            report.Number(prefix + "rename_a11y_bytes", renameBytes);
            report.Number(prefix + "close_a11y_us_p50", Median(close));
            report.Number(prefix + "close_a11y_bytes", closeBytes);
        }

        return 0;
    }

    private static double Median(double[] values)
    {
        Array.Sort(values);
        return values[values.Length / 2];
    }

    private sealed class ModalScene : IDisposable
    {
        private readonly DirectWriteFontProvider _fonts = new();
        private readonly Signal<bool> _open = Signal.Create(false);
        private readonly AccessibilityInfo[] _names =
        [
            new() { Role = SemanticsRole.Button, Name = "Renamed" },
            new() { Role = SemanticsRole.Button, Name = "Again" },
        ];

        private readonly GlyphAtlas _atlas = new(static () => new DirectWriteGlyphRasterizer());
        private readonly UiTree _tree;
        private readonly WindowFrames _frames;
        private readonly ScopeHandle _scope;
        private readonly Win32Window? _window;
        private readonly Win32Accessibility? _provider;
        private NodeHandle _first;

        public ModalScene(int buttons, bool accessKit)
        {
            _tree = new UiTree(new TextContext(_fonts));
            NodeHandle root = _tree.CreateNode(new LayoutStyle());
            _frames = new WindowFrames(_tree, root, new NoTarget(), _atlas, new NoScheduler(), default);
            UiWindow.Current = _tree.MainWindow;
            try
            {
                _scope = Scope.Create(() =>
                {
                    var info = new AccessibilityInfo { Role = SemanticsRole.Button, Name = "Button" };
                    var rows = new Element[buttons + 1];
                    for (int i = 0; i < buttons; i++)
                    {
                        rows[i] = Box().Width(100).Height(20).Accessible(info);
                    }

                    _first = rows[0].Node;
                    Element Window()
                    {
                        rows[buttons] = Primitive.Dialog(_open, () => Box().Width(100).Height(20).Accessible(info));
                        return Column(rows);
                    }

                    _tree.AppendChild(root, Localization.Provide(Signal.Create(CldrLocales.En), Window).Node);
                });
            }
            finally
            {
                UiWindow.Current = null;
            }

            _frames.Resize(new Size(800, 600), 1);
            _frames.RunFrame();
            if (!accessKit)
            {
                _tree.MainWindow.Accessibility.Start();
                return;
            }

            _window = new Win32Window("modal", 800, 600);
            _provider = new Win32Accessibility(_window, _tree.MainWindow);
            _window.Accessibility = _provider;
            _ = TerraFX.Interop.Windows.Windows.SendMessageW(_window.Hwnd, TerraFX.Interop.Windows.WM.WM_GETOBJECT, 0, UiaRootObjectId);
            if (!_tree.MainWindow.AccessibilityActive)
            {
                throw new InvalidOperationException("The window's WM_GETOBJECT did not make the accessibility tree.");
            }
        }

        public (double Us, long Bytes) Open(bool open)
        {
            _open.Set(open);
            return Stage();
        }

        public (double Us, long Bytes) Rename(int i)
        {
            _tree.SetAccessibility(_first, _names[i & 1]);
            return Stage();
        }

        public void Dispose()
        {
            _provider?.Dispose();
            _window?.Dispose();
            Scope.Dispose(_scope);
            _atlas.Dispose();
            _fonts.Dispose();
        }

        private (double Us, long Bytes) Stage()
        {
            LayoutEngine.RunLayoutPass(_tree);
            long before = GC.GetAllocatedBytesForCurrentThread();
            long start = Stopwatch.GetTimestamp();
            _tree.MainWindow.UpdateAccessibility();
            double us = Stopwatch.GetElapsedTime(start).TotalMicroseconds;
            long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
            _frames.RunFrame();
            return (us, bytes);
        }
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
}
