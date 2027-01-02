using System.Numerics;
using XylemUI.Primitives;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;

namespace XylemUI.Desktop.Tests;

// A drag from one window of the app to another (row MW1, design §6.0.1, "窓をまたぐドラッグ") in a headless app. Window A, 200 x 200,
// is at the screen's (0, 0) with a source 100 x 30 at its top left and a target 100 x 30 under it; window B, 200 x 200, is at
// (300, 0) with a target that fills its top 100. The scale is 1, so a point (x, y) of A is (x - 300, y) of B.
public sealed class DragAcrossWindowsTests
{
    /// <summary>
    /// A drag from a source of one window to a target of another gives the target the value itself, at the place in its own window; the
    /// source's end runs with the effect, and the window dropped on is not activated.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The two windows; A is active. The targets log their calls with the place.
    ///
    /// Steps:
    /// - Press the source and move over A's target, then to B's (20, 40) and (21, 40), reading the target's drag-over state; release.
    ///
    /// Expected:
    /// - "A enter", "A leave" before "B enter 20,40", "B over 21,40", "B drop 21,40", "ended Move". The value is the source's object.
    ///   B's target has the drag-over state while the drag is over it alone. A is active, B is not.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Drop_OnAnotherWindow_GivesItsTargetTheValue()
    {
        await using Scene scene = await Scene.StartAsync();

        scene.StartDrag();
        scene.A.Pointer.Move(20, 45);
        scene.A.Pointer.Move(320, 40);
        bool over = scene.IsOverB;
        scene.A.Pointer.Move(321, 40);
        scene.A.Pointer.Up();
        _ = scene.App.PumpAndSettle();

        Assert.Equal(["A enter", "A leave", "B enter 20,40", "B over 21,40", "B drop 21,40", "ended Move"], scene.Log);
        Assert.Same(scene.Value, scene.Dropped);
        Assert.True(over);
        Assert.False(scene.IsOverB);
        Assert.True(scene.A.IsActive);
        Assert.False(scene.B.IsActive);
    }

    /// <summary>
    /// Where two windows of the app lie over each other, the drag goes to the one in front, also inside the client area of the window it
    /// began in.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - B is moved to (50, 30), over A's target, and is in front of A, or behind it.
    ///
    /// Steps:
    /// - Press the source, which B does not cover, and move to A's (70, 45). With B in front, B is activated after the press.
    ///
    /// Expected:
    /// - With B in front, B's target gets the enter; with A in front, A's.
    /// </remarks>
    /// <param name="inFront">Whether B is in front.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Drag_WhereWindowsOverlap_GoesToTheOneInFront(bool inFront)
    {
        await using Scene scene = await Scene.StartAsync();
        scene.B.MoveTo(scene.B.Placement with { Position = new ScreenPoint(50, 30) });

        scene.StartDrag();
        if (inFront)
        {
            scene.B.SetActive(true);
        }

        scene.A.Pointer.Move(70, 45);
        List<string> entered = [.. scene.Log];
        scene.A.Pointer.Up();

        Assert.Equal([inFront ? "B enter 20,15" : "A enter"], entered);
    }

    /// <summary>
    /// A window that a modal one keeps from input takes no drag, and neither does the window behind it; the drag is not handed to the OS
    /// there, and goes on to a window that takes it. A drag from the OS is refused at the same place.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - B owns an open modal window, placed away from B. A third window, C, with a target of its own, lies behind B at the same place.
    ///   The source gives a file for other apps.
    ///
    /// Steps:
    /// - Drag to B's place; read the calls and the cursor; move back over A's target; release. Then have the OS bring text over C at that
    ///   place, as it does when it passes over the disabled B.
    ///
    /// Expected:
    /// - No call of B's or C's target, the "not allowed" cursor, nothing handed to the OS; then "A enter", "A drop", "ended Move". The
    ///   OS's drag gets no effect at C.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Drag_OverADisabledWindow_ReachesNeitherItNorTheOneBehind()
    {
        await using Scene scene = await Scene.StartAsync(external: true);
        var behind = new List<string>();
        HeadlessWindow c = scene.App.OpenWindow(
            () =>
                Box()
                    .Width(200)
                    .Height(100)
                    .DropTarget(
                        new DropTargetOptions<object>
                        {
                            Enter = (in DragEvent<object> _) => behind.Add("C enter"),
                            Drop = static (in DragEvent<object> _) => { },
                        }
                    ),
            new WindowOptions(Width: 200, Height: 200) { Position = new ScreenPoint(300, 0) }
        );
        scene.B.SetActive(true);
        scene.ModalOpen.Set(true);
        _ = scene.App.PumpAndSettle();

        scene.StartDrag();
        scene.A.Pointer.Move(320, 40);
        _ = scene.App.PumpAndSettle();
        (List<string> calls, CursorKind cursor) = ([.. scene.Log], scene.A.Cursor);
        scene.A.Pointer.Move(20, 45);
        scene.A.Pointer.Up();
        DragEffects fromOs = c.Input.DropEnter(new DroppedText("t"), 20, 40, DragEffects.Copy, KeyModifiers.None);
        c.Input.DropLeave();

        Assert.False(scene.B.TakesInput);
        Assert.Empty(calls);
        Assert.Equal(CursorKind.NotAllowed, cursor);
        Assert.Empty(scene.A.Platform.ExternalDrags);
        Assert.Equal(["A enter", "A drop", "ended Move"], scene.Log);
        Assert.Equal(DragEffects.None, fromOs);
        Assert.Empty(behind);
    }

    /// <summary>
    /// A drag that left its window, and which the OS runs since, comes over a window of the app with its own value: another window and
    /// the source's own get it, and the effect is the app's rule's. The source's end runs once, when the OS's drag ended.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The source gives a file for other apps. The space between the windows is on none of them.
    ///
    /// Steps:
    /// - Drag to (250, 40), between the windows. While the OS runs the drag, have it come over the window, move, and drop there; the
    ///   OS's drag ends with the effect of the drop. Then ask the window to go on with a drag of the app while the OS runs none.
    ///
    /// Expected:
    /// - The target gets the source's object, not the file: an enter, a move, a drop with the place, each with Move. Then one end with
    ///   Move. With no drag the OS runs, the window takes nothing.
    /// </remarks>
    /// <param name="toSource">Whether it comes back to the window it left.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Drag_HandedToTheOs_ComesOverTheAppsWindowsWithItsValue(bool toSource)
    {
        await using Scene scene = await Scene.StartAsync(external: true);
        HeadlessWindow window = toSource ? scene.A : scene.B;
        var effects = new List<DragEffects>();
        scene.A.Platform.ExternalEffect = DragEffects.Move;
        scene.A.Platform.DuringExternalDrag = () =>
        {
            effects.Add(window.Input.DropReturn(20, 45, KeyModifiers.None));
            effects.Add(window.Input.DropOver(21, 45, KeyModifiers.None));
            effects.Add(window.Input.Drop(21, 45, KeyModifiers.None));
        };

        scene.StartDrag();
        scene.A.Pointer.Move(250, 40);
        _ = scene.App.PumpAndSettle();
        DragEffects after = window.Input.DropReturn(20, 45, KeyModifiers.None);

        string[] calls = toSource ? ["A enter", "A over", "A drop"] : ["B enter 20,45", "B over 21,45", "B drop 21,45"];
        Assert.Equal([.. calls, "ended Move"], scene.Log);
        Assert.Same(scene.Value, scene.Dropped);
        Assert.Equal([DragEffects.Move, DragEffects.Move, DragEffects.Move], effects);
        Assert.Equal(DragEffects.None, after);
    }

    /// <summary>
    /// The preview goes with the drag: it closes in the window left and opens in the window entered, as large and at the same place from
    /// the pointer; the release closes it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The source has a preview 60 x 20 and is pressed at its (10, 10).
    ///
    /// Steps:
    /// - Start the drag; move to B's (50, 40); move back to A's (20, 45); move to B's (50, 40) again; release. Count the popups of each
    ///   window after each step, and read the preview's box in B.
    ///
    /// Expected:
    /// - (A, B): (1, 0), (0, 1), (1, 0), (0, 1), (0, 0). The box in B is at (40, 30), 60 x 20.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Preview_IsInTheWindowUnderThePointer()
    {
        await using Scene scene = await Scene.StartAsync(preview: true);
        var counts = new List<(int A, int B)>();
        void Count()
        {
            _ = scene.App.PumpAndSettle();
            counts.Add((scene.A.Popups.Count, scene.B.Popups.Count));
        }

        scene.StartDrag();
        Count();
        scene.A.Pointer.Move(350, 40);
        Count();
        Rect box = scene.B.Tree.Nodes.GetRef(scene.B.Tree.MainWindow.Popups.Opened[0].Frame).Layout.Rect;
        scene.A.Pointer.Move(20, 45);
        Count();
        scene.A.Pointer.Move(350, 40);
        Count();
        scene.A.Pointer.Up();
        Count();

        Assert.Equal([(1, 0), (0, 1), (1, 0), (0, 1), (0, 0)], counts);
        Assert.Equal(new Rect(40, 30, 60, 20), box);
    }

    /// <summary>
    /// Past an edge of a list in the other window, that list scrolls and the one in the window left stands still; past the window's edge,
    /// where no window is, it goes on.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A and B each end in a scroll view 200 x 100 at (0, 100) of a content 1,000 tall.
    ///
    /// Steps:
    /// - Drag over A's view, then over B's, then to B's (50, 220), under B, and pump 100 ms in frames of 10 ms.
    ///
    /// Expected:
    /// - B's view moved by about 20 × 50 × 0.09 s: between 80 and 100. A's did not move.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task EdgeScroll_MovesTheListOfTheWindowUnderThePointer()
    {
        await using Scene scene = await Scene.StartAsync();

        scene.StartDrag();
        scene.A.Pointer.Move(50, 150);
        scene.A.Pointer.Move(350, 150);
        scene.A.Pointer.Move(350, 220);
        for (int i = 0; i < 10; i++)
        {
            scene.App.Pump(TimeSpan.FromMilliseconds(10));
        }

        float a = scene.A.Tree.ScrollOffsetOf(scene.ViewA.Node).Y;
        float b = scene.B.Tree.ScrollOffsetOf(scene.ViewB.Node).Y;
        scene.A.Pointer.Up();

        Assert.Equal(0, a);
        Assert.InRange(b, 80, 100);
    }

    /// <summary>
    /// While nothing takes the drag where the pointer is, the cursor is the "not allowed" one, in the window it began in, in another, and
    /// outside both; over a target, and after the drag, it is the node's as before.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The two windows; the source has the hand cursor.
    ///
    /// Steps:
    /// - Read the cursor over the source; after the drag's start there; over A's target; under B's target, where nothing takes it; over
    ///   B's target; between the windows; and after the release there.
    ///
    /// Expected:
    /// - Hand, NotAllowed, Hand, NotAllowed, Hand, NotAllowed; then the arrow, as the pointer is over nothing.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Cursor_SaysWhereNothingTakesTheDrag()
    {
        await using Scene scene = await Scene.StartAsync();
        var cursors = new List<CursorKind>();
        void At(int x, int y)
        {
            scene.A.Pointer.Move(x, y);
            _ = scene.App.PumpAndSettle();
            cursors.Add(scene.A.Cursor);
        }

        At(10, 10);
        scene.A.Pointer.Down();
        At(20, 10);
        At(20, 45);
        At(320, 180);
        At(320, 40);
        At(250, 40);
        scene.A.Pointer.Up();
        _ = scene.App.PumpAndSettle();
        cursors.Add(scene.A.Cursor);

        Assert.Equal(
            [
                CursorKind.Hand,
                CursorKind.NotAllowed,
                CursorKind.Hand,
                CursorKind.NotAllowed,
                CursorKind.Hand,
                CursorKind.NotAllowed,
                CursorKind.Arrow,
            ],
            cursors
        );
    }

    /// <summary>
    /// The drag goes on when another window of the app becomes active, and is cancelled when none is, or by Esc in any of them.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The two windows; A is active, and the drag is over B's target.
    ///
    /// Steps:
    /// - Activate B and read whether the drag runs. Then deactivate B, or press Esc in B.
    ///
    /// Expected:
    /// - It runs after B's activation; then "B leave" and "ended None".
    /// </remarks>
    /// <param name="byEsc">Whether Esc ends it.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Drag_EndsWithTheAppsActivation_OrEscInAnyWindow(bool byEsc)
    {
        await using Scene scene = await Scene.StartAsync();

        scene.StartDrag();
        scene.A.Pointer.Move(320, 40);
        scene.B.SetActive(true);
        bool runs = scene.A.Input.Dragging;
        if (byEsc)
        {
            _ = scene.B.Keyboard.Press(Key.Escape);
        }
        else
        {
            scene.B.SetActive(false);
        }

        Assert.True(runs);
        Assert.False(scene.A.Input.Dragging);
        Assert.Equal(["B enter 20,40", "B leave", "ended None"], scene.Log);
    }

    /// <summary>
    /// The window the drag began in closes: the drag is cancelled. The window it is over closes: its target gets the leave, and the drag
    /// goes on to the next window.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The two windows; the drag has a preview and is over B's target.
    ///
    /// Steps:
    /// - Close A, or close B, move to A's target, and release.
    ///
    /// Expected:
    /// - A closed: "B leave", "ended None", and no preview in B. B closed: "B leave", "A enter", "A drop", "ended Move".
    /// </remarks>
    /// <param name="source">Whether the window it began in closes.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Close_OfAWindowOfTheDrag_CancelsOrLeaves(bool source)
    {
        await using Scene scene = await Scene.StartAsync(preview: true);

        scene.StartDrag();
        scene.A.Pointer.Move(320, 40);
        _ = scene.App.PumpAndSettle();
        (source ? scene.A : scene.B).Close();
        _ = scene.App.PumpAndSettle();
        if (!source)
        {
            scene.A.Pointer.Move(20, 45);
            scene.A.Pointer.Up();
        }
        else
        {
            Assert.Empty(scene.B.Popups);
        }

        string[] rest = source ? ["ended None"] : ["A enter", "A drop", "ended Move"];
        Assert.Equal(["B enter 20,40", "B leave", .. rest], scene.Log);
    }

    /// <summary>
    /// The moves of a drag over another window, with its frames, allocate nothing in the steady state.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The two windows; targets that log nothing; a drag with a preview over B's target.
    ///
    /// Steps:
    /// - 100 moves between two points of B's target, each with its frames, to warm up; then 1,000 in the measuring helper.
    ///
    /// Expected:
    /// - No allocation.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task SteadyState_MovesOverAnotherWindow_AllocateNothing()
    {
        await using Scene scene = await Scene.StartAsync(preview: true, logs: false);
        void Step(int i)
        {
            scene.A.Pointer.Move(320 + (i & 1), 40);
            _ = scene.App.PumpAndSettle();
        }

        scene.StartDrag();
        for (int i = 0; i < 100; i++)
        {
            Step(i);
        }

        bool over = scene.IsOverB;
        _ = PerformanceAssert.DoesNotAllocate(1_000, Step);
        scene.A.Pointer.Up();

        Assert.True(over);
    }

    // The two windows of the class's comment, and the log of their targets and the source's end.
    private sealed class Scene : IAsyncDisposable
    {
        private Element _targetB;

        private Scene(HeadlessApp app) => App = app;

        public HeadlessApp App { get; }

        public HeadlessWindow A { get; private set; } = null!;

        public HeadlessWindow B { get; private set; } = null!;

        public Element ViewA { get; private set; }

        public Element ViewB { get; private set; }

        public Signal<bool> ModalOpen { get; } = Signal.Create(false);

        public object Value { get; private set; } = null!;

        public object? Dropped { get; private set; }

        public List<string> Log { get; } = [];

        public bool IsOverB => (B.Tree.Nodes.GetRef(_targetB.Node).Pseudo & PseudoState.DragOver) != 0;

        public static async Task<Scene> StartAsync(bool external = false, bool preview = false, bool logs = true)
        {
            var value = new object();
            Scene? made = null;
            Element viewA = default;
            var options = new DragSourceOptions
            {
                Preview = preview ? static () => Box().Width(60).Height(20) : null,
                External = external ? static () => new ExternalDragData([@"C:\a.txt"], null) : null,
                Ended = effect => made!.Log.Add($"ended {effect}"),
            };
            HeadlessApp app = await HeadlessApp.StartAsync(
                () =>
                {
                    viewA = ScrollView(Box().Width(200).Height(1000)).Width(200).Height(100);
                    return Column(
                        Box().Width(100).Height(30).Cursor(CursorKind.Hand).DragSource(() => value, options),
                        Box().Width(100).Height(30).DropTarget(Target("A", places: false)),
                        Box().Width(100).Height(40),
                        viewA
                    );
                },
                new HeadlessOptions { Width = 200, Height = 200 }
            );
            made = new Scene(app)
            {
                Value = value,
                ViewA = viewA,
                A = app.Windows[0],
            };
            made.B = app.OpenWindow(
                () =>
                {
                    made._targetB = Box().Width(200).Height(100).DropTarget(Target("B", places: true));
                    made.ViewB = ScrollView(Box().Width(200).Height(1000)).Width(200).Height(100);
                    return Column(
                        made._targetB,
                        made.ViewB,
                        Window(made.ModalOpen, Box, new OwnedWindowOptions { IsModal = true, Position = new ScreenPoint(0, 400) })
                    );
                },
                new WindowOptions(Width: 200, Height: 200) { Position = new ScreenPoint(300, 0) }
            );
            made.A.SetActive(true);
            _ = app.PumpAndSettle();
            return made;

            DropTargetOptions<object> Target(string name, bool places) =>
                !logs
                    ? new DropTargetOptions<object> { Drop = static (in DragEvent<object> _) => { } }
                    : new DropTargetOptions<object>
                    {
                        Enter = (in DragEvent<object> e) => made!.Log.Add($"{name} enter{Place(places, e.Position)}"),
                        Over = (in DragEvent<object> e) => made!.Log.Add($"{name} over{Place(places, e.Position)}"),
                        Leave = (in DragEvent<object> _) => made!.Log.Add($"{name} leave"),
                        Drop = (in DragEvent<object> e) =>
                        {
                            made!.Log.Add($"{name} drop{Place(places, e.Position)}");
                            made.Dropped = e.Value;
                        },
                    };
        }

        // Presses the source at its (10, 10) and moves past the drag size.
        public void StartDrag()
        {
            A.Pointer.Move(10, 10);
            A.Pointer.Down();
            A.Pointer.Move(20, 10);
        }

        // With no frame left due, which the end of an app checks.
        public ValueTask DisposeAsync()
        {
            _ = App.PumpAndSettle();
            return App.DisposeAsync();
        }

        private static string Place(bool places, Vector2 at) => places ? $" {at.X},{at.Y}" : string.Empty;
    }
}
