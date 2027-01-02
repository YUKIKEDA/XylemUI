using XylemUI.Testing;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;

namespace XylemUI.Primitives.Tests;

// The split button and the toggle split button (row B1, design §13.1, "The button group", "DropDownButton and SplitButton") in a
// headless window of 800 × 600. The primary part holds a box of 100 × 30 at the top left, so that (50, 15) is on it; the part that
// opens holds a box of 30 × 30 beside it, so that (115, 15) is on it. The popup holds two focusable boxes of 50 × 20, "first" and
// "last". A focusable box of 50 × 20 comes after the button.
public sealed class SplitButtonTests
{
    /// <summary>
    /// A press on the primary part runs it; a press on the part that opens opens the popup and leaves the focus on the button; a
    /// press on either part while the popup is open only closes it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A split button whose primary part counts its runs.
    ///
    /// Steps:
    /// - Click (50, 15); read. Click (115, 15); read. Click (115, 15); read. Click (115, 15), then (50, 15); read.
    ///
    /// Expected:
    /// - One run, closed, the button focused; one run, open, the button focused; one run, closed; one run, closed: the press on the
    ///   primary part while open only closed the popup.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Presses_RunThePrimaryPart_OrOpenThePopup()
    {
        await using Scene scene = await Scene.StartAsync(toggle: false);
        HeadlessApp app = scene.App;
        var seen = new List<string>();
        void Read() => seen.Add($"{scene.Runs} {scene.State()}");

        app.Pointer.Click(50, 15);
        _ = app.PumpAndSettle();
        Read();
        app.Pointer.Click(115, 15);
        _ = app.PumpAndSettle();
        Read();
        app.Pointer.Click(115, 15);
        _ = app.PumpAndSettle();
        Read();
        app.Pointer.Click(115, 15);
        _ = app.PumpAndSettle();
        app.Pointer.Click(50, 15);
        _ = app.PumpAndSettle();
        Read();

        Assert.Equal(["1 closed button", "1 open button", "1 closed button", "1 closed button"], seen);
    }

    /// <summary>
    /// A pointer that presses the primary part and lets go while Space holds it makes no run and leaves it pressed: the first press
    /// alone counts, and the up of Space runs it (design §7, "The button's keys", Issue #1707).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A focused split button whose primary part counts its runs.
    ///
    /// Steps:
    /// - Down of Space; press the pointer on the primary part, and release it there or below the button; read; up of Space; read.
    ///
    /// Expected:
    /// - No run, and pressed; then one run, and not pressed.
    /// </remarks>
    /// <param name="y">Where the pointer lets go.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(15)]
    [InlineData(200)]
    public async Task PointerWhileSpaceIsDown_LeavesTheRunToSpace(int y)
    {
        await using Scene scene = await Scene.StartAsync(toggle: false);
        HeadlessApp app = scene.App;
        Assert.True(scene.Button.Focus());
        bool Pressed() => (app.Tree.Nodes.GetRef(scene.Primary).Pseudo & PseudoState.Pressed) != 0;

        _ = app.Keyboard.Down(Key.Space);
        app.Pointer.Move(50, 15);
        app.Pointer.Down();
        app.Pointer.Move(50, y);
        app.Pointer.Up();
        (int, bool) between = (scene.Runs, Pressed());
        _ = app.Keyboard.Up(Key.Space);
        (int, bool) after = (scene.Runs, Pressed());
        _ = app.PumpAndSettle();

        Assert.Equal((0, true), between);
        Assert.Equal((1, false), after);
    }

    /// <summary>
    /// Enter and Space run the primary part, which has the pressed pseudo-state while Space is down; F4, Alt+Down, and Down open the
    /// popup with its first node focused; the keys with another modifier are not the button's.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A focused split button whose primary part counts its runs.
    ///
    /// Steps:
    /// - Down of Enter; down of Space, read the primary part's pressed state; up of Space. F4, read, Esc; Alt+Down, read, Esc; Down,
    ///   read, Esc. Shift+Enter; Control+Down.
    ///
    /// Expected:
    /// - Two runs, pressed while Space was down; open with "first" focused three times, closed with the button focused after each
    ///   Esc; Shift+Enter and Control+Down are not handled.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Keys_RunThePrimaryPart_OrOpenThePopup()
    {
        await using Scene scene = await Scene.StartAsync(toggle: false);
        HeadlessApp app = scene.App;
        Assert.True(app.Focus(scene.Button));
        var seen = new List<string>();

        _ = app.Keyboard.Down(Key.Enter);
        _ = app.Keyboard.Down(Key.Space);
        bool pressed = (app.Tree.Nodes.GetRef(scene.Primary).Pseudo & PseudoState.Pressed) != 0;
        _ = app.Keyboard.Up(Key.Space);
        _ = app.PumpAndSettle();
        foreach (
            (Key key, KeyModifiers modifiers) in new[] { (Key.F4, KeyModifiers.None), (Key.Down, KeyModifiers.Alt), (Key.Down, KeyModifiers.None) }
        )
        {
            _ = app.Keyboard.Press(key, modifiers);
            _ = app.PumpAndSettle();
            seen.Add(scene.State());
            _ = app.Keyboard.Press(Key.Escape);
            _ = app.PumpAndSettle();
            seen.Add(scene.State());
        }

        bool shiftEnter = app.Keyboard.Down(Key.Enter, KeyModifiers.Shift);
        bool controlDown = app.Keyboard.Press(Key.Down, KeyModifiers.Control);
        _ = app.PumpAndSettle();

        Assert.Equal(2, scene.Runs);
        Assert.True(pressed);
        Assert.Equal(["open first", "closed button", "open first", "closed button", "open first", "closed button"], seen);
        Assert.False(shiftEnter);
        Assert.False(controlDown);
        Assert.Equal("closed button", scene.State());
    }

    /// <summary>
    /// On a split button whose popup a press on the part that opens has opened, F4, Alt+Down, and Down move the focus into the popup.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A focused split button, closed.
    ///
    /// Steps:
    /// - For F4, Alt+Down, and Down: click the part that opens; read; press the key; read; Esc.
    ///
    /// Expected:
    /// - Each time, open with the button focused, then open with "first" focused.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task OpenKeys_OnAnOpenPopup_MoveTheFocusIntoIt()
    {
        await using Scene scene = await Scene.StartAsync(toggle: false);
        HeadlessApp app = scene.App;
        Assert.True(app.Focus(scene.Button));
        var seen = new List<string>();

        foreach (
            (Key key, KeyModifiers modifiers) in new[] { (Key.F4, KeyModifiers.None), (Key.Down, KeyModifiers.Alt), (Key.Down, KeyModifiers.None) }
        )
        {
            app.Pointer.Click(115, 15);
            _ = app.PumpAndSettle();
            seen.Add(scene.State());
            _ = app.Keyboard.Press(key, modifiers);
            _ = app.PumpAndSettle();
            seen.Add(scene.State());
            _ = app.Keyboard.Press(Key.Escape);
            _ = app.PumpAndSettle();
        }

        Assert.Equal(["open button", "open first", "open button", "open first", "open button", "open first"], seen);
    }

    /// <summary>
    /// The toggle split button's primary part turns the value from assistive technology (a click with no count, as its Toggle and
    /// Invoke make), and the down of Space puts the pressed state on the primary part, not on the button.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A focused toggle split button, not checked.
    ///
    /// Steps:
    /// - Click the primary part from assistive technology; read the value; again; read. Down of Space; read the pressed states of the
    ///   button and the primary part; up of Space; read the value.
    ///
    /// Expected:
    /// - True, then false; the primary part pressed and the button not; true after the up.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ToggleSplitButton_AssistiveTechnologyAndSpace_TurnTheValueOnThePrimaryPart()
    {
        await using Scene scene = await Scene.StartAsync(toggle: true);
        HeadlessApp app = scene.App;
        Assert.True(app.Focus(scene.Button));
        var values = new List<bool>();

        app.Input.ClickFromKey(scene.Primary, app.Time.Elapsed);
        _ = app.PumpAndSettle();
        values.Add(scene.IsChecked.Peek());
        app.Input.ClickFromKey(scene.Primary, app.Time.Elapsed);
        _ = app.PumpAndSettle();
        values.Add(scene.IsChecked.Peek());
        _ = app.Keyboard.Down(Key.Space);
        bool primaryPressed = (app.Tree.Nodes.GetRef(scene.Primary).Pseudo & PseudoState.Pressed) != 0;
        bool buttonPressed = (app.Tree.Nodes.GetRef(scene.Button.Node).Pseudo & PseudoState.Pressed) != 0;
        _ = app.Keyboard.Up(Key.Space);
        _ = app.PumpAndSettle();
        values.Add(scene.IsChecked.Peek());

        Assert.Equal([true, false, true], values);
        Assert.True(primaryPressed);
        Assert.False(buttonPressed);
    }

    /// <summary>
    /// A press on the button while the popup closes with its motion opens it again.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A split button whose popup fades in and out over 100 ms.
    ///
    /// Steps:
    /// - Click the part that opens; settle. Click it again (the popup starts to close); pump 30 ms; read. Click it again; settle; read.
    /// - Then focus the button, press F4 (open with "first" focused), Esc; write true to the signal; read; Esc.
    /// - Press F4 and, before a frame, write false to the signal; settle; write true; settle; read.
    ///
    /// Expected:
    /// - Closing (the signal false, the popup still shown); then open, the signal true. After the key's open and its close, the
    ///   app's open leaves the focus on the button; after a key's open that the app closed before it came to a frame, too.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task PressWhileClosing_OpensAgain_AndAnAppOpenAfterAKeyOpenMovesNoFocus()
    {
        await using Scene scene = await Scene.StartAsync(
            toggle: false,
            new PopupOptions { Motion = ShowMotion.Fade(TimeSpan.FromMilliseconds(100)) }
        );
        HeadlessApp app = scene.App;

        app.Pointer.Click(115, 15);
        _ = app.PumpAndSettle();
        app.Pointer.Click(115, 15);
        app.Pump(TimeSpan.FromMilliseconds(30));
        (bool Open, int Popups) closing = (scene.IsOpen.Peek(), app.Popups.Count);
        app.Pointer.Click(115, 15);
        _ = app.PumpAndSettle();
        (bool Open, int Popups) again = (scene.IsOpen.Peek(), app.Popups.Count);
        _ = app.Keyboard.Press(Key.Escape);
        _ = app.PumpAndSettle();
        Assert.True(app.Focus(scene.Button));
        _ = app.Keyboard.Press(Key.F4);
        _ = app.PumpAndSettle();
        string byKey = scene.State();
        _ = app.Keyboard.Press(Key.Escape);
        _ = app.PumpAndSettle();
        scene.IsOpen.Set(true);
        _ = app.PumpAndSettle();
        string byApp = scene.State();
        _ = app.Keyboard.Press(Key.Escape);
        _ = app.PumpAndSettle();
        Assert.True(app.Focus(scene.Button));
        _ = app.Keyboard.Press(Key.F4);
        scene.IsOpen.Set(false);
        _ = app.PumpAndSettle();
        scene.IsOpen.Set(true);
        _ = app.PumpAndSettle();

        Assert.Equal((false, 1), closing);
        Assert.Equal((true, 1), again);
        Assert.Equal("open first", byKey);
        Assert.Equal("open button", byApp);
        Assert.Equal("open button", scene.State());
    }

    /// <summary>
    /// Tab stops at the split button once: the primary part and the part that opens take no stop of their own.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A split button, and a focusable box after it.
    ///
    /// Steps:
    /// - Press Tab; read the focus; press Tab; read the focus.
    ///
    /// Expected:
    /// - The button, then the box after.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Tab_StopsAtTheButtonOnce()
    {
        await using Scene scene = await Scene.StartAsync(toggle: false);
        HeadlessApp app = scene.App;

        _ = app.Keyboard.Press(Key.Tab);
        NodeHandle first = app.Tree.MainWindow.Focus.Focused;
        _ = app.Keyboard.Press(Key.Tab);
        NodeHandle second = app.Tree.MainWindow.Focus.Focused;
        _ = app.PumpAndSettle();

        Assert.Equal(scene.Button.Node, first);
        Assert.Equal(scene.After.Node, second);
    }

    /// <summary>
    /// Assistive technology reads a button that opens and closes, with one child, the primary part: a button it can invoke; the part
    /// that opens is left out. The button's Expand opens the popup.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A split button, closed.
    ///
    /// Steps:
    /// - Read the button and its primary part; Expand the button from assistive technology; read.
    ///
    /// Expected:
    /// - The button: a button, closed, one child, not invocable. The primary part: a button that can be invoked, with no open state.
    ///   The part that opens has no node. After the Expand: open.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Accessibility_IsAButtonThatOpens_AroundThePrimaryButton()
    {
        await using Scene scene = await Scene.StartAsync(toggle: false);
        HeadlessApp app = scene.App;

        AccessibilityNodeInfo button = app.AccessibilityOf(scene.Button);
        AccessibilityTree tree = app.Tree.MainWindow.Accessibility;
        AccessibilityNode node = tree.Find(scene.Button.Node)!;
        AccessibilityNode primary = tree.Find(scene.Primary)!;
        AccessibilityNode? opener = tree.Find(scene.Opener);
        tree.SetExpanded(node, open: true);
        _ = app.PumpAndSettle();

        Assert.Equal((SemanticsRole.Button, false, 1), (button.Role, button.IsExpanded, button.ChildCount));
        Assert.Same(node, primary.Parent);
        Assert.Equal(SemanticsRole.Button, primary.Role);
        Assert.Equal(AccessibilityStates.Clickable, primary.States & (AccessibilityStates.Clickable | AccessibilityStates.Expandable));
        Assert.Equal(AccessibilityStates.Expandable, node.States & (AccessibilityStates.Clickable | AccessibilityStates.Expandable));
        Assert.Null(opener);
        Assert.True(app.AccessibilityOf(scene.Button).IsExpanded);
    }

    /// <summary>
    /// The toggle split button's primary part turns its value from a press, Enter, and Space: the button and both its parts have the
    /// checked pseudo-state while it is true, and assistive technology reads the primary part as a button that can be checked; a
    /// value the app writes moves them too; the part that opens does not turn it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A toggle split button at false.
    ///
    /// Steps:
    /// - Read; click (50, 15); read; focus the button, down of Enter; read; down and up of Space; read. Click (115, 15), Esc; read.
    ///   Write false; read.
    ///
    /// Expected:
    /// - false; true; false; true; true; false. The checked state of the three nodes and the primary part's Checked follow the value;
    ///   the primary part is Checkable throughout.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ToggleSplitButton_PrimaryPart_TurnsTheValue()
    {
        await using Scene scene = await Scene.StartAsync(toggle: true);
        HeadlessApp app = scene.App;
        var seen = new List<string>();
        void Read()
        {
            bool all = Checked(app, scene.Button.Node) && Checked(app, scene.Primary) && Checked(app, scene.Opener);
            bool none = !Checked(app, scene.Button.Node) && !Checked(app, scene.Primary) && !Checked(app, scene.Opener);
            string states = app.Tree.MainWindow.Accessibility.Find(scene.Primary)!.States switch
            {
                var s when (s & AccessibilityStates.Checked) != 0 => "checked",
                var s when (s & AccessibilityStates.Checkable) != 0 => "checkable",
                _ => "none",
            };
            seen.Add($"{scene.IsChecked.Peek()} {(all ? "all" : none ? "none" : "mixed")} {states}");
        }

        _ = app.AccessibilityOf(scene.Button);
        Read();
        app.Pointer.Click(50, 15);
        _ = app.PumpAndSettle();
        Read();
        _ = app.Focus(scene.Button);
        _ = app.Keyboard.Down(Key.Enter);
        _ = app.PumpAndSettle();
        Read();
        _ = app.Keyboard.Press(Key.Space);
        _ = app.PumpAndSettle();
        Read();
        app.Pointer.Click(115, 15);
        _ = app.PumpAndSettle();
        _ = app.Keyboard.Press(Key.Escape);
        _ = app.PumpAndSettle();
        Read();
        scene.IsChecked.Set(false);
        _ = app.PumpAndSettle();
        Read();

        Assert.Equal(
            ["False none checkable", "True all checked", "False none checkable", "True all checked", "True all checked", "False none checkable"],
            seen
        );
    }

    /// <summary>
    /// The toggle split button's node that takes the focus carries the toggle state and follows the value, so that a screen reader
    /// reads its change (design §13.1, "The a11y of SplitButton and ToggleSplitButton"; WinUI's ToggleSplitButtonAutomationPeer, Issue
    /// #1450), and assistive technology's Toggle on that node turns the value once; the keys and a press on the primary part turn it
    /// once too.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A toggle split button at false, focused, with a padding of 4 around its parts, so that (2, 15) is on the button and on
    ///   neither part.
    ///
    /// Steps:
    /// - Read the button's accessibility states. Press Space; read. Click the button itself from assistive technology (a click with
    ///   no count on its node); read. Click (50, 15); read. Click (2, 15); read. Click the primary part from assistive technology;
    ///   read. Write true to the value; read. Press F4; read.
    ///
    /// Expected:
    /// - The value and the button's states: false, checkable and clickable; true, checked; false, checkable; true, checked; true,
    ///   checked (the pointer's click on the button's own box turns nothing); false, checkable; true, checked; true, checked and
    ///   expanded. The button is clickable and expandable throughout.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ToggleSplitButton_FocusedButton_CarriesTheToggleStateAndTakesToggle()
    {
        await using Scene scene = await Scene.StartAsync(toggle: true, padding: 4);
        HeadlessApp app = scene.App;
        Assert.True(app.Focus(scene.Button));
        _ = app.AccessibilityOf(scene.Button);
        var seen = new List<string>();
        void Read()
        {
            _ = app.PumpAndSettle();
            seen.Add($"{scene.IsChecked.Peek()} {StatesOf(app, scene.Button.Node)}");
        }

        Read();
        _ = app.Keyboard.Press(Key.Space);
        Read();
        app.Input.ClickFromKey(scene.Button.Node, app.Time.Elapsed);
        Read();
        app.Pointer.Click(50, 15);
        Read();
        app.Pointer.Click(2, 15);
        Read();
        app.Input.ClickFromKey(scene.Primary, app.Time.Elapsed);
        Read();
        scene.IsChecked.Set(true);
        Read();
        _ = app.Keyboard.Press(Key.F4);
        Read();

        Assert.Equal(
            [
                "False checkable clickable expandable",
                "True checked clickable expandable",
                "False checkable clickable expandable",
                "True checked clickable expandable",
                "True checked clickable expandable",
                "False checkable clickable expandable",
                "True checked clickable expandable",
                "True checked clickable expanded",
            ],
            seen
        );
    }

    /// <summary>
    /// A split button's node that takes the focus is neither checkable nor clickable: only the toggle split button's carries a toggle
    /// state (design §13.1, "The a11y of SplitButton and ToggleSplitButton").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A split button, closed.
    ///
    /// Steps:
    /// - Read the button's accessibility states; click the button itself from assistive technology; read them and the primary part's
    ///   runs.
    ///
    /// Expected:
    /// - Expandable, not checkable, not clickable, both times; no run.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task SplitButton_FocusedButton_CarriesNoToggleState()
    {
        await using Scene scene = await Scene.StartAsync(toggle: false);
        HeadlessApp app = scene.App;
        _ = app.AccessibilityOf(scene.Button);
        string before = StatesOf(app, scene.Button.Node);
        app.Input.ClickFromKey(scene.Button.Node, app.Time.Elapsed);
        _ = app.PumpAndSettle();

        Assert.Equal(("none expandable", "none expandable", 0), (before, StatesOf(app, scene.Button.Node), scene.Runs));
    }

    /// <summary>
    /// The split buttons refuse null arguments (design §13.1, question 24).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - None.
    ///
    /// Steps:
    /// - In an app's root function, make split buttons and toggle split buttons with a null action, signal, popup, or label.
    ///
    /// Expected:
    /// - <see cref="ArgumentNullException"/> each time.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task SplitButtons_NullArguments_Throw()
    {
        var value = Signal.Create(false);
        Func<Element>[] parts =
        [
            () => SplitButton(Box(), null!, value, Box),
            () => SplitButton(Box(), () => { }, null!, Box),
            () => SplitButton(Box(), () => { }, value, null!),
            () => SplitButton((string)null!, () => { }, value, Box),
            () => ToggleSplitButton(Box(), null!, value, Box),
            () => ToggleSplitButton(Box(), value, null!, Box),
            () => ToggleSplitButton(Box(), value, value, null!),
            () => ToggleSplitButton((string)null!, value, value, Box),
        ];
        int thrown = 0;

        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
        {
            foreach (Func<Element> part in parts)
            {
                try
                {
                    _ = part();
                }
                catch (ArgumentNullException)
                {
                    thrown++;
                }
            }

            return Box();
        });

        Assert.Equal(parts.Length, thrown);
    }

    /// <summary>
    /// An arrow that has a parent throws before the primary part is made: the content passed stays free for the app to use.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - In an app's root function, an arrow put in a box, and a free content.
    ///
    /// Steps:
    /// - Make a split button and a toggle split button with them; catch the exception; read whether the content has a parent.
    ///
    /// Expected:
    /// - <see cref="ArgumentException"/> both times, and the content has no parent after each.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task SplitButtons_AnArrowWithAParent_ThrowsBeforeThePrimaryPart()
    {
        var value = Signal.Create(false);
        var seen = new List<(bool Threw, bool ContentFree)>();

        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
        {
            Func<Element, Element, Element>[] parts =
            [
                (content, arrow) => SplitButton(content, () => { }, value, Box, arrow: arrow),
                (content, arrow) => ToggleSplitButton(content, value, value, Box, arrow: arrow),
            ];
            foreach (Func<Element, Element, Element> part in parts)
            {
                Element content = Box();
                Element arrow = Box();
                _ = Box(arrow);
                bool threw = false;
                try
                {
                    _ = part(content, arrow);
                }
                catch (ArgumentException)
                {
                    threw = true;
                }

                seen.Add((threw, content.Tree!.Nodes.GetRef(content.Node).Parent == default));
            }

            return Box();
        });

        Assert.Equal([(true, true), (true, true)], seen);
    }

    private static bool Checked(HeadlessApp app, NodeHandle node) => (app.Tree.Nodes.GetRef(node).Pseudo & PseudoState.Checked) != 0;

    // A node's toggle, click, and expand states in the accessibility tree: "checked", "checkable", or "none"; then "clickable" when
    // it is; then "expanded", "expandable", or nothing.
    private static string StatesOf(HeadlessApp app, NodeHandle node)
    {
        AccessibilityStates s = app.Tree.MainWindow.Accessibility.Find(node)!.States;
        string toggle =
            (s & AccessibilityStates.Checked) != 0 ? "checked"
            : (s & AccessibilityStates.Checkable) != 0 ? "checkable"
            : "none";
        string click = (s & AccessibilityStates.Clickable) != 0 ? " clickable" : string.Empty;
        string expand =
            (s & AccessibilityStates.Expanded) != 0 ? " expanded"
            : (s & AccessibilityStates.Expandable) != 0 ? " expandable"
            : string.Empty;
        return toggle + click + expand;
    }

    private sealed class Scene : IAsyncDisposable
    {
        private NodeHandle _first;
        private NodeHandle _last;

        public HeadlessApp App { get; private set; } = null!;

        public Signal<bool> IsOpen { get; } = Signal.Create(false);

        public Signal<bool> IsChecked { get; } = Signal.Create(false);

        public Element Button { get; private set; }

        public Element After { get; private set; }

        public NodeHandle Primary => App.Tree.Nodes.GetRef(Button.Node).FirstChild;

        public NodeHandle Opener => App.Tree.Nodes.GetRef(Primary).NextSibling;

        public int Runs { get; private set; }

        public static async Task<Scene> StartAsync(bool toggle, PopupOptions? options = null, float padding = 0)
        {
            var scene = new Scene();
            scene.App = await HeadlessApp.StartAsync(() =>
            {
                Element content = Box().Width(100).Height(30);
                Element arrow = Box().Width(30).Height(30);
                Element button = toggle
                    ? ToggleSplitButton(content, scene.IsChecked, scene.IsOpen, scene.Popup, options, arrow)
                    : SplitButton(content, () => scene.Runs++, scene.IsOpen, scene.Popup, options, arrow);
                button = padding > 0 ? button.Padding(padding) : button;
                scene.Button = button;
                scene.After = Box().Width(50).Height(20).Focusable();
                return Column(Row(button), scene.After);
            });
            _ = scene.App.PumpAndSettle();
            return scene;
        }

        // Whether the popup is open, and which of the button and the popup's two nodes has the focus.
        public string State()
        {
            NodeHandle focused = App.Tree.MainWindow.Focus.Focused;
            string at =
                focused == Button.Node ? "button"
                : focused == _first ? "first"
                : focused == _last ? "last"
                : "other";
            return $"{(App.Popups.Count > 0 ? "open" : "closed")} {at}";
        }

        public ValueTask DisposeAsync() => App.DisposeAsync();

        private Element Popup()
        {
            Element a = Box().Width(50).Height(20).Focusable();
            Element b = Box().Width(50).Height(20).Focusable();
            (_first, _last) = (a.Node, b.Node);
            return Column(a, b);
        }
    }
}
