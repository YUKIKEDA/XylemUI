using XylemUI.Testing;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;

namespace XylemUI.Primitives.Tests;

// The command bar (row B8, design §13.1, "The menu and toolbar group", "CommandBar") in a headless window of 800 × 600: the items it
// hides and the "More" menu that shows them, the separators, the arrows and Tab, the items that name actions, the toggles, and
// what assistive technology reads. A focusable "editor" box of 60 × 20 comes before the bar, which lies in a box whose width the
// test sets, and another focusable box, "other", after it. The looks are boxes, so that no test needs text: a bar item 50 × 20, a separator 10 × 20, the "More" button 30 × 20,
// a menu item 200 × 30.
public sealed class CommandBarTests
{
    /// <summary>
    /// The primary items that do not fit are hidden in the bar, the lowest priority first, and shown in the "More" menu in the bar's
    /// order, then a line and the secondary items; the "More" button shows while the menu has an item.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Five buttons "a" to "e", "b" of priority -1; one secondary button "s". The bar 200 wide.
    ///
    /// Steps:
    /// - Read which bar items are hidden. Click "More", settle, and read which menu items show. Close it, make the bar 320 wide,
    ///   open the menu again, and read the same. Make a bar of the same items with no secondary item, 320 wide.
    ///
    /// Expected:
    /// - At 200: "b" and "e" hidden (priority, then the end); the menu shows "b", "e", the line, and "s". At 320: nothing hidden;
    ///   the menu shows "s" alone, with no line. With no secondary item at 320 the "More" button is hidden.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Overflow_ShowsTheHiddenItemsInTheMenu_ThenTheSecondaryOnes()
    {
        CommandBarItem[] primary = [.. Buttons("abcde")];
        primary[1] = primary[1] with { OverflowPriority = -1 };
        await using Scene scene = await Scene.StartAsync(primary, [Button("s")], width: 200);

        string hiddenAt200 = scene.HiddenInBar();
        string menuAt200 = await scene.MenuShown();
        scene.Width.Set(320);
        _ = scene.App.PumpAndSettle();
        string hiddenAt320 = scene.HiddenInBar();
        string menuAt320 = await scene.MenuShown();
        bool moreShown = !scene.App.Tree.Nodes.GetRef(scene.More.Node).HidesSubtree;

        await using Scene plain = await Scene.StartAsync([.. Buttons("abcde")], [], width: 320);
        bool plainMore = plain.App.Tree.Nodes.GetRef(plain.More.Node).HidesSubtree;

        Assert.Equal(("be", "be|s", string.Empty, "s", true, true), (hiddenAt200, menuAt200, hiddenAt320, menuAt320, moreShown, plainMore));
    }

    /// <summary>
    /// A separator shows only between two items shown: in the bar it hides with the item after it, and in the menu it shows between
    /// two items the bar hides.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Items "a", a separator, "b", "c", a separator, "d" (the separators after index 0 and 2 of the buttons). The bar 300 wide,
    ///   then 140 wide.
    ///
    /// Steps:
    /// - At 300, read the hidden bar items; at 140, read them and open the menu.
    ///
    /// Expected:
    /// - At 300: nothing hidden. At 140: "a" and the first separator and "b" fit beside "More"; "c", the second separator, and "d"
    ///   are hidden, and the menu shows "c", the separator, and "d".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Separators_ShowOnlyBetweenItemsShown()
    {
        CommandBarItem[] items = [Button("a"), new CommandBarSeparator(), Button("b"), Button("c"), new CommandBarSeparator(), Button("d")];
        await using Scene scene = await Scene.StartAsync(items, [], width: 300);
        string wide = scene.HiddenInBar();
        scene.Width.Set(140);
        _ = scene.App.PumpAndSettle();
        string narrow = scene.HiddenInBar();
        string menu = await scene.MenuShown();

        Assert.Equal((string.Empty, "c|d", "c|d"), (wide, narrow, menu));
    }

    /// <summary>
    /// Tab stops at the bar once, at the item focused last or the first enabled one; the arrows move between the buttons and the
    /// "More" button, past the disabled and the hidden ones, round the ends.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Buttons "a" to "e", "b" disabled; the bar 200 wide, so "d" and "e" are hidden. The editor focused.
    ///
    /// Steps:
    /// - Tab; Right three times; Left; Shift+Tab; Tab.
    ///
    /// Expected:
    /// - Tab reaches "a"; Right goes to "c", then "More", then "a" again; Left goes back to "More"; Shift+Tab leaves for the editor,
    ///   and Tab comes back to "More".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Keys_StopOnce_AndTheArrowsGoRound()
    {
        CommandBarItem[] primary = [.. Buttons("abcde")];
        primary[1] = ((CommandBarButton)primary[1]) with { Enabled = Signal.Create(false) };
        await using Scene scene = await Scene.StartAsync(primary, [], width: 200);
        _ = scene.App.Focus(scene.Editor);
        var seen = new List<string>();

        void Press(Key key, KeyModifiers modifiers = KeyModifiers.None)
        {
            _ = scene.App.Keyboard.Press(key, modifiers);
            _ = scene.App.PumpAndSettle();
            seen.Add(scene.FocusedName());
        }

        Press(Key.Tab);
        Press(Key.Right);
        Press(Key.Right);
        Press(Key.Right);
        Press(Key.Left);
        Press(Key.Tab, KeyModifiers.Shift);
        Press(Key.Tab);

        Assert.Equal(["a", "c", "More", "a", "More", "editor", "More"], seen);
    }

    /// <summary>
    /// An item that names an action is enabled while the node the focus was on handles it, a press keeps the focus there and
    /// dispatches it there, and Enter on the item, after the focus came to the bar, dispatches it at the node it came from.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A button "a" of an action the editor handles, counting; a second focusable box "other" that does not. The bar 300 wide.
    ///
    /// Steps:
    /// - Focus "other", read whether "a" is disabled. Focus the editor, read; click "a"; read the focus and the count. Tab to "a"
    ///   and press Enter; read the count.
    ///
    /// Expected:
    /// - Disabled from "other", enabled from the editor; the click leaves the focus on the editor and counts 1; Enter counts 2.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ActionItem_ReadsAndDispatchesWhereTheFocusCameFrom()
    {
        int count = 0;
        await using Scene scene = await Scene.StartAsync([new CommandBarButton(new Ping(), () => "a")], [], width: 300, editorAction: () => count++);
        _ = scene.App.Focus(scene.Other);
        _ = scene.App.PumpAndSettle();
        bool disabledFromOther = scene.IsDisabled(scene.Items[0]);
        _ = scene.App.Focus(scene.Editor);
        _ = scene.App.PumpAndSettle();
        bool disabledFromEditor = scene.IsDisabled(scene.Items[0]);
        scene.App.Pointer.Click(scene.Items[0]);
        _ = scene.App.PumpAndSettle();
        string focused = scene.FocusedName();
        int afterClick = count;
        _ = scene.App.Keyboard.Press(Key.Tab);
        _ = scene.App.PumpAndSettle();
        string inBar = scene.FocusedName();
        _ = scene.App.Keyboard.Press(Key.Enter);
        _ = scene.App.PumpAndSettle();

        Assert.Equal((true, false, "editor", 1, "a", 2), (disabledFromOther, disabledFromEditor, focused, afterClick, inBar, count));
    }

    /// <summary>
    /// A toggle turns its value over on a press, has the checked pseudo-state while on, and is read as a button that can be checked;
    /// in the menu it is a check item.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A toggle "t" of a signal at false, and a secondary toggle "u" of another signal at true; the bar 300 wide.
    ///
    /// Steps:
    /// - Read "t"; click it; read it. Click "More", settle, and read the role and the states of the secondary toggle's item.
    ///
    /// Expected:
    /// - Before: no Checked, role Button, state Checkable. After: the value true, Checked, states Checkable and Checked. The menu's
    ///   item: role MenuItemCheckBox, state Checked.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Toggle_TurnsItsValue_AndIsACheckItemInTheMenu()
    {
        var value = Signal.Create(false);
        var other = Signal.Create(true);
        await using Scene scene = await Scene.StartAsync(
            [new CommandBarToggle(value, () => "t")],
            [new CommandBarToggle(other, () => "u")],
            width: 300
        );
        Element toggle = scene.Items[0];
        (bool, SemanticsRole, SemanticsStates) before = scene.Read(toggle);
        scene.App.Pointer.Click(toggle);
        _ = scene.App.PumpAndSettle();
        (bool, SemanticsRole, SemanticsStates) after = scene.Read(toggle);
        scene.App.Pointer.Click(scene.More);
        _ = scene.App.PumpAndSettle();
        AccessibilityNodeInfo item = scene.App.AccessibilityOf(scene.MenuItems[^1]);

        Assert.Equal((false, SemanticsRole.Button, SemanticsStates.Checkable), before);
        Assert.Equal((true, SemanticsRole.Button, SemanticsStates.Checkable | SemanticsStates.Checked), after);
        Assert.True(value.Get());
        Assert.Equal((SemanticsRole.MenuItemCheckBox, SemanticsStates.Checked), (item.Role, item.States));
    }

    /// <summary>
    /// Assistive technology reads a horizontal toolbar, buttons named by their labels, separators, and a "More" button named
    /// "More" that opens and closes; a vertical bar is a vertical toolbar whose arrows are up and down.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Items "a", a separator, "b"; a secondary "s". The bar 300 wide. Then the same bar vertical.
    ///
    /// Steps:
    /// - Read the bar, "a", the separator, and "More". Make the vertical bar, Tab into it, press Down.
    ///
    /// Expected:
    /// - Toolbar horizontal; Button "a"; Separator; Button "More", expandable. The vertical bar: Toolbar vertical; Down moves to "b".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Accessibility_ReadsAToolbar_AndAVerticalOneMovesWithUpAndDown()
    {
        CommandBarItem[] items = [Button("a"), new CommandBarSeparator(), Button("b")];
        await using Scene scene = await Scene.StartAsync(items, [Button("s")], width: 300);
        AccessibilityNodeInfo bar = scene.App.AccessibilityOf(scene.Bar);
        AccessibilityNodeInfo a = scene.App.AccessibilityOf(scene.Items[0]);
        AccessibilityNodeInfo separator = scene.App.AccessibilityOf(scene.Items[1]);
        AccessibilityNodeInfo more = scene.App.AccessibilityOf(scene.More);

        await using Scene column = await Scene.StartAsync(items, [Button("s")], width: 300, vertical: true);
        AccessibilityNodeInfo verticalBar = column.App.AccessibilityOf(column.Bar);
        _ = column.App.Focus(column.Editor);
        _ = column.App.Keyboard.Press(Key.Tab);
        _ = column.App.Keyboard.Press(Key.Down);
        _ = column.App.PumpAndSettle();

        Assert.Equal((SemanticsRole.Toolbar, SemanticsOrientation.Horizontal), (bar.Role, bar.Orientation));
        Assert.Equal((SemanticsRole.Button, "a"), (a.Role, a.Name));
        Assert.Equal(SemanticsRole.Separator, separator.Role);
        Assert.Equal((SemanticsRole.Button, "More"), (more.Role, more.Name));
        Assert.False(more.IsExpanded);
        Assert.Equal((SemanticsRole.Toolbar, SemanticsOrientation.Vertical), (verticalBar.Role, verticalBar.Orientation));
        Assert.Equal("b", column.FocusedName());
    }

    /// <summary>
    /// Down and Up on the "More" button open the menu with its first or its last item focused, and choosing an item closes it and
    /// runs it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A button "a"; secondary buttons "s" and "t", counting. The bar 300 wide.
    ///
    /// Steps:
    /// - Focus "More" (Tab, Right). Press Down; read the focus; Esc. Press Up; read the focus; Enter.
    ///
    /// Expected:
    /// - "s" after Down, "t" after Up; after Enter no popup and "t" counted once.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task MoreButton_DownAndUp_OpenTheMenuAtItsEnds()
    {
        var chosen = new List<string>();
        await using Scene scene = await Scene.StartAsync(
            [Button("a")],
            [new CommandBarButton(() => "s", () => chosen.Add("s")), new CommandBarButton(() => "t", () => chosen.Add("t"))],
            width: 300
        );
        _ = scene.App.Focus(scene.Editor);
        _ = scene.App.Keyboard.Press(Key.Tab);
        _ = scene.App.Keyboard.Press(Key.Right);
        _ = scene.App.Keyboard.Press(Key.Down);
        _ = scene.App.PumpAndSettle();
        string first = scene.FocusedName();
        _ = scene.App.Keyboard.Press(Key.Escape);
        _ = scene.App.PumpAndSettle();
        _ = scene.App.Keyboard.Press(Key.Up);
        _ = scene.App.PumpAndSettle();
        string last = scene.FocusedName();
        _ = scene.App.Keyboard.Press(Key.Enter);
        _ = scene.App.PumpAndSettle();

        Assert.Equal(("s", "t", 0), (first, last, scene.App.Popups.Count));
        Assert.Equal(["t"], chosen);
    }

    /// <summary>
    /// A secondary item cannot be a content, which has nowhere to show.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - None.
    ///
    /// Steps:
    /// - Make a bar whose secondary item is a content.
    ///
    /// Expected:
    /// - It throws an <see cref="ArgumentException"/>, which the window reports.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task SecondaryContent_Throws()
    {
        Exception? thrown = null;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
        {
            try
            {
                return CommandBar([Button("a")], [new CommandBarContent(() => Box())]);
            }
            catch (ArgumentException e)
            {
                thrown = e;
                return Box();
            }
        });

        _ = Assert.IsType<ArgumentException>(thrown);
    }

    /// <summary>
    /// A vertical bar hides along its height: the buttons that do not fit under one another are hidden and shown in the menu.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Five buttons "a" to "e"; the bar vertical, in a column 70 high: each button 20 high, "More" 20 high.
    ///
    /// Steps:
    /// - Read the hidden bar items; open the menu and read its items shown.
    ///
    /// Expected:
    /// - "a" and "b" fit above "More"; "c", "d", and "e" are hidden, and the menu shows them.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Vertical_HidesTheItemsThatDoNotFitItsHeight()
    {
        await using Scene scene = await Scene.StartAsync([.. Buttons("abcde")], [], width: 300, vertical: true, height: 70);
        string hidden = scene.HiddenInBar();
        string menu = await scene.MenuShown();

        Assert.Equal(("cde", "cde"), (hidden, menu));
    }

    /// <summary>
    /// The separators among the secondary items show in the menu only between two items: not first, not last, and once where two
    /// follow each other.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A button "a"; the secondary items a separator, "s", two separators, "t", and a separator. The bar 300 wide.
    ///
    /// Steps:
    /// - Open the menu and read its items shown.
    ///
    /// Expected:
    /// - "s", one separator, "t"; no line before them, as the bar hides no item.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task SecondarySeparators_ShowOnlyBetweenTwoItemsInTheMenu()
    {
        CommandBarItem[] secondary =
        [
            new CommandBarSeparator(),
            Button("s"),
            new CommandBarSeparator(),
            new CommandBarSeparator(),
            Button("t"),
            new CommandBarSeparator(),
        ];
        await using Scene scene = await Scene.StartAsync([Button("a")], secondary, width: 300);

        Assert.Equal("s|t", await scene.MenuShown());
    }

    /// <summary>
    /// A content stays in the bar: the bar hides it as an item when it does not fit, and the menu has no entry for it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Buttons "a", "b", "c", then a content, a box of 50 × 20. The bar 150 wide.
    ///
    /// Steps:
    /// - Read whether the bar hides the content and which bar items it hides; open the menu and read its items shown, and the
    ///   number of its entries.
    ///
    /// Expected:
    /// - "a" and "b" fit beside "More"; "c" and the content are hidden. The menu shows "c" alone, and has four entries: "a", "b",
    ///   "c", and the line, none for the content.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Content_StaysInTheBar_AndHasNoMenuEntry()
    {
        CommandBarItem[] items = [Button("a"), Button("b"), Button("c"), new CommandBarContent(() => Box().Width(50).Height(20))];
        await using Scene scene = await Scene.StartAsync(items, [], width: 150);
        bool contentHidden = scene.App.Tree.Nodes.GetRef(scene.Items[3].Node).HidesSubtree;
        string hidden = scene.HiddenInBar();
        string menu = await scene.MenuShown();

        Assert.True(contentHidden);
        Assert.Equal(("c|", "c", 4), (hidden, menu, scene.MenuEntries));
    }

    private static CommandBarButton Button(string name) => new(() => name, () => { });

    private static IEnumerable<CommandBarItem> Buttons(string names) => names.Select(c => (CommandBarItem)Button(c.ToString()));

    private sealed class Ping : IAction;

    // A window with the editor, another focusable box, and the bar in a box whose width the test sets.
    private sealed class Scene : IAsyncDisposable
    {
        private readonly Dictionary<NodeHandle, string> _names = [];
        private readonly List<NodeHandle> _menuNodes = [];

        private Scene(float width) => Width = Signal.Create(width);

        public HeadlessApp App { get; private set; } = null!;

        public Signal<float> Width { get; }

        public Element Editor { get; private set; }

        public Element Other { get; private set; }

        public Element Bar { get; private set; }

        public Element More { get; private set; }

        // The bar's nodes of the primary items, in order.
        public List<Element> Items { get; } = [];

        // The menu's nodes of the buttons and the toggles, made each time it opens.
        public List<Element> MenuItems { get; } = [];

        // The number of entries the menu's panel was given when it opened last: the items and the line.
        public int MenuEntries { get; private set; }

        public static async Task<Scene> StartAsync(
            IReadOnlyList<CommandBarItem> primary,
            IReadOnlyList<CommandBarItem> secondary,
            float width,
            Action? editorAction = null,
            bool vertical = false,
            float? height = null
        )
        {
            var scene = new Scene(width);
            scene.App = await HeadlessApp.StartAsync(() => scene.Build(primary, secondary, editorAction, vertical, height));
            return scene;
        }

        public ValueTask DisposeAsync() => App.DisposeAsync();

        // The names of the bar's items the layout hid, the separators as "|", in order.
        public string HiddenInBar() =>
            string.Concat(Items.Where(i => App.Tree.Nodes.GetRef(i.Node).HidesSubtree).Select(i => _names.GetValueOrDefault(i.Node, "|")));

        // Opens the menu with a click on "More", reads the names of its items shown, the lines as "|", and closes it.
        public async Task<string> MenuShown()
        {
            await Task.Yield();
            MenuItems.Clear();
            App.Pointer.Click(More);
            _ = App.PumpAndSettle();
            string shown = string.Concat(
                _menuNodes.Where(n => App.Tree.Nodes.IsAlive(n) && !IsHidden(n)).Select(n => _names.GetValueOrDefault(n, "|"))
            );
            _ = App.Keyboard.Press(Key.Escape);
            _ = App.PumpAndSettle();
            return shown;
        }

        public bool IsDisabled(Element item) => App.Tree.Nodes.GetRef(item.Node).Input is { Disabled: true };

        public string FocusedName()
        {
            NodeHandle focused = App.Tree.MainWindow.Focus.Focused;
            return focused == Editor.Node ? "editor"
                : focused == Other.Node ? "other"
                : focused == More.Node ? "More"
                : _names.GetValueOrDefault(focused, "?");
        }

        public (bool Checked, SemanticsRole Role, SemanticsStates States) Read(Element item)
        {
            AccessibilityNodeInfo node = App.AccessibilityOf(item);
            return ((App.Tree.Nodes.GetRef(item.Node).Pseudo & PseudoState.Checked) != 0, node.Role, node.States);
        }

        private static string Label(CommandBarItem item) =>
            item switch
            {
                CommandBarButton b => b.Label(),
                CommandBarToggle t => t.Label(),
                _ => "|",
            };

        private bool IsHidden(NodeHandle node)
        {
            for (NodeHandle at = node; !at.IsNone; at = App.Tree.Nodes.GetRef(at).Parent)
            {
                if (App.Tree.Nodes.GetRef(at).HidesSubtree)
                {
                    return true;
                }
            }

            return false;
        }

        private Element Build(
            IReadOnlyList<CommandBarItem> primary,
            IReadOnlyList<CommandBarItem> secondary,
            Action? editorAction,
            bool vertical,
            float? height
        )
        {
            Editor = Box().Width(60).Height(20).Focusable();
            if (editorAction is not null)
            {
                _ = Editor.OnAction((in ActionEvent<Ping> _) => editorAction());
            }

            Other = Box().Width(60).Height(20).Focusable();
            var options = new CommandBarOptions
            {
                Vertical = vertical,
                Button = _ => Box().Width(50).Height(20),
                MenuItem = _ => Box().Width(200).Height(30),
                Separator = place => place == CommandBarPlace.Bar ? Box().Width(10).Height(20) : Box().Width(200).Height(1),
                MoreButton = () => Box().Width(30).Height(20),
                Panel = entries =>
                {
                    _menuNodes.Clear();
                    _menuNodes.AddRange(entries.Select(e => e.Node));
                    MenuEntries = entries.Length;
                    return Column(entries);
                },
            };
            var dress = new CommandBarDress(
                (node, _, item) => _names[node.Node] = Label(item),
                (node, _, item) =>
                {
                    _names[node.Node] = Label(item);
                    MenuItems.Add(node);
                },
                (more, _) => More = more
            );
            Element bar = CommandBar(primary, secondary, options, dress);
            Bar = bar;
            UiTree tree = bar.Tree!;
            for (NodeHandle child = tree.Nodes.GetRef(bar.Node).FirstChild; !child.IsNone; child = tree.Nodes.GetRef(child).NextSibling)
            {
                if (child != More.Node)
                {
                    Items.Add(new Element(tree, child));
                }
            }

            // A vertical bar is held in a column, so that the holder's height bounds it along its own axis as the width bounds a row.
            Element holder = vertical ? Column(bar) : Box(bar);
            _ = Effect.Create(() => holder.Width(Width.Get()));
            if (height is { } h)
            {
                _ = holder.Height(h);
            }

            return Column(Editor, holder, Other);
        }
    }
}
