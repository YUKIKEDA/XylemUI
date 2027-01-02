using XylemUI.Testing;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;

namespace XylemUI.Primitives.Tests;

// The page stack (row NS1, design §13.1, "The page stack") in a headless window: the last page shown and the pages below kept,
// the keys and the mouse button that go back, the stacks inside one another, the focus, the motions, and the arguments.
// Each page is a column of two boxes that take the focus, X above Y; its content counts the runs of an effect that reads a signal
// of the scene, and the disposals of its scope.
public sealed class PageStackTests
{
    private static readonly string[] A = ["a"];
    private static readonly string[] Ab = ["a", "b"];
    private static readonly string[] Abc = ["a", "b", "c"];

    /// <summary>
    /// The stack shows its last page and keeps the pages below it hidden with their scopes paused; a page taken off is disposed,
    /// and the page below shows again as it was, not made again.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Pages "a".
    ///
    /// Steps:
    /// - Push "b"; set the signal the effects read; read the hidden pages and the runs. Write the pages "a"; read the hidden pages,
    ///   the runs, the pages made, and the disposals.
    ///
    /// Expected:
    /// - "a" hidden, a1 b2. Nothing hidden, a2; "a" and "b" made once; "b" disposed once, and its boxes freed.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task LastPageShows_PagesBelowAreKeptPaused_PageTakenOffIsDisposed()
    {
        await using Scene scene = await Scene.StartAsync(A);

        scene.Pages.Set(Ab);
        _ = scene.App.PumpAndSettle();
        scene.Tick.Set(1);
        _ = scene.App.PumpAndSettle();
        (bool A, bool B, string Runs) pushed = (scene.IsHidden("a"), scene.IsHidden("b"), scene.Runs("a", "b"));
        Element b = scene.X["b"];
        scene.Pages.Set(A);
        _ = scene.App.PumpAndSettle();

        Assert.Equal((true, false, "a1 b2"), pushed);
        Assert.False(scene.IsHidden("a"));
        Assert.Equal("a2", scene.Runs("a"));
        Assert.Equal("a1 b1", scene.Made());
        Assert.Equal("b1", scene.Disposed());
        Assert.False(scene.App.Tree.Nodes.IsAlive(b.Node));
    }

    /// <summary>
    /// Alt+Left and the browser's back key, from a node of the last page, take the last page off and write the pages; with one page
    /// left, the key goes on to the ancestors.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Pages "a" to "c", "c"'s X focused; a handler of the back action on the column around the stack counts what reaches it.
    ///
    /// Steps:
    /// - Press Alt+Left; read the pages. Focus "b"'s X; press the browser's back key; read the pages and the count. Press Alt+Left;
    ///   read the pages and the count.
    ///
    /// Expected:
    /// - "a b"; "a", 0; "a", 1.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task BackKeys_TakeTheLastPageOff_OnePageLeavesThemToTheAncestors()
    {
        await using Scene scene = await Scene.StartAsync(Abc);
        scene.Focus(scene.X["c"]);

        _ = scene.App.Keyboard.Press(Key.Left, KeyModifiers.Alt);
        _ = scene.App.PumpAndSettle();
        string first = scene.PagesText();
        scene.Focus(scene.X["b"]);
        _ = scene.App.Keyboard.Press(Key.BrowserBack);
        _ = scene.App.PumpAndSettle();
        (string Pages, int Outer) second = (scene.PagesText(), scene.Outer);
        _ = scene.App.Keyboard.Press(Key.Left, KeyModifiers.Alt);
        _ = scene.App.PumpAndSettle();

        Assert.Equal("a b", first);
        Assert.Equal(("a", 0), second);
        Assert.Equal(("a", 1), (scene.PagesText(), scene.Outer));
    }

    /// <summary>
    /// The back action can be taken from a page while there is a page below it, so that a menu item that names it shows enabled
    /// then alone.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Pages "a" and "b", each a box that takes the focus, and no other handler of the action.
    ///
    /// Steps:
    /// - Ask whether the action can be dispatched from "b". Write the pages "a"; ask from "a".
    ///
    /// Expected:
    /// - True; false.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task BackAction_CanBeTaken_WhileAPageIsBelow()
    {
        Signal<IReadOnlyList<string>> pages = Signal.Create<IReadOnlyList<string>>(Ab);
        var boxes = new Dictionary<string, Element>();
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Column(PageStack(pages, s => s, page => boxes[page.Get()] = Box().Width(50).Height(20).Focusable()))
        );
        _ = app.PumpAndSettle();

        bool two = boxes["b"].CanDispatch(new PageStackActions.GoBack(), boxes["b"]);
        pages.Set(A);
        _ = app.PumpAndSettle();

        Assert.True(two);
        Assert.False(boxes["a"].CanDispatch(new PageStackActions.GoBack(), boxes["a"]));
    }

    /// <summary>
    /// The page shown fills the stack's height where the stack has one, as a stack's child does, so that a list in it scrolls; where
    /// it has none, the stack is as tall as the page (design §13.1, "Stack"; Issue #2003).
    /// </summary>
    /// <param name="height">The stack's height; 0 for none.</param>
    /// <param name="expected">The list's height.</param>
    /// <remarks>
    /// Preconditions:
    /// - Pages "a" and "b", each a list of 100 rows of 20 with no size of its own.
    ///
    /// Steps:
    /// - Read the height of "b"'s list and how far it scrolls. Write the pages "a"; read the same of "a"'s.
    ///
    /// Expected:
    /// - Both times 300, scrolling 1,700, with a height; 2,000, scrolling 0, without one.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(300, 300)]
    [InlineData(0, 2_000)]
    public async Task Page_FillsTheStacksHeight_WhereItHasOne(float height, float expected)
    {
        Signal<IReadOnlyList<string>> pages = Signal.Create<IReadOnlyList<string>>(Ab);
        IReadOnlySignal<IReadOnlyList<int>> rows = Signal.Create<IReadOnlyList<int>>([.. Enumerable.Range(0, 100)]);
        var lists = new Dictionary<string, Element>();
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
        {
            Element stack = PageStack(
                pages,
                static s => s,
                page =>
                    lists[page.Get()] = ListBox(
                        rows,
                        static i => i,
                        new SelectionModel<int>(SelectionMode.Single),
                        static _ => Box().Width(50).Height(20)
                    )
            );
            return Column(height > 0 ? stack.Height(height) : stack.FlexShrink(0));
        });
        _ = app.PumpAndSettle();
        (float, float) Of(string page) => (app.Tree.GetRect(lists[page].Node).Height, app.Tree.ScrollStateOf(lists[page].Node)!.MaxOffset.Get().Y);
        (float, float) last = Of("b");

        pages.Set(A);
        _ = app.PumpAndSettle();

        (float, float) full = (expected, 2_000 - expected);
        Assert.Equal((full, full), (last, Of("a")));
    }

    /// <summary>
    /// The mouse's first extra button over the stack takes the last page off; with one page left, it goes on to the ancestors.
    /// Another button goes back from no page.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Pages "a" and "b"; a handler of pointer presses on the column around the stack counts the extra buttons that reach it.
    ///
    /// Steps:
    /// - Click "b"'s Y with the second extra button and with the right one; read the pages. Click it with the first extra button;
    ///   read the pages and the count. Click "a"'s Y with the first extra button; read the pages and the count.
    ///
    /// Expected:
    /// - "a b"; "a", 0; "a", 1.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task BackButtonOfTheMouse_TakesTheLastPageOff_OnePageLeavesItToTheAncestors()
    {
        await using Scene scene = await Scene.StartAsync(Ab);

        scene.App.Pointer.Click(scene.Y["b"], PointerButton.XButton2);
        scene.App.Pointer.Click(scene.Y["b"], PointerButton.Right);
        _ = scene.App.PumpAndSettle();
        string others = scene.PagesText();
        scene.App.Pointer.Click(scene.Y["b"], PointerButton.XButton1);
        _ = scene.App.PumpAndSettle();
        (string Pages, int Outer) back = (scene.PagesText(), scene.OuterPresses);
        scene.App.Pointer.Click(scene.Y["a"], PointerButton.XButton1);
        _ = scene.App.PumpAndSettle();

        Assert.Equal("a b", others);
        Assert.Equal(("a", 0), back);
        Assert.Equal(("a", 1), (scene.PagesText(), scene.OuterPresses));
    }

    /// <summary>
    /// In a page stack inside a page of another, the inner one goes back while it can, and the outer one when the inner has one
    /// page, by the keys and by the mouse (design §13.1, "The page stack", question 10).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Outer pages "o1" and "o2"; "o2" holds an inner stack of pages "i1" and "i2", each a box that takes the focus; "i2"
    ///   focused.
    ///
    /// Steps:
    /// - Press Alt+Left; read both stacks. Press Alt+Left; read both. Write the outer pages "o1" and "o2", and the inner "i1" and
    ///   "i2". Click "i2" with the first extra button, then "i1", reading both stacks after each.
    ///
    /// Expected:
    /// - Keys: "o1 o2 / i1", then "o1 / i1". Mouse: "o1 o2 / i1", then "o1 / i1".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Nested_InnerGoesBackFirst_ThenTheOuter()
    {
        string[] outerPages = ["o1", "o2"];
        string[] innerPages = ["i1", "i2"];
        Signal<IReadOnlyList<string>> outer = Signal.Create<IReadOnlyList<string>>(outerPages);
        Signal<IReadOnlyList<string>> inner = Signal.Create<IReadOnlyList<string>>(innerPages);
        var boxes = new Dictionary<string, Element>();
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Column(
                    PageStack(
                        outer,
                        s => s,
                        page =>
                            page.Get() == "o2"
                                ? PageStack(inner, s => s, i => boxes[i.Get()] = Box().Width(50).Height(20).Focusable())
                                : Box().Width(50).Height(20)
                    )
                )
                .AlignItems(AlignItems.Start)
        );
        _ = app.PumpAndSettle();
        string Read() => string.Join(" ", outer.Get()) + " / " + string.Join(" ", inner.Get());
        var keys = new List<string>();
        var mouse = new List<string>();

        _ = app.Tree.MainWindow.Focus.Focus(boxes["i2"].Node);
        for (int i = 0; i < 2; i++)
        {
            _ = app.Keyboard.Press(Key.Left, KeyModifiers.Alt);
            _ = app.PumpAndSettle();
            keys.Add(Read());
        }

        outer.Set(outerPages);
        inner.Set(innerPages);
        _ = app.PumpAndSettle();
        foreach (string k in innerPages.Reverse())
        {
            app.Pointer.Click(boxes[k], PointerButton.XButton1);
            _ = app.PumpAndSettle();
            mouse.Add(Read());
        }

        Assert.Equal(["o1 o2 / i1", "o1 / i1"], keys);
        Assert.Equal(["o1 o2 / i1", "o1 / i1"], mouse);
    }

    /// <summary>
    /// A page pushed takes the focus at its first node that can; going back gives the focus to the node of the page below that had
    /// it last (design §13.1, "The page stack", question 9). The first page does not take it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Pages "a"; nothing focused.
    ///
    /// Steps:
    /// - Read the focused node. Focus "a"'s Y; push "b"; read the focused node. Press Alt+Left; read the focused node.
    ///
    /// Expected:
    /// - None; "b"'s X; "a"'s Y.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Focus_GoesIntoAPagePushed_AndBackToTheNodeBelow()
    {
        await using Scene scene = await Scene.StartAsync(A);
        NodeHandle start = scene.App.Tree.MainWindow.Focus.Focused;

        scene.Focus(scene.Y["a"]);
        scene.Pages.Set(Ab);
        _ = scene.App.PumpAndSettle();
        NodeHandle pushed = scene.App.Tree.MainWindow.Focus.Focused;
        _ = scene.App.Keyboard.Press(Key.Left, KeyModifiers.Alt);
        _ = scene.App.PumpAndSettle();

        Assert.True(start.IsNone);
        Assert.Equal(scene.X["b"].Node, pushed);
        Assert.Equal(scene.Y["a"].Node, scene.App.Tree.MainWindow.Focus.Focused);
    }

    /// <summary>
    /// Going on runs the push motion: the page shown leaves, then the new one enters; going back with no pop motion shows the page
    /// below at once (design §13.1, "The page stack", question 11).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Pages "a"; a linear fade of 100 ms to go on, none to go back.
    ///
    /// Steps:
    /// - Push "b"; 3 frames of 1/60 s; read "a"'s presence. Settle; read "b"'s presence. Write the pages "a"; 1 frame; read "a"'s
    ///   presence and whether it is hidden.
    ///
    /// Expected:
    /// - "a" partly out; "b" at 1; "a" at 1 and shown.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task PushMotion_GoesOn_NoPopMotionGoesBackAtOnce()
    {
        await using Scene scene = await Scene.StartAsync(A, new PageStackOptions { PushMotion = Fade });

        scene.Pages.Set(Ab);
        scene.Frames(3);
        float leaving = scene.PresenceOf("a");
        _ = scene.App.PumpAndSettle();
        float entered = scene.PresenceOf("b");
        scene.Pages.Set(A);
        scene.Frames(1);

        Assert.InRange(leaving, 0.05f, 0.95f);
        Assert.Equal(1f, entered);
        Assert.Equal((1f, false), (scene.PresenceOf("a"), scene.IsHidden("a")));
        Assert.Empty(scene.App.TakeExceptions());
    }

    /// <summary>
    /// Going back runs the pop motion: the page taken off is gone at once and the page below enters; going on with no push motion
    /// shows the new page at once. Taking off several pages at once goes back too.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Pages "a" to "c"; none to go on, a linear fade of 100 ms to go back.
    ///
    /// Steps:
    /// - Write the pages "a"; 3 frames of 1/60 s; read "a"'s presence and whether "c"'s box is alive. Settle; push "b"; 1 frame;
    ///   read "b"'s presence and whether "a" is hidden. Write no pages; settle; read the stack's children and the reports.
    ///
    /// Expected:
    /// - "a" partly in, "c" freed; "b" at 1, "a" hidden; no child, and no report.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task PopMotion_GoesBack_NoPushMotionGoesOnAtOnce()
    {
        await using Scene scene = await Scene.StartAsync(Abc, new PageStackOptions { PopMotion = Fade });
        Element c = scene.X["c"];

        scene.Pages.Set(A);
        scene.Frames(3);
        (float A, bool CAlive) back = (scene.PresenceOf("a"), scene.App.Tree.Nodes.IsAlive(c.Node));
        _ = scene.App.PumpAndSettle();
        scene.Pages.Set(Ab);
        scene.Frames(1);

        Assert.InRange(back.A, 0.05f, 0.95f);
        Assert.False(back.CAlive);
        Assert.Equal((1f, true), (scene.PresenceOf("b"), scene.IsHidden("a")));
        scene.Pages.Set([]);
        _ = scene.App.PumpAndSettle();
        Assert.True(scene.App.Tree.Nodes.GetRef(scene.Root.Node).FirstChild.IsNone);
        Assert.Empty(scene.App.TakeExceptions());
    }

    /// <summary>
    /// Going back, the page below waits the pop delay, wholly out, before it enters with the pop motion; going on waits nothing,
    /// the new page entering as the page shown has left (design §13.1, "ページの積み重ね", "Fluent の見た目と動き").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Pages "a" and "b"; a linear fade of 100 ms to go on and to go back, and a pop delay of 50 ms.
    ///
    /// Steps:
    /// - Write the pages "a"; pump a frame, then 40 ms; read "a"'s presence. Pump 60 ms; read it. Settle; push "b"; pump a frame,
    ///   then 100 ms, as "a" has left; then 50 ms; read "b"'s presence.
    ///
    /// Expected:
    /// - 0, 0.5, 0.5.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task PopDelay_WaitsBeforeThePageBelowEnters_GoingBackOnly()
    {
        await using Scene scene = await Scene.StartAsync(
            Ab,
            new PageStackOptions
            {
                PushMotion = Fade,
                PopMotion = Fade,
                PopDelay = TimeSpan.FromMilliseconds(50),
            }
        );

        scene.Pages.Set(A);
        scene.App.Pump(TimeSpan.Zero);
        scene.App.Pump(TimeSpan.FromMilliseconds(40));
        float waiting = scene.PresenceOf("a");
        scene.App.Pump(TimeSpan.FromMilliseconds(60));
        float back = scene.PresenceOf("a");
        _ = scene.App.PumpAndSettle();
        scene.Pages.Set(Ab);
        scene.App.Pump(TimeSpan.Zero);
        scene.App.Pump(TimeSpan.FromMilliseconds(100));
        scene.App.Pump(TimeSpan.FromMilliseconds(50));
        float on = scene.PresenceOf("b");
        _ = scene.App.PumpAndSettle();

        Assert.Equal(0f, waiting);
        Assert.Equal(0.5f, back, 0.01f);
        Assert.Equal(0.5f, on, 0.01f);
    }

    /// <summary>
    /// A pop delay below zero is refused; zero, the default, waits nothing.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - None.
    ///
    /// Steps:
    /// - Make page stack options with a pop delay of −1 ms; read the default's.
    ///
    /// Expected:
    /// - An <see cref="ArgumentOutOfRangeException"/>; zero.
    /// </remarks>
    [Fact]
    public void PopDelay_BelowZero_Throws()
    {
        Exception? thrown = Record.Exception(() => new PageStackOptions { PopDelay = TimeSpan.FromMilliseconds(-1) });

        Assert.IsType<ArgumentOutOfRangeException>(thrown);
        Assert.Equal(TimeSpan.Zero, new PageStackOptions().PopDelay);
    }

    /// <summary>
    /// A page that only moves to the end of the list, the last page still in it, shows at once with either motion, as Flutter's
    /// default transition delegate adds it with no motion (design §13.1, "The page stack", question 17).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Pages "a" to "c"; a linear fade of 100 ms to go on and to go back.
    ///
    /// Steps:
    /// - Write the pages "a", "c", "b"; 1 frame of 1/60 s; read "b"'s presence and whether "c" is hidden.
    ///
    /// Expected:
    /// - "b" at 1, "c" hidden.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task PageMovedToTheEnd_ShowsAtOnce()
    {
        await using Scene scene = await Scene.StartAsync(Abc, new PageStackOptions { PushMotion = Fade, PopMotion = Fade });

        scene.Pages.Set(["a", "c", "b"]);
        scene.Frames(1);

        Assert.Equal((1f, true), (scene.PresenceOf("b"), scene.IsHidden("c")));
    }

    /// <summary>
    /// New pages with the same last page keep the motion under way, while the page below leaves and while the new page enters:
    /// only a change of the last page moves.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Pages "a"; a linear fade of 100 ms to go on.
    ///
    /// Steps:
    /// - Push "b"; 3 frames of 1/60 s; write a new list of "a" and "b"; 1 frame; read "a"'s presence and whether it is hidden.
    ///   4 frames; write a new list of "a" and "b"; 1 frame; read "b"'s presence.
    ///
    /// Expected:
    /// - "a" partly out and not hidden; "b" partly in.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task NewPagesWithTheSameLastPage_KeepTheMotion()
    {
        await using Scene scene = await Scene.StartAsync(A, new PageStackOptions { PushMotion = Fade });

        scene.Pages.Set(Ab);
        scene.Frames(3);
        scene.Pages.Set(["a", "b"]);
        scene.Frames(1);
        (float Presence, bool Hidden) leaving = (scene.PresenceOf("a"), scene.IsHidden("a"));
        scene.Frames(4);
        scene.Pages.Set(["a", "b"]);
        scene.Frames(1);
        float entering = scene.PresenceOf("b");
        _ = scene.App.PumpAndSettle();

        Assert.InRange(leaving.Presence, 0.05f, 0.95f);
        Assert.False(leaving.Hidden);
        Assert.InRange(entering, 0.05f, 0.95f);
    }

    /// <summary>
    /// A page pushed on a stack left with no pages goes on, even when its key is the default one, which an empty stack selects.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Pages keyed by numbers, the page 1; a linear fade of 100 ms to go on; each page a box.
    ///
    /// Steps:
    /// - Write no pages; settle. Write the page 0; 3 frames of 1/60 s; read its presence.
    ///
    /// Expected:
    /// - Partly in.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task PageOfTheDefaultKey_PushedOnAnEmptyStack_GoesOn()
    {
        Signal<IReadOnlyList<int>> pages = Signal.Create<IReadOnlyList<int>>([1]);
        var boxes = new Dictionary<int, Element>();
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Column(PageStack(pages, i => i, page => boxes[page.Get()] = Box().Width(50).Height(20), new PageStackOptions { PushMotion = Fade }))
        );
        _ = app.PumpAndSettle();

        pages.Set([]);
        _ = app.PumpAndSettle();
        pages.Set([0]);
        for (int i = 0; i < 3; i++)
        {
            app.Pump(TimeSpan.FromSeconds(1.0 / 60));
        }

        float presence = app.Tree.Nodes.GetRef(app.Tree.Nodes.GetRef(boxes[0].Node).Parent).Visual?.Presence ?? 1;
        _ = app.PumpAndSettle();

        Assert.InRange(presence, 0.05f, 0.95f);
    }

    /// <summary>
    /// A stack with no pages shows nothing and cannot go back, with no options; its first page shows and still cannot go back
    /// (design §13.1, "The page stack", question 21).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - No pages, no options, and no other handler of the back action; each page a box that takes the focus.
    ///
    /// Steps:
    /// - Read whether the stack has a child, and ask whether the back action can be dispatched from it. Write the pages "a";
    ///   settle; ask from "a". Push "b"; settle; ask from "b".
    ///
    /// Expected:
    /// - No child, false; false; true.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task EmptyStack_ShowsNothing_CannotGoBack()
    {
        Signal<IReadOnlyList<string>> pages = Signal.Create<IReadOnlyList<string>>([]);
        var boxes = new Dictionary<string, Element>();
        Element stack = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Column(stack = PageStack(pages, s => s, page => boxes[page.Get()] = Box().Width(50).Height(20).Focusable()))
        );
        _ = app.PumpAndSettle();

        (bool None, bool Can) empty = (app.Tree.Nodes.GetRef(stack.Node).FirstChild.IsNone, stack.CanDispatch(new PageStackActions.GoBack(), stack));
        pages.Set(A);
        _ = app.PumpAndSettle();
        bool one = boxes["a"].CanDispatch(new PageStackActions.GoBack(), boxes["a"]);
        pages.Set(Ab);
        _ = app.PumpAndSettle();

        Assert.Equal((true, false), empty);
        Assert.False(one);
        Assert.True(boxes["b"].CanDispatch(new PageStackActions.GoBack(), boxes["b"]));
    }

    /// <summary>
    /// Alt+Left in a list across goes back when the list cannot move its rows, as a key goes on to the next row when nothing
    /// handles the action of the deeper one; a list that can move its rows takes it, and the browser's back key still goes back.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Pages "a" to "c", each a list across of "x" and "y"; "c"'s list can move its rows and counts the requests.
    ///
    /// Steps:
    /// - Focus "c"'s row "y"; press Alt+Left; read the pages and the requests. Press the browser's back key; read the pages.
    ///   Focus "b"'s row "y"; press Alt+Left; read the pages.
    ///
    /// Expected:
    /// - "a b c", 1; "a b"; "a".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task AltLeft_InAListAcross_GoesBackUnlessTheListMovesRows()
    {
        Signal<IReadOnlyList<string>> pages = Signal.Create<IReadOnlyList<string>>(Abc);
        IReadOnlyList<string> rows = ["x", "y"];
        var made = new Dictionary<string, Element>();
        int moves = 0;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            PageStack(
                pages,
                s => s,
                page =>
                {
                    string name = page.Get();
                    var options = new ListBoxOptions<string, string>
                    {
                        Orientation = SemanticsOrientation.Horizontal,
                        OnMove = name == "c" ? (_, _) => moves++ : null,
                    };
                    return ListBox(
                            Signal.Create(rows),
                            s => s,
                            new SelectionModel<string>(SelectionMode.Single),
                            look => made[name + look.Item.Get()] = Box().Width(20).Height(20),
                            options
                        )
                        .Width(100)
                        .Height(20);
                }
            )
        );
        _ = app.PumpAndSettle();

        _ = app.Focus(made["cy"]);
        _ = app.Keyboard.Press(Key.Left, KeyModifiers.Alt);
        _ = app.PumpAndSettle();
        (string Pages, int Moves) moved = (string.Join(" ", pages.Get()), moves);
        _ = app.Keyboard.Press(Key.BrowserBack);
        _ = app.PumpAndSettle();
        string back = string.Join(" ", pages.Get());
        _ = app.Focus(made["by"]);
        _ = app.Keyboard.Press(Key.Left, KeyModifiers.Alt);
        _ = app.PumpAndSettle();

        Assert.Equal(("a b c", 1), moved);
        Assert.Equal("a b", back);
        Assert.Equal("a", string.Join(" ", pages.Get()));
    }

    /// <summary>
    /// A page that leaves with the focus in it gives the focus at once to the page pushed, which waits while it leaves (Issue #1428);
    /// when it comes back as the last page while it leaves, it takes the focus back.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Pages "a", its Y focused; a linear fade of 100 ms to go on.
    ///
    /// Steps:
    /// - Push "b"; 2 frames of 1/60 s; read the focused node. Write the pages "a"; settle; read the focused node.
    ///
    /// Expected:
    /// - "b"'s X; "a"'s Y.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task PageComingBackWhileItLeaves_TakesTheFocusBack()
    {
        await using Scene scene = await Scene.StartAsync(A, new PageStackOptions { PushMotion = Fade });
        scene.Focus(scene.Y["a"]);

        scene.Pages.Set(Ab);
        scene.Frames(2);
        NodeHandle leaving = scene.App.Tree.MainWindow.Focus.Focused;
        scene.Pages.Set(A);
        _ = scene.App.PumpAndSettle();

        Assert.Equal(scene.X["b"].Node, leaving);
        Assert.Equal(scene.Y["a"].Node, scene.App.Tree.MainWindow.Focus.Focused);
    }

    /// <summary>
    /// A change with no motion while a page enters ends the move at once, with no error.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Pages "a"; a linear fade of 100 ms to go on, none to go back.
    ///
    /// Steps:
    /// - Push "b"; 9 frames of 1/60 s, which "a" leaves in and "b" starts to enter; read "b"'s presence. Write the pages "c", "b";
    ///   settle; read "b"'s presence and the reports.
    ///
    /// Expected:
    /// - "b" partly in; "b" at 1, and no report.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ChangeWithNoMotion_WhileAPageEnters_EndsItsMove()
    {
        await using Scene scene = await Scene.StartAsync(A, new PageStackOptions { PushMotion = Fade });

        scene.Pages.Set(Ab);
        scene.Frames(9);
        float entering = scene.PresenceOf("b");
        scene.Pages.Set(["c", "b"]);
        _ = scene.App.PumpAndSettle();

        Assert.InRange(entering, 0.05f, 0.95f);
        Assert.Equal(1f, scene.PresenceOf("b"));
        Assert.Empty(scene.App.TakeExceptions());
    }

    /// <summary>
    /// The page stack has no role of its own.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Pages "a".
    ///
    /// Steps:
    /// - Read the accessibility of the stack.
    ///
    /// Expected:
    /// - It is not in the accessibility tree.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task PageStack_HasNoRole()
    {
        await using Scene scene = await Scene.StartAsync(A);

        _ = Assert.Throws<InvalidOperationException>(() => scene.App.AccessibilityOf(scene.Root));
    }

    /// <summary>
    /// A guard of the last page stops going back while it says no, and is told; every guard of the page has to let it go; a guard
    /// whose scope is disposed guards no more; the app's own writes are not guarded (design §13.1, "The page stack", question 7).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Pages "a" and "b"; "b" has two guards, one in a scope of its own, each with a signal that says whether it lets go and a
    ///   count of its stops; both say no. "b"'s X focused.
    ///
    /// Steps:
    /// - Press Alt+Left; read the pages and the counts. Let the first guard go; press Alt+Left; read. Dispose the second guard's
    ///   scope; press Alt+Left; read the pages. Push "b" again, both guards saying no; write the pages "a"; read the pages.
    ///
    /// Expected:
    /// - "a b", 1 1; "a b", 1 2; "a"; "a".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Guards_StopGoingBack_AllMustLetGo()
    {
        await using Scene scene = await Scene.StartAsync(Ab, guarded: "b");
        scene.Focus(scene.X["b"]);

        _ = scene.App.Keyboard.Press(Key.Left, KeyModifiers.Alt);
        _ = scene.App.PumpAndSettle();
        (string Pages, int First, int Second) both = (scene.PagesText(), scene.FirstStops, scene.SecondStops);
        scene.FirstLets.Set(true);
        _ = scene.App.Keyboard.Press(Key.Left, KeyModifiers.Alt);
        _ = scene.App.PumpAndSettle();
        (string Pages, int First, int Second) one = (scene.PagesText(), scene.FirstStops, scene.SecondStops);
        Scope.Dispose(scene.SecondGuardScope);
        _ = scene.App.Keyboard.Press(Key.Left, KeyModifiers.Alt);
        _ = scene.App.PumpAndSettle();
        string none = scene.PagesText();
        scene.FirstLets.Set(false);
        scene.Pages.Set(Ab);
        _ = scene.App.PumpAndSettle();
        scene.Pages.Set(A);
        _ = scene.App.PumpAndSettle();

        Assert.Equal(("a b", 1, 1), both);
        Assert.Equal(("a b", 1, 2), one);
        Assert.Equal("a", none);
        Assert.Equal("a", scene.PagesText());
    }

    /// <summary>
    /// A stop is taken: the back key and the mouse's back button that a guard stopped do not go on to the stacks around, and the
    /// back action can still be taken, so that it shows enabled (design §13.1, "The page stack", questions 13 and 14).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Pages "a" and "b"; "b"'s two guards say no; "b"'s X focused; the column around the stack counts the back actions and the
    ///   first extra buttons that reach it.
    ///
    /// Steps:
    /// - Press Alt+Left; press the browser's back key; click "b"'s Y with the first extra button. Read the pages, the first guard's
    ///   stops, the two counts, and whether the action can be dispatched from "b"'s X.
    ///
    /// Expected:
    /// - "a b", 3, 0, 0, true.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task StopByAGuard_IsTaken_TheActionStaysEnabled()
    {
        await using Scene scene = await Scene.StartAsync(Ab, guarded: "b");
        scene.Focus(scene.X["b"]);

        _ = scene.App.Keyboard.Press(Key.Left, KeyModifiers.Alt);
        _ = scene.App.Keyboard.Press(Key.BrowserBack);
        scene.App.Pointer.Click(scene.Y["b"], PointerButton.XButton1);
        _ = scene.App.PumpAndSettle();

        Assert.Equal(("a b", 3, 0, 0), (scene.PagesText(), scene.FirstStops, scene.Outer, scene.OuterPresses));
        Assert.True(scene.X["b"].CanDispatch(new PageStackActions.GoBack(), scene.X["b"]));
    }

    /// <summary>
    /// Only the guards of the last page are asked: a guard of a page below does not stop going back from the page above it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Pages "a" and "b"; "a"'s two guards say no; "b"'s X focused.
    ///
    /// Steps:
    /// - Press Alt+Left; read the pages and the first guard's stops.
    ///
    /// Expected:
    /// - "a", 0.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task GuardOfAPageBelow_DoesNotStop()
    {
        await using Scene scene = await Scene.StartAsync(Ab, guarded: "a");
        scene.Pages.Set(A);
        _ = scene.App.PumpAndSettle();
        scene.Pages.Set(Ab);
        _ = scene.App.PumpAndSettle();
        scene.Focus(scene.X["b"]);

        _ = scene.App.Keyboard.Press(Key.Left, KeyModifiers.Alt);
        _ = scene.App.PumpAndSettle();

        Assert.Equal(("a", 0), (scene.PagesText(), scene.FirstStops));
    }

    /// <summary>
    /// A page made again under the key of a page taken off has its own guards: the taken-off page's scope is disposed before the
    /// new page is made, so its cleanup does not take the new page's guards away, with a motion and with none.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Pages "a" and "b"; a linear fade of 100 ms to go back; "b"'s two guards say no.
    ///
    /// Steps:
    /// - Write the pages "a"; 2 frames of 1/60 s; write the pages "a" and "b"; settle; focus "b"'s X; press Alt+Left; read the
    ///   pages, the first guard's stops, and the pages made. Write the pages "a"; settle; write "a" and "b"; settle; focus "b"'s
    ///   X; press Alt+Left; read the same.
    ///
    /// Expected:
    /// - "a b", 1, "a1 b2"; "a b", 2, "a1 b3".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task PageMadeAgainUnderItsKey_HasItsGuards()
    {
        await using Scene scene = await Scene.StartAsync(Ab, new PageStackOptions { PopMotion = Fade }, guarded: "b");

        scene.Pages.Set(A);
        scene.Frames(2);
        scene.Pages.Set(Ab);
        _ = scene.App.PumpAndSettle();
        (string Pages, int Stops, string Made) moving = Press(scene);
        scene.Pages.Set(A);
        _ = scene.App.PumpAndSettle();
        scene.Pages.Set(Ab);
        _ = scene.App.PumpAndSettle();

        Assert.Equal(("a b", 1, "a1 b2"), moving);
        Assert.Equal(("a b", 2, "a1 b3"), Press(scene));

        static (string, int, string) Press(Scene scene)
        {
            scene.Focus(scene.X["b"]);
            _ = scene.App.Keyboard.Press(Key.Left, KeyModifiers.Alt);
            _ = scene.App.PumpAndSettle();
            return (scene.PagesText(), scene.FirstStops, scene.Made());
        }
    }

    /// <summary>
    /// A guard told it stopped may take itself away and add another: every guard that stopped is told once, and the next back key
    /// asks the guards there are then.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Pages "a" and "b"; "b" has two guards that say no, each in a scope of its own. When told, the first disposes its scope
    ///   and adds, in a new scope of the page, a guard that says yes; the second counts. "b"'s X focused.
    ///
    /// Steps:
    /// - Press Alt+Left; read the pages and the counts. Let the second go; press Alt+Left; read the pages.
    ///
    /// Expected:
    /// - "a b", first told 1, second 1; "a".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task GuardTold_MayChangeTheGuards()
    {
        Signal<IReadOnlyList<string>> pages = Signal.Create<IReadOnlyList<string>>(Ab);
        Signal<bool> secondLets = Signal.Create(false);
        var boxes = new Dictionary<string, Element>();
        (int First, int Second) told = (0, 0);
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Column(
                PageStack(
                    pages,
                    s => s,
                    page =>
                    {
                        if (page.Get() == "b")
                        {
                            ScopeHandle pageScope = Scope.Current;
                            ScopeHandle first = default;
                            void FirstTold()
                            {
                                told.First++;
                                Scope.Dispose(first);
                                _ = Scope.Run(pageScope, () => GuardBack(Signal.Create(true), () => { }));
                            }

                            first = Scope.Create(() => GuardBack(Signal.Create(false), FirstTold), "First guard");
                            _ = Scope.Create(() => GuardBack(secondLets, () => told.Second++), "Second guard");
                        }

                        return boxes[page.Get()] = Box().Width(50).Height(20).Focusable();
                    }
                )
            )
        );
        _ = app.PumpAndSettle();
        _ = app.Focus(boxes["b"]);

        _ = app.Keyboard.Press(Key.Left, KeyModifiers.Alt);
        _ = app.PumpAndSettle();
        (string Pages, int First, int Second) stopped = (string.Join(" ", pages.Get()), told.First, told.Second);
        secondLets.Set(true);
        _ = app.Keyboard.Press(Key.Left, KeyModifiers.Alt);
        _ = app.PumpAndSettle();

        Assert.Equal(("a b", 1, 1), stopped);
        Assert.Equal("a", string.Join(" ", pages.Get()));
    }

    /// <summary>
    /// A guard told it stopped may go back in another page stack: every guard of both that stopped is told once, and the other
    /// stack goes back when its guards let it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Two page stacks side by side, each of pages "a" and "b". The left "b" has two guards that say no: when told, the first
    ///   dispatches the back action from the right stack's "b", and the second counts. The right "b" has two guards that count and
    ///   say what a signal says, no at first. The left "b" focused.
    ///
    /// Steps:
    /// - Press Alt+Left; read both stacks' pages and the four counts. Let the right guards go; press Alt+Left; read the same.
    ///
    /// Expected:
    /// - "a b" and "a b", 1 1 1 1; "a b" and "a", 2 2 1 1.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task GuardTold_MayGoBackInAnotherStack()
    {
        Signal<IReadOnlyList<string>> left = Signal.Create<IReadOnlyList<string>>(Ab);
        Signal<IReadOnlyList<string>> right = Signal.Create<IReadOnlyList<string>>(Ab);
        Signal<bool> rightLets = Signal.Create(false);
        var boxes = new Dictionary<string, Element>();
        int[] told = new int[4];
        void FirstTold()
        {
            told[0]++;
            _ = boxes["right b"].Dispatch(new PageStackActions.GoBack(), boxes["right b"]);
        }

        Element Page(string side, string k)
        {
            if (k == "b" && side == "left")
            {
                GuardBack(Signal.Create(false), FirstTold);
                GuardBack(Signal.Create(false), () => told[1]++);
            }
            else if (k == "b")
            {
                GuardBack(rightLets, () => told[2]++);
                GuardBack(rightLets, () => told[3]++);
            }

            return boxes[$"{side} {k}"] = Box().Width(50).Height(20).Focusable();
        }

        string Read() => $"{string.Join(" ", left.Get())} / {string.Join(" ", right.Get())}, {string.Join(" ", told)}";

        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Row(PageStack(left, s => s, page => Page("left", page.Get())), PageStack(right, s => s, page => Page("right", page.Get())))
        );
        _ = app.PumpAndSettle();
        _ = app.Focus(boxes["left b"]);

        _ = app.Keyboard.Press(Key.Left, KeyModifiers.Alt);
        _ = app.PumpAndSettle();
        string stopped = Read();
        rightLets.Set(true);
        _ = app.Keyboard.Press(Key.Left, KeyModifiers.Alt);
        _ = app.PumpAndSettle();

        Assert.Equal("a b / a b, 1 1 1 1", stopped);
        Assert.Equal("a b / a, 2 2 1 1", Read());
        Assert.Empty(app.TakeExceptions());
    }

    /// <summary>
    /// A guard is added in a page; anywhere else, adding one throws.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A window whose root function adds a guard outside any page stack.
    ///
    /// Steps:
    /// - Start the window; read what the call threw.
    ///
    /// Expected:
    /// - An <see cref="InvalidOperationException"/>.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task GuardBack_OutsideAPage_Throws()
    {
        Exception? thrown = null;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
        {
            thrown = Record.Exception(() => GuardBack(Signal.Create(false), () => { }));
            return Box();
        });

        _ = Assert.IsType<InvalidOperationException>(thrown);
    }

    /// <summary>
    /// The arguments that cannot be null throw.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A window whose root function makes page stacks with a null argument.
    ///
    /// Steps:
    /// - Start the window; read what each call threw.
    ///
    /// Expected:
    /// - An <see cref="ArgumentNullException"/> for each.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task NullArguments_Throw()
    {
        var thrown = new List<Exception?>();
        Signal<IReadOnlyList<string>> pages = Signal.Create<IReadOnlyList<string>>(A);
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
        {
            thrown.Add(Record.Exception(() => PageStack(null!, (string s) => s, _ => Box())));
            thrown.Add(Record.Exception(() => PageStack<string, string>(pages, null!, _ => Box())));
            thrown.Add(Record.Exception(() => PageStack(pages, s => s, null!)));
            thrown.Add(Record.Exception(() => GuardBack(null!, () => { })));
            thrown.Add(Record.Exception(() => GuardBack(Signal.Create(true), null!)));
            return Box();
        });

        Assert.All(thrown, e => Assert.IsType<ArgumentNullException>(e));
        Assert.Equal(5, thrown.Count);
    }

    private static ShowMotion Fade => ShowMotion.Fade(TimeSpan.FromMilliseconds(100), Curve.Linear);

    private sealed class Scene : IAsyncDisposable
    {
        private readonly Dictionary<string, int> _made = [];
        private readonly Dictionary<string, int> _runs = [];
        private readonly Dictionary<string, int> _disposed = [];

        public HeadlessApp App { get; private set; } = null!;

        public Signal<IReadOnlyList<string>> Pages { get; private set; } = null!;

        public Signal<int> Tick { get; } = Signal.Create(0);

        public Dictionary<string, Element> X { get; } = [];

        public Dictionary<string, Element> Y { get; } = [];

        public Element Root { get; private set; }

        public int Outer { get; private set; }

        public int OuterPresses { get; private set; }

        public Signal<bool> FirstLets { get; } = Signal.Create(false);

        public Signal<bool> SecondLets { get; } = Signal.Create(false);

        public int FirstStops { get; private set; }

        public int SecondStops { get; private set; }

        public ScopeHandle SecondGuardScope { get; private set; }

        // The scene: the stack at the start of a column that counts the back actions and the extra buttons that reach it.
        public static async Task<Scene> StartAsync(IReadOnlyList<string> pages, PageStackOptions? options = null, string? guarded = null)
        {
            var scene = new Scene { Pages = Signal.Create(pages) };
            scene.App = await HeadlessApp.StartAsync(() =>
                Column(scene.Root = PageStack(scene.Pages, s => s, page => scene.Page(page.Get(), guarded), options))
                    .AlignItems(AlignItems.Start)
                    .OnAction<PageStackActions.GoBack>((in ActionEvent<PageStackActions.GoBack> _) => scene.Outer++)
                    .On(PointerEventKind.Down, EventPhase.Bubble, (in PointerEvent e) =>
                    {
                        if (e.Button == PointerButton.XButton1)
                        {
                            scene.OuterPresses++;
                        }
                    })
            );
            _ = scene.App.PumpAndSettle();
            return scene;
        }

        public bool IsHidden(string k) => App.Tree.Nodes.GetRef(PanelOf(k)).Layout.Style.Hidden;

        public float PresenceOf(string k) => App.Tree.Nodes.GetRef(PanelOf(k)).Visual?.Presence ?? 1;

        public void Focus(Element element) => _ = App.Tree.MainWindow.Focus.Focus(element.Node);

        public string PagesText() => string.Join(" ", Pages.Get());

        public string Made() => string.Join(" ", _made.OrderBy(p => p.Key, StringComparer.Ordinal).Select(p => $"{p.Key}{p.Value}"));

        public string Disposed() => string.Join(" ", _disposed.OrderBy(p => p.Key, StringComparer.Ordinal).Select(p => $"{p.Key}{p.Value}"));

        public string Runs(params string[] keys) => string.Join(" ", keys.Select(k => $"{k}{_runs.GetValueOrDefault(k)}"));

        public void Frames(int count)
        {
            for (int i = 0; i < count; i++)
            {
                App.Pump(TimeSpan.FromSeconds(1.0 / 60));
            }
        }

        public ValueTask DisposeAsync() => App.DisposeAsync();

        // A page's panel: the parent of the page's column, whose parent X is.
        private NodeHandle PanelOf(string k) => App.Tree.Nodes.GetRef(App.Tree.Nodes.GetRef(X[k].Node).Parent).Parent;

        private Element Page(string k, string? guarded)
        {
            _made[k] = _made.GetValueOrDefault(k) + 1;
            _ = Effect.Create(() =>
            {
                _ = Tick.Get();
                _runs[k] = _runs.GetValueOrDefault(k) + 1;
            });
            Scope.OnCleanup(() => _disposed[k] = _disposed.GetValueOrDefault(k) + 1);
            if (k == guarded)
            {
                GuardBack(FirstLets, () => FirstStops++);
                SecondGuardScope = Scope.Create(() => GuardBack(SecondLets, () => SecondStops++), "Second guard");
            }

            return Column(X[k] = Box().Width(50).Height(20).Focusable(), Y[k] = Box().Width(50).Height(20).Focusable());
        }
    }
}
