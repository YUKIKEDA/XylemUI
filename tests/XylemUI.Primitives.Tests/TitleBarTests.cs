using XylemUI.Testing;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;

namespace XylemUI.Primitives.Tests;

// The headless title bar and its buttons (row TB1, design §13.1, "タイトルバー", and §6.0.2, "確かめ方" layer 5) in a headless window
// of 800 × 600 whose tree draws its title bar: the window's hit test of the bar, the buttons, and a part on the bar; the operations
// the buttons ask for; what assistive technology reads; the focus; and the window with the OS's title bar. The bar is a row 300 wide
// and 30 high: a box of 100 × 30 at its left, which the tests fill with what they need, and three buttons of 40 × 30 at x 180, 220,
// and 260, each holding a box of 10 × 10. The names are the primitives' English strings: the window has no other locale.
public sealed class TitleBarTests
{
    private static readonly HeadlessOptions Custom = new() { TitleBar = TitleBarKind.Custom };

    /// <summary>
    /// The window's hit test answers the bar's mark where nothing is operated, each button's mark over the button and its content,
    /// and the client area over a part of the bar that takes the focus.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The bar, with a focusable box of 60 × 30 in its left box.
    ///
    /// Steps:
    /// - Ask <see cref="HeadlessApp.WindowControlAt"/> at (80, 15), (150, 15), (200, 15) (the minimize button's content), (230, 5),
    ///   (275, 25), (30, 15), and (10, 50) below the bar.
    ///
    /// Expected:
    /// - Drag, Drag, Minimize, Maximize, Close, the client area, the client area.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task HitTest_AnswersTheBarTheButtonsAndAPartOnTheBar()
    {
        await using HeadlessApp app = await HeadlessApp.StartAsync(() => Bar(Box().Width(60).Height(30).Focusable()), Custom);
        _ = app.PumpAndSettle();

        WindowControlArea?[] answers =
        [
            app.WindowControlAt(80, 15),
            app.WindowControlAt(150, 15),
            app.WindowControlAt(200, 15),
            app.WindowControlAt(230, 5),
            app.WindowControlAt(275, 25),
            app.WindowControlAt(30, 15),
            app.WindowControlAt(10, 50),
        ];

        WindowControlArea?[] expected =
        [
            WindowControlArea.Drag,
            WindowControlArea.Drag,
            WindowControlArea.Minimize,
            WindowControlArea.Maximize,
            WindowControlArea.Close,
            null,
            null,
        ];
        Assert.Equal(expected, answers);
    }

    /// <summary>
    /// A left click on each button asks the window for its operation; another button's click asks for nothing; assistive
    /// technology's invoke, which clicks a node that takes clicks, asks as the left click does.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The bar. Its window keeps open when it is asked to close.
    ///
    /// Steps:
    /// - Click the right and the middle button on each button and read the counts. Left-click the minimize, the maximize, and the
    ///   close button. Then click each button as assistive technology's invoke does (the window input's click from a key, which
    ///   the Windows host calls for an invoke of a node that is clickable to assistive technology).
    ///
    /// Expected:
    /// - No request after the right and middle clicks. One minimize, one toggle of the maximized state (the window is then
    ///   maximized), and one close after the left clicks; each button is clickable to assistive technology; two of each after the
    ///   invokes, and the window is no longer maximized.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Click_AsksTheWindow_LeftButtonAndInvokeOnly()
    {
        Element[] buttons = [];
        await using HeadlessApp app = await HeadlessApp.StartAsync(() => Bar(Box(), made => buttons = made), Custom);
        KeepOpen(app);
        _ = app.PumpAndSettle();

        foreach (Element button in buttons)
        {
            app.Pointer.Click(button, PointerButton.Right);
            app.Pointer.Click(button, PointerButton.Middle);
        }

        int afterOthers = app.MinimizeRequests + app.ToggleMaximizeRequests + app.CloseRequests;
        foreach (Element button in buttons)
        {
            app.Pointer.Click(button);
        }

        _ = app.PumpAndSettle();
        (int, int, int, bool) afterClicks = (app.MinimizeRequests, app.ToggleMaximizeRequests, app.CloseRequests, app.IsMaximized);
        _ = app.AccessibilityTree();
        bool[] clickable = [.. buttons.Select(button => IsClickable(app, button))];
        foreach (Element button in buttons)
        {
            app.Input.ClickFromKey(button.Node, TimeSpan.Zero);
        }

        _ = app.PumpAndSettle();

        Assert.Equal(0, afterOthers);
        Assert.Equal((1, 1, 1, true), afterClicks);
        Assert.Equal([true, true, true], clickable);
        Assert.Equal((2, 2, 2, false), (app.MinimizeRequests, app.ToggleMaximizeRequests, app.CloseRequests, app.IsMaximized));
    }

    /// <summary>
    /// Assistive technology reads the bar as a title bar named with the window's title, and the buttons as buttons named from the
    /// primitives' strings; the maximize button is named Restore while the window is maximized, and Maximize again after.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The bar.
    ///
    /// Steps:
    /// - Read the bar's and each button's role and name. SetMaximized(true), pump, and read the maximize button; SetMaximized(false),
    ///   pump, and read it again.
    ///
    /// Expected:
    /// - TitleBar "XylemUI"; Button "Minimize", "Maximize", "Close"; "Restore" while maximized, "Maximize" after. The title bar
    ///   holds the three buttons.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Accessibility_NamesTheBarAndTheButtons_AndRestoreWhileMaximized()
    {
        Element bar = default;
        Element[] buttons = [];
        await using HeadlessApp app = await HeadlessApp.StartAsync(() => bar = Bar(Box(), made => buttons = made), Custom);
        _ = app.PumpAndSettle();

        AccessibilityNodeInfo barInfo = app.AccessibilityOf(bar);
        (SemanticsRole, string?)[] names = [.. buttons.Select(button => app.AccessibilityOf(button)).Select(info => (info.Role, info.Name))];
        app.SetMaximized(true);
        _ = app.PumpAndSettle();
        string? maximized = app.AccessibilityOf(buttons[1]).Name;
        app.SetMaximized(false);
        _ = app.PumpAndSettle();
        string? restored = app.AccessibilityOf(buttons[1]).Name;

        Assert.Equal((SemanticsRole.TitleBar, "XylemUI"), (barInfo.Role, barInfo.Name));
        Assert.Equal(3, barInfo.ChildCount);
        (SemanticsRole, string?)[] expected =
        [
            (SemanticsRole.Button, "Minimize"),
            (SemanticsRole.Button, "Maximize"),
            (SemanticsRole.Button, "Close"),
        ];
        Assert.Equal(expected, names);
        Assert.Equal("Restore", maximized);
        Assert.Equal("Maximize", restored);
    }

    /// <summary>
    /// The maximize button is disabled while the user cannot change the window's size, also for assistive technology, and follows the
    /// limits while the window is open; one that is maximized at that moment can still be restored.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The bar, in a window with no size limits.
    ///
    /// Steps:
    /// - After each of these, pump, click the maximize button, pump, and read whether the button is disabled before the click, and the
    ///   requests and the maximized state after it: no change; limits of 800 × 600 for both sizes; none again; the limits again, now
    ///   maximized; a second click.
    ///
    /// Expected:
    /// - Enabled, and the click maximizes; then, restored by the test, disabled, and the click asks for nothing; enabled, and it
    ///   maximizes; enabled, and it restores; disabled, and nothing.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task MaximizeButton_IsDisabled_WhileTheSizeIsFixed()
    {
        Element[] buttons = [];
        await using HeadlessApp app = await HeadlessApp.StartAsync(() => Bar(Box(), made => buttons = made), Custom);
        var log = new List<(bool Disabled, int Requests, bool Maximized)>();
        void Click()
        {
            _ = app.PumpAndSettle();
            bool disabled = app.AccessibilityOf(buttons[1]).IsDisabled;
            app.Pointer.Click(230, 15);
            _ = app.PumpAndSettle();
            log.Add((disabled, app.ToggleMaximizeRequests, app.IsMaximized));
        }

        WindowHandle window = app.Windows[0].Handle!;
        var size = new WindowSizeLimits(800, 600, 800, 600);
        Click();
        app.SetMaximized(false);
        window.SetSizeLimits(size);
        Click();
        window.SetSizeLimits(default);
        Click();
        window.SetSizeLimits(size);
        Click();
        Click();

        Assert.Equal([(false, 1, true), (true, 1, false), (false, 2, true), (false, 3, false), (true, 3, false)], log);
    }

    /// <summary>
    /// The buttons take no focus from Tab or from a press, and a press on one leaves the focus where it was.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The bar, with a focusable box of 60 × 30 in its left box, held by a focusable box, so that a press that took the focus would
    ///   give it to the holder; below the holder a second focusable box. Its window keeps open when it is asked to close.
    ///
    /// Steps:
    /// - Focus the bar's box; press Tab three times, reading the focus after each; focus the bar's box again and click each button.
    ///
    /// Expected:
    /// - Tab goes from the bar's box to the box below, to the holder, and to the bar's box, never to a button; the buttons are not
    ///   focusable to assistive technology; after the clicks the bar's box still has the focus.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Focus_TabPassesTheButtons_AndAPressKeepsTheFocus()
    {
        Element holder = default;
        Element field = default;
        Element below = default;
        Element[] buttons = [];
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                Column(
                    holder = Box(Bar(field = Box().Width(60).Height(30).Focusable(), made => buttons = made)).Focusable(),
                    below = Box().Width(60).Height(30).Focusable()
                ),
            Custom
        );
        KeepOpen(app);
        _ = app.PumpAndSettle();
        _ = app.Focus(field);

        var focused = new List<Handle<UiNode>>();
        for (int i = 0; i < 3; i++)
        {
            _ = app.Keyboard.Press(Key.Tab);
            _ = app.PumpAndSettle();
            focused.Add(app.Tree.MainWindow.Focus.Focused);
        }

        bool[] focusable = [.. buttons.Select(button => app.AccessibilityOf(button).IsFocusable)];
        _ = app.Focus(field);
        foreach (Element button in buttons)
        {
            app.Pointer.Click(button);
        }

        _ = app.PumpAndSettle();

        Assert.Equal([below.Node, holder.Node, field.Node], focused);
        Assert.Equal([false, false, false], focusable);
        Assert.Equal(field.Node, app.Tree.MainWindow.Focus.Focused);
    }

    /// <summary>
    /// A button has the hovered pseudo-state while the pointer is over it and the pressed one while the left button is down on it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The bar. Its window keeps open when it is asked to close.
    ///
    /// Steps:
    /// - Move the pointer over the close button and read its pseudo-states; press the left button and read them; release, move the
    ///   pointer below the bar, and read them.
    ///
    /// Expected:
    /// - Hovered; hovered and pressed; neither.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Button_IsHoveredAndPressed_AsABoxThatTakesClicks()
    {
        Element[] buttons = [];
        await using HeadlessApp app = await HeadlessApp.StartAsync(() => Bar(Box(), made => buttons = made), Custom);
        KeepOpen(app);
        _ = app.PumpAndSettle();
        PseudoState Read() => app.Tree.Nodes.GetRef(buttons[2].Node).Pseudo & (PseudoState.Hovered | PseudoState.Pressed);

        app.Pointer.Move(270, 15);
        PseudoState hovered = Read();
        app.Pointer.Down();
        PseudoState pressed = Read();
        app.Pointer.Up();
        app.Pointer.Move(10, 100);
        _ = app.PumpAndSettle();

        Assert.Equal(PseudoState.Hovered, hovered);
        Assert.Equal(PseudoState.Hovered | PseudoState.Pressed, pressed);
        Assert.Equal(PseudoState.None, Read());
    }

    /// <summary>
    /// In a window with the OS's title bar the buttons take no room, are not hit, and are left out of the accessibility tree, while
    /// the bar is still a title bar that holds its content.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The bar in a window with the default <see cref="TitleBarKind.System"/>; the bar is a row, so a button that took room would
    ///   move the ones after it.
    ///
    /// Steps:
    /// - Read each button's layout rectangle and whether the accessibility tree has it; click where the buttons would be; read the
    ///   bar's role and its children to assistive technology, and its rectangle.
    ///
    /// Expected:
    /// - Each rectangle is empty, none is in the accessibility tree, and the clicks ask for nothing. The bar is a title bar
    ///   "XylemUI" with no child to assistive technology, 300 × 30.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task SystemTitleBar_ButtonsTakeNoRoom_NoInput_AndNoAccessibility()
    {
        Element bar = default;
        Element[] buttons = [];
        await using HeadlessApp app = await HeadlessApp.StartAsync(() => bar = Bar(Box(), made => buttons = made));
        _ = app.PumpAndSettle();

        Rect[] rects = [.. buttons.Select(button => app.Tree.Nodes.GetRef(button.Node).Layout.Rect)];
        bool[] read = [.. buttons.Select(button => app.FindByRole(SemanticsRole.Button).Any(found => found.Node == button.Node))];
        foreach (int x in new[] { 200, 240, 280 })
        {
            app.Pointer.Click(x, 15);
        }

        _ = app.PumpAndSettle();
        AccessibilityNodeInfo barInfo = app.AccessibilityOf(bar);

        Assert.All(rects, rect => Assert.True(rect.Width == 0 && rect.Height == 0));
        Assert.Equal([false, false, false], read);
        Assert.Equal(0, app.MinimizeRequests + app.ToggleMaximizeRequests + app.CloseRequests);
        Assert.Equal((SemanticsRole.TitleBar, "XylemUI", 0), (barInfo.Role, barInfo.Name, barInfo.ChildCount));
        Rect barRect = app.Tree.Nodes.GetRef(bar.Node).Layout.Rect;
        Assert.Equal((300f, 30f), (barRect.Width, barRect.Height));
    }

    /// <summary>
    /// A button refuses Drag and values outside the enum before it makes any node.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A window whose root makes a box and tries each refused value, counting the window's nodes before and after.
    ///
    /// Steps:
    /// - Call TitleBarButton with Drag, 0, and 5, catching each exception.
    ///
    /// Expected:
    /// - Three <see cref="ArgumentOutOfRangeException"/>s whose parameter is "area"; the count of nodes did not change.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task TitleBarButton_RefusesDragAndOutOfRange_BeforeMakingANode()
    {
        var thrown = new List<string?>();
        int before = 0;
        int after = 0;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
            {
                Element root = Box();
                Element content = Box();
                before = root.Tree!.Nodes.Count;
                foreach (WindowControlArea area in new WindowControlArea[] { WindowControlArea.Drag, 0, (WindowControlArea)5 })
                {
                    try
                    {
                        _ = TitleBarButton(area, content);
                    }
                    catch (ArgumentOutOfRangeException exception)
                    {
                        thrown.Add(exception.ParamName);
                    }
                }

                after = root.Tree!.Nodes.Count;
                return root;
            },
            Custom
        );

        Assert.Equal(["area", "area", "area"], thrown);
        Assert.Equal(before, after);
    }

    /// <summary>
    /// A hovered frame over the buttons allocates nothing: the pointer moving among the bar's buttons, whose hovered and pressed
    /// looks change, and the frames that draw them.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The bar, whose buttons lay a background over their look while hovered; warmed up with the iterations.
    ///
    /// Steps:
    /// - 1,000 iterations in the windows of <c>PerformanceAssert.DoesNotAllocate</c>: move the pointer to the button the
    ///   iteration's number picks, or off the bar, and settle.
    ///
    /// Expected:
    /// - No allocation.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task SteadyState_HoverAmongTheButtons_AllocatesNothing()
    {
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                Bar(Box(), made => Array.ForEach(made, button => button.Hovered(new PaintStyle { Background = new Paint(Color.FromRgb(0x808080)) }))),
            Custom
        );
        _ = app.PumpAndSettle();

        void Step(int i)
        {
            int index = ((i % 4) + 4) % 4;
            app.Pointer.Move(index == 3 ? 100 : 200 + (index * 40), 15);
            _ = app.PumpAndSettle();
        }

        for (int i = 0; i < 100; i++)
        {
            Step(i);
        }

        _ = PerformanceAssert.DoesNotAllocate(1_000, Step);
    }

    // The bar: a box of 300 × 30 around a row of the same size that holds a box of 100 × 30 with the content, and the minimize, maximize, and close buttons of
    // 40 × 30 at x 180, 220, and 260, each holding a box of 10 × 10 in its middle.
    private static Element Bar(Element content, Action<Element[]>? made = null)
    {
        Element[] buttons = [Button(WindowControlArea.Minimize), Button(WindowControlArea.Maximize), Button(WindowControlArea.Close)];
        made?.Invoke(buttons);
        Element left = Row(content).Width(100).Height(30);
        return TitleBar(Row(left, Box().Width(80).Height(30), buttons[0], buttons[1], buttons[2]).Width(300).Height(30)).Width(300).Height(30);
    }

    private static Element Button(WindowControlArea area) => TitleBarButton(area, Box().Width(10).Height(10)).Width(40).Height(30).Padding(15, 10);

    // The close button closes the window, unless a handler cancels.
    private static void KeepOpen(HeadlessApp app) => app.Windows[0].Handle!.Closing += (_, question) => question.Cancel = true;

    private static bool IsClickable(HeadlessApp app, Element element) =>
        (app.Tree.MainWindow.Accessibility.Find(element.Node)!.States & AccessibilityStates.Clickable) != 0;
}
