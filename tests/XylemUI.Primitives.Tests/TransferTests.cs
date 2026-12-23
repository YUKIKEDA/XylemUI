using XylemUI.Testing;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;

namespace XylemUI.Primitives.Tests;

// The transfer (row B2b, design §13.1, "選ぶ組の残り", "Transfer") over a headless window of 800 × 600: the checks and the moves, the
// "all" check box, the items that cannot be chosen, one way, Tab, the roles and the names, and the steady state. The items are "i0"
// to "i9"; each row is a 200 × 20 box, and the transfer is 600 × 300. The tests of the search, which lays out text, are in
// XylemUI.Desktop.Tests.
public sealed class TransferTests
{
    /// <summary>
    /// Space checks rows of the source list, the move button moves the checked items to the target list in the order of the items,
    /// empties the source list's checks, and gives the focus to the source list; the move back does the same the other way.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A transfer of two ways with nothing chosen, the row of i0 focused.
    ///
    /// Steps:
    /// - Down, Down, Space, Up, Up, Space; read the move buttons' disabled states. Focus the button that moves right and press Space.
    ///   Read the target, the lists, the checks, and the focused list. Check i2 in the target list with Space and press the button
    ///   that moves left.
    ///
    /// Expected:
    /// - Before: the right button enabled, the left one disabled. After the move: target {i0, i2}, source i1 i3 … i9 with no check,
    ///   target i0 i2, the focus in the source list. After the move back: target {i0}, source i1 i2 i3 … i9, the focus in the target
    ///   list.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Move_CheckedItemsGoAcross_ChecksEmpty_FocusStaysInTheList()
    {
        await using Scene scene = await Scene.StartAsync();
        _ = scene.App.Focus(scene.Row("i0"));
        scene.Press(Key.Down, Key.Down, Key.Space, Key.Up, Key.Up, Key.Space);
        (bool rightDisabled, bool leftDisabled) = (scene.IsDisabled(scene.MoveRight), scene.IsDisabled(scene.MoveLeft));

        _ = scene.App.Focus(scene.MoveRight);
        scene.Press(Key.Space);
        string afterRight = scene.State();
        string focusedAfterRight = scene.FocusedList();

        _ = scene.App.Focus(scene.Row("i2"));
        scene.Press(Key.Space);
        _ = scene.App.Focus(scene.MoveLeft);
        scene.Press(Key.Space);

        Assert.Equal((false, true), (rightDisabled, leftDisabled));
        Assert.Equal("target {i0 i2} | source i1 i3 i4 i5 i6 i7 i8 i9 [] | target i0 i2 []", afterRight);
        Assert.Equal("source", focusedAfterRight);
        Assert.Equal("target {i0} | source i1 i2 i3 i4 i5 i6 i7 i8 i9 [] | target i0 []", scene.State());
        Assert.Equal("target", scene.FocusedList());
    }

    /// <summary>
    /// The "all" check box follows the checks of the items that can be chosen (none, some, all), checks all those items at a press,
    /// and unchecks them at a press when all are checked; Control+A checks only the items that can be chosen, and a move leaves the
    /// others where they are.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A transfer of two ways whose items i1 and i5 cannot be chosen.
    ///
    /// Steps:
    /// - Read the source header's value and count. Check i0 with Space; read. Press the "all" check box; read the value, the count,
    ///   and the checks. Press it again; read. Press Control+A in the source list; read the checks. Press the button that moves
    ///   right; read the target.
    ///
    /// Expected:
    /// - false 0; null 1; true 8 with the eight others checked; false 0; the eight checked; target {i0 i2 i3 i4 i6 i7 i8 i9}, and the
    ///   source list i1 i5.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task AllCheckBox_FollowsAndChecksTheItemsThatCanBeChosen_ControlAToo()
    {
        await using Scene scene = await Scene.StartAsync(new TransferOptions<string> { IsEnabled = s => s is not ("i1" or "i5") });
        string none = scene.SourceHeader();
        _ = scene.App.Focus(scene.Row("i0"));
        scene.Press(Key.Space);
        string some = scene.SourceHeader();

        scene.App.Pointer.Click(scene.SourceAll);
        _ = scene.App.PumpAndSettle();
        string all = scene.SourceHeader() + " " + scene.Checks(TransferSide.Source);
        scene.App.Pointer.Click(scene.SourceAll);
        _ = scene.App.PumpAndSettle();
        string cleared = scene.SourceHeader();

        _ = scene.App.Focus(scene.Row("i0"));
        _ = scene.App.Keyboard.Press(Key.A, KeyModifiers.Control);
        _ = scene.App.PumpAndSettle();
        string controlA = scene.Checks(TransferSide.Source);
        scene.App.Pointer.Click(scene.MoveRight);
        _ = scene.App.PumpAndSettle();

        Assert.Equal("false 0", none);
        Assert.Equal("null 1", some);
        Assert.Equal("true 8 [i0 i2 i3 i4 i6 i7 i8 i9]", all);
        Assert.Equal("false 0", cleared);
        Assert.Equal("[i0 i2 i3 i4 i6 i7 i8 i9]", controlA);
        Assert.Equal("target {i0 i2 i3 i4 i6 i7 i8 i9} | source i1 i5 [] | target i0 i2 i3 i4 i6 i7 i8 i9 []", scene.State());
    }

    /// <summary>
    /// A one-way transfer has no button that moves back and no "all" check box in the target list; the button in a target row and
    /// Enter on the row take the item out, and not one that cannot be chosen.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A one-way transfer whose item i3 cannot be chosen, with i1, i2, and i3 chosen.
    ///
    /// Steps:
    /// - Read whether the button that moves left and the target's check box exist. Press the remove button of i1's row; read the
    ///   target. Focus the row of i2 and press Enter; read, and the list the focus is in. Press the remove button of i3's row;
    ///   read, and whether it is disabled. Choose i4 and double click its row; read.
    ///
    /// Expected:
    /// - Neither exists; {i2 i3}; {i3} with the focus in the target list; {i3}, disabled; {i3}.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task OneWay_RowsHaveRemoveButtons_EnterRemoves_NotWhatCannotBeChosen()
    {
        await using Scene scene = await Scene.StartAsync(
            new TransferOptions<string> { OneWay = true, IsEnabled = s => s != "i3" },
            chosen: ["i1", "i2", "i3"]
        );
        bool noLeft = scene.MoveLeft.IsNone;
        bool noTargetAll = scene.TargetAll.IsNone;

        scene.App.Pointer.Click(scene.Remove("i1"));
        _ = scene.App.PumpAndSettle();
        string first = scene.Target();
        _ = scene.App.Focus(scene.ListRow("i2"));
        scene.Press(Key.Enter);
        string second = scene.Target();
        string focusedAfterEnter = scene.FocusedList();
        scene.App.Pointer.Click(scene.Remove("i3"));
        _ = scene.App.PumpAndSettle();
        string third = scene.Target();
        scene.Chosen.Set(new HashSet<string> { "i3", "i4" });
        _ = scene.App.PumpAndSettle();
        scene.DoubleClick("i4");

        Assert.True(noLeft);
        Assert.True(noTargetAll);
        Assert.Equal("{i2 i3}", first);
        Assert.Equal(("{i3}", "target"), (second, focusedAfterEnter));
        Assert.Equal("{i3}", third);
        Assert.True(scene.IsDisabled(scene.Remove("i3")));
        Assert.Equal("{i3}", scene.Target());
    }

    /// <summary>
    /// Tab goes from the source list to the buttons that can be pressed and on to the target list.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A transfer of two ways with i9 chosen, between two focusable boxes; i0 checked.
    ///
    /// Steps:
    /// - Focus the box before; press Tab four times and name the focus after each.
    ///
    /// Expected:
    /// - The source's "all" check box, the source list (its row i0), the button that moves right, the target's "all" check box;
    ///   one more Tab reaches the target list (its row i9), the button that moves left being disabled.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Tab_GoesFromTheSourceToTheButtonsToTheTarget()
    {
        await using Scene scene = await Scene.StartAsync(chosen: ["i9"]);
        _ = scene.App.Focus(scene.Row("i0"));
        scene.Press(Key.Space);
        _ = scene.App.Focus(scene.Before);

        string[] seen = new string[5];
        for (int i = 0; i < seen.Length; i++)
        {
            scene.Press(Key.Tab);
            seen[i] = scene.FocusedName();
        }

        Assert.Equal(["source all", "row i0", "move right", "target all", "row i9"], seen);
    }

    /// <summary>
    /// Assistive technology reads the lists as list boxes that select many items, named by their titles, the move buttons and the
    /// remove buttons by their names, and the "all" check box as "Select all" with its state.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A transfer of two ways with the titles "Available" and "Chosen", i0 checked; a one-way transfer with i1 chosen.
    ///
    /// Steps:
    /// - Read the roles, the names, the states, and the labels.
    ///
    /// Expected:
    /// - The source list: ListBox, multiselectable, labelled by the title "Available"; the buttons "Move selected right" and "Move
    ///   selected left"; the "all" check box: CheckBox, "Select all", mixed; the one-way row's button: Button, "Remove".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Accessibility_ReadsTheListsTheButtonsAndTheCheckBox()
    {
        await using Scene scene = await Scene.StartAsync(titles: true);
        _ = scene.App.Focus(scene.Row("i0"));
        scene.Press(Key.Space);
        AccessibilityNodeInfo list = scene.App.AccessibilityOf(scene.SourceList);
        AccessibilityNodeInfo right = scene.App.AccessibilityOf(scene.MoveRight);
        AccessibilityNodeInfo left = scene.App.AccessibilityOf(scene.MoveLeft);
        AccessibilityNodeInfo all = scene.App.AccessibilityOf(scene.SourceAll);
        await using Scene oneWay = await Scene.StartAsync(new TransferOptions<string> { OneWay = true }, chosen: ["i1"]);
        AccessibilityNodeInfo remove = oneWay.App.AccessibilityOf(oneWay.Remove("i1"));

        Assert.Equal(SemanticsRole.ListBox, list.Role);
        Assert.True(list.States.HasFlag(SemanticsStates.Multiselectable));
        Assert.Equal([scene.SourceTitle.Node], list.LabelledBy.Select(e => e.Node));
        Assert.Equal((SemanticsRole.Button, "Move selected right"), (right.Role, right.Name));
        Assert.Equal((SemanticsRole.Button, "Move selected left"), (left.Role, left.Name));
        Assert.Equal((SemanticsRole.CheckBox, "Select all", true), (all.Role, all.Name, all.States.HasFlag(SemanticsStates.Mixed)));
        Assert.Equal((SemanticsRole.Button, "Remove"), (remove.Role, remove.Name));
    }

    /// <summary>
    /// A move that empties the list it moved from gives the focus to the other list.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A transfer of two ways with nothing chosen.
    ///
    /// Steps:
    /// - Focus the row of i0, press Control+A, focus the button that moves right and press Space; read the lists and the list the
    ///   focus is in.
    ///
    /// Expected:
    /// - The source list is empty, the target list has i0 to i9 in order, and the focus is in the target list.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Move_ThatEmptiesTheList_GivesTheFocusToTheOther()
    {
        await using Scene scene = await Scene.StartAsync();
        _ = scene.App.Focus(scene.Row("i0"));
        _ = scene.App.Keyboard.Press(Key.A, KeyModifiers.Control);
        _ = scene.App.PumpAndSettle();
        _ = scene.App.Focus(scene.MoveRight);
        scene.Press(Key.Space);

        Assert.Equal("target {i0 i1 i2 i3 i4 i5 i6 i7 i8 i9} | source  [] | target i0 i1 i2 i3 i4 i5 i6 i7 i8 i9 []", scene.State());
        Assert.Equal("target", scene.FocusedList());
    }

    /// <summary>
    /// A list whose items all cannot be chosen has its "all" check box disabled, and a press on it checks nothing and leaves it
    /// unchecked.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A transfer of two ways whose items i0 to i8 cannot be chosen, with i9 chosen: the source list has no item that can be
    ///   chosen.
    ///
    /// Steps:
    /// - Read whether the source's check box is disabled; press it; read its value, the source's checks, and its checked state.
    ///
    /// Expected:
    /// - Disabled; false 0, no check, and not checked.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task AllCheckBox_OfAListWithNothingToChoose_IsDisabled_AndStaysUnchecked()
    {
        await using Scene scene = await Scene.StartAsync(new TransferOptions<string> { IsEnabled = s => s == "i9" }, chosen: ["i9"]);
        bool disabled = scene.IsDisabled(scene.SourceAll);
        scene.App.Pointer.Click(scene.SourceAll);
        _ = scene.App.PumpAndSettle();

        Assert.True(disabled);
        Assert.Equal(("false 0", "[]"), (scene.SourceHeader(), scene.Checks(TransferSide.Source)));
        Assert.False(scene.App.AccessibilityOf(scene.SourceAll).States.HasFlag(SemanticsStates.Checked));
    }

    /// <summary>
    /// The steady frames of moving in a list and of checking a row allocate nothing (design §13.1, "選ぶ組の残り", "確かめ方").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A transfer of two ways with nothing chosen; warmed up with 100 rounds of each step.
    ///
    /// Steps:
    /// - In the windows of <c>PerformanceAssert.DoesNotAllocate</c>: 1,000 presses of Down and Up in turn, each settled; then 1,000
    ///   settled frames with nothing changed.
    ///
    /// Expected:
    /// - No allocation.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task SteadyState_MovingAndIdleFrames_AllocateNothing()
    {
        await using Scene scene = await Scene.StartAsync();
        _ = scene.App.Focus(scene.Row("i0"));

        void Arrow(int i)
        {
            _ = scene.App.Keyboard.Press(i % 2 == 0 ? Key.Down : Key.Up);
            _ = scene.App.PumpAndSettle();
        }

        void Idle(int i) => _ = scene.App.PumpAndSettle();

        for (int i = 0; i < 100; i++)
        {
            Arrow(i);
            Idle(i);
        }

        _ = PerformanceAssert.DoesNotAllocate(1_000, Arrow);
        _ = PerformanceAssert.DoesNotAllocate(1_000, Idle);
    }

    /// <summary>
    /// The transfer refuses null arguments, and is made only where a scope is current.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - No window's root function is running.
    ///
    /// Steps:
    /// - Call Transfer with a null argument, and with all its arguments outside a root function.
    ///
    /// Expected:
    /// - ArgumentNullException, then InvalidOperationException.
    /// </remarks>
    [UiFact]
    public void Transfer_RefusesNullArguments_AndNeedsAScope()
    {
        var items = Signal.Create<IReadOnlyList<string>>(["a"]);
        var target = Signal.Create<IReadOnlySet<string>>(new HashSet<string>());

        _ = Assert.Throws<ArgumentNullException>(() => Transfer<string, string>(null!, s => s, target, s => s, l => Box(), b => Box()));
        _ = Assert.Throws<ArgumentNullException>(() => Transfer<string, string>(items, s => s, null!, s => s, l => Box(), b => Box()));
        _ = Assert.Throws<InvalidOperationException>(() => Transfer(items, s => s, target, s => s, l => Box(), b => Box()));
    }

    private sealed class Scene : IAsyncDisposable
    {
        private readonly string[] _items = [.. Enumerable.Range(0, 10).Select(i => $"i{i}")];
        private readonly Dictionary<string, NodeHandle> _rows = [];
        private readonly Dictionary<string, IReadOnlySignal<bool>> _checked = [];
        private readonly Dictionary<TransferMove, NodeHandle> _buttons = [];
        private readonly Dictionary<TransferSide, NodeHandle> _headers = [];
        private readonly Dictionary<TransferSide, IReadOnlySignal<bool?>> _all = [];
        private readonly Dictionary<TransferSide, IReadOnlySignal<int>> _count = [];
        private bool _oneWay;

        private Scene(Signal<IReadOnlySet<string>> target) => Chosen = target;

        public HeadlessApp App { get; private set; } = null!;

        public Signal<IReadOnlySet<string>> Chosen { get; }

        public Element Before { get; private set; }

        public Element SourceTitle { get; private set; }

        // The buttons and the check boxes are the parents of the contents the functions made; none when the function was not called.
        public Element MoveRight => ParentOf(_buttons.GetValueOrDefault(TransferMove.ToTarget));

        public Element MoveLeft => ParentOf(_buttons.GetValueOrDefault(TransferMove.ToSource));

        public Element SourceAll => ParentOf(_headers.GetValueOrDefault(TransferSide.Source));

        public Element TargetAll => ParentOf(_headers.GetValueOrDefault(TransferSide.Target));

        // The source list: the parent of a source row.
        public Element SourceList => ParentOf(_rows[Shown(TransferSide.Source).First()]);

        public static async Task<Scene> StartAsync(TransferOptions<string>? options = null, string[]? chosen = null, bool titles = false)
        {
            var target = Signal.Create<IReadOnlySet<string>>(new HashSet<string>(chosen ?? []));
            var scene = new Scene(target) { _oneWay = options?.OneWay == true };
            var items = Signal.Create<IReadOnlyList<string>>(scene._items);
            options ??= new TransferOptions<string>();
            scene.App = await HeadlessApp.StartAsync(() =>
            {
                scene.Before = Box().Width(50).Height(20).Focusable();
                TransferOptions<string> made = options with { Header = scene.MakeHeader };
                if (titles)
                {
                    scene.SourceTitle = Box()
                        .Width(100)
                        .Height(20)
                        .Accessible(new AccessibilityInfo { Role = SemanticsRole.Text, Name = "Available" });
                    made = made with { SourceTitle = scene.SourceTitle, TargetTitle = Box().Width(100).Height(20) };
                }

                Element transfer = Transfer(items, s => s, target, s => s, scene.MakeRow, scene.MakeButton, made).Width(600).Height(300);
                return Column(scene.Before, transfer, Box().Width(50).Height(20).Focusable());
            });
            _ = scene.App.PumpAndSettle();
            return scene;
        }

        public Element Row(string item) => new(App.Tree, _rows[item]);

        // The row the list made for an item: a one-way target row is the parent of the row's look and its remove button.
        public Element ListRow(string item) => _oneWay && Chosen.Get().Contains(item) ? ParentOf(_rows[item]) : Row(item);

        // The remove button of a one-way target row: the sibling after the row's look.
        public Element Remove(string item) => new(App.Tree, App.Tree.Nodes.GetRef(_rows[item]).NextSibling);

        public void Press(params Key[] keys)
        {
            foreach (Key key in keys)
            {
                _ = App.Keyboard.Press(key);
                _ = App.PumpAndSettle();
            }
        }

        public bool IsDisabled(Element element) => App.AccessibilityOf(element).IsDisabled;

        // The target set, and each list's items and checks.
        public string State() =>
            $"target {Target()} | source {string.Join(' ', Shown(TransferSide.Source))} {Checks(TransferSide.Source)} | "
            + $"target {string.Join(' ', Shown(TransferSide.Target))} {Checks(TransferSide.Target)}";

        public string Target() => "{" + string.Join(' ', Chosen.Get().Order(StringComparer.Ordinal)) + "}";

        public string SourceHeader() =>
            $"{(_all[TransferSide.Source].Get() is { } on ? (on ? "true" : "false") : "null")} {_count[TransferSide.Source].Get()}";

        public string Checks(TransferSide side) => "[" + string.Join(' ', Shown(side).Where(i => _checked[i].Get())) + "]";

        // The list the focus is in: the source list is the left half of the transfer, the target list the right half, between the
        // boxes before and after it.
        public string FocusedList()
        {
            NodeHandle focused = App.Tree.Focus.Focused;
            if (focused.IsNone || focused == MoveRight.Node || focused == MoveLeft.Node)
            {
                return "none";
            }

            (int x, int y) = App.CenterOf(new Element(App.Tree, focused));
            return y is <= 20 or >= 320 ? "none" : SideOf(x).ToString().ToLowerInvariant();
        }

        public void DoubleClick(string item)
        {
            (int x, int y) = App.CenterOf(Row(item));
            App.Pointer.Move(x, y);
            App.Pointer.Down();
            App.Pointer.Up();
            App.Pointer.Down(clickCount: 2);
            App.Pointer.Up();
            _ = App.PumpAndSettle();
        }

        public string FocusedName()
        {
            NodeHandle focused = App.Tree.Focus.Focused;
            return focused == Before.Node ? "before"
                : focused == MoveRight.Node ? "move right"
                : focused == MoveLeft.Node ? "move left"
                : focused == SourceAll.Node ? "source all"
                : focused == TargetAll.Node ? "target all"
                : _rows.FirstOrDefault(r => r.Value == focused).Key is { } item ? "row " + item
                : "none";
        }

        public ValueTask DisposeAsync() => App.DisposeAsync();

        private Element ParentOf(NodeHandle node) => node.IsNone ? default : new Element(App.Tree, App.Tree.Nodes.GetRef(node).Parent);

        // The items a list shows, from the rows alive in it in the order of their places.
        private IEnumerable<string> Shown(TransferSide side) =>
            _rows
                .Where(r => App.Tree.Nodes.IsAlive(r.Value))
                .Select(r => (Item: r.Key, Center: App.CenterOf(new Element(App.Tree, r.Value))))
                .Where(r => SideOf(r.Center.X) == side)
                .OrderBy(r => r.Center.Y)
                .Select(r => r.Item);

        private static TransferSide SideOf(int x) => x < 300 ? TransferSide.Source : TransferSide.Target;

        private Element MakeRow(ListRowLook<string> look)
        {
            Element row = Box().Width(200).Height(20);
            string item = look.Item.Get();
            _rows[item] = row.Node;
            _checked[item] = look.IsSelected;
            return row;
        }

        private Element MakeButton(TransferButtonLook look)
        {
            Element content = Box().Width(40).Height(20);
            if (look.Move != TransferMove.Remove)
            {
                _buttons[look.Move] = content.Node;
            }

            return content;
        }

        private Element MakeHeader(TransferHeaderLook look)
        {
            _all[look.Side] = look.Checked;
            _count[look.Side] = look.CheckedCount;
            Element content = Box().Width(20).Height(20);
            _headers[look.Side] = content.Node;
            return content;
        }
    }
}
