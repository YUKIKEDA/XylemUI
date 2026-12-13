using XylemUI.Testing;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;

namespace XylemUI.Primitives.Tests;

// The page stack (row NS1, design §13.1, "The page stack") in a headless window: the last page shown and the pages below kept,
// the keys and the mouse button that go back, the stacks inside one another, the guards, the focus, the motions, and the arguments.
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

        _ = app.Tree.Focus.Focus(boxes["i2"].Node);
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
        NodeHandle start = scene.App.Tree.Focus.Focused;

        scene.Focus(scene.Y["a"]);
        scene.Pages.Set(Ab);
        _ = scene.App.PumpAndSettle();
        NodeHandle pushed = scene.App.Tree.Focus.Focused;
        _ = scene.App.Keyboard.Press(Key.Left, KeyModifiers.Alt);
        _ = scene.App.PumpAndSettle();

        Assert.True(start.IsNone);
        Assert.Equal(scene.X["b"].Node, pushed);
        Assert.Equal(scene.Y["a"].Node, scene.App.Tree.Focus.Focused);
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
    /// shows the new page at once. A page that was in the list before, below the last, goes back however far.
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
    /// A page that leaves with the focus in it, and comes back as the last page while it leaves, takes the focus back.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Pages "a", its Y focused; a linear fade of 100 ms to go on.
    ///
    /// Steps:
    /// - Push "b"; 2 frames of 1/60 s; read the focused node. Write the pages "a"; settle; read the focused node.
    ///
    /// Expected:
    /// - Nothing focused; "a"'s Y.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task PageComingBackWhileItLeaves_TakesTheFocusBack()
    {
        await using Scene scene = await Scene.StartAsync(A, new PageStackOptions { PushMotion = Fade });
        scene.Focus(scene.Y["a"]);

        scene.Pages.Set(Ab);
        scene.Frames(2);
        NodeHandle leaving = scene.App.Tree.Focus.Focused;
        scene.Pages.Set(A);
        _ = scene.App.PumpAndSettle();

        Assert.True(leaving.IsNone);
        Assert.Equal(scene.Y["a"].Node, scene.App.Tree.Focus.Focused);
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
    /// The arguments that cannot be null throw.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A window whose root function makes page stacks and guards with a null argument.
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
                    .On(
                        PointerEventKind.Down,
                        EventPhase.Bubble,
                        (in PointerEvent e) =>
                        {
                            if (e.Button == PointerButton.XButton1)
                            {
                                scene.OuterPresses++;
                            }
                        }
                    )
            );
            _ = scene.App.PumpAndSettle();
            return scene;
        }

        public bool IsHidden(string k) => App.Tree.Nodes.GetRef(PanelOf(k)).Layout.Style.Hidden;

        public float PresenceOf(string k) => App.Tree.Nodes.GetRef(PanelOf(k)).Visual?.Presence ?? 1;

        public void Focus(Element element) => _ = App.Tree.Focus.Focus(element.Node);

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
