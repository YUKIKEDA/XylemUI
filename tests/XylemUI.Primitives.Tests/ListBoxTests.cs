using System.Globalization;
using XylemUI.Testing;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;

namespace XylemUI.Primitives.Tests;

// The list box (row B4, design §13.1, "The list and data group") over a headless window of 800 × 600: the keys of each mode, the
// presses, invoking, Tab, the items that go, typing, the roles, and the steady state. The items are the strings "i0" to "i99" unless
// a test gives others; each row is a 200 × 20 box, and the list is 200 × 200 (ten rows show), between two focusable 50 × 20 boxes.
public sealed partial class ListBoxTests
{
    /// <summary>
    /// In a single list, the arrows, Home, End, and the pages move and select; Control and an arrow only moves; Space selects the
    /// focused row, and Control+Space takes it out; Shift and an arrow is not the list's.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A list of the mode Single, its first row focused.
    ///
    /// Steps:
    /// - Down, Down, Ctrl+Down, Space, Ctrl+Space, End, Home, PageDown, Shift+Down, Up; read the focused row and the selection after
    ///   each.
    ///
    /// Expected:
    /// - i1 [i1]; i2 [i2]; i3 [i2]; i3 [i3]; i3 []; i99 [i99]; i0 [i0]; i10 [i10]; i10 [i10]; i9 [i9].
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Single_KeysMoveAndSelect_ControlOnlyMoves()
    {
        await using Scene scene = await Scene.StartAsync(SelectionMode.Single);

        string[] seen = scene.Keys(
            (Key.Down, KeyModifiers.None),
            (Key.Down, KeyModifiers.None),
            (Key.Down, KeyModifiers.Control),
            (Key.Space, KeyModifiers.None),
            (Key.Space, KeyModifiers.Control),
            (Key.End, KeyModifiers.None),
            (Key.Home, KeyModifiers.None),
            (Key.PageDown, KeyModifiers.None),
            (Key.Down, KeyModifiers.Shift),
            (Key.Up, KeyModifiers.None)
        );

        Assert.Equal(["i1 [i1]", "i2 [i2]", "i3 [i2]", "i3 [i3]", "i3 []", "i99 [i99]", "i0 [i0]", "i10 [i10]", "i10 [i10]", "i9 [i9]"], seen);
    }

    /// <summary>
    /// In a multiple list, the arrows only move; Space toggles the focused row; Shift and an arrow adds the range from the anchor;
    /// Control+A selects all.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A list of the mode Multiple, its first row focused.
    ///
    /// Steps:
    /// - Space, Down, Down, Space, Shift+Down, Space, Ctrl+A; read the focused row and the selection after each, the selection as the
    ///   count after Ctrl+A.
    ///
    /// Expected:
    /// - i0 [i0]; i1 [i0]; i2 [i0]; i2 [i0 i2]; i3 [i0 i2 i3]; i3 [i0 i2]; 100 selected.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Multiple_ArrowsOnlyMove_SpaceToggles_ShiftAddsTheRange()
    {
        await using Scene scene = await Scene.StartAsync(SelectionMode.Multiple);

        string[] seen = scene.Keys(
            (Key.Space, KeyModifiers.None),
            (Key.Down, KeyModifiers.None),
            (Key.Down, KeyModifiers.None),
            (Key.Space, KeyModifiers.None),
            (Key.Down, KeyModifiers.Shift),
            (Key.Space, KeyModifiers.None)
        );
        _ = scene.App.Keyboard.Press(Key.A, KeyModifiers.Control);

        Assert.Equal(["i0 [i0]", "i1 [i0]", "i2 [i0]", "i2 [i0 i2]", "i3 [i0 i2 i3]", "i3 [i0 i2]"], seen);
        Assert.Equal(100, scene.Selection.Count);
    }

    /// <summary>
    /// In an extended list, an arrow selects the row it reaches alone; Shift and an arrow replaces the selection with the range from
    /// the anchor; Control and Shift and an arrow adds it; Control+Space toggles; Shift+Space selects the range.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An extended list, its first row focused.
    ///
    /// Steps:
    /// - Down, Shift+Down, Shift+Down, Ctrl+Down, Ctrl+Down, Ctrl+Space, Ctrl+Shift+Down, Up, Shift+Space after Ctrl+Up; read after
    ///   each.
    ///
    /// Expected:
    /// - i1 [i1]; i2 [i1 i2]; i3 [i1 i2 i3]; i4 [i1 i2 i3]; i5 [i1 i2 i3]; i5 [i1 i2 i3 i5]; i6 [i1 i2 i3 i5 i6]; i5 [i5];
    ///   i4 [i4 i5].
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Extended_ArrowReplaces_ShiftReplacesWithTheRange_ControlShiftAdds()
    {
        await using Scene scene = await Scene.StartAsync(SelectionMode.Extended);

        string[] seen = scene.Keys(
            (Key.Down, KeyModifiers.None),
            (Key.Down, KeyModifiers.Shift),
            (Key.Down, KeyModifiers.Shift),
            (Key.Down, KeyModifiers.Control),
            (Key.Down, KeyModifiers.Control),
            (Key.Space, KeyModifiers.Control),
            (Key.Down, KeyModifiers.Control | KeyModifiers.Shift),
            (Key.Up, KeyModifiers.None)
        );
        _ = scene.App.Keyboard.Press(Key.Up, KeyModifiers.Control);
        string[] last = scene.Keys((Key.Space, KeyModifiers.Shift));

        Assert.Equal(
            ["i1 [i1]", "i2 [i1 i2]", "i3 [i1 i2 i3]", "i4 [i1 i2 i3]", "i5 [i1 i2 i3]", "i5 [i1 i2 i3 i5]", "i6 [i1 i2 i3 i5 i6]", "i5 [i5]"],
            seen
        );
        Assert.Equal(["i4 [i4 i5]"], last);
    }

    /// <summary>
    /// PageUp moves by as many rows as PageDown, those that fit whole in the viewport, also when the viewport cuts a row.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A list box of 100 rows of 20 high, or a grid view of 400 tiles in lines of 4, 20 high, in a viewport of the height; i40
    ///   focused.
    ///
    /// Steps:
    /// - PageDown; read the focused row; PageUp; read it; PageUp; read it; PageDown; read it.
    ///
    /// Expected:
    /// - The row a page below, i40, the row a page above, and i40: a page is 5 rows in 100 and in 110, 1 in 30, and 1 in 10.
    /// </remarks>
    /// <param name="height">The viewport's height.</param>
    /// <param name="page">The rows, or the lines, of a page.</param>
    /// <param name="grid">Whether the list is a grid view.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(100, 5, false)]
    [InlineData(110, 5, false)]
    [InlineData(30, 1, false)]
    [InlineData(10, 1, false)]
    [InlineData(100, 5, true)]
    [InlineData(110, 5, true)]
    [InlineData(30, 1, true)]
    [InlineData(10, 1, true)]
    public async Task PageUp_MovesByAsManyRowsAsPageDown(int height, int page, bool grid)
    {
        int line = grid ? 4 : 1;
        var items = Signal.Create<IReadOnlyList<string>>([.. Enumerable.Range(0, 100 * line).Select(i => $"i{i}")]);
        var selection = new SelectionModel<string>(SelectionMode.Single);
        var rows = new Dictionary<string, Element>();
        Element Make(ListRowLook<string> look) => rows[look.Item.Get()] = Box().Height(20);
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            (
                grid
                    ? GridView(items, static s => s, selection, Make, new TileLayout { Columns = 4, TileExtent = 20 })
                    : ListBox(items, static s => s, selection, Make)
            )
                .Width(200)
                .Height(height)
        );
        _ = app.PumpAndSettle();
        Assert.True(app.Focus(rows["i0"]));
        for (int i = 0; i < 40 / line; i++)
        {
            _ = app.Keyboard.Press(Key.Down);
            _ = app.PumpAndSettle();
        }

        var seen = new List<string>();
        foreach (Key key in new[] { Key.PageDown, Key.PageUp, Key.PageUp, Key.PageDown })
        {
            _ = app.Keyboard.Press(key);
            _ = app.PumpAndSettle();
            seen.Add(Assert.Single(items.Get(), selection.IsSelected));
        }

        Assert.Equal([$"i{40 + (page * line)}", "i40", $"i{40 - (page * line)}", "i40"], seen);
    }

    /// <summary>
    /// The keys of a list or a grid view with no length in a page that scrolls move the page to the focused row, a page key by as many
    /// lines as the page shows; only the lines near those that show are made, and a screen reader is told the row's place among all.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A column of 110 that scrolls: a box of 30, a list box of 400 rows of 20 high or a grid view of 400 tiles in lines of 4, 20
    ///   high, and a box of 30; neither has a height. i0 focused.
    ///
    /// Steps:
    /// - PageDown three times, PageUp, End, and Home; after each, read the focused row, whether the whole row shows in the page, and
    ///   the number of the rows made. After the PageUp, read the row's node of the accessibility tree.
    ///
    /// Expected:
    /// - The rows 5, 10, 15, and 10 lines after i0, i399, and i0; each shows; at most 40 lines are made. The node is the 10th of the
    ///   list, counted from 0.
    /// </remarks>
    /// <param name="grid">Whether the list is a grid view.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task NoLengthInAPage_KeysScrollThePage(bool grid)
    {
        int line = grid ? 4 : 1;
        var items = Signal.Create<IReadOnlyList<string>>([.. Enumerable.Range(0, 400).Select(i => $"i{i}")]);
        var selection = new SelectionModel<string>(SelectionMode.Single);
        var rows = new Dictionary<string, Element>();
        Element page = default;
        Element Make(ListRowLook<string> look) => rows[look.Item.Get()] = Box().Height(20);
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            page = Column(
                    Box().Height(30).FlexShrink(0),
                    (
                        grid
                            ? GridView(items, static s => s, selection, Make, new TileLayout { Columns = 4, TileExtent = 20 })
                            : ListBox(items, static s => s, selection, Make)
                    )
                        .Width(200)
                        .FlexShrink(0),
                    Box().Height(30).FlexShrink(0)
                )
                .Width(200)
                .Height(110)
                .Overflow(Overflow.Visible, Overflow.Scroll)
        );
        _ = app.PumpAndSettle();
        Assert.True(app.Focus(rows["i0"]));

        var seen = new List<(string Row, bool Shows)>();
        int most = 0;
        int place = -1;
        foreach (Key key in new[] { Key.PageDown, Key.PageDown, Key.PageDown, Key.PageUp, Key.End, Key.Home })
        {
            _ = app.Keyboard.Press(key);
            _ = app.PumpAndSettle();
            string row = Assert.Single(items.Get(), selection.IsSelected);
            Rect box = app.Frames.WindowBox(rows[row].Node);
            Rect view = app.Frames.WindowBox(page.Node);
            seen.Add((row, app.Tree.MainWindow.Focus.Focused == rows[row].Node && box.Y >= view.Y - 0.01f && box.Y + 20 <= view.Y + 110.01f));
            most = Math.Max(most, rows.Values.Count(made => app.Tree.Nodes.IsAlive(made.Node)));
            if (key == Key.PageUp)
            {
                place = app.AccessibilityTree().Find(rows[row].Node)!.PositionInSet;
            }
        }

        string At(int lines) => $"i{lines * line}";
        Assert.Equal([(At(5), true), (At(10), true), (At(15), true), (At(10), true), ("i399", true), ("i0", true)], seen);
        Assert.InRange(most, 5 * line, 40 * line);
        Assert.Equal(10 * line, place);
    }

    /// <summary>
    /// The keys pass the rows that cannot be chosen and stop at the ends, in a list that selects and in one that does not; a row
    /// that cannot be chosen is disabled.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A list of the mode (Single or None) whose items i1, i2, and i99 cannot be chosen, its first row focused.
    ///
    /// Steps:
    /// - Read whether the row of i1 is disabled. Down, Up, Up, End, PageDown, Home, PageUp; read after each.
    ///
    /// Expected:
    /// - Disabled. The focus goes to i3, i0, i0, i98, i98 (i99 cannot be chosen), i0, i0; a single list selects the row focused
    ///   ("i3 [i3]"), and a list of None selects nothing ("i3 []").
    /// </remarks>
    /// <param name="mode">The mode.</param>
    /// <param name="expected">The focused row and the selection after each key.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(SelectionMode.Single, new[] { "i3 [i3]", "i0 [i0]", "i0 [i0]", "i98 [i98]", "i98 [i98]", "i0 [i0]", "i0 [i0]" })]
    [InlineData(SelectionMode.None, new[] { "i3 []", "i0 []", "i0 []", "i98 []", "i98 []", "i0 []", "i0 []" })]
    public async Task Keys_PassRowsThatCannotBeChosen_AndStopAtTheEnds(SelectionMode mode, string[] expected)
    {
        await using Scene scene = await Scene.StartAsync(
            mode,
            new ListBoxOptions<string, string> { IsEnabled = s => s is not ("i1" or "i2" or "i99") }
        );

        bool disabled = scene.App.AccessibilityOf(scene.Row("i1")).IsDisabled;

        string[] seen = scene.Keys(
            (Key.Down, KeyModifiers.None),
            (Key.Up, KeyModifiers.None),
            (Key.Up, KeyModifiers.None),
            (Key.End, KeyModifiers.None),
            (Key.PageDown, KeyModifiers.None),
            (Key.Home, KeyModifiers.None),
            (Key.PageUp, KeyModifiers.None)
        );

        Assert.True(disabled);
        Assert.Equal(expected, seen);
    }

    /// <summary>
    /// A list of <see cref="ListBoxOptions{T, TKey}.SelectionRequired"/> selects its first row when it has none, and Control does not
    /// take the selected row out, by the keys or by a press.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A single list that requires a selection, with none given.
    ///
    /// Steps:
    /// - Read the selection. Ctrl+Space on the focused first row; Ctrl and a press on it; read.
    ///
    /// Expected:
    /// - [i0]; [i0].
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task SelectionRequired_SelectsTheFirst_AndKeepsIt()
    {
        await using Scene scene = await Scene.StartAsync(SelectionMode.Single, new ListBoxOptions<string, string> { SelectionRequired = true });
        string first = scene.SelectionText();

        _ = scene.App.Keyboard.Press(Key.Space, KeyModifiers.Control);
        scene.App.Pointer.Click(scene.Row("i0"), KeyModifiers.Control);
        _ = scene.App.PumpAndSettle();

        Assert.Equal("[i0]", first);
        Assert.Equal("[i0]", scene.SelectionText());
    }

    /// <summary>
    /// In an extended list, a press selects its row alone, with Control toggles it, and with Shift selects the range from the anchor;
    /// a press with no modifier on a row of a selection of many keeps it until the up, which leaves the row alone selected; a right
    /// press on a selected row keeps the selection, and on another row selects it alone.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An extended list.
    ///
    /// Steps:
    /// - Click i2; Ctrl+click i4; Shift+click i6; read. Down on i5; read; up; read. Ctrl+click i3. Right click i5; read. Right click
    ///   i7; read the selection and the focused row.
    ///
    /// Expected:
    /// - [i4 i5 i6] (the range from the anchor i4); during the press the same; after the up [i5]; after the right click on i5
    ///   [i3 i5]; after the one on i7 [i7], focused i7.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Extended_Presses_SelectByTheModifiers_AndASelectedRowAtTheUp()
    {
        await using Scene scene = await Scene.StartAsync(SelectionMode.Extended);
        HeadlessPointer pointer = scene.App.Pointer;

        pointer.Click(scene.Row("i2"));
        pointer.Click(scene.Row("i4"), KeyModifiers.Control);
        pointer.Click(scene.Row("i6"), KeyModifiers.Shift);
        string range = scene.SelectionText();
        (int x, int y) = scene.App.CenterOf(scene.Row("i5"));
        pointer.Move(x, y);
        pointer.Down();
        string down = scene.SelectionText();
        pointer.Up();
        string up = scene.SelectionText();
        pointer.Click(scene.Row("i3"), KeyModifiers.Control);
        pointer.Click(scene.Row("i5"), PointerButton.Right);
        string rightOnSelected = scene.SelectionText();
        pointer.Click(scene.Row("i7"), PointerButton.Right);
        _ = scene.App.PumpAndSettle();

        Assert.Equal("[i4 i5 i6]", range);
        Assert.Equal("[i4 i5 i6]", down);
        Assert.Equal("[i5]", up);
        Assert.Equal("[i3 i5]", rightOnSelected);
        Assert.Equal("i7 [i7]", scene.State());
    }

    /// <summary>
    /// A touch and a pen select at their up, not at their down.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A single list.
    ///
    /// Steps:
    /// - Down of the pointer on i3; read; up; read.
    ///
    /// Expected:
    /// - []; [i3].
    /// </remarks>
    /// <param name="type">The pointer.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(PointerType.Touch)]
    [InlineData(PointerType.Pen)]
    public async Task TouchAndPen_SelectAtTheUp(PointerType type)
    {
        await using Scene scene = await Scene.StartAsync(SelectionMode.Single);
        (int x, int y) = scene.App.CenterOf(scene.Row("i3"));

        scene.Touch(PointerInputKind.Down, x, y, type);
        string down = scene.SelectionText();
        scene.Touch(PointerInputKind.Up, x, y, type);

        Assert.Equal("[]", down);
        Assert.Equal("[i3]", scene.SelectionText());
    }

    /// <summary>
    /// A list that selects invokes a row with Enter and a double click, and its second press keeps the selection; a list of
    /// <see cref="SelectionMode.None"/> invokes with a click, Enter, and Space, and selects nothing.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A multiple list and a list of None, each recording what it invokes, first row focused.
    ///
    /// Steps:
    /// - Multiple: Enter; double click on i2 (down, up, down with 2 clicks, up); read the invoked and the selection. None: click i1;
    ///   Down; Enter; Space; read the invoked and the selection's count.
    ///
    /// Expected:
    /// - Multiple: i0, i2; [i2]. None: i1, i2, i2; 0.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Invoke_EnterAndDoubleClick_OrClickAndSpaceWhenNone()
    {
        var invoked = new List<string>();
        await using (Scene scene = await Scene.StartAsync(SelectionMode.Multiple, new ListBoxOptions<string, string> { OnInvoke = invoked.Add }))
        {
            _ = scene.App.Keyboard.Press(Key.Enter);
            (int x, int y) = scene.App.CenterOf(scene.Row("i2"));
            scene.App.Pointer.Move(x, y);
            scene.App.Pointer.Down();
            scene.App.Pointer.Up();
            scene.App.Pointer.Down(clickCount: 2);
            scene.App.Pointer.Up();
            _ = scene.App.PumpAndSettle();

            Assert.Equal(["i0", "i2"], invoked);
            Assert.Equal("[i2]", scene.SelectionText());
        }

        invoked.Clear();
        await using (Scene scene = await Scene.StartAsync(SelectionMode.None, new ListBoxOptions<string, string> { OnInvoke = invoked.Add }))
        {
            scene.App.Pointer.Click(scene.Row("i1"));
            _ = scene.App.Keyboard.Press(Key.Down);
            _ = scene.App.Keyboard.Press(Key.Enter);
            _ = scene.App.Keyboard.Press(Key.Space);
            _ = scene.App.PumpAndSettle();

            Assert.Equal(["i1", "i2", "i2"], invoked);
            Assert.Equal(0, scene.Selection.Count);
        }
    }

    /// <summary>
    /// Tab stops once in the list: at the row focused last, also after it scrolled out and was let go; with none, at the first
    /// selected row; with none, at the first row. Shift+Tab from the row leaves the list.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A single list with i5 selected, between two focusable boxes, the box before focused.
    ///
    /// Steps:
    /// - Tab; read the focus. Tab; read. Shift+Tab; read. Ctrl+Down twice (focus i7); scroll the list to its end; Tab from the box
    ///   before; read the focus and the list's scroll. A list with nothing selected: Tab from the box before; read.
    ///
    /// Expected:
    /// - i5; the box after; i5; i7 with the list scrolled back to it; i0.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Tab_StopsAtTheRowFocusedLast_ThenTheSelected_ThenTheFirst()
    {
        await using (Scene scene = await Scene.StartAsync(SelectionMode.Single, focusFirst: false, select: "i5"))
        {
            _ = scene.App.Focus(scene.Before);
            _ = scene.App.PumpAndSettle();
            var seen = new List<string>();
            foreach (
                (Key key, KeyModifiers modifiers) in new[]
                {
                    (Key.Tab, KeyModifiers.None),
                    (Key.Tab, KeyModifiers.None),
                    (Key.Tab, KeyModifiers.Shift),
                }
            )
            {
                _ = scene.App.Keyboard.Press(key, modifiers);
                _ = scene.App.PumpAndSettle();
                seen.Add(scene.FocusedText());
            }

            _ = scene.App.Keyboard.Press(Key.Down, KeyModifiers.Control);
            _ = scene.App.Keyboard.Press(Key.Down, KeyModifiers.Control);
            _ = scene.App.PumpAndSettle();
            scene.List.ScrollToIndex(99, ScrollAlign.Nearest);
            _ = scene.App.PumpAndSettle();
            _ = scene.App.Focus(scene.Before);
            _ = scene.App.PumpAndSettle();
            _ = scene.App.Keyboard.Press(Key.Tab);
            _ = scene.App.PumpAndSettle();
            seen.Add(scene.FocusedText());

            Assert.Equal(["i5", "after", "i5", "i7"], seen);
            Assert.True(scene.List.InRange(scene.Row("i7").Node, out _));
        }

        await using (Scene scene = await Scene.StartAsync(SelectionMode.Single, focusFirst: false))
        {
            _ = scene.App.Focus(scene.Before);
            _ = scene.App.PumpAndSettle();
            _ = scene.App.Keyboard.Press(Key.Tab);
            _ = scene.App.PumpAndSettle();

            Assert.Equal("i0", scene.FocusedText());
        }
    }

    /// <summary>
    /// Keys of items that are gone leave the selection, and an anchor that is gone is forgotten; a list that requires a selection
    /// selects its first row again when the selected item goes.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A multiple list with i1, i2, i3 selected and the anchor i1; a single list that requires a selection with i4 selected.
    ///
    /// Steps:
    /// - Write the items without i1 and i3 to each; read the selection and the anchor.
    ///
    /// Expected:
    /// - Multiple: [i2], no anchor. Single: [i0].
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ItemsThatGo_LeaveTheSelection()
    {
        await using (Scene scene = await Scene.StartAsync(SelectionMode.Multiple, focusFirst: false))
        {
            scene.Selection.Toggle("i1");
            scene.Selection.SelectRange(scene.Items.Get(), s => s, 2, 3);
            scene.Items.Set([.. scene.Items.Get().Where(s => s is not ("i1" or "i3"))]);
            _ = scene.App.PumpAndSettle();

            Assert.Equal("[i2]", scene.SelectionText());
            Assert.False(scene.Selection.TryGetAnchor(out _));
        }

        await using (
            Scene scene = await Scene.StartAsync(
                SelectionMode.Single,
                new ListBoxOptions<string, string> { SelectionRequired = true },
                focusFirst: false,
                select: "i4"
            )
        )
        {
            scene.Items.Set([.. scene.Items.Get().Where(s => s is not ("i4" or "i3"))]);
            _ = scene.App.PumpAndSettle();

            Assert.Equal("[i0]", scene.SelectionText());
        }
    }

    /// <summary>
    /// Typing finds the next row whose text starts with the letters typed in the last second, from the row after the focused one and
    /// round the end, and moves to it as an arrow does; a second later the letters start again.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A single list of "apple", "banana", "blueberry", "cherry", "bean" with TextOf, its first row focused.
    ///
    /// Steps:
    /// - Type "b"; read. Type "l"; read. Pump 1.5 s; type "b"; read. Type "e" at once; read. Pump 1.5 s; type "z"; read.
    ///
    /// Expected:
    /// - banana [banana]; blueberry [blueberry]; bean [bean]; bean [bean]; bean [bean].
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Typing_FindsTheNextRowThatStartsWithTheLetters()
    {
        await using Scene scene = await Scene.StartAsync(
            SelectionMode.Single,
            new ListBoxOptions<string, string> { TextOf = s => s },
            items: ["apple", "banana", "blueberry", "cherry", "bean"]
        );
        var seen = new List<string>();

        void Type(string text)
        {
            _ = scene.App.Keyboard.Type(text);
            _ = scene.App.PumpAndSettle();
            seen.Add(scene.State());
        }

        Type("b");
        Type("l");
        scene.App.Pump(TimeSpan.FromSeconds(1.5));
        Type("b");
        Type("e");
        scene.App.Pump(TimeSpan.FromSeconds(1.5));
        Type("z");

        Assert.Equal(["banana [banana]", "blueberry [blueberry]", "bean [bean]", "bean [bean]", "bean [bean]"], seen);
    }

    /// <summary>
    /// The roles (design §13.1, the table of the roles): a list that selects is a list box, multiselectable in the multiple and the
    /// extended modes and with no state in the single mode, SelectionRequired included (design §13.1), whose rows are list box items that tell whether they are selected and
    /// have the pseudo-state Selected; a list of None is a list of list items.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An extended list with i1 selected; a single list that requires a selection; a list of None.
    ///
    /// Steps:
    /// - Read the roles and states of each list and of its rows i0 and i1, the pseudo-state of the rows, and the orientation.
    ///
    /// Expected:
    /// - Extended: ListBox, Multiselectable, Vertical; i1 ListBoxItem Selectable and Selected with the pseudo-state, i0 Selectable and
    ///   neither. Single with SelectionRequired: no state. None: List; ListItem with no state, not Selectable (design §4.4.1, "The
    ///   state that can be selected").
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Roles_FollowTheMode()
    {
        await using (Scene scene = await Scene.StartAsync(SelectionMode.Extended, focusFirst: false, select: "i1"))
        {
            AccessibilityNodeInfo list = scene.App.AccessibilityOf(scene.Box);
            AccessibilityNodeInfo selected = scene.App.AccessibilityOf(scene.Row("i1"));
            AccessibilityNodeInfo other = scene.App.AccessibilityOf(scene.Row("i0"));

            Assert.Equal(SemanticsRole.ListBox, list.Role);
            Assert.True(list.States.HasFlag(SemanticsStates.Multiselectable));
            Assert.Equal(SemanticsOrientation.Vertical, list.Orientation);
            Assert.Equal(SemanticsRole.ListBoxItem, selected.Role);
            Assert.Equal(SemanticsStates.Selectable | SemanticsStates.Selected, selected.States);
            Assert.Equal(SemanticsStates.Selectable, other.States);
            Assert.NotEqual(PseudoState.None, scene.App.Tree.Nodes.GetRef(scene.Row("i1").Node).Pseudo & PseudoState.Selected);
            Assert.Equal(PseudoState.None, scene.App.Tree.Nodes.GetRef(scene.Row("i0").Node).Pseudo & PseudoState.Selected);
        }

        await using (
            Scene scene = await Scene.StartAsync(
                SelectionMode.Single,
                new ListBoxOptions<string, string> { SelectionRequired = true },
                focusFirst: false
            )
        )
        {
            Assert.Equal(SemanticsStates.None, scene.App.AccessibilityOf(scene.Box).States);
        }

        await using (Scene scene = await Scene.StartAsync(SelectionMode.None, focusFirst: false))
        {
            Assert.Equal(SemanticsRole.List, scene.App.AccessibilityOf(scene.Box).Role);
            Assert.Equal(
                (SemanticsRole.ListItem, SemanticsStates.None),
                (scene.App.AccessibilityOf(scene.Row("i0")).Role, scene.App.AccessibilityOf(scene.Row("i0")).States)
            );
        }
    }

    /// <summary>
    /// A horizontal list moves with the left and the right arrows, and leaves up and down to its ancestors.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A single horizontal list, its first row focused.
    ///
    /// Steps:
    /// - Right, Right, Down, Left; read after each.
    ///
    /// Expected:
    /// - i1 [i1]; i2 [i2]; i2 [i2]; i1 [i1].
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Horizontal_MovesWithLeftAndRight()
    {
        await using Scene scene = await Scene.StartAsync(
            SelectionMode.Single,
            new ListBoxOptions<string, string> { Orientation = SemanticsOrientation.Horizontal }
        );

        string[] seen = scene.Keys(
            (Key.Right, KeyModifiers.None),
            (Key.Right, KeyModifiers.None),
            (Key.Down, KeyModifiers.None),
            (Key.Left, KeyModifiers.None)
        );

        Assert.Equal(["i1 [i1]", "i2 [i2]", "i2 [i2]", "i1 [i1]"], seen);
    }

    /// <summary>
    /// Each row of the table of the keys (design §13.1, "Keys") by the mode: what the key does to the focus and to the selection,
    /// from the row i5 focused with a selection given before, whose last key is the anchor.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A list of the mode with i5 focused, the keys of the preset toggled in their order.
    ///
    /// Steps:
    /// - Press the key with its modifiers; read the focused row and the selection.
    ///
    /// Expected:
    /// - The state of the row of data; "[all]" when every item is selected.
    /// </remarks>
    /// <param name="mode">The mode.</param>
    /// <param name="preset">The keys toggled before, separated by spaces.</param>
    /// <param name="key">The key.</param>
    /// <param name="modifiers">The modifiers.</param>
    /// <param name="expected">The focused row and the selection after it.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(SelectionMode.Single, "", Key.Down, KeyModifiers.None, "i6 [i6]")]
    [InlineData(SelectionMode.Single, "i5", Key.Down, KeyModifiers.Control, "i6 [i5]")]
    [InlineData(SelectionMode.Single, "i5", Key.Down, KeyModifiers.Shift, "i5 [i5]")]
    [InlineData(SelectionMode.Single, "i5", Key.Home, KeyModifiers.Shift, "i5 [i5]")]
    [InlineData(SelectionMode.Single, "", Key.Space, KeyModifiers.None, "i5 [i5]")]
    [InlineData(SelectionMode.Single, "i5", Key.Space, KeyModifiers.Control, "i5 []")]
    [InlineData(SelectionMode.Single, "", Key.Space, KeyModifiers.Shift, "i5 []")]
    [InlineData(SelectionMode.Single, "i5", Key.A, KeyModifiers.Control, "i5 [i5]")]
    [InlineData(SelectionMode.Single, "", Key.Home, KeyModifiers.None, "i0 [i0]")]
    [InlineData(SelectionMode.Single, "", Key.End, KeyModifiers.None, "i99 [i99]")]
    [InlineData(SelectionMode.Single, "", Key.PageUp, KeyModifiers.None, "i0 [i0]")]
    [InlineData(SelectionMode.Single, "", Key.PageDown, KeyModifiers.None, "i15 [i15]")]
    [InlineData(SelectionMode.Multiple, "i5", Key.Down, KeyModifiers.None, "i6 [i5]")]
    [InlineData(SelectionMode.Multiple, "i5", Key.Down, KeyModifiers.Control, "i6 [i5]")]
    [InlineData(SelectionMode.Multiple, "i2", Key.Down, KeyModifiers.Shift, "i6 [i2 i3 i4 i5 i6]")]
    [InlineData(SelectionMode.Multiple, "i9 i7", Key.Down, KeyModifiers.Control | KeyModifiers.Shift, "i6 [i6 i7 i9]")]
    [InlineData(SelectionMode.Multiple, "i3", Key.Home, KeyModifiers.Shift, "i0 [i0 i1 i2 i3]")]
    [InlineData(SelectionMode.Multiple, "i9 i3", Key.Home, KeyModifiers.Control | KeyModifiers.Shift, "i0 [i0 i1 i2 i3 i9]")]
    [InlineData(SelectionMode.Multiple, "i97", Key.End, KeyModifiers.Shift, "i99 [i97 i98 i99]")]
    [InlineData(SelectionMode.Multiple, "i3", Key.PageUp, KeyModifiers.Shift, "i0 [i0 i1 i2 i3]")]
    [InlineData(SelectionMode.Multiple, "i20 i5", Key.PageDown, KeyModifiers.Shift, "i15 [i5 i6 i7 i8 i9 i10 i11 i12 i13 i14 i15 i20]")]
    [InlineData(SelectionMode.Multiple, "i5", Key.Space, KeyModifiers.None, "i5 []")]
    [InlineData(SelectionMode.Multiple, "i5", Key.Space, KeyModifiers.Control, "i5 []")]
    [InlineData(SelectionMode.Multiple, "i8 i3", Key.Space, KeyModifiers.Shift, "i5 [i3 i4 i5 i8]")]
    [InlineData(SelectionMode.Multiple, "i5", Key.A, KeyModifiers.Control, "i5 [all]")]
    [InlineData(SelectionMode.Extended, "i3 i5", Key.Down, KeyModifiers.None, "i6 [i6]")]
    [InlineData(SelectionMode.Extended, "i5", Key.Down, KeyModifiers.Control, "i6 [i5]")]
    [InlineData(SelectionMode.Extended, "i9 i3", Key.Down, KeyModifiers.Shift, "i6 [i3 i4 i5 i6]")]
    [InlineData(SelectionMode.Extended, "i9 i3", Key.Down, KeyModifiers.Control | KeyModifiers.Shift, "i6 [i3 i4 i5 i6 i9]")]
    [InlineData(SelectionMode.Extended, "i9 i3", Key.Home, KeyModifiers.Shift, "i0 [i0 i1 i2 i3]")]
    [InlineData(SelectionMode.Extended, "i9 i3", Key.Home, KeyModifiers.Control | KeyModifiers.Shift, "i0 [i0 i1 i2 i3 i9]")]
    [InlineData(SelectionMode.Extended, "i0 i97", Key.End, KeyModifiers.Control | KeyModifiers.Shift, "i99 [i0 i97 i98 i99]")]
    [InlineData(SelectionMode.Extended, "i97", Key.End, KeyModifiers.Shift, "i99 [i97 i98 i99]")]
    [InlineData(SelectionMode.Extended, "i3", Key.PageUp, KeyModifiers.Shift, "i0 [i0 i1 i2 i3]")]
    [InlineData(SelectionMode.Extended, "i5", Key.PageDown, KeyModifiers.Shift, "i15 [i5 i6 i7 i8 i9 i10 i11 i12 i13 i14 i15]")]
    [InlineData(SelectionMode.Extended, "", Key.Home, KeyModifiers.None, "i0 [i0]")]
    [InlineData(SelectionMode.Extended, "", Key.End, KeyModifiers.None, "i99 [i99]")]
    [InlineData(SelectionMode.Extended, "", Key.PageUp, KeyModifiers.None, "i0 [i0]")]
    [InlineData(SelectionMode.Extended, "", Key.PageDown, KeyModifiers.None, "i15 [i15]")]
    [InlineData(SelectionMode.Extended, "i3 i5", Key.Space, KeyModifiers.None, "i5 [i5]")]
    [InlineData(SelectionMode.Extended, "i1 i5", Key.Space, KeyModifiers.Control, "i5 [i1]")]
    [InlineData(SelectionMode.Extended, "i9 i3", Key.Space, KeyModifiers.Shift, "i5 [i3 i4 i5]")]
    [InlineData(SelectionMode.Extended, "i5", Key.A, KeyModifiers.Control, "i5 [all]")]
    [InlineData(SelectionMode.None, "", Key.Down, KeyModifiers.None, "i6 []")]
    [InlineData(SelectionMode.None, "", Key.Down, KeyModifiers.Shift, "i5 []")]
    [InlineData(SelectionMode.None, "", Key.A, KeyModifiers.Control, "i5 []")]
    [InlineData(SelectionMode.None, "", Key.End, KeyModifiers.None, "i99 []")]
    public async Task KeyTable_EachRow(SelectionMode mode, string preset, Key key, KeyModifiers modifiers, string expected)
    {
        await using Scene scene = await Scene.StartAsync(mode, focus: "i5");
        scene.Preset(preset);

        string[] seen = scene.Keys((key, modifiers));

        Assert.Equal([expected], seen);
    }

    /// <summary>
    /// Each press by the mode, the button, and the modifiers (design §13.1, "The selection model"): a single list selects the row
    /// pressed and with Control takes it out; a multiple list toggles it and with Shift adds the range from the anchor; an extended
    /// list with Control and Shift adds the range; a right press on a row that is not selected selects it alone and on a selected one
    /// keeps the selection; a list of None selects nothing.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A list of the mode, the keys of the preset toggled in their order (the last is the anchor).
    ///
    /// Steps:
    /// - Press the row with the button and the modifiers and release it; read the selection.
    ///
    /// Expected:
    /// - The selection of the row of data.
    /// </remarks>
    /// <param name="mode">The mode.</param>
    /// <param name="preset">The keys toggled before, separated by spaces.</param>
    /// <param name="row">The row pressed.</param>
    /// <param name="button">The button.</param>
    /// <param name="modifiers">The modifiers.</param>
    /// <param name="expected">The selection after it.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(SelectionMode.Single, "i2", "i3", PointerButton.Left, KeyModifiers.None, "[i3]")]
    [InlineData(SelectionMode.Single, "i3", "i3", PointerButton.Left, KeyModifiers.Control, "[]")]
    [InlineData(SelectionMode.Single, "i2", "i3", PointerButton.Right, KeyModifiers.None, "[i3]")]
    [InlineData(SelectionMode.Multiple, "i2", "i4", PointerButton.Left, KeyModifiers.None, "[i2 i4]")]
    [InlineData(SelectionMode.Multiple, "i2", "i2", PointerButton.Left, KeyModifiers.None, "[]")]
    [InlineData(SelectionMode.Multiple, "i8 i2", "i4", PointerButton.Left, KeyModifiers.Shift, "[i2 i3 i4 i8]")]
    [InlineData(SelectionMode.Multiple, "i2", "i4", PointerButton.Right, KeyModifiers.None, "[i4]")]
    [InlineData(SelectionMode.Multiple, "i2 i4", "i4", PointerButton.Right, KeyModifiers.None, "[i2 i4]")]
    [InlineData(SelectionMode.Extended, "i0 i2", "i4", PointerButton.Left, KeyModifiers.Control | KeyModifiers.Shift, "[i0 i2 i3 i4]")]
    [InlineData(SelectionMode.None, "", "i4", PointerButton.Left, KeyModifiers.None, "[]")]
    [InlineData(SelectionMode.None, "", "i4", PointerButton.Right, KeyModifiers.None, "[]")]
    public async Task PressTable_EachRow(SelectionMode mode, string preset, string row, PointerButton button, KeyModifiers modifiers, string expected)
    {
        await using Scene scene = await Scene.StartAsync(mode, focusFirst: false);
        scene.Preset(preset);

        scene.App.Pointer.Click(scene.Row(row), button, modifiers);
        _ = scene.App.PumpAndSettle();

        Assert.Equal(expected, scene.SelectionText());
    }

    /// <summary>
    /// A row Tab stops at that cannot be chosen any more gives the stop to the next that can: Tab does not pass the list.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A single list whose items can be chosen but the one a signal names, with i0 focused (the stop), then the box before.
    ///
    /// Steps:
    /// - Write i0 to the signal; Tab from the box before; read the focus.
    ///
    /// Expected:
    /// - i1.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Tab_StopLeavesARowThatCannotBeChosenAnyMore()
    {
        var off = Signal.Create(string.Empty);
        await using Scene scene = await Scene.StartAsync(
            SelectionMode.Single,
            new ListBoxOptions<string, string> { IsEnabled = s => s != off.Get() }
        );
        _ = scene.App.Focus(scene.Before);
        _ = scene.App.PumpAndSettle();

        off.Set("i0");
        _ = scene.App.PumpAndSettle();
        _ = scene.App.Keyboard.Press(Key.Tab);
        _ = scene.App.PumpAndSettle();

        Assert.Equal("i1", scene.FocusedText());
    }

    /// <summary>
    /// With no anchor, Shift and a press select the range from the row focused before the press, not the row pressed alone.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An extended list with i2 focused and nothing selected (no anchor).
    ///
    /// Steps:
    /// - Shift and a press on i4; read.
    ///
    /// Expected:
    /// - [i2 i3 i4].
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Range_WithNoAnchor_StartsAtTheRowFocusedBefore()
    {
        await using Scene scene = await Scene.StartAsync(SelectionMode.Extended, focus: "i2");

        scene.App.Pointer.Click(scene.Row("i4"), KeyModifiers.Shift);
        _ = scene.App.PumpAndSettle();

        Assert.Equal("[i2 i3 i4]", scene.SelectionText());
    }

    /// <summary>
    /// The anchor is a key: after the items move, a range with Shift starts at the anchor's item where it now is.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An extended list with i3 toggled (the anchor).
    ///
    /// Steps:
    /// - Write the items with i3 moved after i7 (to the index 7); Shift and a press on i8 (the index 8); read.
    ///
    /// Expected:
    /// - [i3 i8].
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Anchor_FollowsItsItem_AfterTheItemsMove()
    {
        await using Scene scene = await Scene.StartAsync(SelectionMode.Extended, focusFirst: false);
        scene.Preset("i3");
        List<string> moved = [.. scene.Items.Get().Where(s => s != "i3")];
        moved.Insert(7, "i3");

        scene.Items.Set(moved);
        _ = scene.App.PumpAndSettle();
        scene.App.Pointer.Click(scene.Row("i8"), KeyModifiers.Shift);
        _ = scene.App.PumpAndSettle();

        Assert.Equal("[i3 i8]", scene.SelectionText());
    }

    /// <summary>
    /// After all is selected, a key left out that goes from the items leaves the selection, and the count tells it; an item added
    /// after it is selected.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A multiple list with all selected but i3; a computed of the selection's count.
    ///
    /// Steps:
    /// - Read the count; write the items without i3 and with a new item i100; read the count and whether i100 is selected.
    ///
    /// Expected:
    /// - 99; 100, selected.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task SelectAll_KeyLeftOutThatGoes_LeavesTheSelection()
    {
        await using Scene scene = await Scene.StartAsync(SelectionMode.Multiple, focusFirst: false);
        scene.Selection.SelectAll();
        scene.Selection.Deselect("i3");
        using Computed<int> count = Computed.Create(() => scene.Selection.Count);
        int before = count.Get();

        scene.Items.Set([.. scene.Items.Get().Where(s => s != "i3"), "i100"]);
        _ = scene.App.PumpAndSettle();

        Assert.Equal(99, before);
        Assert.Equal(100, count.Get());
        Assert.True(scene.Selection.IsSelected("i100"));
    }

    /// <summary>
    /// Moving with the arrows among the rows made, and typing, allocate nothing in the steady state (design §13.1, "What the
    /// implementation PRs measure" 1 and 2).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An extended list of 100 items with TextOf, its first row focused; warmed up with the iterations.
    ///
    /// Steps:
    /// - 1,000 iterations in the windows of <c>PerformanceAssert.DoesNotAllocate</c>: Down, Shift+Down, Ctrl+Up, Up by the
    ///   iteration's number (rows 0 to 2, all made), and settle. Then 1,000 of typing "i1" or "i0" by the iteration's number and
    ///   pumping 2 s. Read the focused row.
    ///
    /// Expected:
    /// - No allocation; i0.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task SteadyState_ArrowsAndTyping_AllocateNothing()
    {
        await using Scene scene = await Scene.StartAsync(SelectionMode.Extended, new ListBoxOptions<string, string> { TextOf = s => s });

        void Step(int i)
        {
            (Key key, KeyModifiers modifiers) = (i & 3) switch
            {
                0 => (Key.Down, KeyModifiers.None),
                1 => (Key.Down, KeyModifiers.Shift),
                2 => (Key.Up, KeyModifiers.Control),
                _ => (Key.Up, KeyModifiers.None),
            };
            _ = scene.App.Keyboard.Press(key, modifiers);
            _ = scene.App.PumpAndSettle();
        }

        // "i1" goes from i0 to i1, and "i0" from i1 to i0, by i2 for its first letter. The letters are sent as texts made once: the
        // headless keyboard's Type makes a text of each letter, as the platform does of each WM_CHAR.
        void Typing(int i)
        {
            _ = scene.App.Input.Handle(new TextInput("i", scene.App.Time.Elapsed));
            _ = scene.App.Input.Handle(new TextInput((i & 1) == 0 ? "1" : "0", scene.App.Time.Elapsed));
            scene.App.Pump(TimeSpan.FromSeconds(2));
        }

        for (int i = 0; i < 100; i++)
        {
            Step(i);
        }

        _ = PerformanceAssert.DoesNotAllocate(1_000, Step);
        for (int i = 0; i < 100; i++)
        {
            Typing(i);
        }

        _ = PerformanceAssert.DoesNotAllocate(1_000, Typing);
        Assert.Equal("i0", scene.FocusedText());
    }

    private sealed class Scene : IAsyncDisposable
    {
        private readonly Dictionary<string, Element> _rows = [];
        private readonly Dictionary<NodeHandle, string> _names = [];
        private readonly Dictionary<string, int> _looks = [];
        private readonly Dictionary<string, IReadOnlySignal<bool>> _moving = [];
        private bool _horizontal;
        private int _rootKeys;

        private Scene(Signal<IReadOnlyList<string>> items, SelectionModel<string> selection)
        {
            Items = items;
            Selection = selection;
        }

        public HeadlessApp App { get; private set; } = null!;

        public Signal<IReadOnlyList<string>> Items { get; }

        public SelectionModel<string> Selection { get; }

        public Element Box { get; private set; }

        public Element Before { get; private set; }

        public Element After { get; private set; }

        // The list's virtualized rows.
        public IVirtualHost List => App.Tree.VirtualHostOf(Box.Node)!;

        public static async Task<Scene> StartAsync(
            SelectionMode mode,
            ListBoxOptions<string, string>? options = null,
            bool focusFirst = true,
            string? select = null,
            string[]? items = null,
            string? focus = null,
            bool groups = false,
            float paddingRight = 0,
            bool horizontal = false,
            int groupItems = 10,
            IEqualityComparer<IReadOnlyList<string>>? itemsComparer = null,
            HeadlessOptions? app = null
        )
        {
            var list = Signal.Create<IReadOnlyList<string>>(items ?? [.. Enumerable.Range(0, 100).Select(i => $"i{i}")], itemsComparer);
            var scene = new Scene(list, new SelectionModel<string>(mode)) { _horizontal = horizontal };
            if (horizontal)
            {
                options = (options ?? new ListBoxOptions<string, string>()) with { Orientation = SemanticsOrientation.Horizontal };
            }

            Element Root()
            {
                scene.Before = Box().Width(50).Height(20).Focusable();
                scene.Box = (
                    groups
                        ? ListBox(list, s => s, scene.Selection, scene.MakeRow, s => GroupOf(s, groupItems), scene.MakeHeader, options)
                        : ListBox(list, s => s, scene.Selection, scene.MakeRow, options)
                )
                    .Width(200)
                    .Height(200)
                    .Padding(0, 0, paddingRight, horizontal ? 20 : 0);
                scene.After = Box().Width(50).Height(20).Focusable();
                return Column(scene.Before, scene.Box, scene.After).On(KeyEventKind.Down, EventPhase.Bubble, (in KeyEvent e) => scene._rootKeys++);
            }

            scene.App = await HeadlessApp.StartAsync(Root, app);
            if (select is not null)
            {
                scene.Selection.Select(select);
            }

            _ = scene.App.PumpAndSettle();
            if (focusFirst)
            {
                _ = scene.App.Focus(scene.Row(focus ?? list.Get()[0]));
                _ = scene.App.PumpAndSettle();
            }

            return scene;
        }

        // The focused row and the selection, after each key.
        public string[] Keys(params (Key Key, KeyModifiers Modifiers)[] keys)
        {
            var seen = new string[keys.Length];
            for (int i = 0; i < keys.Length; i++)
            {
                _ = App.Keyboard.Press(keys[i].Key, keys[i].Modifiers);
                _ = App.PumpAndSettle();
                seen[i] = State();
            }

            return seen;
        }

        // Toggles the keys in their order: the last is the anchor.
        public void Preset(string keys)
        {
            foreach (string key in keys.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            {
                Selection.Toggle(key);
            }

            _ = App.PumpAndSettle();
        }

        public string State() => $"{FocusedText()} {SelectionText()}";

        // The key downs that reached the root while an action ran.
        public int KeysReachingTheRoot(Action act)
        {
            int before = _rootKeys;
            act();
            return _rootKeys - before;
        }

        // "[all]" when every item is selected.
        public string SelectionText() =>
            Selection.Count > 0 && Selection.Count == Items.Get().Count
                ? "[all]"
                : "[" + string.Join(' ', Selection.SelectedKeys(Items.Get(), s => s)) + "]";

        public string FocusedText()
        {
            NodeHandle focused = App.Tree.MainWindow.Focus.Focused;
            return _names.TryGetValue(focused, out string? name) ? name
                : focused == After.Node ? "after"
                : focused == Before.Node ? "before"
                : "other";
        }

        public Element Row(string item) => _rows[item];

        // Whether the item has a row made now.
        public bool HasRow(string item) => _rows.TryGetValue(item, out Element row) && App.Tree.Nodes.IsAlive(row.Node);

        // How many looks the list made for an item, and whether the last look made was of a selected item.
        public int LooksOf(string item) => _looks.TryGetValue(item, out int count) ? count : 0;

        public bool LastLookSelected { get; private set; }

        // The items of the given ones whose last look's IsMoving is true now.
        public string MovingOf(string items) =>
            string.Join(' ', items.Split(' ').Where(i => _moving.TryGetValue(i, out IReadOnlySignal<bool>? m) && m.Get()));

        // The IsMoving of the last look made for an item.
        public IReadOnlySignal<bool> MovingSignal(string item) => _moving[item];

        // The header of a group, "g0" to "g9".
        public Element Header(string group) => _rows["h:" + group];

        // The group of an item: "g" and its number divided by the items in a group, so that in groups of 10 i0 to i9 are g0.
        public static string GroupOf(string item, int groupItems) =>
            "g" + (int.Parse(item.AsSpan(1), CultureInfo.InvariantCulture) / groupItems).ToString(CultureInfo.InvariantCulture);

        public void Touch(PointerInputKind kind, int x, int y, PointerType type = PointerType.Touch)
        {
            App.Input.Handle(
                new PointerInput(
                    kind,
                    x,
                    y,
                    PointerButton.Left,
                    kind == PointerInputKind.Down ? PointerButtons.Left : PointerButtons.None,
                    KeyModifiers.None,
                    1,
                    TimeSpan.Zero,
                    type
                )
            );
            _ = App.PumpAndSettle();
        }

        public ValueTask DisposeAsync() => App.DisposeAsync();

        // A header as tall as a row, named by its group for assistive technology, with no text.
        private Element MakeHeader(string group)
        {
            Element header = Box().Width(200).Height(20).Accessible(new AccessibilityInfo { Role = SemanticsRole.Text, Name = group });
            _rows["h:" + group] = header;
            return header;
        }

        private Element MakeRow(ListRowLook<string> look)
        {
            string name = look.Item.Get();
            _looks[name] = LooksOf(name) + 1;
            LastLookSelected = look.IsSelected.Get();
            _moving[name] = look.IsMoving;

            // No text: a text needs HarfBuzz, which the headless tests on Linux and macOS do not load. A horizontal list's rows are 20
            // wide and as tall as the list less its padding.
            Element row = _horizontal ? Box().Width(20).Height(180) : Box().Width(200).Height(20);
            _rows[name] = row;
            _names[row.Node] = name;
            return row;
        }
    }
}
