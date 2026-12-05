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
        NodeHandle first = app.Tree.Focus.Focused;
        _ = app.Keyboard.Press(Key.Tab);
        NodeHandle second = app.Tree.Focus.Focused;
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
        AccessibilityTree tree = app.Tree.Accessibility;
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
            string states = app.Tree.Accessibility.Find(scene.Primary)!.States switch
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

    private static bool Checked(HeadlessApp app, NodeHandle node) => (app.Tree.Nodes.GetRef(node).Pseudo & PseudoState.Checked) != 0;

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

        public static async Task<Scene> StartAsync(bool toggle)
        {
            var scene = new Scene();
            scene.App = await HeadlessApp.StartAsync(() =>
            {
                Element content = Box().Width(100).Height(30);
                Element arrow = Box().Width(30).Height(30);
                Element button = toggle
                    ? ToggleSplitButton(content, scene.IsChecked, scene.IsOpen, scene.Popup, arrow: arrow)
                    : SplitButton(content, () => scene.Runs++, scene.IsOpen, scene.Popup, arrow: arrow);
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
            NodeHandle focused = App.Tree.Focus.Focused;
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
