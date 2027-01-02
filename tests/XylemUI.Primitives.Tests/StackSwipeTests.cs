using System.Numerics;
using XylemUI.Testing;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;

namespace XylemUI.Primitives.Tests;

// The swipe of a stack's content (row B5, design §13.1, "The navigation group", "The content's touch swipe") in a headless window,
// on a set of tabs whose stack swipes: the page beside shown at the drag's start with its scope resumed, the release's decision (a
// fling, half the width), the spring, the key written once the pages rest, the devices, the default, and the contest with what
// is inside a page (§7, "Touch and pen"). Each page is 300 × 200 with a focusable box; its content counts the runs of an effect
// that reads a signal of the scene. The strip is 20 high, so the pages lie from y 20 to 220.
public sealed class StackSwipeTests
{
    /// <summary>
    /// The release's decision before half the width rests on the conditions of a fling (design §13.1, the swipe's speed threshold,
    /// decided on 2026-12-19 with §3.4.1's "スナップ"): a release just under them goes back, one just over moves on. Over the 100 ms
    /// the velocity reads, the offset's 18 logical pixels bound the speed here, since 50 a second moves 5 in that time.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Tabs a, b, c, a selected, the stack swiping.
    ///
    /// Steps:
    /// - Each drag starts at x 250 with three moves of 10 to the left 1 ms apart, which take the drag at the second, and waits
    ///   100 ms. Then 9 moves of 2 to the left every 12 ms (167 a second, 16 over the positions read), released; settle; read the
    ///   key. Then 11 moves of 2 every 10 ms (200 a second, 20 over them), released; settle; read the key.
    ///
    /// Expected:
    /// - a, then b; both released less than half the width (150) in.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Release_BeforeHalf_MovesOnOnlyPastTheFlingConditions()
    {
        await using Scene scene = await Scene.StartAsync();

        float under = scene.Drag(250, preDrag: true, steps: 9, step: -2, milliseconds: 12);
        _ = scene.App.PumpAndSettle();
        string afterUnder = scene.Selected.Peek();
        float over = scene.Drag(250, preDrag: true, steps: 11, step: -2, milliseconds: 10);
        _ = scene.App.PumpAndSettle();

        Assert.Equal("a", afterUnder);
        Assert.Equal("b", scene.Selected.Peek());
        Assert.InRange(-under, 18, 150);
        Assert.InRange(-over, 18, 150);
    }

    /// <summary>
    /// A slow release past half the width moves on, and one before it goes back (Flutter's PageScrollPhysics rounds the page).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Tabs a, b, c, a selected, the stack swiping.
    ///
    /// Steps:
    /// - A drag from x 280: the pre-drag, then 15 moves of 10 to the left every 50 ms (each gap past the velocity's 40 ms), released
    ///   160 in; settle; read the key. Then a drag from x 20 back: the pre-drag to the right, 12 moves of 10 to the right, released
    ///   130 in; settle; read the key.
    ///
    /// Expected:
    /// - b, then b (a was not reached).
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task SlowRelease_PastHalf_MovesOn_BeforeHalf_GoesBack()
    {
        await using Scene scene = await Scene.StartAsync();

        float first = scene.Drag(280, preDrag: true, steps: 15, step: -10, milliseconds: 50);
        _ = scene.App.PumpAndSettle();
        string past = scene.Selected.Peek();
        float second = scene.Drag(20, preDrag: true, steps: 12, step: 10, milliseconds: 50, preStep: 10);
        _ = scene.App.PumpAndSettle();

        Assert.Equal((-160f, "b"), (first, past));
        Assert.Equal((130f, "b"), (second, scene.Selected.Peek()));
    }

    /// <summary>
    /// A fling the other way goes back, also past half the width: the release adds half a page in the velocity's direction.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Tabs a, b, c, a selected, the stack swiping.
    ///
    /// Steps:
    /// - A drag from x 290: the pre-drag, 17 moves of 10 to the left every 50 ms (180 in), a wait of 100 ms, then 6 moves of 5 to the
    ///   right every 10 ms (500 a second, 30 over the positions read), released 150 in; settle.
    ///
    /// Expected:
    /// - The key is still a.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Fling_TheOtherWay_GoesBack()
    {
        await using Scene scene = await Scene.StartAsync();

        scene.Down(290);
        scene.PreDrag(-10);
        scene.Moves(17, -10, 50);
        scene.App.Time.Advance(TimeSpan.FromMilliseconds(100));
        scene.Moves(6, 5, 10);
        scene.Up();
        _ = scene.App.PumpAndSettle();

        Assert.Equal("a", scene.Selected.Peek());
    }

    /// <summary>
    /// The drag's start shows the page beside and resumes its scope, so that it shows its live content while it follows the finger
    /// (design §13.1, PR #1352's question 4); both pages move with the finger by a transform; a release that goes back hides and
    /// pauses the page again once the pages rest.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Tabs a, b, c, b made once and hidden, a selected, the stack swiping. The scene's signal changed while b was hidden.
    ///
    /// Steps:
    /// - Down at x 250 and the pre-drag (10 in); read b's runs, whether it is hidden, and the two panels' transforms. Release; settle;
    ///   read b's hidden state and the transforms; change the signal; read b's runs.
    ///
    /// Expected:
    /// - b ran again at the drag's start (2), shown; a at x -10, b at 290. After: hidden, no transforms, 2 runs.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task DragStart_ShowsThePageBeside_Live_AndGoingBackPausesIt()
    {
        await using Scene scene = await Scene.StartAsync();
        scene.Selected.Set("b");
        _ = scene.App.PumpAndSettle();
        scene.Selected.Set("a");
        _ = scene.App.PumpAndSettle();
        scene.Tick.Set(1);
        _ = scene.App.PumpAndSettle();
        int before = scene.Runs["b"];

        scene.Down(250);
        scene.PreDrag(-10);
        _ = scene.App.PumpAndSettle();
        scene.App.Time.Advance(TimeSpan.FromMilliseconds(100));
        (int, bool, float?, float?) during = (scene.Runs["b"], scene.IsHidden("b"), scene.ShiftOf("a"), scene.ShiftOf("b"));
        scene.Up();
        _ = scene.App.PumpAndSettle();
        (bool, float?, float?) after = (scene.IsHidden("b"), scene.ShiftOf("a"), scene.ShiftOf("b"));
        scene.Tick.Set(2);
        _ = scene.App.PumpAndSettle();

        Assert.Equal(1, before);
        Assert.Equal((2, false, -10f, 290f), during);
        Assert.Equal((true, (float?)null, (float?)null), after);
        Assert.Equal(2, scene.Runs["b"]);
    }

    /// <summary>
    /// The key moved to is written once the pages rest, not at the release, as Flutter's TabBarView writes its index at the scroll's
    /// end (material/tabs.dart lines 2351 to 2353) and the flip view of row B4 writes its current key; the page that left is hidden
    /// and paused, and the focus in it goes to the page shown.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Tabs a, b, c, a selected, the stack swiping; the focus on a's box.
    ///
    /// Steps:
    /// - A fast drag to the left (the pre-drag and 8 moves of 4 every 10 ms); read the key at the release; run one frame; read the
    ///   key; settle; read the key, whether a is hidden, and the focus.
    ///
    /// Expected:
    /// - a, a, then b, hidden, b's box.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Key_IsWrittenWhenThePagesRest_AndTheFocusFollows()
    {
        await using Scene scene = await Scene.StartAsync();
        _ = scene.App.Focus(scene.Boxes["a"]);
        _ = scene.App.PumpAndSettle();

        _ = scene.Drag(250, preDrag: true, steps: 8, step: -4, milliseconds: 10);
        string released = scene.Selected.Peek();
        scene.App.Pump(TimeSpan.FromMilliseconds(16));
        string moving = scene.Selected.Peek();
        _ = scene.App.PumpAndSettle();

        Assert.Equal(("a", "a"), (released, moving));
        Assert.Equal(("b", true), (scene.Selected.Peek(), scene.IsHidden("a")));
        Assert.Equal(scene.Boxes["b"].Node, scene.App.Tree.MainWindow.Focus.Focused);
        Assert.Equal((float?)null, scene.ShiftOf("b"));
    }

    /// <summary>
    /// Only a touch and a pen swipe (design §13.1, PR #1352's question 11): the mouse's drag moves nothing.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Tabs a, b, c, a selected, the stack swiping.
    ///
    /// Steps:
    /// - The same fast drag to the left by the mouse; settle; read the key and a's transform. Then by a pen; settle; read the key.
    ///
    /// Expected:
    /// - a with no transform, then b.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Mouse_DoesNotSwipe_APenDoes()
    {
        await using Scene scene = await Scene.StartAsync();

        scene.Type = PointerType.Mouse;
        _ = scene.Drag(250, preDrag: true, steps: 8, step: -4, milliseconds: 10);
        _ = scene.App.PumpAndSettle();
        (string, float?) mouse = (scene.Selected.Peek(), scene.ShiftOf("a"));
        scene.Type = PointerType.Pen;
        _ = scene.Drag(250, preDrag: true, steps: 8, step: -4, milliseconds: 10);
        _ = scene.App.PumpAndSettle();

        Assert.Equal(("a", (float?)null), mouse);
        Assert.Equal("b", scene.Selected.Peek());
    }

    /// <summary>
    /// A stack swipes only when its options say so (design §13.1, PR #1352's question 13): by default a touch's drag moves nothing.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Tabs a, b, c, a selected, the stack with its default options.
    ///
    /// Steps:
    /// - The fast drag to the left by a touch; settle.
    ///
    /// Expected:
    /// - The key is a, and b was never made.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Default_DoesNotSwipe()
    {
        await using Scene scene = await Scene.StartAsync(swipe: false);

        _ = scene.Drag(250, preDrag: true, steps: 8, step: -4, milliseconds: 10);
        _ = scene.App.PumpAndSettle();

        Assert.Equal(("a", false), (scene.Selected.Peek(), scene.Runs.ContainsKey("b")));
    }

    /// <summary>
    /// The page beside is the next one the user can choose, with no wrap: a disabled tab is passed over, as the keys pass over it,
    /// and there is no page before the first.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Tabs a, b, c, b disabled, a selected, the stack swiping.
    ///
    /// Steps:
    /// - The fast drag to the right; settle; read the key and whether a moved. Then the fast drag to the left; settle.
    ///
    /// Expected:
    /// - a, unmoved (no page before a); then c.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Neighbor_PassesOverADisabledTab_AndDoesNotWrap()
    {
        await using Scene scene = await Scene.StartAsync(enabled: static k => k != "b");

        _ = scene.Drag(50, preDrag: true, steps: 8, step: 4, milliseconds: 10, preStep: 10);
        _ = scene.App.PumpAndSettle();
        string right = scene.Selected.Peek();
        _ = scene.Drag(250, preDrag: true, steps: 8, step: -4, milliseconds: 10);
        _ = scene.App.PumpAndSettle();

        Assert.Equal("a", right);
        Assert.Equal("c", scene.Selected.Peek());
    }

    /// <summary>
    /// The swipe takes the drag as a scroll container does (§7, "Touch and pen"): the press's node gets a cancel and no click.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Tabs a, b, c, a selected, the stack swiping; a's box counts its clicks and cancels.
    ///
    /// Steps:
    /// - The fast drag to the left from a's box (x 20, 10 down the page); settle.
    ///
    /// Expected:
    /// - No click, one cancel, the key b.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Drag_CancelsThePress()
    {
        await using Scene scene = await Scene.StartAsync();

        _ = scene.Drag(20, preDrag: true, steps: 8, step: -4, milliseconds: 10, y: 10);
        _ = scene.App.PumpAndSettle();

        Assert.Equal((0, 1, "b"), (scene.Clicks, scene.Cancels, scene.Selected.Peek()));
    }

    /// <summary>
    /// A horizontal scroll container inside a page takes the drag while it can move that way, and the stack does not; at the end of
    /// its range it does not take it, and the stack does (design §13.1, the gesture's contest).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Tabs a, b, c, a selected, the stack swiping; a holds a box 300 wide that scrolls across, its content 400 wide.
    ///
    /// Steps:
    /// - The fast drag to the left over the box; settle; read the box's position and the key. Again; settle.
    ///
    /// Expected:
    /// - The box at 100 and a, then b.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task InnerScroll_TakesTheDragUntilItsEnd()
    {
        await using Scene scene = await Scene.StartAsync(inner: Inner.Across);

        _ = scene.Drag(250, preDrag: true, steps: 8, step: -10, milliseconds: 10, y: 100);
        _ = scene.App.PumpAndSettle();
        (float, string) first = (scene.App.Tree.ScrollOffsetOf(scene.Scroller.Node).X, scene.Selected.Peek());
        _ = scene.Drag(250, preDrag: true, steps: 8, step: -4, milliseconds: 10, y: 100);
        _ = scene.App.PumpAndSettle();

        Assert.Equal((100f, "a"), first);
        Assert.Equal("b", scene.Selected.Peek());
    }

    /// <summary>
    /// A vertical scroll container measures down, the stack across: the axis that passes 18 first takes the drag.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Tabs a, b, c, a selected, the stack swiping; a holds a box that scrolls down, its content 400 high.
    ///
    /// Steps:
    /// - A drag from (150, 100) whose first move goes 20 up and 10 left, the next 20 up and 20 left, a wait of 100 ms, then 40
    ///   on to the left; release; settle; read the key and the box's position. A drag whose first move goes 20 left and 10 up, then 60 on to the left; release; settle.
    ///
    /// Expected:
    /// - a with the box scrolled; then b.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task DiagonalFinger_TheAxisPastTheSlopFirstTakesIt()
    {
        await using Scene scene = await Scene.StartAsync(inner: Inner.Down);

        scene.Down(150, 100);
        scene.MoveTo(140, 80);
        scene.MoveTo(120, 60);
        scene.App.Time.Advance(TimeSpan.FromMilliseconds(100));
        scene.Moves(4, -10, 10);
        scene.Up();
        _ = scene.App.PumpAndSettle();
        (string, bool) down = (scene.Selected.Peek(), scene.App.Tree.ScrollOffsetOf(scene.Scroller.Node).Y > 0);
        scene.Down(150, 100);
        scene.MoveTo(130, 90);
        scene.Moves(6, -10, 10);
        scene.Up();
        _ = scene.App.PumpAndSettle();

        Assert.Equal(("a", true), down);
        Assert.Equal("b", scene.Selected.Peek());
    }

    /// <summary>
    /// A part that takes the pointer at its press wins over the swipe: a slider's drag moves its value, and the stack stays.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Tabs a, b, c, a selected, the stack swiping; a holds a slider 200 × 24 at its top left, its value 50 of 0 to 100.
    ///
    /// Steps:
    /// - The fast drag to the left from the slider's middle; settle.
    ///
    /// Expected:
    /// - The key is a, and the value went down.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Slider_WinsOverTheSwipe()
    {
        await using Scene scene = await Scene.StartAsync(inner: Inner.Slider);
        Rect slider = scene.App.Frames.WindowBox(scene.Scroller.Node);

        int y = (int)(slider.Y + (slider.Height / 2)) - scene.Top;
        _ = scene.Drag((int)(slider.X + (slider.Width / 2)), preDrag: true, steps: 8, step: -4, milliseconds: 10, y: y);
        _ = scene.App.PumpAndSettle();

        Assert.Equal("a", scene.Selected.Peek());
        Assert.True(scene.Value.Peek() < 50, $"The value is {scene.Value.Peek()}.");
    }

    /// <summary>
    /// A press while the pages spring catches them where they are, and its finger drives them again (Flutter's hold under a
    /// PageView's spring): its release decides again.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Tabs a, b, c, a selected, the stack swiping.
    ///
    /// Steps:
    /// - The fast drag to the left; run two frames; read a's transform. Down at x 150; run two frames; read a's transform; move 80
    ///   to the right in 8 steps of 10 every 50 ms; release; settle.
    ///
    /// Expected:
    /// - a moved left of -42 (more than the drag's 42), unchanged while held; the key is still a, with no transform.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Press_WhileTheSpringRuns_CatchesThePages()
    {
        await using Scene scene = await Scene.StartAsync();

        _ = scene.Drag(250, preDrag: true, steps: 8, step: -4, milliseconds: 10);
        scene.App.Pump(TimeSpan.FromMilliseconds(16));
        scene.App.Pump(TimeSpan.FromMilliseconds(16));
        float springing = scene.ShiftOf("a")!.Value;
        scene.Down(150);
        scene.App.Pump(TimeSpan.FromMilliseconds(16));
        scene.App.Pump(TimeSpan.FromMilliseconds(16));
        float held = scene.ShiftOf("a")!.Value;
        scene.Moves(8, 10, 50);
        scene.Up();
        _ = scene.App.PumpAndSettle();

        Assert.True(springing < -42, $"The page is at {springing}.");
        Assert.Equal(springing, held);
        Assert.Equal(("a", (float?)null), (scene.Selected.Peek(), scene.ShiftOf("a")));
    }

    /// <summary>
    /// A key the app writes while a drag runs ends the swipe: the pages go back to their places, and the key's page shows.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Tabs a, b, c, a selected, the stack swiping.
    ///
    /// Steps:
    /// - Down at x 250 and the pre-drag; select c; settle; read the transforms, which pages are hidden; move 40 more to the left;
    ///   release; settle.
    ///
    /// Expected:
    /// - No transforms; a and b hidden; the key stays c.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task AppWrite_DuringTheDrag_EndsTheSwipe()
    {
        await using Scene scene = await Scene.StartAsync();

        scene.Down(250);
        scene.PreDrag(-10);
        scene.Selected.Set("c");
        _ = scene.App.PumpAndSettle();
        (float?, float?, bool, bool) after = (scene.ShiftOf("a"), scene.ShiftOf("b"), scene.IsHidden("a"), scene.IsHidden("b"));
        scene.Moves(4, -10, 10);
        scene.Up();
        _ = scene.App.PumpAndSettle();

        Assert.Equal(((float?)null, (float?)null, true, true), after);
        Assert.Equal("c", scene.Selected.Peek());
    }

    /// <summary>
    /// New items while the spring runs end the swipe too, though they keep both pages: the pages go back to their places.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Tabs a, b, c, a selected, the stack swiping.
    ///
    /// Steps:
    /// - The fast drag to the left; run one frame; set the items to a, b, c, d; settle.
    ///
    /// Expected:
    /// - The key is a; b hidden; no transforms.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task NewItems_DuringTheSpring_EndTheSwipe()
    {
        await using Scene scene = await Scene.StartAsync();

        _ = scene.Drag(250, preDrag: true, steps: 8, step: -4, milliseconds: 10);
        scene.App.Pump(TimeSpan.FromMilliseconds(16));
        scene.Items.Set(["a", "b", "c", "d"]);
        _ = scene.App.PumpAndSettle();

        Assert.Equal(("a", true), (scene.Selected.Peek(), scene.IsHidden("b")));
        Assert.Equal(((float?)null, (float?)null), (scene.ShiftOf("a"), scene.ShiftOf("b")));
    }

    /// <summary>
    /// A swipe allocates nothing once warm (design §11.3, the frame path): its start, moves, release, spring, and rest, on to the next
    /// page and back.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Tabs a, b, c, a selected, the stack swiping; a and b made.
    ///
    /// Steps:
    /// - Warm with 20 runs, then measure 100 runs of: the fast drag to the left, settle, the fast drag to the right, settle.
    ///
    /// Expected:
    /// - No allocation; each run ends on a.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Swipe_DoesNotAllocate()
    {
        await using Scene scene = await Scene.StartAsync();

        void Step(int i)
        {
            _ = scene.Drag(250, preDrag: true, steps: 8, step: -4, milliseconds: 10);
            _ = scene.App.PumpAndSettle();
            _ = scene.Drag(50, preDrag: true, steps: 8, step: 4, milliseconds: 10, preStep: 10);
            _ = scene.App.PumpAndSettle();
        }

        for (int i = 0; i < 20; i++)
        {
            Step(i);
        }

        _ = PerformanceAssert.DoesNotAllocate(100, Step);

        Assert.Equal("a", scene.Selected.Peek());
    }

    /// <summary>
    /// A stack that only reads its key cannot write the key a swipe moves to: its options may not swipe.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A window's root function that makes a stack with a read-only key and options that swipe.
    ///
    /// Steps:
    /// - Start the window.
    ///
    /// Expected:
    /// - ArgumentException naming the options.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ReadOnlyKey_RejectsASwipe()
    {
        IReadOnlySignal<string> selected = Computed.Create(static () => "a");
        Exception? thrown = null;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
        {
            thrown = Record.Exception(() =>
                Stack(Signal.Create<IReadOnlyList<string>>(["a"]), static s => s, selected, static _ => Box(), new StackOptions { Swipe = true })
            );
            return Box();
        });

        Assert.Equal("options", Assert.IsType<ArgumentException>(thrown).ParamName);
    }

    /// <summary>
    /// A stepper's stack swipes too, through its options (design §13.1: Tabs, Stepper, NavigationView, and Pivot hand their
    /// StackOptions to the stack), to the next step the user can choose.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A linear stepper of a, b, c, a selected, its stack swiping.
    ///
    /// Steps:
    /// - The fast drag to the left; settle; read the key. Again; settle.
    ///
    /// Expected:
    /// - b, then c.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Stepper_Swipes_OverTheStepsItCanChoose()
    {
        await using Scene scene = await Scene.StartAsync(stepper: true);

        _ = scene.Drag(250, preDrag: true, steps: 8, step: -4, milliseconds: 10);
        _ = scene.App.PumpAndSettle();
        string first = scene.Selected.Peek();
        _ = scene.Drag(250, preDrag: true, steps: 8, step: -4, milliseconds: 10);
        _ = scene.App.PumpAndSettle();

        Assert.Equal("b", first);
        Assert.Equal("c", scene.Selected.Peek());
    }

    /// <summary>
    /// A linear stepper's swipe goes only to a step the user can reach (design §13.1, implementation 10's question 4): the next
    /// step it can choose, so a step past the next one that is not completed is not beside, and a completed one is.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A linear stepper of a, b, c, b disabled, a selected, its stack swiping; c not completed, then completed.
    ///
    /// Steps:
    /// - The fast drag to the left; settle; read the key and whether c was made. Mark c completed; the same drag; settle.
    ///
    /// Expected:
    /// - a, c not made; then c.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task LinearStepper_SwipesOnlyToAStepItCanReach()
    {
        Signal<bool> completed = Signal.Create(false);
        var steps = new StepperOptions<string>
        {
            IsEnabled = static k => k != "b",
            State = k => k == "c" && completed.Get() ? StepState.Completed : StepState.None,
        };
        await using Scene scene = await Scene.StartAsync(stepper: true, steps: steps);

        _ = scene.Drag(250, preDrag: true, steps: 8, step: -4, milliseconds: 10);
        _ = scene.App.PumpAndSettle();
        (string, bool) before = (scene.Selected.Peek(), scene.Runs.ContainsKey("c"));
        completed.Set(true);
        _ = scene.App.PumpAndSettle();
        _ = scene.Drag(250, preDrag: true, steps: 8, step: -4, milliseconds: 10);
        _ = scene.App.PumpAndSettle();

        Assert.Equal(("a", false), before);
        Assert.Equal("c", scene.Selected.Peek());
    }

    /// <summary>
    /// The key a swipe writes runs no motion (design §13.1, implementation 10's question 3): the pages already moved with the
    /// finger and the spring, so the page that left is hidden at once and the one that came in shows whole.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Tabs a, b, c, a selected, the stack swiping with a fade of 300 ms.
    ///
    /// Steps:
    /// - The fast drag to the left; pump frames of 16 ms until the key is b; read whether a is hidden and b's presence; pump three
    ///   more frames and read them again.
    ///
    /// Expected:
    /// - Both times: a hidden, b's presence 1.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task SwipedKey_RunsNoMotion()
    {
        await using Scene scene = await Scene.StartAsync(motion: ShowMotion.Fade(TimeSpan.FromMilliseconds(300), Curve.Linear));

        _ = scene.Drag(250, preDrag: true, steps: 8, step: -4, milliseconds: 10);
        for (int i = 0; i < 100 && scene.Selected.Peek() != "b"; i++)
        {
            scene.App.Pump(TimeSpan.FromMilliseconds(16));
        }

        (bool, float) atKey = (scene.IsHidden("a"), scene.PresenceOf("b"));
        for (int i = 0; i < 3; i++)
        {
            scene.App.Pump(TimeSpan.FromMilliseconds(16));
        }

        Assert.Equal("b", scene.Selected.Peek());
        Assert.Equal((true, 1f), atKey);
        Assert.Equal((true, 1f), (scene.IsHidden("a"), scene.PresenceOf("b")));
    }

    /// <summary>
    /// A swipe does not start while the stack's motion runs (design §13.1, the owner's decision on PR #1536's comment 7911826456,
    /// point 1): a drag over a page that enters moves nothing.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Tabs a, b, c, a selected, the stack swiping with a fade of 100 ms.
    ///
    /// Steps:
    /// - Write b; pump nine frames of 16 ms (a has left, b enters). With no rest, the fast drag to the left; settle.
    ///
    /// Expected:
    /// - The key b, and c never made.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Drag_WhileTheMotionRuns_DoesNotSwipe()
    {
        await using Scene scene = await Scene.StartAsync(motion: ShowMotion.Fade(TimeSpan.FromMilliseconds(100), Curve.Linear));

        scene.Selected.Set("b");
        for (int i = 0; i < 9; i++)
        {
            scene.App.Pump(TimeSpan.FromMilliseconds(16));
        }

        float entering = scene.PresenceOf("b");
        _ = scene.Drag(250, preDrag: true, steps: 8, step: -4, milliseconds: 10, rest: false);
        _ = scene.App.PumpAndSettle();

        Assert.InRange(entering, 0.05f, 0.95f);
        Assert.Equal(("b", false), (scene.Selected.Peek(), scene.Runs.ContainsKey("c")));
    }

    /// <summary>
    /// A stack that swipes always clips its content to its box (design §13.1, implementation 10's question 7), so the page beside
    /// is cut at the stack's edge while it comes in; a stack that does not swipe keeps its overflow.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Tabs a, b, c in a box 300 wide at the window's left, a selected; the stack swiping, then not.
    ///
    /// Steps:
    /// - Read the stack box's overflow. Down at x 250, the pre-drag of three moves of 10 to the left; pump a frame; hit-test the
    ///   window 10 below the pages' top at x 290 and 310, either side of the stack's right edge, where b's box lies.
    /// - Start the stack that does not swipe; read its overflow.
    ///
    /// Expected:
    /// - Clip on both axes; b's box hit at 290 and not at 310.
    /// - Not clip, on either axis.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task SwipingStack_Clips_ThePageBesideAtItsEdge()
    {
        (Overflow, Overflow) plain;
        await using (Scene off = await Scene.StartAsync(swipe: false))
        {
            LayoutStyle style = off.App.Tree.Nodes.GetRef(off.StackNode).Layout.Style;
            plain = (style.OverflowX, style.OverflowY);
        }

        await using Scene scene = await Scene.StartAsync();
        LayoutStyle swiping = scene.App.Tree.Nodes.GetRef(scene.StackNode).Layout.Style;
        scene.Down(250);
        scene.PreDrag(-10);
        scene.App.Pump(TimeSpan.FromMilliseconds(16));
        NodeHandle inside = scene.App.Frames.List.HitTest(290, scene.Top + 10);
        NodeHandle outside = scene.App.Frames.List.HitTest(310, scene.Top + 10);
        scene.Up();
        _ = scene.App.PumpAndSettle();

        Assert.Equal((Overflow.Clip, Overflow.Clip), (swiping.OverflowX, swiping.OverflowY));
        Assert.Equal(scene.Boxes["b"].Node, inside);
        Assert.NotEqual(scene.Boxes["b"].Node, outside);
        Assert.NotEqual(Overflow.Clip, plain.Item1);
        Assert.NotEqual(Overflow.Clip, plain.Item2);
    }

    /// <summary>
    /// A swipe moves one way only (design §13.1, the owner's decision on PR #1536's comment 7911826456, point 2): a drag that turns
    /// back past its start stops the pages there and shows no page on the other side.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Tabs a, b, c, b selected, the stack swiping.
    ///
    /// Steps:
    /// - Down at x 200, the pre-drag of three moves of 10 to the left (towards c); then 10 moves of 10 to the right, 10 ms apart;
    ///   read the shifts of b and c and whether a is hidden; release; settle.
    ///
    /// Expected:
    /// - b at 0, c at 300, a hidden; then the key b.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Drag_TurnedBackPastItsStart_StopsThePagesThere()
    {
        await using Scene scene = await Scene.StartAsync();
        scene.Selected.Set("b");
        _ = scene.App.PumpAndSettle();

        scene.Down(200);
        scene.PreDrag(-10);
        scene.Moves(10, 10, 10);
        (float?, float?, bool) turned = (scene.ShiftOf("b"), scene.ShiftOf("c"), scene.IsHidden("a"));
        scene.Up();
        _ = scene.App.PumpAndSettle();

        Assert.Equal(((float?)0, (float?)300, true), turned);
        Assert.Equal("b", scene.Selected.Peek());
    }

    /// <summary>
    /// A navigation view hands its StackOptions to its stack (design §13.1, "The content's touch swipe"; the owner's decision on the
    /// argument and the order, Issue #1258's comment 7909454636): a swipe moves through the whole tree depth first, the foot last,
    /// over the items a press selects, whether the pane shows them or not.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Roots a (closed, with child a1), heading h, b, c (disabled), d (selects nothing); the foot's item f. The left form, a
    ///   selected, the stack swiping.
    ///
    /// Steps:
    /// - A fast drag to the left over the content three times, settling after each, reading the key; then one to the right.
    ///
    /// Expected:
    /// - a1, b, f; then b.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task NavigationView_SwipesThroughTheTreeDepthFirst()
    {
        Signal<string?> selected = Signal.Create<string?>("a");
        var contents = new Dictionary<string, Element>();
        var options = new NavigationViewOptions<string, string>
        {
            Mode = NavigationViewMode.Left,
            KindOf = static s => s == "h" ? NavigationItemKind.Header : NavigationItemKind.Item,
            IsEnabled = static s => s != "c",
            SelectsOnInvoked = static s => s != "d",
            FooterItems = Signal.Create<IReadOnlyList<string>>(["f"]),
        };
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                NavigationView(
                    Signal.Create<IReadOnlyList<string>>(["a", "h", "b", "c", "d"]),
                    static s => s,
                    static s => Signal.Create<IReadOnlyList<string>>(s == "a" ? ["a1"] : []),
                    static s => s == "a",
                    selected,
                    static _ => Box().Width(100).Height(30),
                    item => contents[item.Get()] = Box().Width(300).Height(200),
                    options,
                    new StackOptions { Swipe = true }
                ),
            new HeadlessOptions { Width = 1200, Height = 600 }
        );
        _ = app.PumpAndSettle();
        var seen = new List<string?>();

        void Fling(int step)
        {
            Rect box = app.Frames.WindowBox(contents[selected.Peek()!].Node);
            int x = (int)box.X + (step < 0 ? 250 : 50);
            int y = (int)box.Y + 100;
            app.Time.Advance(TimeSpan.FromSeconds(1));
            Touch(app, PointerInputKind.Down, x, y);
            for (int i = 0; i < 8; i++)
            {
                app.Time.Advance(TimeSpan.FromMilliseconds(5));
                x += step;
                Touch(app, PointerInputKind.Move, x, y);
            }

            Touch(app, PointerInputKind.Up, x, y);
            _ = app.PumpAndSettle();
            seen.Add(selected.Peek());
        }

        Fling(-10);
        Fling(-10);
        Fling(-10);
        Fling(10);

        Assert.Equal(["a1", "b", "f", "b"], seen);
    }

    private static void Touch(HeadlessApp app, PointerInputKind kind, int x, int y)
    {
        bool contact = kind is PointerInputKind.Down or PointerInputKind.Move;
        app.Input.Handle(
            new PointerInput(
                kind,
                x,
                y,
                kind is PointerInputKind.Down or PointerInputKind.Up ? PointerButton.Left : PointerButton.None,
                contact ? PointerButtons.Left : PointerButtons.None,
                KeyModifiers.None,
                kind is PointerInputKind.Down or PointerInputKind.Up ? 1 : 0,
                app.Time.Elapsed,
                PointerType.Touch,
                PointerId: 1,
                IsPrimary: true,
                Pressure: contact ? 0.5f : 0
            )
        );
    }

    private enum Inner : byte
    {
        None,
        Across,
        Down,
        Slider,
    }

    private sealed class Scene : IAsyncDisposable
    {
        private static readonly string[] Abc = ["a", "b", "c"];
        private int _x;
        private int _y;

        // The window's y of the pages' top.
        public int Top { get; private set; }

        public HeadlessApp App { get; private set; } = null!;

        public Signal<string> Selected { get; } = Signal.Create("a");

        public Signal<IReadOnlyList<string>> Items { get; } = Signal.Create<IReadOnlyList<string>>(Abc);

        public Signal<int> Tick { get; } = Signal.Create(0);

        public Signal<double> Value { get; } = Signal.Create(50.0);

        public Dictionary<string, int> Runs { get; } = [];

        public Dictionary<string, Element> Boxes { get; } = [];

        public Dictionary<string, Element> Contents { get; } = [];

        public Element Scroller { get; private set; }

        public PointerType Type { get; set; } = PointerType.Touch;

        public int Clicks { get; private set; }

        public int Cancels { get; private set; }

        public static async Task<Scene> StartAsync(
            bool swipe = true,
            Func<string, bool>? enabled = null,
            Inner inner = Inner.None,
            bool stepper = false,
            ShowMotion? motion = null,
            StepperOptions<string>? steps = null
        )
        {
            var scene = new Scene();
            Signal<IReadOnlyList<string>> items = scene.Items;
            var stack = new StackOptions { Swipe = swipe, Motion = motion };
            scene.App = await HeadlessApp.StartAsync(() =>
                Box(
                        stepper
                            ? Stepper(items, static s => s, scene.Selected, static _ => Box().Width(40).Height(20), scene.Page, steps, stack)
                            : Tabs(
                                items,
                                static s => s,
                                scene.Selected,
                                static _ => Box().Width(40).Height(20),
                                item => scene.Page(item, inner),
                                new TabStripOptions<string> { IsEnabled = enabled },
                                stack
                            )
                    )
                    .Width(300)
            );
            _ = scene.App.PumpAndSettle();
            scene.Top = (int)scene.App.Frames.WindowBox(scene.Contents["a"].Node).Y;
            return scene;
        }

        // The stack's box: the panels' parent.
        public NodeHandle StackNode => App.Tree.Nodes.GetRef(PanelOf("a")).Parent;

        // The presence of a panel: 1 when it shows no motion.
        public float PresenceOf(string k) => App.Tree.Nodes.GetRef(PanelOf(k)).Visual?.Presence ?? 1;

        public bool IsHidden(string k) => App.Tree.Nodes.GetRef(PanelOf(k)).Layout.Style.Hidden;

        // The x of a panel's transform, or null for none.
        public float? ShiftOf(string k) => App.Tree.Nodes.GetRef(PanelOf(k)).Visual?.Transform is { } transform ? transform.M31 : null;

        // A touch's drag: down at x and y from the pages' top, with a pre-drag of three moves of preStep 1 ms apart (which takes the drag) and a wait of
        // 100 ms, then `steps` moves of `step` every `milliseconds`, released with the last move. Returns how far the page shown moved.
        public float Drag(int x, bool preDrag, int steps, int step, double milliseconds, int preStep = -10, int y = 100, bool rest = true)
        {
            Down(x, y, rest);
            if (preDrag)
            {
                PreDrag(preStep);
                App.Time.Advance(TimeSpan.FromMilliseconds(100));
            }

            Moves(steps, step, milliseconds);
            float shift = ShiftOf(Selected.Peek()) ?? 0;
            Up();
            return shift;
        }

        // Down at x and y from the pages' top; after a second's rest unless `rest` is false.
        public void Down(int x, int y = 100, bool rest = true)
        {
            if (rest)
            {
                App.Time.Advance(TimeSpan.FromSeconds(1));
            }

            (_x, _y) = (x, Top + y);
            Send(PointerInputKind.Down);
        }

        public void PreDrag(int step)
        {
            for (int i = 0; i < 3; i++)
            {
                App.Time.Advance(TimeSpan.FromMilliseconds(1));
                _x += step;
                Send(PointerInputKind.Move);
            }
        }

        public void MoveTo(int x, int y)
        {
            App.Time.Advance(TimeSpan.FromMilliseconds(5));
            (_x, _y) = (x, Top + y);
            Send(PointerInputKind.Move);
        }

        public void Moves(int steps, int step, double milliseconds)
        {
            for (int i = 0; i < steps; i++)
            {
                App.Time.Advance(TimeSpan.FromMilliseconds(milliseconds));
                _x += step;
                Send(PointerInputKind.Move);
            }
        }

        public void Up() => Send(PointerInputKind.Up);

        public ValueTask DisposeAsync() => App.DisposeAsync();

        private NodeHandle PanelOf(string k) => App.Tree.Nodes.GetRef(Contents[k].Node).Parent;

        private Element Page(IReadOnlySignal<string> item) => Page(item, Inner.None);

        private Element Page(IReadOnlySignal<string> item, Inner inner)
        {
            string k = item.Get();
            _ = Effect.Create(() =>
            {
                _ = Tick.Get();
                Runs[k] = Runs.GetValueOrDefault(k) + 1;
            });
            Element box = Boxes[k] = Box()
                .Width(50)
                .Height(20)
                .Focusable()
                .On(PointerEventKind.Click, EventPhase.Bubble, (in PointerEvent _) => Clicks++)
                .On(PointerEventKind.Cancel, EventPhase.Bubble, (in PointerEvent _) => Cancels++);
            Element content =
                k != "a" || inner == Inner.None ? Column(box)
                : inner == Inner.Across ? Column(box, Scroller = Across())
                : inner == Inner.Down ? Column(Scroller = ScrollView(Box().Width(300).Height(400)).Width(300).Height(150))
                : Column(Scroller = Slider(Value).Width(200).Height(24));
            return Contents[k] = content.Width(300).Height(200);
        }

        // A box that scrolls across, wider inside than out.
        private static Element Across() =>
            Box(Box().Width(400).Height(100)).Width(300).Height(100).Overflow(Overflow.Scroll, Overflow.Visible).ScrollState(new ScrollState());

        private void Send(PointerInputKind kind)
        {
            bool contact = kind is PointerInputKind.Down or PointerInputKind.Move;
            App.Input.Handle(
                new PointerInput(
                    kind,
                    _x,
                    _y,
                    kind is PointerInputKind.Down or PointerInputKind.Up ? PointerButton.Left : PointerButton.None,
                    contact ? PointerButtons.Left : PointerButtons.None,
                    KeyModifiers.None,
                    kind is PointerInputKind.Down or PointerInputKind.Up ? 1 : 0,
                    App.Time.Elapsed,
                    Type,
                    PointerId: Type == PointerType.Mouse ? 0 : 1,
                    IsPrimary: true,
                    Pressure: contact ? 0.5f : 0
                )
            );
        }
    }
}
