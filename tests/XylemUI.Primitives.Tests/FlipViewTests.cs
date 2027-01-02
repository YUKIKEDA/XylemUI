using System.Numerics;
using XylemUI.Testing;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;

namespace XylemUI.Primitives.Tests;

// The flip view (row B4, implementation PR 10, design §13.1, "FlipView") over a headless window of 800 × 600: the pages and the roles,
// the keys, the key the app writes, a key that is gone and items that go with it (from a list or a list signal), a swipe and a wheel,
// the buttons and when they show, a change of the box's width, typing, and the frames of a drag. The items are p0 to p9, each page a box
// with no text; the flip view is 300 × 200 between two focusable boxes of 50 × 20, and its buttons are boxes of 20 × 20.
public sealed class FlipViewTests
{
    /// <summary>
    /// Each page is as large as the box, the current page is the selected item of a horizontal list box, and the others are items that
    /// are not selected.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The current key p0.
    ///
    /// Steps:
    /// - Read the boxes of p0 and p1 and the roles of the flip view, p0, and p1.
    ///
    /// Expected:
    /// - p0 is 300 × 200 at the flip view's top left, p1 starts 300 after it. The flip view is a horizontal list box; p0 a selected list
    ///   box item, p1 one not selected.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Pages_FillTheBox_TheCurrentIsTheSelectedItem()
    {
        await using Scene scene = await Scene.StartAsync();

        Rect view = scene.App.Frames.WindowBox(scene.View.Node);
        Rect first = scene.App.Frames.WindowBox(scene.Page("p0"));
        Rect second = scene.App.Frames.WindowBox(scene.Page("p1"));
        AccessibilityNodeInfo list = scene.App.AccessibilityOf(scene.View);
        AccessibilityNodeInfo current = scene.App.AccessibilityOf(new Element(scene.App.Tree, scene.Page("p0")));
        AccessibilityNodeInfo other = scene.App.AccessibilityOf(new Element(scene.App.Tree, scene.Page("p1")));

        Assert.Equal(new Rect(view.X, view.Y, 300, 200), first);
        Assert.Equal(view.X + 300, second.X);
        Assert.Equal((SemanticsRole.ListBox, SemanticsOrientation.Horizontal), (list.Role, list.Orientation));
        Assert.Equal(SemanticsRole.ListBoxItem, current.Role);
        Assert.Equal(SemanticsStates.Selected, current.States & SemanticsStates.Selected);
        Assert.Equal(SemanticsStates.None, other.States & SemanticsStates.Selected);
    }

    /// <summary>
    /// Tab stops at the current page; the right and the down arrows and Page Down show the page after, the left and the up arrows and
    /// Page Up the page before, Home and End the first and the last, each without an animation and with the focus; at the ends nothing
    /// moves.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The current key p0, the focus on the box before the flip view.
    ///
    /// Steps:
    /// - Tab; then Right, Down, Page Down, Left, Up, Page Up, Page Up, End, Right, Home; read the focused page, the current key, and
    ///   the position after each, with no frame in between but the one the key asks for.
    ///
    /// Expected:
    /// - p0 p0 0; p1 p1 300; p2 p2 600; p3 p3 900; p2 p2 600; p1 p1 300; p0 p0 0; p0 p0 0; p9 p9 2700; p9 p9 2700; p0 p0 0.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Keys_ShowThePages_AndStopAtTheEnds()
    {
        await using Scene scene = await Scene.StartAsync();
        _ = scene.App.Focus(scene.Before);
        _ = scene.App.PumpAndSettle();

        string[] seen = scene.Keys(
            Key.Tab,
            Key.Right,
            Key.Down,
            Key.PageDown,
            Key.Left,
            Key.Up,
            Key.PageUp,
            Key.PageUp,
            Key.End,
            Key.Right,
            Key.Home
        );

        Assert.Equal(
            ["p0 p0 0", "p1 p1 300", "p2 p2 600", "p3 p3 900", "p2 p2 600", "p1 p1 300", "p0 p0 0", "p0 p0 0", "p9 p9 2700", "p9 p9 2700", "p0 p0 0"],
            seen
        );
    }

    /// <summary>
    /// A key the app writes shows its page at once, without moving the focus from outside the flip view; when the current item leaves
    /// the items, the page at the box's position, the item after it, becomes the current one.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The current key p0, the focus on the box before the flip view.
    ///
    /// Steps:
    /// - Write p5; settle; read the position, the current page's selection, and the focus. Take p5 out of the items; settle; read the
    ///   current key and the position.
    ///
    /// Expected:
    /// - 1,500; p5 selected; the focus stays on the box before. Then the current key is p6, now at index 5, and the position stays
    ///   1,500.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task AppWritesTheKey_ItsPageShows_AGoneKeyGivesWayToThePageAtThePosition()
    {
        await using Scene scene = await Scene.StartAsync();
        _ = scene.App.Focus(scene.Before);

        scene.Current.Set("p5");
        _ = scene.App.PumpAndSettle();
        float shown = scene.Offset;
        SemanticsStates states = scene.App.AccessibilityOf(new Element(scene.App.Tree, scene.Page("p5"))).States;
        string focused = scene.FocusedText();
        scene.Items.Set([.. scene.Items.Peek().Where(static s => s != "p5")]);
        _ = scene.App.PumpAndSettle();

        Assert.Equal(1_500, shown);
        Assert.Equal(SemanticsStates.Selected, states & SemanticsStates.Selected);
        Assert.Equal("before", focused);
        Assert.Equal("p6", scene.Current.Peek());
        Assert.Equal(1_500, scene.Offset);
    }

    /// <summary>
    /// When the current item and an item before it leave the items in the same change, the item after the current one in the old
    /// items becomes the current one (design §13.1, "FlipView", question 62), not the item that now stands at the old index.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The current key p5, the focus on the box before the flip view.
    ///
    /// Steps:
    /// - Set the items to p0 to p9 without p2 and p5; settle; read the current key and the position. Then take p6 and p7 out in the
    ///   same way; settle; read them again. Then take p8 and p9 out, the last items; settle; read them again.
    ///
    /// Expected:
    /// - p6, now at index 4: 1,200. Then p8, now at index 4: 1,200. Then p4, the last item left, at index 3: 900.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task CurrentAndAnEarlierItemGo_TheItemAfterTheCurrentShows()
    {
        await using Scene scene = await Scene.StartAsync("p5");
        _ = scene.App.Focus(scene.Before);
        _ = scene.App.PumpAndSettle();

        string Remove(params string[] gone)
        {
            scene.Items.Set([.. scene.Items.Peek().Where(s => !gone.Contains(s))]);
            _ = scene.App.PumpAndSettle();
            return $"{scene.Current.Peek()} {scene.Offset}";
        }

        Assert.Equal(["p6 1200", "p8 1200", "p4 900"], [Remove("p2", "p5"), Remove("p6", "p7"), Remove("p8", "p9")]);
    }

    /// <summary>
    /// The flip view of a list signal takes the item after the current one in the old items, as the flip view of a list does: when the
    /// current item and an item before it go in splices of one batch, when the item after it goes with it, when the whole list is set,
    /// and, when no item after it stays, the item at the old index.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The items p0 to p9 as a list signal, the current key p5, the focus on the box before the flip view.
    ///
    /// Steps:
    /// - In one batch splice p2 out, then p5 and p6 (indices 4 and 5); settle; read the current key and the position. Set the list to
    ///   its items without p1 and p7; settle; read them again. In one batch splice p8 out (index 3), then p9 (index 3), then insert
    ///   p10 at the end; settle; read them again.
    ///
    /// Expected:
    /// - p7, now at index 4: 1,200. Then p8, now at index 3: 900. Then no old item after p8 stays, and p10, at the old index 3: 900.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ListSignal_CurrentAndAnEarlierItemGo_TheItemAfterTheCurrentShows()
    {
        await using Scene scene = await Scene.StartAsync("p5", spliced: true);
        ListSignal<string, string> items = scene.Spliced!;
        _ = scene.App.Focus(scene.Before);
        _ = scene.App.PumpAndSettle();

        string Read()
        {
            _ = scene.App.PumpAndSettle();
            return $"{scene.Current.Peek()} {scene.Offset}";
        }

        ReactiveRuntime.Batch(() =>
        {
            items.Splice(2, 1, []);
            items.Splice(4, 2, []);
        });
        string spliced = Read();
        items.Set([.. items.Where(static s => s is not "p1" and not "p7")]);
        string set = Read();
        ReactiveRuntime.Batch(() =>
        {
            items.Splice(3, 1, []);
            items.Splice(3, 1, []);
            items.Splice(3, 0, ["p10"]);
        });
        string last = Read();

        Assert.Equal(["p7 1200", "p8 900", "p10 900"], [spliced, set, last]);
    }

    /// <summary>
    /// A touch's swipe moves one page and makes it the current one once it comes to rest, with the focus when the focus is in the flip
    /// view; a horizontal wheel goes to the next page at once.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The current key p0, the focus on p0.
    ///
    /// Steps:
    /// - A touch moves 150 to the left over the flip view in 10 steps of 16 ms and is released; read the current key at the release;
    ///   settle; read the current key, the focus, and the position. Turn a horizontal wheel one notch to the right; read the current key
    ///   and the position.
    ///
    /// Expected:
    /// - p0 at the release; then p1 p1 300. After the wheel p2 at 600.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task SwipeAndWheel_ShowTheNextPage_ItBecomesTheCurrent()
    {
        await using Scene scene = await Scene.StartAsync();
        _ = scene.App.Focus(new Element(scene.App.Tree, scene.Page("p0")));
        _ = scene.App.PumpAndSettle();

        scene.Swipe(250, 10, -15);
        string released = scene.Current.Peek();
        _ = scene.App.PumpAndSettle();
        string rested = scene.State();
        scene.Wheel(new Vector2(120, 0));
        _ = scene.App.PumpAndSettle();

        Assert.Equal("p0", released);
        Assert.Equal("p1 p1 300", rested);
        Assert.Equal(("p2", 600f), (scene.Current.Peek(), scene.Offset));
    }

    /// <summary>
    /// A mouse's vertical wheel turns the page of a horizontal flip view, as WinUI's FlipView turns it on any wheel
    /// (FlipView_Partial.cpp lines 651 to 750; design §13.1, "FlipView", question 66): down shows the next page, up the one before, and
    /// a wheel in the same direction less than 200 ms after the last one is taken without moving.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The current key p0 at position 0.
    ///
    /// Steps:
    /// - Turn the vertical wheel one notch down; settle; read the current key and the position. 100 ms later, one notch down again;
    ///   settle; read them. 300 ms later, one notch up; settle; read them.
    ///
    /// Expected:
    /// - p1 at 300; still p1 at 300; p0 at 0.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task VerticalWheel_TurnsTheHorizontalPage()
    {
        await using Scene scene = await Scene.StartAsync();

        scene.Wheel(new Vector2(0, 120));
        _ = scene.App.PumpAndSettle();
        (string, float) down = (scene.Current.Peek(), scene.Offset);
        scene.App.Time.Advance(TimeSpan.FromMilliseconds(100));
        scene.Wheel(new Vector2(0, 120));
        _ = scene.App.PumpAndSettle();
        (string, float) paused = (scene.Current.Peek(), scene.Offset);
        scene.App.Time.Advance(TimeSpan.FromMilliseconds(300));
        scene.Wheel(new Vector2(0, -120));
        _ = scene.App.PumpAndSettle();

        Assert.Equal(("p1", 300f), down);
        Assert.Equal(("p1", 300f), paused);
        Assert.Equal(("p0", 0f), (scene.Current.Peek(), scene.Offset));
    }

    /// <summary>
    /// A key while the release's spring runs ends the spring: the page the key shows stays, and the spring does not pull the box back.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The current key p2 (position 600), the focus on p2.
    ///
    /// Steps:
    /// - A touch moves 150 to the left in 10 steps of 16 ms and is released; after 2 frames press Home; settle.
    ///
    /// Expected:
    /// - p0 p0 0.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task KeyDuringTheSpring_EndsIt()
    {
        await using Scene scene = await Scene.StartAsync(current: "p2");
        _ = scene.App.Focus(new Element(scene.App.Tree, scene.Page("p2")));
        _ = scene.App.PumpAndSettle();

        scene.Swipe(250, 10, -15);
        scene.App.Pump(TimeSpan.FromMilliseconds(32));
        _ = scene.App.Keyboard.Press(Key.Home);
        _ = scene.App.PumpAndSettle();

        Assert.Equal("p0 p0 0", scene.State());
    }

    /// <summary>
    /// The buttons show while a mouse is over the flip view and while the keyboard's focus is in it, and are left out of the
    /// accessibility tree otherwise; each is named, the button before is disabled on the first page, a click shows the page after and
    /// keeps the focus where it is, and a touch does not show them.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The current key p0, the focus on the box before the flip view.
    ///
    /// Steps:
    /// - Read the buttons; a touch down and up on the flip view, read them; focus the box before; move the mouse over the flip view,
    ///   read them; click the
    ///   button after; read the current key and the focus; move the mouse out, read the buttons; Tab into the flip view, read them;
    ///   Tab out, read them.
    ///
    /// Expected:
    /// - None; none after the touch; "Previous page" disabled and "Next page" enabled over the flip view; after the click p1, the focus
    ///   on the box before, and both enabled; none after the mouse left; both after Tab; none after Tab out.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Buttons_ShowOnHoverAndKeyboardFocus_NamedAndDisabledAtTheEnd()
    {
        await using Scene scene = await Scene.StartAsync(buttons: true);
        _ = scene.App.Focus(scene.Before);
        _ = scene.App.PumpAndSettle();
        Rect view = scene.App.Frames.WindowBox(scene.View.Node);
        int x = (int)(view.X + 150);
        int y = (int)(view.Y + 100);

        string start = scene.ButtonsText();
        scene.Touch(PointerInputKind.Down, x, y);
        scene.Touch(PointerInputKind.Up, x, y);
        _ = scene.App.PumpAndSettle();
        string touched = scene.ButtonsText();
        _ = scene.App.Focus(scene.Before);
        scene.App.Pointer.Move(x, y);
        _ = scene.App.PumpAndSettle();
        string hovered = scene.ButtonsText();
        scene.App.Pointer.Click(scene.App.FindByRole(SemanticsRole.Button, "Next page")[0]);
        _ = scene.App.PumpAndSettle();
        string clicked = scene.Current.Peek() + " " + scene.FocusedText() + " " + scene.ButtonsText();
        scene.App.Pointer.Move(700, 500);
        _ = scene.App.PumpAndSettle();
        string left = scene.ButtonsText();
        _ = scene.App.Keyboard.Press(Key.Tab);
        _ = scene.App.PumpAndSettle();
        string focused = scene.ButtonsText();
        _ = scene.App.Keyboard.Press(Key.Tab);
        _ = scene.App.PumpAndSettle();

        Assert.Equal(string.Empty, start);
        Assert.Equal(string.Empty, touched);
        Assert.Equal("Previous page (disabled), Next page", hovered);
        Assert.Equal("p1 before Previous page, Next page", clicked);
        Assert.Equal(string.Empty, left);
        Assert.Equal("Previous page, Next page", focused);
        Assert.Equal(string.Empty, scene.ButtonsText());
    }

    /// <summary>
    /// A change of the box's width keeps the page shown, each page as wide as the box.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The current key p2 (position 600).
    ///
    /// Steps:
    /// - Make the flip view 400 wide; settle; read the position, the current key, and p2's width.
    ///
    /// Expected:
    /// - 800, p2, 400.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task WidthChange_KeepsThePage()
    {
        await using Scene scene = await Scene.StartAsync(current: "p2");

        scene.Width.Set(400);
        _ = scene.App.PumpAndSettle();

        Assert.Equal((800f, "p2", 400f), (scene.Offset, scene.Current.Peek(), scene.App.Frames.WindowBox(scene.Page("p2")).Width));
    }

    /// <summary>
    /// With a text for the items, typing shows the next page whose text starts with what was typed, as a select finds an option.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The items' texts "page 0" to "page 9" except p7's "seven"; the current key p0, the focus on p0.
    ///
    /// Steps:
    /// - Type "s"; read the current key and the focus.
    ///
    /// Expected:
    /// - p7 p7 2100.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Typing_ShowsTheNextPageWhoseTextMatches()
    {
        await using Scene scene = await Scene.StartAsync(textOf: static s => s == "p7" ? "seven" : "page " + s[1..]);
        _ = scene.App.Focus(new Element(scene.App.Tree, scene.Page("p0")));
        _ = scene.App.PumpAndSettle();

        _ = scene.App.Input.Handle(new TextInput("s", scene.App.Time.Elapsed));
        _ = scene.App.PumpAndSettle();

        Assert.Equal("p7 p7 2100", scene.State());
    }

    /// <summary>
    /// The frames of a touch's drag within a page allocate nothing once warm: the layout of the pages, the snap, and the flip view's
    /// reading of the position.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The current key p0, the buttons shown by the mouse over the flip view, a touch down on it and moved past its slop.
    ///
    /// Steps:
    /// - 100 times, move the touch 10 to the left or back and run a frame; then measure 1,000 more of them.
    ///
    /// Expected:
    /// - No allocation.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task DragFrames_DoNotAllocate()
    {
        await using Scene scene = await Scene.StartAsync(buttons: true);
        Rect view = scene.App.Frames.WindowBox(scene.View.Node);
        int x = (int)(view.X + 150);
        int y = (int)(view.Y + 100);
        scene.App.Pointer.Move(x, y);
        scene.Touch(PointerInputKind.Down, x, y);
        scene.Touch(PointerInputKind.Move, x - 30, y);
        scene.Touch(PointerInputKind.Move, x - 40, y);
        _ = scene.App.PumpAndSettle();

        void Step(int i)
        {
            scene.Touch(PointerInputKind.Move, x - 40 - (i % 2 == 0 ? 10 : 0), y);
            scene.App.Pump(TimeSpan.FromMilliseconds(16));
        }

        for (int i = 0; i < 100; i++)
        {
            Step(i);
        }

        _ = PerformanceAssert.DoesNotAllocate(1_000, Step);

        Assert.Equal("p0", scene.Current.Peek());
    }

    /// <summary>
    /// The frames of the keys, the wheel, and the spring of a release allocate nothing once warm, when they make no page: the two
    /// pages are both made at either page, so the moves between them make none (a frame that makes a page costs what the list's page
    /// costs, docs/benchmarks/b4j-flipview.md).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The items p0 and p1 (the cache extent of 250 holds both at either page), the buttons shown by the mouse over the flip view,
    ///   the focus on p0.
    ///
    /// Steps:
    /// - Measure 100 runs of: Right, 3 frames, Left, 3 frames. Then 100 runs of: 300 ms, a horizontal wheel's notch to the right,
    ///   3 frames, 300 ms, a vertical wheel's notch up, 3 frames. Then 100 runs of: a touch's slow drag of 30 to the left from page 0 and
    ///   its release, which springs back to the page, and 60 frames.
    ///
    /// Expected:
    /// - No allocation in any of the three; each run ends on p0.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task KeyWheelAndSpringFrames_DoNotAllocate()
    {
        await using Scene scene = await Scene.StartAsync(buttons: true, count: 2);
        Rect view = scene.App.Frames.WindowBox(scene.View.Node);
        int x = (int)(view.X + 150);
        int y = (int)(view.Y + 100);
        scene.App.Pointer.Move(x, y);
        _ = scene.App.Focus(new Element(scene.App.Tree, scene.Page("p0")));
        _ = scene.App.PumpAndSettle();

        void Frames(int count)
        {
            for (int i = 0; i < count; i++)
            {
                scene.App.Pump(TimeSpan.FromMilliseconds(16));
            }
        }

        void Keys(int i)
        {
            _ = scene.App.Keyboard.Press(Key.Right);
            Frames(3);
            _ = scene.App.Keyboard.Press(Key.Left);
            Frames(3);
        }

        void Wheels(int i)
        {
            scene.App.Pump(TimeSpan.FromMilliseconds(300));
            scene.Wheel(new Vector2(120, 0));
            Frames(3);
            scene.App.Pump(TimeSpan.FromMilliseconds(300));
            scene.Wheel(new Vector2(0, -120));
            Frames(3);
        }

        void Spring(int i)
        {
            scene.Touch(PointerInputKind.Down, x, y);
            for (int step = 1; step <= 3; step++)
            {
                scene.App.Pump(TimeSpan.FromMilliseconds(200));
                scene.Touch(PointerInputKind.Move, x - (step * 10), y);
            }

            scene.Touch(PointerInputKind.Up, x - 30, y);
            Frames(60);
        }

        _ = PerformanceAssert.DoesNotAllocate(100, Keys);
        string keys = scene.Current.Peek();
        _ = PerformanceAssert.DoesNotAllocate(100, Wheels);
        string wheels = scene.Current.Peek();
        _ = PerformanceAssert.DoesNotAllocate(100, Spring);

        Assert.Equal(("p0", "p0", "p0", 0f), (keys, wheels, scene.Current.Peek(), scene.Offset));
    }

    /// <summary>
    /// A flip view focused by a press, whose window stops being active after a key and is active again, does not show its buttons: the
    /// focus that comes back with the window is not the keyboard's (design §7, "The window's activation").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - 10 pages with the two buttons, a focusable box before the flip view.
    ///
    /// Steps:
    /// - Click the page, move the mouse out, and press the left Alt key, as Alt+Tab does; read the focus and the buttons. Make the
    ///   window not active, then active; read the buttons. Focus the box before and press Tab; make the window not active, then
    ///   active; read them.
    ///
    /// Expected:
    /// - The focus on p0 and no button; none; then both.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task WindowReturn_AfterAPressAndAKey_DoesNotShowTheButtons()
    {
        await using Scene scene = await Scene.StartAsync(buttons: true);
        Rect view = scene.App.Frames.WindowBox(scene.View.Node);
        scene.App.Pointer.Move((int)(view.X + 150), (int)(view.Y + 100));
        scene.App.Pointer.Down();
        scene.App.Pointer.Up();
        scene.App.Pointer.Move(700, 500);
        _ = scene.App.Keyboard.Press(Key.LeftAlt);
        _ = scene.App.PumpAndSettle();
        string pressed = scene.FocusedText() + " " + scene.ButtonsText();

        string returned = LeaveAndReturn();
        _ = scene.App.Focus(scene.Before);
        _ = scene.App.Keyboard.Press(Key.Tab);

        Assert.Equal("p0 ", pressed);
        Assert.Equal(string.Empty, returned);
        Assert.Equal("Previous page (disabled), Next page", LeaveAndReturn());

        string LeaveAndReturn()
        {
            scene.App.SetActive(false);
            scene.App.SetActive(true);
            _ = scene.App.PumpAndSettle();
            return scene.ButtonsText();
        }
    }

    private sealed class Scene : IAsyncDisposable
    {
        private readonly Dictionary<string, NodeHandle> _pages = [];
        private readonly Dictionary<NodeHandle, string> _names = [];

        public HeadlessApp App { get; private set; } = null!;

        public Signal<IReadOnlyList<string>> Items { get; } =
            Signal.Create<IReadOnlyList<string>>([.. Enumerable.Range(0, 10).Select(static i => $"p{i}")]);

        public Signal<string> Current { get; } = Signal.Create("p0");

        // The items as a list signal, when the scene was started with one.
        public ListSignal<string, string>? Spliced { get; private set; }

        public Signal<float> Width { get; } = Signal.Create(300f);

        public Element View { get; private set; }

        public Element Before { get; private set; }

        public Element After { get; private set; }

        public float Offset => App.Tree.ScrollOffsetOf(View.Node).X;

        public static async Task<Scene> StartAsync(
            string current = "p0",
            bool buttons = false,
            Func<string, string>? textOf = null,
            int count = 10,
            bool spliced = false
        )
        {
            var scene = new Scene();
            scene.Current.Set(current);
            scene.Items.Set([.. Enumerable.Range(0, count).Select(static i => $"p{i}")]);
            if (spliced)
            {
                scene.Spliced = Signal.CreateList<string, string>([.. scene.Items.Peek()], static s => s);
            }

            scene.App = await HeadlessApp.StartAsync(() =>
            {
                scene.Before = Box().Width(50).Height(20).Focusable();
                var options = new FlipViewOptions<string> { Button = buttons ? static _ => Box().Width(20).Height(20) : null, TextOf = textOf };
                scene.View = scene.Spliced is { } list
                    ? FlipView(list, scene.Current, scene.MakePage, options)
                    : FlipView(scene.Items, static s => s, scene.Current, scene.MakePage, options);
                _ = Effect.Create(() => scene.View.Width(scene.Width.Get()));
                _ = scene.View.Height(200);
                scene.After = Box().Width(50).Height(20).Focusable();
                return Column(scene.Before, scene.View, scene.After);
            });
            _ = scene.App.PumpAndSettle();
            return scene;
        }

        public NodeHandle Page(string name) => _pages[name];

        // The focused page, the current key, and the position after each key.
        public string[] Keys(params Key[] keys)
        {
            var seen = new string[keys.Length];
            for (int i = 0; i < keys.Length; i++)
            {
                _ = App.Keyboard.Press(keys[i]);
                App.Pump(TimeSpan.FromMilliseconds(16));
                seen[i] = State();
            }

            return seen;
        }

        public string State() => $"{FocusedText()} {Current.Peek()} {Offset}";

        public string FocusedText()
        {
            NodeHandle focused = App.Tree.MainWindow.Focus.Focused;
            return focused == After.Node ? "after"
                : focused == Before.Node ? "before"
                : _names.TryGetValue(focused, out string? name) ? name
                : "other";
        }

        // The buttons in the accessibility tree, by name, with "(disabled)" after a disabled one.
        public string ButtonsText() =>
            string.Join(
                ", ",
                App.FindByRole(SemanticsRole.Button)
                    .Select(b => App.AccessibilityOf(b))
                    .Select(static info => info.IsDisabled ? info.Name + " (disabled)" : info.Name)
            );

        // A touch of number 1 at a point; down and moves hold the left button.
        public void Touch(PointerInputKind kind, int x, int y)
        {
            bool contact = kind is PointerInputKind.Down or PointerInputKind.Move;
            App.Input.Handle(
                new PointerInput(
                    kind,
                    x,
                    y,
                    kind is PointerInputKind.Down or PointerInputKind.Up ? PointerButton.Left : PointerButton.None,
                    contact ? PointerButtons.Left : PointerButtons.None,
                    KeyModifiers.None,
                    kind is PointerInputKind.Down or PointerInputKind.Up ? 1 : 0,
                    App.Time.Elapsed,
                    PointerType.Touch,
                    PointerId: 1,
                    IsPrimary: true,
                    Pressure: contact ? 0.5f : 0
                )
            );
        }

        // A touch down at (fromX, the flip view's middle), moved `step` logical pixels on x `steps` times, one every 16 ms, and
        // released with the last move.
        public void Swipe(int fromX, int steps, int step)
        {
            Rect view = App.Frames.WindowBox(View.Node);
            int x = (int)view.X + fromX;
            int y = (int)(view.Y + 100);
            Touch(PointerInputKind.Down, x, y);
            for (int i = 0; i < steps; i++)
            {
                App.Time.Advance(TimeSpan.FromMilliseconds(16));
                x += step;
                Touch(PointerInputKind.Move, x, y);
            }

            Touch(PointerInputKind.Up, x, y);
        }

        // A mouse's wheel over the flip view's middle.
        public void Wheel(Vector2 delta)
        {
            Rect view = App.Frames.WindowBox(View.Node);
            App.Input.Handle(
                new PointerInput(
                    PointerInputKind.Wheel,
                    (int)(view.X + 150),
                    (int)(view.Y + 100),
                    PointerButton.None,
                    PointerButtons.None,
                    KeyModifiers.None,
                    0,
                    App.Time.Elapsed,
                    PointerType.Mouse,
                    Delta: delta
                )
            );
        }

        public ValueTask DisposeAsync() => App.DisposeAsync();

        private Element MakePage(IReadOnlySignal<string> item)
        {
            string name = item.Get();
            Element page = Box();
            _pages[name] = page.Node;
            _names[page.Node] = name;
            return page;
        }
    }
}
