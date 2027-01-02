using System.Numerics;
using XylemUI.Text;
using static XylemUI.Elements;
using static XylemUI.Tests.FrameDoubles;

namespace XylemUI.Tests;

// Row TB1's first implementation PR (design §6.0.2): the window control areas a node is marked with, the walk that answers the OS's
// hit test from the last display lists (HitTestWindowControl), and the window's controls the core provides at the root
// (WindowControls), with the activation and the maximized state the host tells it. A window with the title bar the tree draws is
// made through the window tier here (FakeWindow.TitleBar): choosing it from the options comes with the second PR.
public sealed partial class WindowCoreTests
{
    // The bar: a row of 30 px across the window, marked Drag, with ten boxes of 20 x 30 side by side. The content below it is a box
    // of 100 x 70 that takes clicks.
    private const int BarHeight = 30;

    /// <summary>
    /// A mark outside the four values throws and leaves the node's mark as it was; a second mark replaces the first.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A mounted core whose root is a box of 200 x 100 marked Drag.
    ///
    /// Steps:
    /// - Mark the box with 0 (<c>default</c>) and with 5; then mark it Close.
    ///
    /// Expected:
    /// - Both throw <see cref="ArgumentOutOfRangeException"/> for <c>area</c>, and the point answers Drag after each. After the
    ///   second mark, the point answers Close.
    /// </remarks>
    [Fact]
    public void WindowControlArea_OutOfRangeThrows_AndASecondMarkReplacesTheFirst() =>
        ui.Invoke(() =>
        {
            using var atlas = new GlyphAtlas(new NoGlyphs());
            (WindowCore core, FakeWindow window) = ConnectedWindow(atlas);
            Element box = default;
            core.Mount(
                () => box = Box().Width(200).Height(100).WindowControlArea(WindowControlArea.Drag),
                null,
                default,
                "TB1",
                new Size(200, 100),
                1
            );

            ArgumentOutOfRangeException zero = Assert.Throws<ArgumentOutOfRangeException>(() => box.WindowControlArea(default));
            WindowControlArea? afterZero = core.HitTestWindowControl(50, 50);
            ArgumentOutOfRangeException five = Assert.Throws<ArgumentOutOfRangeException>(() => box.WindowControlArea((WindowControlArea)5));
            WindowControlArea? afterFive = core.HitTestWindowControl(50, 50);
            _ = box.WindowControlArea(WindowControlArea.Close);
            window.Scheduler.Run();

            Assert.Equal("area", zero.ParamName);
            Assert.Equal("area", five.ParamName);
            Assert.Equal(WindowControlArea.Drag, afterZero);
            Assert.Equal(WindowControlArea.Drag, afterFive);
            Assert.Equal(WindowControlArea.Close, core.HitTestWindowControl(50, 50));
            core.DisposeRoot();
        });

    /// <summary>
    /// A marked box writes a hit region with no handler, so that the box behind it, which takes clicks, is not hit under it (design
    /// §6.0.2, "置き場所").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A mounted core: a box of 200 x 100 with a click handler, and over it, at (0, 0), a box of 200 x 30 with no handler,
    ///   marked Drag.
    ///
    /// Steps:
    /// - Hit test the window's display list at (10, 10), and ask the core at (10, 10) and at (10, 50).
    ///
    /// Expected:
    /// - The list hits the marked box. The core answers Drag at (10, 10) and the client area at (10, 50).
    /// </remarks>
    [Fact]
    public void WindowControlArea_MarkedBoxWithNoHandler_WritesAHitRegion() =>
        ui.Invoke(() =>
        {
            using var atlas = new GlyphAtlas(new NoGlyphs());
            (WindowCore core, _) = ConnectedWindow(atlas);
            Element drag = default;
            core.Mount(
                () =>
                {
                    drag = Box().WindowControlArea(WindowControlArea.Drag);
                    core.Tree.SetStyle(drag.Node, Placed(0, 0, 200, 30));
                    return Box(drag).Width(200).Height(100).OnClick(static () => { });
                },
                null,
                default,
                "TB1",
                new Size(200, 100),
                1
            );

            Assert.Equal(drag.Node, core.Frames.List.HitTest(10, 10));
            Assert.Equal(WindowControlArea.Drag, core.HitTestWindowControl(10, 10));
            Assert.Null(core.HitTestWindowControl(10, 50));
            core.DisposeRoot();
        });

    /// <summary>
    /// The walk from the node hit to the root answers with the first mark, unless a node that takes a press comes first (design
    /// §6.0.2, "歩き方" and "操作できるノード", decided in PR #1012's questions 3 and 4): a press, a release, or a click handler
    /// and the focus take a press; hover handlers, a wheel handler, a cursor, and a passive press handler (a tooltip's) do not. A
    /// disabled button is its nearest enabled ancestor's, the bar's.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The bar (see <c>MountBar</c>), at a scale of 1: boxes at x 0 (none), 20 (a passive press handler), 40 (a press handler),
    ///   60 (enter, move, and wheel handlers and a cursor), 80 (focusable), 100 (minimize: a click handler, with a 10 x 10 child
    ///   that has a cursor), 120 (maximize, disabled), 140 (close), 160 (a click handler), 180 (a release handler). The content
    ///   below.
    ///
    /// Steps:
    /// - Ask the core at the point given.
    ///
    /// Expected:
    /// - The area given: <see langword="null"/> stands for the client area.
    /// </remarks>
    /// <param name="x">The point's column.</param>
    /// <param name="y">The point's row.</param>
    /// <param name="expected">The area, or <see langword="null"/>.</param>
    [Theory]
    [InlineData(5, 15, WindowControlArea.Drag)]
    [InlineData(25, 15, WindowControlArea.Drag)]
    [InlineData(45, 15, null)]
    [InlineData(65, 15, WindowControlArea.Drag)]
    [InlineData(85, 15, null)]
    [InlineData(103, 3, WindowControlArea.Minimize)]
    [InlineData(115, 20, WindowControlArea.Minimize)]
    [InlineData(125, 15, WindowControlArea.Drag)]
    [InlineData(145, 15, WindowControlArea.Close)]
    [InlineData(165, 15, null)]
    [InlineData(185, 15, null)]
    [InlineData(50, 50, null)]
    [InlineData(150, 50, null)]
    public void HitTestWindowControl_WalksToTheFirstMark_UnlessANodeTakesAPressFirst(int x, int y, WindowControlArea? expected) =>
        ui.Invoke(() =>
        {
            using var atlas = new GlyphAtlas(new NoGlyphs());
            (WindowCore core, _) = ConnectedWindow(atlas);
            MountBar(core, 1);

            Assert.Equal(expected, core.HitTestWindowControl(x, y));
            core.DisposeRoot();
        });

    /// <summary>
    /// The point is in the client area's physical pixels, as the window's input takes it (design §6.0.2, "変わる契約").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The bar at a scale of 2: the close button is at x 280 to 320 and y 0 to 60 in physical pixels.
    ///
    /// Steps:
    /// - Ask the core at (290, 50), (170, 50), and (290, 70).
    ///
    /// Expected:
    /// - Close, the client area (the logical (85, 25) is the focusable box), and the client area (the logical (145, 35) is below
    ///   the bar, in no box).
    /// </remarks>
    [Fact]
    public void HitTestWindowControl_TakesPhysicalPixels() =>
        ui.Invoke(() =>
        {
            using var atlas = new GlyphAtlas(new NoGlyphs());
            (WindowCore core, _) = ConnectedWindow(atlas);
            MountBar(core, 2);

            Assert.Equal(WindowControlArea.Close, core.HitTestWindowControl(290, 50));
            Assert.Null(core.HitTestWindowControl(170, 50));
            Assert.Null(core.HitTestWindowControl(290, 70));
            core.DisposeRoot();
        });

    /// <summary>
    /// A point in a popup that is not modal is the client area: the walk ends at the popup's root, and a popup's frame blocks the
    /// pointer without taking a press. Where a modal popup's root itself is hit, the window's list answers, so that the bar still
    /// moves and closes the window; a point in the modal popup's content is the client area (design §6.0.2, "モーダルのポップアップ",
    /// decided in PR #1012's question 25).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The bar, with an anchor of 0 x 0 at (0, 0) that opens a popup below it: a box of 60 x 20 (the popup's frame blocks the
    ///   pointer). A second anchor opens a modal popup that fills the window, with a box of 40 x 20 at its top left that blocks
    ///   the pointer.
    ///
    /// Steps:
    /// - Open the popup and run the frames; ask at (5, 10). Close it, open the modal one, run the frames; ask at (5, 10), (30, 25),
    ///   (145, 15), (45, 15), and (50, 50).
    ///
    /// Expected:
    /// - The popup: the client area at (5, 10), over the bar's Drag. The modal popup: the client area in its content (5, 10); Drag
    ///   (30, 25) and Close (145, 15) through the backdrop; the client area (45, 15) where the bar's press handler is, and (50, 50)
    ///   in the content that takes clicks.
    /// </remarks>
    [Fact]
    public void HitTestWindowControl_InPopups_IsTheClientArea_AndTheModalBackdropPassesToTheWindow() =>
        ui.Invoke(() =>
        {
            using var atlas = new GlyphAtlas(new NoGlyphs());
            (WindowCore core, FakeWindow window) = ConnectedWindow(atlas);
            Signal<bool>? open = null;
            Signal<bool>? modal = null;
            MountBar(core, 1, () =>
            {
                open = Signal.Create(false);
                modal = Signal.Create(false);
                Element anchor = Box()
                    .Popup(open, static () => Box().Width(60).Height(20))
                    .Popup(
                        modal,
                        static () => Box(Box().Width(40).Height(20).BlocksPointer()).Width(40).Height(20),
                        new PopupOptions { IsModal = true, Placement = PopupPlacement.Fill }
                    );
                core.Tree.SetStyle(anchor.Node, Placed(0, 0, 0, 0));
                return anchor;
            });

            open!.Set(true);
            RunFrames(window);
            WindowControlArea? inPopup = core.HitTestWindowControl(5, 10);
            open.Set(false);
            modal!.Set(true);
            RunFrames(window);

            Assert.Null(inPopup);
            Assert.Single(core.Tree.MainWindow.Popups.Opened);
            Assert.True(core.Tree.MainWindow.Popups.Opened[0].Options.IsModal);
            Assert.Null(core.HitTestWindowControl(5, 10));
            Assert.Equal(WindowControlArea.Drag, core.HitTestWindowControl(30, 25));
            Assert.Equal(WindowControlArea.Close, core.HitTestWindowControl(145, 15));
            Assert.Null(core.HitTestWindowControl(45, 15));
            Assert.Null(core.HitTestWindowControl(50, 50));
            core.DisposeRoot();
        });

    /// <summary>
    /// A hit test that comes while a display list is being built answers the client area and is counted; after the frame, the same
    /// point answers its mark (design §6.0.2, "どの表示リストか", decided in PR #1012's question 5).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A mounted core: a box of 200 x 100 marked Drag, with a draw function that asks the core at (10, 10) while it draws and
    ///   records the answer.
    ///
    /// Steps:
    /// - Read the answer recorded in the first frame; ask at (10, 10) after it.
    ///
    /// Expected:
    /// - Inside the draw: the client area, and the count is 1. After: Drag, and the count stays 1.
    /// </remarks>
    [Fact]
    public void HitTestWindowControl_WhileAListIsBuilt_IsTheClientAreaAndIsCounted() =>
        ui.Invoke(() =>
        {
            using var atlas = new GlyphAtlas(new NoGlyphs());
            (WindowCore core, _) = ConnectedWindow(atlas);
            var inside = new List<WindowControlArea?>();
            core.Mount(
                () =>
                    Box()
                        .Width(200)
                        .Height(100)
                        .WindowControlArea(WindowControlArea.Drag)
                        .Draw((_, _) => inside.Add(core.HitTestWindowControl(10, 10))),
                null,
                default,
                "TB1",
                new Size(200, 100),
                1
            );
            int whileBuilding = core.Input.WindowControlHitsWhileBuilding;

            Assert.Equal([null], inside);
            Assert.Equal(1, whileBuilding);
            Assert.Equal(WindowControlArea.Drag, core.HitTestWindowControl(10, 10));
            Assert.Equal(1, core.Input.WindowControlHitsWhileBuilding);
            core.DisposeRoot();
        });

    /// <summary>
    /// The answer allocates nothing (design §6.0.2, "費用"), on each kind of point: a mark, a node that takes a press, a mark found
    /// under a disabled node, and the client area with no node.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The bar, at a scale of 1.
    ///
    /// Steps:
    /// - 1,000 iterations in the windows of <c>PerformanceAssert.DoesNotAllocate</c>: ask at (5, 15), (45, 15), (125, 15), and
    ///   (150, 50), and count the Drag answers.
    ///
    /// Expected:
    /// - No allocation; two Drag answers a run.
    /// </remarks>
    [Fact]
    public void HitTestWindowControl_DoesNotAllocate() =>
        ui.Invoke(() =>
        {
            using var atlas = new GlyphAtlas(new NoGlyphs());
            (WindowCore core, _) = ConnectedWindow(atlas);
            MountBar(core, 1);
            int drags = 0;

            int runs = PerformanceAssert.DoesNotAllocate(1_000, _ =>
            {
                drags += core.HitTestWindowControl(5, 15) == WindowControlArea.Drag ? 1 : 0;
                drags += core.HitTestWindowControl(45, 15) == WindowControlArea.Drag ? 1 : 0;
                drags += core.HitTestWindowControl(125, 15) == WindowControlArea.Drag ? 1 : 0;
                drags += core.HitTestWindowControl(150, 50) == WindowControlArea.Drag ? 1 : 0;
            });

            Assert.Equal(2 * runs, drags);
            core.DisposeRoot();
        });

    /// <summary>
    /// The core makes the window's controls from the window's values when it connects, and provides them at the root (design
    /// §6.0.2, "窓の操作と状態"): the title, the title bar, whether the window is active and maximized.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A window titled "Notes" with the title bar the tree draws, active and maximized.
    ///
    /// Steps:
    /// - Connect a core to it, and mount a root function that reads <see cref="WindowControls.Current"/>.
    ///
    /// Expected:
    /// - The root function read the core's controls: "Notes", <see cref="TitleBarKind.Custom"/>, active, and maximized.
    /// </remarks>
    [Fact]
    public void Controls_TakeTheWindowsValues_AndAreProvidedAtTheRoot() =>
        ui.Invoke(() =>
        {
            using var atlas = new GlyphAtlas(new NoGlyphs());
            var window = new FakeWindow
            {
                Title = "Notes",
                TitleBar = TitleBarKind.Custom,
                IsActive = true,
                IsMaximized = true,
            };
            var core = new WindowCore(null, new FakeSettings(), null, null, null, null);
            core.Connect(window, atlas, Gray);
            WindowControls? seen = null;

            core.Mount(
                () =>
                {
                    seen = WindowControls.Current.Use();
                    return Box();
                },
                null,
                default,
                "TB1",
                new Size(200, 100),
                1
            );

            Assert.Same(core.Controls, seen);
            Assert.Equal("Notes", seen!.Title);
            Assert.Equal(TitleBarKind.Custom, seen.TitleBar);
            Assert.True(seen.IsActive.Get());
            Assert.True(seen.IsMaximized.Get());
            core.DisposeRoot();
        });

    /// <summary>
    /// The activation and the maximized state the host tells the core reach the controls, and a signal is written only when its
    /// value changes; the activation reaches the input too (design §6.0.2, "状態の値").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A core connected to an inactive window that is not maximized, mounted with two effects that count their runs: one reads
    ///   <see cref="WindowControls.IsActive"/>, the other <see cref="WindowControls.IsMaximized"/>.
    ///
    /// Steps:
    /// - <c>SetActive(true)</c> twice, <c>SetMaximized(true)</c> twice, <c>SetActive(false)</c>, <c>SetMaximized(false)</c>.
    ///
    /// Expected:
    /// - The values after each step follow the calls. Each effect ran 3 times: its first run and one for each change. The input
    ///   is active after the first <c>SetActive(true)</c> and inactive at the end.
    /// </remarks>
    [Fact]
    public void SetActiveAndSetMaximized_WriteTheControls_OnlyWhenTheValueChanges() =>
        ui.Invoke(() =>
        {
            using var atlas = new GlyphAtlas(new NoGlyphs());
            (WindowCore core, _) = ConnectedWindow(atlas);
            int activeRuns = 0;
            int maximizedRuns = 0;
            core.Mount(
                () =>
                {
                    WindowControls controls = WindowControls.Current.Use();
                    _ = Effect.Create(() =>
                    {
                        _ = controls.IsActive.Get();
                        activeRuns++;
                    });
                    _ = Effect.Create(() =>
                    {
                        _ = controls.IsMaximized.Get();
                        maximizedRuns++;
                    });
                    return Box();
                },
                null,
                default,
                "TB1",
                new Size(200, 100),
                1
            );

            core.SetActive(true);
            bool inputActive = core.Tree.MainWindow.Focus.IsWindowActive;
            core.SetActive(true);
            core.SetMaximized(true);
            core.SetMaximized(true);
            bool maximized = core.Controls.IsMaximized.Get();
            core.SetActive(false);
            core.SetMaximized(false);

            Assert.True(inputActive);
            Assert.True(maximized);
            Assert.False(core.Tree.MainWindow.Focus.IsWindowActive);
            Assert.False(core.Controls.IsActive.Get());
            Assert.False(core.Controls.IsMaximized.Get());
            Assert.Equal(3, activeRuns);
            Assert.Equal(3, maximizedRuns);
            core.DisposeRoot();
        });

    /// <summary>
    /// The window's value is written even when the input's part of the change throws (design §6.0.2, "状態の値"; PR #1066's review,
    /// finding O8): the inactive window closes its popups that are not modal (design §7.3, "Closing"), and a cleanup of a popup's
    /// part can throw; <see cref="WindowControls.IsActive"/> still follows the window.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A core on an active window, mounted with an anchor whose popup is open: its part registers a cleanup that throws.
    ///
    /// Steps:
    /// - <c>SetActive(false)</c>.
    ///
    /// Expected:
    /// - The cleanup's exception comes out of the call, the popup closed, and the controls' value is inactive.
    /// </remarks>
    [Fact]
    public void SetActive_WhenTheInputThrows_StillWritesTheControls() =>
        ui.Invoke(() =>
        {
            using var atlas = new GlyphAtlas(new NoGlyphs());
            (WindowCore core, FakeWindow window) = ConnectedWindow(atlas);
            Signal<bool>? open = null;
            MountBar(core, 1, () =>
            {
                open = Signal.Create(false);
                Element anchor = Box()
                    .Popup(open, static () =>
                    {
                        Scope.OnCleanup(static () => throw new InvalidOperationException("cleanup"));
                        return Box().Width(60).Height(20);
                    });
                core.Tree.SetStyle(anchor.Node, Placed(0, 0, 0, 0));
                return anchor;
            });
            core.SetActive(true);
            open!.Set(true);
            RunFrames(window);
            Assert.Single(core.Tree.MainWindow.Popups.Opened);

            Exception? thrown = Record.Exception(() => core.SetActive(false));

            Assert.NotNull(thrown);
            Assert.Contains("cleanup", thrown.ToString(), StringComparison.Ordinal);
            Assert.Empty(core.Tree.MainWindow.Popups.Opened);
            Assert.False(core.Controls.IsActive.Get());
            core.DisposeRoot();
        });

    /// <summary>
    /// The controls' operations go to the window while the root lives, and do nothing after the window closed (design §6.0.2,
    /// "操作"): Close is the window's close request.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A mounted core connected to a window that records the operations it is asked for.
    ///
    /// Steps:
    /// - Minimize, ToggleMaximize, Close; tell the core the window closed; Minimize, ToggleMaximize, Close again.
    ///
    /// Expected:
    /// - The window recorded "minimize", "toggle maximize", "close", and nothing after the close.
    /// </remarks>
    [Fact]
    public void Controls_Operations_ReachTheWindow_UntilItClosed() =>
        ui.Invoke(() =>
        {
            using var atlas = new GlyphAtlas(new NoGlyphs());
            (WindowCore core, FakeWindow window) = ConnectedWindow(atlas);
            core.Mount(static () => Box(), null, default, "TB1", new Size(200, 100), 1);
            WindowControls controls = core.Controls;

            controls.Minimize();
            controls.ToggleMaximize();
            controls.Close();
            core.WindowClosed();
            controls.Minimize();
            controls.ToggleMaximize();
            controls.Close();

            Assert.Equal(["minimize", "toggle maximize", "close"], window.Requests);
            core.DisposeRoot();
        });

    /// <summary>
    /// The operations are the UI thread's: from another thread they throw and reach no window.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A mounted core connected to a window that records the operations it is asked for.
    ///
    /// Steps:
    /// - On a thread of the pool, call Minimize, ToggleMaximize, and Close.
    ///
    /// Expected:
    /// - Each throws <see cref="InvalidOperationException"/>; the window recorded nothing.
    /// </remarks>
    [Fact]
    public void Controls_OffTheUiThread_Throw() =>
        ui.Invoke(() =>
        {
            using var atlas = new GlyphAtlas(new NoGlyphs());
            (WindowCore core, FakeWindow window) = ConnectedWindow(atlas);
            core.Mount(static () => Box(), null, default, "TB1", new Size(200, 100), 1);
            WindowControls controls = core.Controls;
            Exception?[] thrown = new Exception?[3];

            Task.Run(() =>
                {
                    thrown[0] = Record.Exception(controls.Minimize);
                    thrown[1] = Record.Exception(controls.ToggleMaximize);
                    thrown[2] = Record.Exception(controls.Close);
                })
                .GetAwaiter()
                .GetResult();

            Assert.All(thrown, exception => Assert.IsType<InvalidOperationException>(exception));
            Assert.Empty(window.Requests);
            core.DisposeRoot();
        });

    /// <summary>
    /// A modal dialog's surface stops the point even where it has no region of its own: only the backdrop outside the content's box
    /// passes to the window's title bar (design §6.0.2, "モーダルのポップアップ", decided in PR #1066's review, finding O3). A modal
    /// popup that fills the window has a frame that takes no pointer, so a press on such a surface hits the popup's root, as one
    /// on the backdrop does.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The bar, with an anchor that opens a modal popup that fills the window; its content is a surface of 80 x 40 at the top
    ///   left, with no handler and no <c>BlocksPointer</c>, over the bar's left four boxes.
    ///
    /// Steps:
    /// - Open the popup and run the frames; hit test the popup's list at (5, 10), and ask the core at (5, 10), (65, 15), (125, 15),
    ///   and (145, 15).
    ///
    /// Expected:
    /// - The list hits the popup's root at (5, 10). The core answers the client area at (5, 10) and (65, 15), on the surface over
    ///   boxes of the bar that answer Drag with no popup; on the backdrop, Drag at (125, 15) and Close at (145, 15).
    /// </remarks>
    [Fact]
    public void HitTestWindowControl_ModalSurfaceWithNoRegion_StopsThePoint_AndOnlyTheBackdropPasses() =>
        ui.Invoke(() =>
        {
            using var atlas = new GlyphAtlas(new NoGlyphs());
            (WindowCore core, FakeWindow window) = ConnectedWindow(atlas);
            Signal<bool>? modal = null;
            MountBar(core, 1, () =>
            {
                modal = Signal.Create(false);
                Element anchor = Box()
                    .Popup(modal, static () => Box().Width(80).Height(40), new PopupOptions { IsModal = true, Placement = PopupPlacement.Fill });
                core.Tree.SetStyle(anchor.Node, Placed(0, 0, 0, 0));
                return anchor;
            });

            modal!.Set(true);
            RunFrames(window);
            PopupHandle popup = Assert.Single(core.Tree.MainWindow.Popups.Opened);

            Assert.Equal(popup.Root, popup.List.HitTest(5, 10));
            Assert.Null(core.HitTestWindowControl(5, 10));
            Assert.Null(core.HitTestWindowControl(65, 15));
            Assert.Equal(WindowControlArea.Drag, core.HitTestWindowControl(125, 15));
            Assert.Equal(WindowControlArea.Close, core.HitTestWindowControl(145, 15));
            core.DisposeRoot();
        });

    /// <summary>
    /// The surface of a modal popup that fills the window is where it is drawn: its transform moves what stops the point and what
    /// passes to the title bar (Issue #1187).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The bar, with an anchor that opens a modal popup that fills the window; its content is a surface of 80 x 40 at the top
    ///   left, with no handler, moved 80 to the right by its transform.
    ///
    /// Steps:
    /// - Open the popup and run the frames; ask the core at (5, 10) and (125, 15).
    ///
    /// Expected:
    /// - Drag at (5, 10), where the surface was laid out and is not drawn; the client area at (125, 15), on the surface as drawn.
    /// </remarks>
    [Fact]
    public void HitTestWindowControl_ModalSurfaceMovedByItsTransform_StopsThePointWhereItIsDrawn() =>
        ui.Invoke(() =>
        {
            using var atlas = new GlyphAtlas(new NoGlyphs());
            (WindowCore core, FakeWindow window) = ConnectedWindow(atlas);
            Signal<bool>? modal = null;
            MountBar(core, 1, () =>
            {
                modal = Signal.Create(false);
                Element anchor = Box()
                    .Popup(
                        modal,
                        static () => Box().Width(80).Height(40).Transform(Matrix3x2.CreateTranslation(80, 0)),
                        new PopupOptions { IsModal = true, Placement = PopupPlacement.Fill }
                    );
                core.Tree.SetStyle(anchor.Node, Placed(0, 0, 0, 0));
                return anchor;
            });

            modal!.Set(true);
            RunFrames(window);

            Assert.Equal(WindowControlArea.Drag, core.HitTestWindowControl(5, 10));
            Assert.Null(core.HitTestWindowControl(125, 15));
            core.DisposeRoot();
        });

    /// <summary>
    /// A mark in a popup answers (design §6.0.2, "モーダルのポップアップ": the popups' lists first, then the walk), and a hit test
    /// that comes while a popup's list is built answers the client area and is counted, as one during the window's list does
    /// (design §6.0.2, "どの表示リストか").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The bar, with an anchor at (0, 0) that opens a popup that is not modal: a box of 60 x 20 marked Close, whose draw
    ///   function asks the core at (5, 10) and records the answer.
    ///
    /// Steps:
    /// - Open the popup and run the frames; read the answers recorded; ask at (5, 10) after the frames.
    ///
    /// Expected:
    /// - Inside the draw: only the client area, and the count grew by the number of answers. After: the popup's list holds the
    ///   point, and the core answers Close, the popup's mark, where the bar under it answers Drag.
    /// </remarks>
    [Fact]
    public void HitTestWindowControl_MarkInAPopup_Answers_AndWhileThePopupsListIsBuilt_IsTheClientArea() =>
        ui.Invoke(() =>
        {
            using var atlas = new GlyphAtlas(new NoGlyphs());
            (WindowCore core, FakeWindow window) = ConnectedWindow(atlas);
            Signal<bool>? open = null;
            var inside = new List<WindowControlArea?>();
            MountBar(core, 1, () =>
            {
                open = Signal.Create(false);
                Element anchor = Box()
                    .Popup(open, () =>
                        Box()
                            .Width(60)
                            .Height(20)
                            .WindowControlArea(WindowControlArea.Close)
                            .Draw((_, _) => inside.Add(core.HitTestWindowControl(5, 10)))
                    );
                core.Tree.SetStyle(anchor.Node, Placed(0, 0, 0, 0));
                return anchor;
            });
            int before = core.Input.WindowControlHitsWhileBuilding;

            open!.Set(true);
            RunFrames(window);
            PopupHandle popup = Assert.Single(core.Tree.MainWindow.Popups.Opened);

            Assert.NotEmpty(inside);
            Assert.All(inside, answer => Assert.Null(answer));
            Assert.Equal(before + inside.Count, core.Input.WindowControlHitsWhileBuilding);
            Assert.False(popup.List.HitTest(5, 10).IsNone);
            Assert.Equal(WindowControlArea.Close, core.HitTestWindowControl(5, 10));
            core.DisposeRoot();
        });

    /// <summary>
    /// A node that the last display list hit but that was removed after it answers the client area, and so does a point before the
    /// first frame, when there is no list (design §6.0.2, "どの表示リストか").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A connected core with nothing mounted; then the bar, with a box of 20 x 20 at (170, 50) marked Close.
    ///
    /// Steps:
    /// - Ask at (5, 15) before mounting. Mount, ask at (175, 55); take the box out of the tree with no frame after it, and ask at
    ///   (175, 55) again.
    ///
    /// Expected:
    /// - The client area before the first frame; Close; then the client area, though the list still hits the removed box's handle.
    /// </remarks>
    [Fact]
    public void HitTestWindowControl_BeforeTheFirstFrame_AndOnANodeRemovedAfterTheList_IsTheClientArea() =>
        ui.Invoke(() =>
        {
            using var atlas = new GlyphAtlas(new NoGlyphs());
            (WindowCore core, _) = ConnectedWindow(atlas);
            WindowControlArea? beforeFirst = core.HitTestWindowControl(5, 15);
            Element close = default;
            MountBar(core, 1, () =>
            {
                close = Box().WindowControlArea(WindowControlArea.Close);
                core.Tree.SetStyle(close.Node, Placed(170, 50, 20, 20));
                return close;
            });
            WindowControlArea? mounted = core.HitTestWindowControl(175, 55);

            core.Tree.Remove(close.Node);

            Assert.Null(beforeFirst);
            Assert.Equal(WindowControlArea.Close, mounted);
            Assert.Equal(close.Node, core.Frames.List.HitTest(175, 55));
            Assert.False(core.Tree.Nodes.IsAlive(close.Node));
            Assert.Null(core.HitTestWindowControl(175, 55));
            core.DisposeRoot();
        });

    /// <summary>
    /// A press handler in the capture phase takes a press, as one in the bubble phase does (design §6.0.2, "操作できるノード"): the
    /// point is the client area.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A mounted core: a row of 200 x 30 marked Drag, with a box of 20 x 30 that has a press handler in the capture phase, and a
    ///   box of 20 x 30 with none.
    ///
    /// Steps:
    /// - Ask at (5, 15) and (25, 15).
    ///
    /// Expected:
    /// - The client area, then Drag.
    /// </remarks>
    [Fact]
    public void HitTestWindowControl_CapturePhasePressHandler_TakesThePress() =>
        ui.Invoke(() =>
        {
            using var atlas = new GlyphAtlas(new NoGlyphs());
            (WindowCore core, _) = ConnectedWindow(atlas);
            core.Mount(
                static () =>
                    Row(Box().Width(20).On(PointerEventKind.Down, EventPhase.Capture, static (in PointerEvent _) => { }), Box().Width(20))
                        .Width(200)
                        .Height(BarHeight)
                        .WindowControlArea(WindowControlArea.Drag),
                null,
                default,
                "TB1",
                new Size(200, 100),
                1
            );

            Assert.Null(core.HitTestWindowControl(5, 15));
            Assert.Equal(WindowControlArea.Drag, core.HitTestWindowControl(25, 15));
            core.DisposeRoot();
        });

    /// <summary>
    /// A window control's input passes a modal popup's backdrop to the window's title bar (design §6.0.2, "クライアント領域でない所の
    /// 入力", decided in PR #1012's question 25): a press of the close button that the host delivers the window control's way reaches
    /// the button, while the same press as the client area's is the backdrop's. A press over the dialog's surface, which has no
    /// region of its own, stops there either way (PR #1066's review, finding O3).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The bar, whose close button (x 140 to 160) counts its clicks, with an anchor that opens a modal popup that fills the window:
    ///   a surface of 80 x 40 at the top left with no handler.
    ///
    /// Steps:
    /// - Open the popup and run the frames. Press and release at (145, 15) as the client area's input; then as the window control's
    ///   input. Press and release at (5, 10), over the surface, as the window control's input.
    ///
    /// Expected:
    /// - The close button counted 0 clicks after the client area's press, 1 after the window control's, and still 1 after the press
    ///   over the surface.
    /// </remarks>
    [Fact]
    public void WindowControlInput_PassesTheModalBackdrop_ButNotTheSurface() =>
        ui.Invoke(() =>
        {
            using var atlas = new GlyphAtlas(new NoGlyphs());
            (WindowCore core, FakeWindow window) = ConnectedWindow(atlas);
            Signal<bool>? modal = null;
            int clicks = 0;
            core.Mount(
                () =>
                {
                    modal = Signal.Create(false);
                    Element anchor = Box()
                        .Popup(modal, static () => Box().Width(80).Height(40), new PopupOptions { IsModal = true, Placement = PopupPlacement.Fill });
                    core.Tree.SetStyle(anchor.Node, Placed(0, 0, 0, 0));
                    Element close = Box().Width(20).OnClick(() => clicks++).WindowControlArea(WindowControlArea.Close);
                    core.Tree.SetStyle(close.Node, Placed(140, 0, 20, BarHeight));
                    return Row(anchor, close).Width(200).Height(100).WindowControlArea(WindowControlArea.Drag);
                },
                null,
                default,
                "TB1",
                new Size(200, 100),
                1
            );
            modal!.Set(true);
            RunFrames(window);

            Press(core.Input.Handle, 145, 15);
            int afterClient = clicks;
            Press(core.Input.HandleWindowControlInput, 145, 15);
            int afterControl = clicks;
            Press(core.Input.HandleWindowControlInput, 5, 10);

            Assert.Equal((0, 1, 1), (afterClient, afterControl, clicks));
            core.DisposeRoot();
        });

    // A left press and its release at the point, through the delivery given.
    private static void Press(PointerHandle deliver, int x, int y)
    {
        deliver(
            new PointerInput(
                PointerInputKind.Down,
                x,
                y,
                PointerButton.Left,
                PointerButtons.Left,
                KeyModifiers.None,
                1,
                TimeSpan.Zero,
                PointerType.Mouse
            )
        );
        deliver(
            new PointerInput(
                PointerInputKind.Up,
                x,
                y,
                PointerButton.Left,
                PointerButtons.None,
                KeyModifiers.None,
                1,
                TimeSpan.Zero,
                PointerType.Mouse
            )
        );
    }

    private delegate void PointerHandle(in PointerInput input);

    private static (WindowCore Core, FakeWindow Window) ConnectedWindow(GlyphAtlas atlas)
    {
        var core = new WindowCore(null, new FakeSettings(), null, null, null, null);
        var window = new FakeWindow();
        core.Connect(window, atlas, Gray);
        return (core, window);
    }

    // The bar and the content (see BarHeight), mounted at the scale given; the extra node, when given, goes first in the column.
    private static void MountBar(WindowCore core, float scale, Func<Element>? extra = null) =>
        core.Mount(
            () =>
            {
                Element Slot() => Box().Width(20);
                Element bar = Row(
                        Slot(),
                        Slot().OnPassive(PointerEventKind.Down, EventPhase.Bubble, static (in PointerEvent _) => { }),
                        Slot().On(PointerEventKind.Down, EventPhase.Bubble, static (in PointerEvent _) => { }),
                        Slot()
                            .On(PointerEventKind.Enter, EventPhase.Bubble, static (in PointerEvent _) => { })
                            .On(PointerEventKind.Move, EventPhase.Bubble, static (in PointerEvent _) => { })
                            .On(PointerEventKind.Wheel, EventPhase.Bubble, static (in PointerEvent _) => { })
                            .Cursor(CursorKind.Hand),
                        Slot().Focusable(),
                        Box(Box().Width(10).Height(10).Cursor(CursorKind.Hand))
                            .Width(20)
                            .OnClick(static () => { })
                            .WindowControlArea(WindowControlArea.Minimize),
                        Slot().OnClick(static () => { }).WindowControlArea(WindowControlArea.Maximize).Disabled(),
                        Slot().OnClick(static () => { }).WindowControlArea(WindowControlArea.Close),
                        Slot().OnClick(static () => { }),
                        Slot().On(PointerEventKind.Up, EventPhase.Bubble, static (in PointerEvent _) => { })
                    )
                    .Height(BarHeight)
                    .WindowControlArea(WindowControlArea.Drag);
                Element content = Box().Width(100).Height(100 - BarHeight).OnClick(static () => { });
                return extra is null ? Column(bar, content).Width(200).Height(100) : Column(extra(), bar, content).Width(200).Height(100);
            },
            null,
            default,
            "TB1",
            new Size(200, 100),
            scale
        );

    // An absolutely placed box of the size given.
    private static LayoutStyle Placed(float x, float y, float width, float height) =>
        new()
        {
            Position = Position.Absolute,
            Inset = new EdgeInsets<LengthPercentageAuto>(
                LengthPercentageAuto.Px(x),
                LengthPercentageAuto.Px(y),
                LengthPercentageAuto.Auto,
                LengthPercentageAuto.Auto
            ),
            Width = Length.Px(width),
            Height = Length.Px(height),
        };

    // Runs the frames asked for, a popup's opening included, until none is pending.
    private static void RunFrames(FakeWindow window)
    {
        for (int i = 0; i < 10 && window.Scheduler.Pending; i++)
        {
            window.Scheduler.Run();
        }

        Assert.False(window.Scheduler.Pending);
    }
}
