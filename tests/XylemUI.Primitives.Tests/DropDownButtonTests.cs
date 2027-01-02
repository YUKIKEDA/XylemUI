using XylemUI.Testing;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;

namespace XylemUI.Primitives.Tests;

// The drop-down button (row B1, design §13.1, "The button group", "DropDownButton and SplitButton") in a headless window of
// 800 × 600. The button holds a box of 100 × 30 at the top left; its popup holds two focusable boxes of 50 × 20, "first" and "last".
public sealed class DropDownButtonTests
{
    /// <summary>
    /// A press opens the popup and leaves the focus on the button; a press on the button while the popup is open only closes it,
    /// and assistive technology reads the button closed, open, and closed.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A drop-down button, closed.
    ///
    /// Steps:
    /// - Read; click the button; read; click the button again; read.
    ///
    /// Expected:
    /// - A button, closed, no popup; then one popup, the signal true, the focus on the button, read open; then no popup, the signal
    ///   false, read closed.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Press_OpensThePopup_AndAPressWhileOpenOnlyClosesIt()
    {
        await using Scene scene = await Scene.StartAsync();
        HeadlessApp app = scene.App;
        var seen = new List<(int Popups, bool Open, bool? Expanded)>();
        void Read() => seen.Add((app.Popups.Count, scene.IsOpen.Peek(), app.AccessibilityOf(scene.Button).IsExpanded));

        Read();
        app.Pointer.Click(scene.Button);
        _ = app.PumpAndSettle();
        Read();
        bool focusStayed = app.Tree.MainWindow.Focus.Focused == scene.Button.Node;
        app.Pointer.Click(scene.Button);
        _ = app.PumpAndSettle();
        Read();

        Assert.Equal([(0, false, false), (1, true, true), (0, false, false)], seen);
        Assert.True(focusStayed);
        Assert.Equal(SemanticsRole.Button, app.AccessibilityOf(scene.Button).Role);
    }

    /// <summary>
    /// Enter and Space open the popup with its first node focused; Enter on the button while the popup is open closes it; Esc
    /// closes it and gives the focus back to the button; a key with a modifier is not the button's.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A focused drop-down button.
    ///
    /// Steps:
    /// - Down of Enter; read; Esc; read. Down of Space; read; up of Space; read. Esc. Click the button (open, the focus stays);
    ///   down of Enter; read. Down of Shift+Enter.
    ///
    /// Expected:
    /// - Open with "first" focused; closed with the button focused; still closed after the down of Space; open with "first" focused
    ///   after its up; closed after Enter on the open button; Shift+Enter is not handled.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task EnterAndSpace_OpenWithTheFirstNodeFocused()
    {
        await using Scene scene = await Scene.StartAsync();
        HeadlessApp app = scene.App;
        Assert.True(app.Focus(scene.Button));
        var seen = new List<string>();

        _ = app.Keyboard.Down(Key.Enter);
        _ = app.PumpAndSettle();
        seen.Add(scene.State());
        _ = app.Keyboard.Press(Key.Escape);
        _ = app.PumpAndSettle();
        seen.Add(scene.State());
        _ = app.Keyboard.Down(Key.Space);
        _ = app.PumpAndSettle();
        seen.Add(scene.State());
        _ = app.Keyboard.Up(Key.Space);
        _ = app.PumpAndSettle();
        seen.Add(scene.State());
        _ = app.Keyboard.Press(Key.Escape);
        _ = app.PumpAndSettle();
        app.Pointer.Click(scene.Button);
        _ = app.PumpAndSettle();
        _ = app.Keyboard.Down(Key.Enter);
        _ = app.PumpAndSettle();
        seen.Add(scene.State());
        bool shiftEnter = app.Keyboard.Down(Key.Enter, KeyModifiers.Shift);
        _ = app.PumpAndSettle();

        Assert.Equal(["open first", "closed button", "closed button", "open first", "closed button"], seen);
        Assert.False(shiftEnter);
    }

    /// <summary>
    /// Down opens the popup with its first node focused and Up with its last; on a button whose popup a press opened, Down moves
    /// the focus into it; a Down that the popup's content leaves goes on and opens nothing.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A focused drop-down button.
    ///
    /// Steps:
    /// - Down; read; Esc. Up; read; Esc. Click the button; read; Down; read. Down again, with "first" focused; read.
    ///
    /// Expected:
    /// - Open with "first"; open with "last"; open with the button focused, then "first"; the second Down is not handled and leaves
    ///   the popup open with "first" focused.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Arrows_OpenWithTheFirstOrTheLastNodeFocused()
    {
        await using Scene scene = await Scene.StartAsync();
        HeadlessApp app = scene.App;
        Assert.True(app.Focus(scene.Button));
        var seen = new List<string>();

        _ = app.Keyboard.Press(Key.Down);
        _ = app.PumpAndSettle();
        seen.Add(scene.State());
        _ = app.Keyboard.Press(Key.Escape);
        _ = app.Keyboard.Press(Key.Up);
        _ = app.PumpAndSettle();
        seen.Add(scene.State());
        _ = app.Keyboard.Press(Key.Escape);
        app.Pointer.Click(scene.Button);
        _ = app.PumpAndSettle();
        seen.Add(scene.State());
        _ = app.Keyboard.Press(Key.Down);
        _ = app.PumpAndSettle();
        seen.Add(scene.State());
        bool inside = app.Keyboard.Press(Key.Down);
        _ = app.PumpAndSettle();
        seen.Add(scene.State());

        Assert.Equal(["open first", "open last", "open button", "open first", "open first"], seen);
        Assert.False(inside);
    }

    /// <summary>
    /// A value the app writes opens and closes the popup and leaves the focus where it is; assistive technology's Expand and
    /// Collapse open and close it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A focused drop-down button.
    ///
    /// Steps:
    /// - Write true; read; write false; read. Expand from assistive technology; read; Collapse; read.
    ///
    /// Expected:
    /// - Open with the button focused; closed; open; closed.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task AppAndAssistiveTechnology_OpenAndClose_WithoutMovingTheFocus()
    {
        await using Scene scene = await Scene.StartAsync();
        HeadlessApp app = scene.App;
        Assert.True(app.Focus(scene.Button));
        var seen = new List<string>();

        scene.IsOpen.Set(true);
        _ = app.PumpAndSettle();
        seen.Add(scene.State());
        scene.IsOpen.Set(false);
        _ = app.PumpAndSettle();
        seen.Add(scene.State());
        _ = app.AccessibilityOf(scene.Button);
        app.Tree.MainWindow.Accessibility.SetExpanded(app.Tree.MainWindow.Accessibility.Find(scene.Button.Node)!, open: true);
        _ = app.PumpAndSettle();
        seen.Add(scene.State());
        app.Tree.MainWindow.Accessibility.SetExpanded(app.Tree.MainWindow.Accessibility.Find(scene.Button.Node)!, open: false);
        _ = app.PumpAndSettle();
        seen.Add(scene.State());

        Assert.Equal(["open button", "closed button", "open button", "closed button"], seen);
    }

    /// <summary>
    /// The drop-down button refuses null arguments (design §13.1, question 24).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - None.
    ///
    /// Steps:
    /// - In an app's root function, make drop-down buttons with a null signal, popup, or label.
    ///
    /// Expected:
    /// - <see cref="ArgumentNullException"/> each time.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task DropDownButton_NullArguments_Throw()
    {
        var open = Signal.Create(false);
        Func<Element>[] parts =
        [
            () => DropDownButton(Box(), null!, Box),
            () => DropDownButton(Box(), open, null!),
            () => DropDownButton((string)null!, open, Box),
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

    private sealed class Scene : IAsyncDisposable
    {
        private Scene(HeadlessApp app, Signal<bool> isOpen, Element button, Func<NodeHandle> first, Func<NodeHandle> last) =>
            (App, IsOpen, Button, First, Last) = (app, isOpen, button, first, last);

        public HeadlessApp App { get; }

        public Signal<bool> IsOpen { get; }

        public Element Button { get; }

        private Func<NodeHandle> First { get; }

        private Func<NodeHandle> Last { get; }

        public static async Task<Scene> StartAsync()
        {
            var isOpen = Signal.Create(false);
            Element button = default;
            NodeHandle first = default;
            NodeHandle last = default;
            HeadlessApp app = await HeadlessApp.StartAsync(() => button = DropDownButton(Box().Width(100).Height(30), isOpen, () =>
                {
                    Element a = Box().Width(50).Height(20).Focusable();
                    Element b = Box().Width(50).Height(20).Focusable();
                    (first, last) = (a.Node, b.Node);
                    return Column(a, b);
                }));
            _ = app.PumpAndSettle();
            return new Scene(app, isOpen, button, () => first, () => last);
        }

        // Whether the popup is open, and which of the button and the popup's two nodes has the focus.
        public string State()
        {
            NodeHandle focused = App.Tree.MainWindow.Focus.Focused;
            string at =
                focused == Button.Node ? "button"
                : focused == First() ? "first"
                : focused == Last() ? "last"
                : "other";
            return $"{(App.Popups.Count > 0 ? "open" : "closed")} {at}";
        }

        public ValueTask DisposeAsync() => App.DisposeAsync();
    }
}
