using XylemUI.Testing;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;

namespace XylemUI.Primitives.Tests;

// Closing and moving tabs (row B3's third implementation PR, design §13.1, "The container group") in a headless window: the four
// ways to ask for a close, where the selection and the focus go after one, the keys and the drags that ask for a move, and the
// steady state of a drag. The set of tabs "a" to "d" lies in a box 400 wide, below a focusable box. Each tab is a row of a
// 40 × 20 box and its close button, whose icon is a 10 × 10 box; the content of "a", "b", and "d" holds two focusable boxes, "x"
// and "y", and the content of "c" none. The app takes an item out when its close is asked, and writes the items in their new order
// when a move is, unless the scene keeps them.
public sealed class TabCloseTests
{
    private static readonly string[] Abcd = ["a", "b", "c", "d"];

    /// <summary>
    /// A tab's close button asks for its close and neither selects the tab nor takes the focus; it is no Tab stop, it is hidden while
    /// its tab cannot be closed, and assistive technology reads it as a button named Close inside its tab.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - "c" cannot be closed; the app keeps the items; "a" selected, the focus on "a"'s "x".
    ///
    /// Steps:
    /// - Click "b"'s close button; read the requests, the selection, and the focus. Focus the box before; Tab twice; read the focus.
    ///   Read whether "b"'s and "c"'s buttons are hidden, and "b"'s button's accessibility.
    ///
    /// Expected:
    /// - Requests "b"; "a" selected; the focus on "a.x". Tab goes to the tab "a", then "a.x". "c"'s button hidden, "b"'s not; a
    ///   button named Close whose parent is the tab "b".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task CloseButton_AsksForTheClose_WithoutSelectingOrTakingTheFocus()
    {
        await using Scene scene = await Scene.StartAsync(new Settings { NotClosable = "c", KeepItems = true });
        _ = scene.App.Focus(scene.X["a"]);

        scene.ClickCloseButton("b");
        _ = scene.App.PumpAndSettle();
        string afterClick = $"{string.Join(",", scene.CloseRequests)} {scene.Selected.Peek()} {scene.Focused()}";
        _ = scene.App.Focus(scene.Before);
        var stops = new List<string>();
        for (int i = 0; i < 2; i++)
        {
            _ = scene.App.Keyboard.Press(Key.Tab);
            _ = scene.App.PumpAndSettle();
            stops.Add(scene.Focused());
        }

        AccessibilityNodeInfo button = scene.App.AccessibilityOf(scene.CloseButtons["b"]);

        Assert.Equal("b a a.x", afterClick);
        Assert.Empty(scene.App.Popups);
        Assert.Equal(["tab a", "a.x"], stops);
        Assert.Equal((true, false), (scene.IsHidden(scene.CloseButtons["c"]), scene.IsHidden(scene.CloseButtons["b"])));
        Assert.Equal((SemanticsRole.Button, "Close"), (button.Role, button.Name));
        Assert.Equal(scene.Tabs["b"].Node, scene.App.Tree.Nodes.GetRef(scene.CloseButtons["b"].Node).Parent);
    }

    /// <summary>
    /// Delete on a tab asks for its close and, once the app took it out, selects the tab after it, else the one before, which takes
    /// the focus; a tab that cannot be closed, and a focus in the content, leave Delete to the ancestors.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - "c" cannot be closed; "b" selected.
    ///
    /// Steps:
    /// - Focus the tab "b"; Delete; read. Delete on "c"; read whether handled. Click "d"; Delete; read. Select "a" and focus its
    ///   "x"; Delete; read whether handled.
    ///
    /// Expected:
    /// - Requests "b", "c" selected and focused; not handled; requests "b,d", "c" selected and focused; not handled.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Delete_AsksToCloseTheFocusedTab_AndTheNextTakesTheFocus()
    {
        await using Scene scene = await Scene.StartAsync(new Settings { NotClosable = "c" }, "b");
        var seen = new List<string>();

        _ = scene.App.Focus(scene.Tabs["b"]);
        _ = scene.App.Keyboard.Press(Key.Delete);
        _ = scene.App.PumpAndSettle();
        seen.Add(scene.State());
        bool onC = scene.App.Keyboard.Press(Key.Delete);
        _ = scene.App.PumpAndSettle();
        scene.App.Pointer.Click(scene.Tabs["d"]);
        _ = scene.App.PumpAndSettle();
        _ = scene.App.Keyboard.Press(Key.Delete);
        _ = scene.App.PumpAndSettle();
        seen.Add(scene.State());
        scene.Selected.Set("a");
        _ = scene.App.PumpAndSettle();
        _ = scene.App.Focus(scene.X["a"]);
        bool inContent = scene.App.Keyboard.Press(Key.Delete);

        Assert.Equal(["b: c focused tab c", "b,d: c focused tab c"], seen);
        Assert.Equal((false, false), (onC, inContent));
    }

    /// <summary>
    /// Delete in a tab strip alone asks for the focused tab's close, and the tab selected then takes the focus.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A tab strip "a" to "d" alone, every tab closable, "a" selected and focused; the app takes an item out when asked.
    ///
    /// Steps:
    /// - Delete; read the items, the selection, and the focus.
    ///
    /// Expected:
    /// - "b", "c", "d"; "b" selected and focused.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Delete_InAStripAlone_AsksForTheClose()
    {
        var items = Signal.Create<IReadOnlyList<string>>(Abcd);
        var selected = Signal.Create("a");
        var tabs = new Dictionary<string, Element>();
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            TabStrip(
                items,
                s => s,
                selected,
                look => tabs[look.Item.Get()] = Box().Width(40).Height(20),
                new TabStripOptions<string> { IsClosable = _ => true, CloseRequested = s => items.Set([.. items.Get().Where(i => i != s)]) }
            )
        );
        _ = app.PumpAndSettle();
        _ = app.Focus(tabs["a"]);

        _ = app.Keyboard.Press(Key.Delete);
        _ = app.PumpAndSettle();

        Assert.Equal(["b", "c", "d"], items.Get());
        Assert.Equal(("b", tabs["b"].Node), (selected.Peek(), app.Tree.MainWindow.Focus.Focused));
    }

    /// <summary>
    /// Control+F4 asks to close the selected tab from anywhere in the set: a focus in its content goes to the content shown next, as
    /// after Control+Tab, and a focus on its tab goes to the tab selected next; a selected tab that cannot be closed leaves the key to
    /// the ancestors.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - "c" cannot be closed; "a" selected, the focus on "a"'s "y"; "b"'s content not made yet.
    ///
    /// Steps:
    /// - Ctrl+F4; read. Focus the tab "b"; Ctrl+F4; read. Ctrl+F4 again; read whether handled.
    ///
    /// Expected:
    /// - "a" asked, "b" selected, the focus on "b.x" (its first node); "a,b" asked, "c" selected and its tab focused; not handled.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ControlF4_ClosesTheSelectedTab_AndTheFocusFollows()
    {
        await using Scene scene = await Scene.StartAsync(new Settings { NotClosable = "c" });
        _ = scene.App.Focus(scene.Y["a"]);
        var seen = new List<string>();

        _ = scene.App.Keyboard.Press(Key.F4, KeyModifiers.Control);
        _ = scene.App.PumpAndSettle();
        seen.Add(scene.State());
        _ = scene.App.Focus(scene.Tabs["b"]);
        _ = scene.App.Keyboard.Press(Key.F4, KeyModifiers.Control);
        _ = scene.App.PumpAndSettle();
        seen.Add(scene.State());
        bool onC = scene.App.Keyboard.Press(Key.F4, KeyModifiers.Control);

        Assert.Equal(["a: b focused b.x", "a,b: c focused tab c"], seen);
        Assert.False(onC);
    }

    /// <summary>
    /// A tab that cannot be chosen cannot be closed: selected by the app, Control+F4 goes on to the ancestors, and its close button,
    /// disabled with it, asks for nothing.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - "d" cannot be chosen; the app keeps the items; "d" selected by the signal, the focus on "d"'s "x".
    ///
    /// Steps:
    /// - Ctrl+F4; read whether handled. Click "d"'s close button. Read the requests.
    ///
    /// Expected:
    /// - Not handled; no request.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task TabThatCannotBeChosen_IsNotClosed()
    {
        await using Scene scene = await Scene.StartAsync(new Settings { NotEnabled = "d", KeepItems = true }, "d");
        _ = scene.App.Focus(scene.X["d"]);

        bool handled = scene.App.Keyboard.Press(Key.F4, KeyModifiers.Control);
        scene.ClickCloseButton("d");

        Assert.False(handled);
        Assert.Empty(scene.CloseRequests);
    }

    /// <summary>
    /// The close button of the selected tab, pressed while the focus is in its content, gives the focus to the content shown next;
    /// the content keeps the node that had the focus last.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - "b" selected, the focus on "b"'s "y"; then "a" selected, the focus on "a"'s "x".
    ///
    /// Steps:
    /// - Click "a"'s close button; read.
    ///
    /// Expected:
    /// - "a" asked, "b" selected, the focus on "b.y".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task CloseButton_FromTheContent_GivesTheFocusToTheNextContent()
    {
        await using Scene scene = await Scene.StartAsync(new Settings(), "b");
        _ = scene.App.Focus(scene.Y["b"]);
        scene.Selected.Set("a");
        _ = scene.App.PumpAndSettle();
        _ = scene.App.Focus(scene.X["a"]);

        scene.ClickCloseButton("a");
        _ = scene.App.PumpAndSettle();

        Assert.Equal("a: b focused b.y", scene.State());
        Assert.Empty(scene.App.Popups);
    }

    /// <summary>
    /// The middle button pressed and released on a tab that can be closed asks for its close; released off the tab, on a tab that
    /// cannot be closed, on a tab that cannot be chosen, or with no press before, it asks for nothing. It selects nothing and moves no focus.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - "c" cannot be closed, "d" cannot be chosen; the app keeps the items; "a" selected, the focus on the box before.
    ///
    /// Steps:
    /// - Middle click "b". Press the middle button on "a", move below the strip, release; move back onto "a" and release the middle button again. Middle click "c" and "d". Read the requests
    ///   and the selection.
    ///
    /// Expected:
    /// - Requests "b" only; "a" selected, the focus on the box before.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task MiddleButton_PressedAndReleasedOnATab_AsksForItsClose()
    {
        await using Scene scene = await Scene.StartAsync(
            new Settings
            {
                NotClosable = "c",
                NotEnabled = "d",
                KeepItems = true,
            }
        );
        _ = scene.App.Focus(scene.Before);

        scene.App.Pointer.Click(scene.Tabs["b"], PointerButton.Middle);
        (int x, int y) = scene.App.CenterOf(scene.Tabs["a"]);
        scene.App.Pointer.Move(x, y);
        scene.App.Pointer.Down(PointerButton.Middle);
        scene.App.Pointer.Move(x, y + 100);
        scene.App.Pointer.Up(PointerButton.Middle);
        scene.App.Pointer.Move(x, y);
        scene.App.Pointer.Up(PointerButton.Middle);
        scene.App.Pointer.Click(scene.Tabs["c"], PointerButton.Middle);
        scene.App.Pointer.Click(scene.Tabs["d"], PointerButton.Middle);
        _ = scene.App.PumpAndSettle();

        Assert.Equal(["b"], scene.CloseRequests);
        Assert.Equal(("a", "before"), (scene.Selected.Peek(), scene.Focused()));
    }

    /// <summary>
    /// With no close asked for (no <see cref="TabStripOptions{T}.CloseRequested"/>), or no close button's content, no tab gets a
    /// close button, every tab reads as not closable, and Delete and Control+F4 go on to the ancestors.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Two sets: one with IsClosable and a close button's content but no CloseRequested; one with IsClosable and CloseRequested
    ///   but no close button's content. The focus on the tab "a" of each.
    ///
    /// Steps:
    /// - Read the looks' close buttons and IsClosable; Delete and Ctrl+F4.
    ///
    /// Expected:
    /// - No button and not closable, keys not handled; no button and closable.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task WithoutTheRequest_OrTheButtonsContent_NoCloseButton()
    {
        await using (Scene scene = await Scene.StartAsync(new Settings { NoRequest = true }))
        {
            _ = scene.App.Focus(scene.Tabs["a"]);
            Assert.Equal((false, false), (scene.Looks["a"].CloseButton.HasValue, scene.Looks["a"].IsClosable.Get()));
            Assert.Equal((false, false), (scene.App.Keyboard.Press(Key.Delete), scene.App.Keyboard.Press(Key.F4, KeyModifiers.Control)));
        }

        await using (Scene scene = await Scene.StartAsync(new Settings { NoButton = true }))
        {
            Assert.Equal((false, true), (scene.Looks["a"].CloseButton.HasValue, scene.Looks["a"].IsClosable.Get()));
        }
    }

    /// <summary>
    /// Control+Shift+Page Down and Control+Shift+Page Up ask to move the selected tab one place, from its tab and from its content;
    /// the tab keeps the selection and the focus once moved; at an end, and with no move asked for, the keys go on to the ancestors.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - "b" selected and its tab focused.
    ///
    /// Steps:
    /// - Ctrl+Shift+PageDown; read the requests, the items, the selection, and the focus. Focus "b.x"; Ctrl+Shift+PageUp twice;
    ///   read. Ctrl+Shift+PageUp again; read whether handled. Select "d"; Ctrl+Shift+PageDown; read whether handled. A set with
    ///   no MoveRequested: Ctrl+Shift+PageDown on its tab; read whether handled.
    ///
    /// Expected:
    /// - "b→2", items a c b d, "b" selected, its tab focused; "b→1", "b→0", items b a c d, the focus on "b.x"; not handled twice;
    ///   not handled.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ControlShiftPages_AskToMoveTheSelectedTab_UpToTheEnds()
    {
        const KeyModifiers ControlShift = KeyModifiers.Control | KeyModifiers.Shift;
        await using (Scene scene = await Scene.StartAsync(new Settings(), "b"))
        {
            _ = scene.App.Focus(scene.Tabs["b"]);

            _ = scene.App.Keyboard.Press(Key.PageDown, ControlShift);
            _ = scene.App.PumpAndSettle();
            string first = $"{string.Join(",", scene.MoveRequests)} {string.Concat(scene.Items.Get())} {scene.State()}";
            _ = scene.App.Focus(scene.X["b"]);
            for (int i = 0; i < 2; i++)
            {
                _ = scene.App.Keyboard.Press(Key.PageUp, ControlShift);
                _ = scene.App.PumpAndSettle();
            }

            string second = $"{string.Join(",", scene.MoveRequests)} {string.Concat(scene.Items.Get())} {scene.State()}";
            bool atStart = scene.App.Keyboard.Press(Key.PageUp, ControlShift);
            scene.Selected.Set("d");
            _ = scene.App.PumpAndSettle();
            bool atEnd = scene.App.Keyboard.Press(Key.PageDown, ControlShift);

            Assert.Equal("b→2 acbd : b focused tab b", first);
            Assert.Equal("b→2,b→1,b→0 bacd : b focused b.x", second);
            Assert.Equal((false, false), (atStart, atEnd));
        }

        await using (Scene scene = await Scene.StartAsync(new Settings { NoMove = true }))
        {
            _ = scene.App.Focus(scene.Tabs["a"]);
            Assert.False(scene.App.Keyboard.Press(Key.PageDown, ControlShift));
        }
    }

    /// <summary>
    /// A tab moved by the keys is scrolled into view when the tabs overflow.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Ten tabs "t0" to "t9" in a strip 100 wide; "t9" selected, scrolled to the strip's end, its tab focused.
    ///
    /// Steps:
    /// - Ctrl+Shift+PageUp nine times, settling after each; read where "t9" lies.
    ///
    /// Expected:
    /// - "t9" first in the items, its tab at the strip's start.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task MovedTab_IsScrolledIntoView()
    {
        string[] ten = [.. Enumerable.Range(0, 10).Select(i => $"t{i}")];
        await using Scene scene = await Scene.StartAsync(new Settings(), "t9", ten, width: 100);
        _ = scene.App.Focus(scene.Tabs["t9"]);
        _ = scene.App.PumpAndSettle();

        for (int i = 0; i < 9; i++)
        {
            _ = scene.App.Keyboard.Press(Key.PageUp, KeyModifiers.Control | KeyModifiers.Shift);
            _ = scene.App.PumpAndSettle();
        }

        Assert.Equal(("t9", 0f), (scene.Items.Get()[0], scene.App.AccessibilityOf(scene.Tabs["t9"]).Bounds.X));
    }

    /// <summary>
    /// A tab dragged onto another asks to move to that tab's place, and dragged onto the strip past the tabs to the last place; one
    /// dropped on itself asks for nothing; a tab that cannot be chosen is not dragged, but takes a drop. A drag selects nothing and
    /// shows the tab's look made again, with no close button.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - "c" cannot be chosen; the app keeps the items; "b" selected.
    ///
    /// Steps:
    /// - Drag "a" onto "c" (reading the looks made and the popups mid-way); "d" onto "a"; "b" onto itself; "a" onto the strip past
    ///   "d"; "c" onto "a". Read the requests and the selection.
    ///
    /// Expected:
    /// - "a→2", "d→0", "a→3"; "b" selected; mid-way one popup and one look more, with no close button.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Drag_AsksToMoveToTheTabDroppedOn()
    {
        await using Scene scene = await Scene.StartAsync(new Settings { NotEnabled = "c", KeepItems = true }, "b");
        int looks = scene.LooksMade;
        string midway = string.Empty;

        scene.Drag(scene.Tabs["a"], scene.App.CenterOf(scene.Tabs["c"]), () =>
            midway = $"{scene.App.Popups.Count} {scene.LooksMade - looks} {scene.LastLook.CloseButton.HasValue}"
        );
        scene.Drag(scene.Tabs["d"], scene.App.CenterOf(scene.Tabs["a"]));
        scene.Drag(scene.Tabs["b"], scene.App.CenterOf(scene.Tabs["b"]));
        scene.Drag(scene.Tabs["a"], (300, scene.App.CenterOf(scene.Tabs["a"]).Y));
        scene.Drag(scene.Tabs["c"], scene.App.CenterOf(scene.Tabs["a"]));

        Assert.Equal(["a→2", "d→0", "a→3"], scene.MoveRequests);
        Assert.Equal("b", scene.Selected.Peek());
        Assert.Equal("1 1 False", midway);
    }

    /// <summary>
    /// A strip takes no drop of another strip's tab.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Two sets of tabs "a" to "d" side by side, each logging its moves.
    ///
    /// Steps:
    /// - Drag the first set's "a" onto the second set's "c".
    ///
    /// Expected:
    /// - Neither logs a move.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Drag_ToAnotherStrip_IsNotTaken()
    {
        var moves = new List<string>();
        var first = new Dictionary<string, Element>();
        var second = new Dictionary<string, Element>();
        Element Set(Dictionary<string, Element> tabs, string name) =>
            TabStrip(
                Signal.Create<IReadOnlyList<string>>(Abcd),
                s => s,
                Signal.Create("a"),
                look => tabs[look.Item.Get()] = Box().Width(40).Height(20),
                new TabStripOptions<string> { MoveRequested = (s, i) => moves.Add($"{name} {s}→{i}") }
            );
        await using HeadlessApp app = await HeadlessApp.StartAsync(() => Column(Set(first, "first"), Set(second, "second")));
        _ = app.PumpAndSettle();

        (int x, int y) = app.CenterOf(first["a"]);
        (int tx, int ty) = app.CenterOf(second["c"]);
        app.Pointer.Move(x, y);
        app.Pointer.Down();
        app.Pointer.Move(x + 10, y);
        app.Pointer.Move(tx, ty);
        _ = app.PumpAndSettle();
        app.Pointer.Move(tx + 1, ty);
        app.Pointer.Up();
        _ = app.PumpAndSettle();

        Assert.Empty(moves);
    }

    /// <summary>
    /// A drag of a tab over the other tabs allocates nothing in the steady state (design §13.1, "What the implementation PRs
    /// measure"; Issue #1089's answer to question 9 of the third PR).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - "a" pressed and dragged; warmed up with the iterations.
    ///
    /// Steps:
    /// - 1,000 iterations in the windows of <c>PerformanceAssert.DoesNotAllocate</c>: move over "b", "c", "d", or past the tabs by
    ///   the iteration's number, and settle.
    ///
    /// Expected:
    /// - No allocation.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task SteadyState_DragOverTheTabs_AllocatesNothing()
    {
        await using Scene scene = await Scene.StartAsync(new Settings { KeepItems = true });
        (int x, int y) = scene.App.CenterOf(scene.Tabs["a"]);
        int[] stops = [scene.App.CenterOf(scene.Tabs["b"]).X, scene.App.CenterOf(scene.Tabs["c"]).X, scene.App.CenterOf(scene.Tabs["d"]).X, 300];
        scene.App.Pointer.Move(x, y);
        scene.App.Pointer.Down();
        scene.App.Pointer.Move(x + 10, y);
        _ = scene.App.PumpAndSettle();

        void Step(int i)
        {
            scene.App.Pointer.Move(stops[i & 3] + (i & 4), y);
            _ = scene.App.PumpAndSettle();
        }

        for (int i = 0; i < 100; i++)
        {
            Step(i);
        }

        _ = PerformanceAssert.DoesNotAllocate(1_000, Step);
        scene.App.Pointer.Up();
    }

    /// <summary>
    /// A move of the selected tab by the keys allocates nothing in the part in the steady state (design §13.1, "What the
    /// implementation PRs measure" 10): the app writes the items from two lists it made before.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Tabs "a" to "d", "a" selected and its tab focused; the app answers a move of "a" to 1 with "b", "a", "c", "d" and to 0
    ///   with "a" to "d"; warmed up with the iterations.
    ///
    /// Steps:
    /// - 1,000 iterations in the windows of <c>PerformanceAssert.DoesNotAllocate</c>: Ctrl+Shift+PageDown or Ctrl+Shift+PageUp,
    ///   by where "a" is, and settle.
    ///
    /// Expected:
    /// - No allocation.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task SteadyState_MoveByTheKeys_AllocatesNothing()
    {
        string[] swapped = ["b", "a", "c", "d"];
        var items = Signal.Create<IReadOnlyList<string>>(Abcd);
        var selected = Signal.Create("a");
        var tabs = new Dictionary<string, Element>();
        var options = new TabStripOptions<string> { MoveRequested = (_, to) => items.Set(to == 1 ? swapped : Abcd) };
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Tabs(items, s => s, selected, look => tabs[look.Item.Get()] = Box().Width(40).Height(20), _ => Box().Width(50).Height(20), options)
        );
        _ = app.PumpAndSettle();
        _ = app.Focus(tabs["a"]);

        void Step(int i)
        {
            _ = app.Keyboard.Press(ReferenceEquals(items.Get(), swapped) ? Key.PageUp : Key.PageDown, KeyModifiers.Control | KeyModifiers.Shift);
            _ = app.PumpAndSettle();
        }

        for (int i = 0; i < 100; i++)
        {
            Step(i);
        }

        _ = PerformanceAssert.DoesNotAllocate(1_000, Step);
        Assert.Equal(tabs["a"].Node, app.Tree.MainWindow.Focus.Focused);
    }

    // What the scene's set of tabs is given: the tab that cannot be closed, the one that cannot be chosen, whether the app keeps the
    // items when asked, and which of the requests and the close button's content are left out.
    private sealed record Settings
    {
        public string? NotClosable { get; init; }

        public string? NotEnabled { get; init; }

        public bool KeepItems { get; init; }

        public bool NoRequest { get; init; }

        public bool NoButton { get; init; }

        public bool NoMove { get; init; }
    }

    private sealed class Scene : IAsyncDisposable
    {
        public HeadlessApp App { get; private set; } = null!;

        public Signal<IReadOnlyList<string>> Items { get; private set; } = null!;

        public Signal<string> Selected { get; private set; } = null!;

        public Dictionary<string, Element> Tabs { get; } = [];

        public Dictionary<string, Element> CloseButtons { get; } = [];

        public Dictionary<string, TabLook<string>> Looks { get; } = [];

        public TabLook<string> LastLook { get; private set; }

        public int LooksMade { get; private set; }

        public Dictionary<string, Element> X { get; } = [];

        public Dictionary<string, Element> Y { get; } = [];

        public List<string> CloseRequests { get; } = [];

        public List<string> MoveRequests { get; } = [];

        public Element Before { get; private set; }

        public static async Task<Scene> StartAsync(Settings settings, string selected = "a", string[]? items = null, float width = 400)
        {
            var scene = new Scene { Items = Signal.Create<IReadOnlyList<string>>(items ?? Abcd), Selected = Signal.Create(selected) };
            var options = new TabStripOptions<string>
            {
                IsEnabled = settings.NotEnabled is { } off ? s => s != off : null,
                IsClosable = s => s != settings.NotClosable,
                CloseRequested = settings.NoRequest ? null : scene.Close(settings.KeepItems),
                MoveRequested = settings.NoMove ? null : scene.Move(settings.KeepItems),
                CloseButton = settings.NoButton ? null : () => Box().Width(10).Height(10),
            };
            scene.App = await HeadlessApp.StartAsync(() =>
            {
                scene.Before = Box().Width(50).Height(20).Focusable();
                Element tabs = Tabs(scene.Items, s => s, scene.Selected, scene.Look, scene.Content, options);
                return Column(scene.Before, Box(tabs).Width(width));
            });
            _ = scene.App.PumpAndSettle();
            return scene;
        }

        public bool IsHidden(Element element) => App.Tree.Nodes.GetRef(element.Node).Layout.Style.Hidden;

        // Clicks a tab's close button and moves the pointer off it before any time passes, so that the button's tooltip, whose text
        // needs HarfBuzz, which this project does not load on Linux and macOS, never shows.
        public void ClickCloseButton(string k)
        {
            App.Pointer.Click(CloseButtons[k]);
            App.Pointer.Move(1, 1);
        }

        // Presses a node's center, moves past the drag size, moves to a point and settles, runs what reads the drag, moves 1 px, and
        // releases.
        public void Drag(Element from, (int X, int Y) to, Action? midway = null)
        {
            (int x, int y) = App.CenterOf(from);
            App.Pointer.Move(x, y);
            App.Pointer.Down();
            App.Pointer.Move(x + 10, y);
            App.Pointer.Move(to.X, to.Y);
            _ = App.PumpAndSettle();
            midway?.Invoke();
            App.Pointer.Move(to.X + 1, to.Y);
            App.Pointer.Up();
            _ = App.PumpAndSettle();
        }

        // The focused node: a tab as "tab k", a box of a content as "k.x" or "k.y", the box before as "before", else "other".
        public string Focused()
        {
            NodeHandle focused = App.Tree.MainWindow.Focus.Focused;
            if (focused == Before.Node)
            {
                return "before";
            }

            foreach ((string k, Element tab) in Tabs)
            {
                if (tab.Node == focused)
                {
                    return $"tab {k}";
                }

                if (X.TryGetValue(k, out Element x) && x.Node == focused)
                {
                    return $"{k}.x";
                }

                if (Y.TryGetValue(k, out Element y) && y.Node == focused)
                {
                    return $"{k}.y";
                }
            }

            return "other";
        }

        // The closes asked, the selected key, and the focused node.
        public string State() => $"{string.Join(",", CloseRequests)}: {Selected.Peek()} focused {Focused()}";

        public ValueTask DisposeAsync()
        {
            _ = App.PumpAndSettle();
            return App.DisposeAsync();
        }

        private Action<string> Close(bool keep) =>
            s =>
            {
                CloseRequests.Add(s);
                if (!keep)
                {
                    Items.Set([.. Items.Get().Where(i => i != s)]);
                }
            };

        private Action<string, int> Move(bool keep) =>
            (s, to) =>
            {
                MoveRequests.Add($"{s}→{to}");
                if (!keep)
                {
                    List<string> list = [.. Items.Get().Where(i => i != s)];
                    list.Insert(to, s);
                    Items.Set(list);
                }
            };

        // A tab's look: a 40 × 20 box and the close button; the look of a drag's preview, which has no button, is counted apart.
        private Element Look(TabLook<string> look)
        {
            string k = look.Item.Get();
            LooksMade++;
            LastLook = look;
            Element box = Box().Width(40).Height(20);
            if (look.CloseButton is not { } button)
            {
                return Looks.TryAdd(k, look) ? Tabs[k] = Row(box) : Row(box);
            }

            Looks[k] = look;
            CloseButtons[k] = button;
            return Tabs[k] = Row(box, button);
        }

        private Element Content(IReadOnlySignal<string> item)
        {
            string k = item.Get();
            if (k == "c")
            {
                return Box().Width(50).Height(20);
            }

            X[k] = Box().Width(50).Height(20).Focusable();
            Y[k] = Box().Width(50).Height(20).Focusable();
            return Column(X[k], Y[k]);
        }
    }
}
