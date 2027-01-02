using XylemUI.Primitives;
using XylemUI.Testing;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;

namespace XylemUI.Desktop.Tests;

// The editing of a data grid's cells (row DG1, design §13.1, "編集できる表", "編集の公開の形", "編集の始め方", and "編集の終わり方")
// over a headless window of 800 × 600. The grid is 400 × 300 between two focusable 50 × 20 boxes; its rows are "r0" to "r49", 20
// high, under headers 20 high. Column 0 ("Name") and column 2 ("Note") are typed columns of text that edit, column 1 only shows its
// cells, and each column is 100 wide. The app keeps the values in a dictionary, which the commit functions write; column 2 refuses
// an empty text with the reason "Required". The cells and editors hold text, so the tests are here and not in XylemUI.Primitives.Tests,
// which CI runs on Linux and macOS without HarfBuzz (testing rule).
public sealed class DataGridEditingTests
{
    /// <summary>
    /// F2 edits the current cell with the caret at the text's end; Enter commits through the column's function and moves to the cell
    /// below, and the row below takes the focus.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - r0 focused, so (r0, 0) is current; r0's name is "n0".
    ///
    /// Steps:
    /// - F2; type "x"; read whether the editor holds the focus. Enter; read the value, the current cell, and the focus.
    ///
    /// Expected:
    /// - The editor holds it. "n0x"; (r1, 0); r1 focused.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task F2_EditsWithTheCaretAtTheEnd_AndEnterCommitsAndMovesDown()
    {
        await using Scene scene = await Scene.StartAsync();
        scene.FocusRow("r0");

        scene.Press(Key.F2);
        scene.Type("x");
        bool editing = scene.EditorHasFocus("r0");
        scene.Press(Key.Enter);

        Assert.True(editing);
        Assert.Equal("n0x", scene.Values[("r0", 0)]);
        Assert.Equal(new DataGridCellKey<string, int>("r1", 0), scene.Current.Get());
        Assert.Equal(scene.RowOf("r1"), scene.App.Tree.MainWindow.Focus.Focused);
    }

    /// <summary>
    /// A click on the cell that is current edits it with its text all selected, so typing replaces it; a click on a cell that was
    /// not current only makes it current.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - r0 focused.
    ///
    /// Steps:
    /// - Click r2's name cell; read whether an editor shows. Click it again; type "z"; Enter; read the value.
    ///
    /// Expected:
    /// - No editor. "z".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ClickOnTheCurrentCell_EditsWithTheTextAllSelected()
    {
        await using Scene scene = await Scene.StartAsync();
        scene.FocusRow("r0");

        scene.Click(scene.Cell("r2", 0));
        bool first = scene.EditorHasFocus("r2");
        scene.Click(scene.Cell("r2", 0));
        scene.Type("z");
        scene.Press(Key.Enter);

        Assert.False(first);
        Assert.Equal("z", scene.Values[("r2", 0)]);
    }

    /// <summary>
    /// Esc cancels: the value stays as it was, the cell shows its text again, and the row takes the focus back.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - r0 focused.
    ///
    /// Steps:
    /// - F2; type "x"; Esc; read the value, whether r0's name cell is made and shows "n0", and the focus.
    ///
    /// Expected:
    /// - "n0"; it does; r0 focused.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Escape_CancelsAndGivesTheFocusBackToTheRow()
    {
        await using Scene scene = await Scene.StartAsync();
        scene.FocusRow("r0");

        scene.Press(Key.F2);
        scene.Type("x");
        scene.Press(Key.Escape);

        Assert.Equal("n0", scene.Values[("r0", 0)]);
        Assert.True(scene.App.Tree.Nodes.IsAlive(scene.Cell("r0", 0).Node));
        Assert.Equal(scene.RowOf("r0"), scene.App.Tree.MainWindow.Focus.Focused);
        Assert.False(scene.EditorHasFocus("r0"));
    }

    /// <summary>
    /// A value the column refuses keeps the cell in editing with the reason, which the editor's look reads; Enter then neither moves
    /// nor ends the editing, and a value it accepts ends it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - r0 focused, the current cell moved to (r0, 2), whose column refuses an empty text; its editor is the app's, which keeps the
    ///   look it is given.
    ///
    /// Steps:
    /// - F2; empty the look's value; Enter; read the look's error, the current cell, the value, and whether the editor holds the focus.
    ///   Write "ok" to the look's value; Enter; read the value and the current cell.
    ///
    /// Expected:
    /// - "Required"; (r0, 2); "t0"; it does. "ok"; (r1, 2).
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task RefusedValue_StaysInEditingWithTheReason()
    {
        await using Scene scene = await Scene.StartAsync();
        scene.FocusRow("r0");
        scene.Current.Set(new DataGridCellKey<string, int>("r0", 2));
        _ = scene.App.PumpAndSettle();

        scene.Press(Key.F2);
        DataGridEditorLook<string> look = scene.LastLook!.Value;
        look.Value.Set(string.Empty);
        scene.Press(Key.Enter);
        string? error = look.Error.Get();
        DataGridCellKey<string, int>? stayed = scene.Current.Get();
        string kept = scene.Values[("r0", 2)];
        bool editing = scene.EditorHasFocus("r0");
        look.Value.Set("ok");
        scene.Press(Key.Enter);

        Assert.Equal("Required", error);
        Assert.Equal(new DataGridCellKey<string, int>("r0", 2), stayed);
        Assert.Equal("t0", kept);
        Assert.True(editing);
        Assert.Equal("ok", scene.Values[("r0", 2)]);
        Assert.Equal(new DataGridCellKey<string, int>("r1", 2), scene.Current.Get());
    }

    /// <summary>
    /// An input the editor reports it cannot read refuses the commit with the editor's reason, without the column's function, and
    /// keeps the cell in editing; once the editor clears it, the commit goes through.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - r0 focused, (r0, 2) current, its editor the app's.
    ///
    /// Steps:
    /// - F2; write "t0!" to the look's value and "Not readable" to its input error; Enter; read the look's error, the commits the
    ///   column's function saw, the value, and the current cell. Clear the input error; Enter; read the value and the current cell.
    ///
    /// Expected:
    /// - "Not readable"; 0; "t0"; (r0, 2). "t0!"; (r1, 2).
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task InputErrorOfTheEditor_RefusesTheCommitWithoutTheColumn()
    {
        await using Scene scene = await Scene.StartAsync();
        scene.FocusRow("r0");
        scene.Current.Set(new DataGridCellKey<string, int>("r0", 2));
        _ = scene.App.PumpAndSettle();

        scene.Press(Key.F2);
        DataGridEditorLook<string> look = scene.LastLook!.Value;
        look.Value.Set("t0!");
        look.InputError.Set("Not readable");
        scene.Press(Key.Enter);
        string? error = look.Error.Get();
        int seen = scene.NoteCommits;
        string kept = scene.Values[("r0", 2)];
        DataGridCellKey<string, int>? stayed = scene.Current.Get();
        look.InputError.Set(null);
        scene.Press(Key.Enter);

        Assert.Equal("Not readable", error);
        Assert.Equal(0, seen);
        Assert.Equal("t0", kept);
        Assert.Equal(new DataGridCellKey<string, int>("r0", 2), stayed);
        Assert.Equal("t0!", scene.Values[("r0", 2)]);
        Assert.Equal(new DataGridCellKey<string, int>("r1", 2), scene.Current.Get());
    }

    /// <summary>
    /// Tab commits and edits the next editable cell, passing the column that only shows, then the next row's first; Shift and Tab go
    /// back; past the last row's last editable cell the focus leaves the grid.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - r48 focused, (r48, 0) current.
    ///
    /// Steps:
    /// - F2; Tab; read the current cell and whether an editor holds the focus. Tab; read the cell. Shift+Tab; read it. Tab, Tab; read
    ///   the cell. Tab; read the focus and whether an editor shows.
    ///
    /// Expected:
    /// - (r48, 2); it does. (r49, 0). (r48, 2). (r49, 2). The box after the grid; none.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Tab_CommitsAndEditsTheNextEditableCell()
    {
        await using Scene scene = await Scene.StartAsync();
        scene.Current.Set(new DataGridCellKey<string, int>("r48", 0));
        _ = scene.App.PumpAndSettle();
        _ = scene.App.Focus(scene.RowElement("r48"));
        _ = scene.App.PumpAndSettle();

        scene.Press(Key.F2);
        scene.Press(Key.Tab);
        DataGridCellKey<string, int>? across = scene.Current.Get();
        bool editing = scene.EditorHasFocus("r48");
        scene.Press(Key.Tab);
        DataGridCellKey<string, int>? next = scene.Current.Get();
        scene.Press(Key.Tab, KeyModifiers.Shift);
        DataGridCellKey<string, int>? back = scene.Current.Get();
        scene.Press(Key.Tab);
        scene.Press(Key.Tab);
        DataGridCellKey<string, int>? last = scene.Current.Get();
        scene.Press(Key.Tab);

        Assert.Equal(new DataGridCellKey<string, int>("r48", 2), across);
        Assert.True(editing);
        Assert.Equal(new DataGridCellKey<string, int>("r49", 0), next);
        Assert.Equal(new DataGridCellKey<string, int>("r48", 2), back);
        Assert.Equal(new DataGridCellKey<string, int>("r49", 2), last);
        Assert.Equal(scene.After.Node, scene.App.Tree.MainWindow.Focus.Focused);
        Assert.False(scene.EditorHasFocus("r49"));
    }

    /// <summary>
    /// The focus leaving the grid commits the editing (the owner's decision on Issue #1822's comment 8066284800).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - r0 focused.
    ///
    /// Steps:
    /// - F2; type "y"; focus the box before the grid; read the value and the focus.
    ///
    /// Expected:
    /// - "n0y"; the box before.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task FocusLeavingTheGrid_Commits()
    {
        await using Scene scene = await Scene.StartAsync();
        scene.FocusRow("r0");

        scene.Press(Key.F2);
        scene.Type("y");
        _ = scene.App.Focus(scene.Before);
        _ = scene.App.PumpAndSettle();

        Assert.Equal("n0y", scene.Values[("r0", 0)]);
        Assert.Equal(scene.Before.Node, scene.App.Tree.MainWindow.Focus.Focused);
    }

    /// <summary>
    /// A press on another cell while editing commits first and then moves there; with a refused value it stays in editing and the
    /// current cell does not move (the owner's decision on Issue #1822's comment 8016568816).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - r0 focused, (r0, 2) current, its editor the app's.
    ///
    /// Steps:
    /// - F2; empty the look's value; click r3's name cell; read the current cell. Write "fine"; click r3's name cell; read the value
    ///   and the current cell.
    ///
    /// Expected:
    /// - (r0, 2). "fine"; (r3, 0).
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task PressOnAnotherCell_CommitsFirst_AndARefusedValueStays()
    {
        await using Scene scene = await Scene.StartAsync();
        scene.FocusRow("r0");
        scene.Current.Set(new DataGridCellKey<string, int>("r0", 2));
        _ = scene.App.PumpAndSettle();

        scene.Press(Key.F2);
        DataGridEditorLook<string> look = scene.LastLook!.Value;
        look.Value.Set(string.Empty);
        scene.Click(scene.Cell("r3", 0));
        DataGridCellKey<string, int>? stayed = scene.Current.Get();
        look.Value.Set("fine");
        scene.Click(scene.Cell("r3", 0));

        Assert.Equal(new DataGridCellKey<string, int>("r0", 2), stayed);
        Assert.Equal("fine", scene.Values[("r0", 2)]);
        Assert.Equal(new DataGridCellKey<string, int>("r3", 0), scene.Current.Get());
    }

    /// <summary>
    /// F2 on a cell of a column that only shows does nothing (design §13.1, "読むだけのセル"; WCT's DataGrid.cs lines 7146 to 7148).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - r0 focused, (r0, 1) current.
    ///
    /// Steps:
    /// - F2; read the focus.
    ///
    /// Expected:
    /// - r0 focused.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task F2_OnAColumnThatOnlyShows_DoesNothing()
    {
        await using Scene scene = await Scene.StartAsync();
        scene.FocusRow("r0");
        scene.Press(Key.Right);

        scene.Press(Key.F2);

        Assert.Equal(new DataGridCellKey<string, int>("r0", 1), scene.Current.Get());
        Assert.Equal(scene.RowOf("r0"), scene.App.Tree.MainWindow.Focus.Focused);
    }

    /// <summary>
    /// The list's keys pass by the editor: Space and Down go to the text field, so the selection and the current row stay.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - r0 focused, nothing selected.
    ///
    /// Steps:
    /// - F2; press Space and Down; read the selection, the current cell, and whether the editor holds the focus.
    ///
    /// Expected:
    /// - Nothing selected; (r0, 0); it does.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ListKeys_PassByTheEditor()
    {
        await using Scene scene = await Scene.StartAsync();
        scene.FocusRow("r0");
        scene.Selection.Clear();
        _ = scene.App.PumpAndSettle();

        scene.Press(Key.F2);
        scene.Press(Key.Space);
        scene.Press(Key.Down);

        Assert.Equal(0, scene.Selection.Count);
        Assert.Equal(new DataGridCellKey<string, int>("r0", 0), scene.Current.Get());
        Assert.True(scene.EditorHasFocus("r0"));
    }

    /// <summary>
    /// The editing row stays made while it scrolls out of view, and keeps what was typed (design §13.1, "編集の途中の行が見えなくなる時").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - r0 focused.
    ///
    /// Steps:
    /// - F2; type "w"; scroll the rows down 600; read whether r0's name cell is made. Scroll back to 0; Enter; read the value.
    ///
    /// Expected:
    /// - It is. "n0w".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task EditingRow_StaysMadeOutOfView()
    {
        await using Scene scene = await Scene.StartAsync();
        scene.FocusRow("r0");

        scene.Press(Key.F2);
        scene.Type("w");
        scene.Scroll.ScrollTo(new System.Numerics.Vector2(0, 600));
        _ = scene.App.PumpAndSettle();
        bool made = scene.App.Tree.Nodes.IsAlive(scene.Cell("r0", 0).Node);
        scene.Scroll.ScrollTo(System.Numerics.Vector2.Zero);
        _ = scene.App.PumpAndSettle();
        scene.Press(Key.Enter);

        Assert.True(made);
        Assert.Equal("n0w", scene.Values[("r0", 0)]);
    }

    /// <summary>
    /// An editor that opens a popup keeps the editing while the focus is in the popup, which counts as inside the grid: a select's
    /// list opens, takes a choice from the keys, closes, and the editing commits on Tab.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A grid with column 3, whose editor is a select; r0 focused, (r0, 3) current, its value "a".
    ///
    /// Steps:
    /// - F2; Enter, which opens the list; read the popups and the value. Down; Enter; read the popups and whether the editor holds the
    ///   focus. Tab; read the value.
    ///
    /// Expected:
    /// - One popup; "a". None; it does. "b".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task SelectEditor_KeepsTheEditingWhileItsListIsOpen()
    {
        await using Scene scene = await Scene.StartAsync(kinds: true);
        scene.FocusRow("r0");
        scene.Current.Set(new DataGridCellKey<string, int>("r0", 3));
        _ = scene.App.PumpAndSettle();

        scene.Press(Key.F2);
        scene.Press(Key.Enter);
        int opened = scene.App.Popups.Count;
        string during = scene.Values[("r0", 3)];
        scene.Press(Key.Down);
        scene.Press(Key.Enter);
        int closed = scene.App.Popups.Count;
        bool editing = scene.EditorHasFocus("r0");
        scene.Press(Key.Tab);

        Assert.Equal((1, "a"), (opened, during));
        Assert.Equal((0, true), (closed, editing));
        Assert.Equal("b", scene.Values[("r0", 3)]);
    }

    /// <summary>
    /// A press on an option in the select's list chooses it and keeps the editing; Esc closes only the list, and a second Esc cancels
    /// the editing, so the chosen value is not written.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A grid with column 3, whose editor is a select; r0 focused, (r0, 3) current, its value "a".
    ///
    /// Steps:
    /// - F2; Enter; click the third option; read the popups and whether the editor holds the focus. Enter; Esc; read the popups and
    ///   whether the editor holds the focus. Esc; read the value and the focus.
    ///
    /// Expected:
    /// - None; it does. None; it does. "a"; r0 focused.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task SelectEditor_PressInTheListKeepsTheEditing_AndEscapeClosesTheListFirst()
    {
        await using Scene scene = await Scene.StartAsync(kinds: true);
        scene.FocusRow("r0");
        scene.Current.Set(new DataGridCellKey<string, int>("r0", 3));
        _ = scene.App.PumpAndSettle();

        scene.Press(Key.F2);
        scene.Press(Key.Enter);
        scene.Click(scene.App.FindByRole(SemanticsRole.ListBoxItem)[2]);
        (int, bool) chosen = (scene.App.Popups.Count, scene.EditorHasFocus("r0"));
        scene.Press(Key.Enter);
        scene.Press(Key.Escape);
        (int, bool) closed = (scene.App.Popups.Count, scene.EditorHasFocus("r0"));
        scene.Press(Key.Escape);

        Assert.Equal((0, true), chosen);
        Assert.Equal((0, true), closed);
        Assert.Equal("a", scene.Values[("r0", 3)]);
        Assert.Equal(scene.RowOf("r0"), scene.App.Tree.MainWindow.Focus.Focused);
    }

    /// <summary>
    /// A press in the editor that is released outside it clicks nothing, and leaves nothing for a later click: a click of assistive
    /// technology on another row is a click on that row, which selects it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - r0 focused and selected, (r0, 2) current; F2, so that its editor, the scene's box, which lets presses pass to the row, holds the
    ///   focus.
    ///
    /// Steps:
    /// - Move the pointer to the editor's center, press, move it onto the box after the grid, and release; settle. Click r3's row as
    ///   assistive technology does; settle; read the selection.
    ///
    /// Expected:
    /// - One row selected, r3.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task PressInTheEditorReleasedOutside_LeavesNothingForAClickOfAssistiveTechnology()
    {
        await using Scene scene = await Scene.StartAsync();
        scene.FocusRow("r0");
        scene.Selection.Select("r0");
        scene.Current.Set(new DataGridCellKey<string, int>("r0", 2));
        _ = scene.App.PumpAndSettle();
        scene.Press(Key.F2);

        (int x, int y) = scene.App.CenterOf(new Element(scene.App.Tree, scene.App.Tree.MainWindow.Focus.Focused));
        scene.App.Pointer.Move(x, y);
        scene.App.Pointer.Down();
        (int ax, int ay) = scene.App.CenterOf(scene.After);
        scene.App.Pointer.Move(ax, ay);
        scene.App.Pointer.Up();
        _ = scene.App.PumpAndSettle();
        scene.App.Input.ClickFromKey(scene.RowOf("r3"), TimeSpan.Zero);
        _ = scene.App.PumpAndSettle();

        Assert.Equal((1, true), (scene.Selection.Count, scene.Selection.IsSelected("r3")));
    }

    /// <summary>
    /// A refused value's reason shows in a tooltip near the editor, which describes the editor while it shows, and the focus stays in
    /// the editor; the tooltip goes when a value is taken, and when Esc cancels the editing.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - r0 focused and selected, (r0, 2) current, whose commit refuses an empty value with "Required".
    ///
    /// Steps:
    /// - F2; empty the look's value; Enter; read the popups, the tooltip's text, the editor's description, and whether the editor
    ///   holds the focus. Write "ok"; Enter; read the popups. Then on (r1, 2): F2; empty it; Enter; Esc; read the popups and the
    ///   editor's description.
    ///
    /// Expected:
    /// - 1 popup whose text is "Required", which describes the editor, which holds the focus; then 0 popups; after Esc 0 popups.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task RefusedValue_ShowsItsReasonInATooltip_UntilTakenOrCancelled()
    {
        await using Scene scene = await Scene.StartAsync();
        scene.FocusRow("r0");
        scene.Current.Set(new DataGridCellKey<string, int>("r0", 2));
        _ = scene.App.PumpAndSettle();

        scene.Press(Key.F2);
        scene.LastLook!.Value.Value.Set(string.Empty);
        scene.Press(Key.Enter);
        Element editor = new(scene.App.Tree, scene.App.Tree.MainWindow.Focus.Focused);
        string?[] described = [.. scene.App.AccessibilityOf(editor).DescribedBy.Select(e => scene.App.AccessibilityOf(e).Name)];
        (int, string?[], bool) refused = (scene.App.Popups.Count, described, scene.EditorHasFocus("r0"));
        scene.LastLook!.Value.Value.Set("ok");
        scene.Press(Key.Enter);
        int taken = scene.App.Popups.Count;
        scene.Press(Key.F2);
        scene.LastLook!.Value.Value.Set(string.Empty);
        scene.Press(Key.Enter);
        int again = scene.App.Popups.Count;
        scene.Press(Key.Escape);

        Assert.Equal((1, true), (refused.Item1, refused.Item3));
        Assert.Equal(["Required"], refused.Item2);
        Assert.Equal((0, 1, 0), (taken, again, scene.App.Popups.Count));
    }

    /// <summary>
    /// Only the editing cell holds an error frame: the grid makes it when the editing begins, last in the cell, shown while a refused
    /// commit's reason stands, and takes it out when the editing ends; no other cell asks for one (design §13.1, "受け付けられない値の見せ方").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - r0 focused and selected, (r0, 2) current, whose commit refuses an empty value; the grid's error frame recorded.
    ///
    /// Steps:
    /// - Read the frames; F2, and read them, the frame's parent and next sibling, and whether it shows; empty the value and press
    ///   Enter, and read whether it shows; Esc, and read whether the frame is alive and the frames.
    ///
    /// Expected:
    /// - 0 frames; then 1, whose parent is the editor's, with no node after it, not shown; shown; then not alive, and still 1 frame.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ErrorFrame_IsMadeForTheEditingCellAlone_AndGoesWithTheEditing()
    {
        await using Scene scene = await Scene.StartAsync();
        scene.FocusRow("r0");
        scene.Current.Set(new DataGridCellKey<string, int>("r0", 2));
        _ = scene.App.PumpAndSettle();
        int before = scene.ErrorFrames.Count;

        scene.Press(Key.F2);
        (Element frame, IReadOnlySignal<bool> shown) = scene.ErrorFrames[0];
        ref UiNode node = ref scene.App.Tree.Nodes.GetRef(frame.Node);
        (NodeHandle, NodeHandle, bool) made = (node.Parent, node.NextSibling, shown.Get());
        NodeHandle editorParent = scene.App.Tree.Nodes.GetRef(scene.App.Tree.MainWindow.Focus.Focused).Parent;
        scene.LastLook!.Value.Value.Set(string.Empty);
        scene.Press(Key.Enter);
        bool refused = shown.Get();
        scene.Press(Key.Escape);

        Assert.Equal((0, 1), (before, scene.ErrorFrames.Count));
        Assert.Equal((editorParent, default(NodeHandle), false), made);
        Assert.True(refused);
        Assert.False(scene.App.Tree.Nodes.IsAlive(frame.Node));
    }

    /// <summary>
    /// In a grid inside a dialog or a flyout, Enter, Tab, and Esc are the editing's: Enter commits and moves down, Tab commits and moves
    /// to the next editable cell, and Esc cancels; the dialog or the flyout stays open.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The grid in an open dialog or flyout; r0 focused and selected, (r0, 0) current; F2, then "x" typed.
    ///
    /// Steps:
    /// - Press the key; read column 0's value of r0, the current cell, whether the dialog or the flyout is open, and whether an editor
    ///   holds the focus.
    ///
    /// Expected:
    /// - Enter: "n0x", (r1, 0), open, no editor. Tab: "n0x", (r0, 2), open, (r0, 2)'s editor. Esc: "n0", (r0, 0), open, no editor.
    /// </remarks>
    /// <param name="host">The dialog or the flyout.</param>
    /// <param name="key">The key.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(Host.Dialog, Key.Enter)]
    [InlineData(Host.Dialog, Key.Tab)]
    [InlineData(Host.Dialog, Key.Escape)]
    [InlineData(Host.Flyout, Key.Enter)]
    [InlineData(Host.Flyout, Key.Tab)]
    [InlineData(Host.Flyout, Key.Escape)]
    public async Task InADialogOrAFlyout_EnterTabAndEsc_AreTheEditings(Host host, Key key)
    {
        await using Scene scene = await Scene.StartAsync(host: host);
        scene.FocusRow("r0");
        scene.Current.Set(new DataGridCellKey<string, int>("r0", 0));
        _ = scene.App.PumpAndSettle();
        scene.Press(Key.F2);
        scene.Type("x");

        scene.Press(key);

        (string, DataGridCellKey<string, int>?, bool, bool) expected = key switch
        {
            Key.Enter => ("n0x", new DataGridCellKey<string, int>("r1", 0), true, false),
            Key.Tab => ("n0x", new DataGridCellKey<string, int>("r0", 2), true, true),
            _ => ("n0", new DataGridCellKey<string, int>("r0", 0), true, false),
        };
        bool editing = key == Key.Tab ? scene.EditorHasFocus("r0") : scene.EditorHasFocus("r0") || scene.EditorHasFocus("r1");
        Assert.Equal(expected, (scene.Values[("r0", 0)], scene.Current.Peek(), scene.HostOpen.Peek(), editing));
    }

    /// <summary>
    /// A cell in editing whose column scrolls out of the columns' range stays, with its text and caret: back at its column, the typing
    /// goes on where it stopped.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The grid with 20 more columns that only show their cells, 2,300 wide in a view of 400; r0 focused, so (r0, 0) is current.
    ///
    /// Steps:
    /// - F2; type "x"; read the editor's node. Scroll to 1,500 across; settle; read whether the node is alive and holds the focus.
    ///   Scroll back to 0; settle; type "y"; Enter; read the value.
    ///
    /// Expected:
    /// - Alive with the focus outside the range; "n0xy".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ACellInEditing_ScrolledOutAndBack_KeepsItsTextAndCaret()
    {
        await using Scene scene = await Scene.StartAsync(wide: 20);
        scene.FocusRow("r0");
        scene.Press(Key.F2);
        scene.Type("x");
        NodeHandle editor = scene.App.Tree.MainWindow.Focus.Focused;

        scene.Scroll.ScrollTo(new System.Numerics.Vector2(1_500, 0));
        _ = scene.App.PumpAndSettle();
        bool alive = scene.App.Tree.Nodes.IsAlive(editor) && scene.App.Tree.MainWindow.Focus.Focused == editor;
        scene.Scroll.ScrollTo(System.Numerics.Vector2.Zero);
        _ = scene.App.PumpAndSettle();
        scene.Type("y");
        scene.Press(Key.Enter);

        Assert.True(alive);
        Assert.Equal("n0xy", scene.Values[("r0", 0)]);
    }

    /// <summary>
    /// The current cell stays when its column scrolls out of the columns' range, and the row's active descendant, which assistive
    /// technology reads, is still that cell.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The grid of <see cref="ACellInEditing_ScrolledOutAndBack_KeepsItsTextAndCaret"/>; r0 focused, so (r0, 0) is current; its cell
    ///   and the row read (the scene finds a row by its column-1 content, which the scroll takes out).
    ///
    /// Steps:
    /// - Scroll to 1,500 across; settle; read whether the cell's node is alive, and the row's active descendant.
    ///
    /// Expected:
    /// - Alive; the active descendant is the cell.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task TheCurrentCell_ScrolledOut_StaysTheRowsActiveDescendant()
    {
        await using Scene scene = await Scene.StartAsync(wide: 20);
        scene.FocusRow("r0");
        Element cell = scene.Cell("r0", 0);
        Element row = scene.RowElement("r0");

        scene.Scroll.ScrollTo(new System.Numerics.Vector2(1_500, 0));
        _ = scene.App.PumpAndSettle();

        Assert.True(scene.App.Tree.Nodes.IsAlive(cell.Node));
        Assert.Equal(cell.Node, scene.App.AccessibilityOf(row).ActiveDescendant.Node);
    }

    /// <summary>
    /// The cell that was current goes once the current cell moved, when its column is outside the columns' range.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The grid of <see cref="ACellInEditing_ScrolledOutAndBack_KeepsItsTextAndCaret"/>; r0 focused, so (r0, 0) is current; its cell
    ///   read; scrolled to 1,500 across and settled, so that the cell is kept outside the range.
    ///
    /// Steps:
    /// - Make (r0, 112), the column at x 1,500, current; settle; read whether the old cell's node is alive, and the row's active
    ///   descendant.
    ///
    /// Expected:
    /// - Not alive; the active descendant is the cell of (r0, 112).
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task TheFormerCurrentCell_GoesWhenTheCurrentCellMoves()
    {
        await using Scene scene = await Scene.StartAsync(wide: 20);
        scene.FocusRow("r0");
        Element cell = scene.Cell("r0", 0);
        Element row = scene.RowElement("r0");
        scene.Scroll.ScrollTo(new System.Numerics.Vector2(1_500, 0));
        _ = scene.App.PumpAndSettle();
        bool kept = scene.App.Tree.Nodes.IsAlive(cell.Node);

        scene.Current.Set(new DataGridCellKey<string, int>("r0", 112));
        _ = scene.App.PumpAndSettle();

        Assert.True(kept);
        Assert.False(scene.App.Tree.Nodes.IsAlive(cell.Node));
        Element active = scene.App.AccessibilityOf(row).ActiveDescendant;
        Assert.Equal(15, scene.App.AccessibilityTree().Find(active.Node)?.ColumnIndex);
    }

    // Where the scene's grid is.
    public enum Host
    {
        Root,
        Dialog,
        Flyout,
    }

    private sealed class Scene : IAsyncDisposable
    {
        private readonly Dictionary<(string Row, int Column), Element> _cells = [];

        public HeadlessApp App { get; private set; } = null!;

        public SelectionModel<string> Selection { get; } = new(SelectionMode.Single);

        // Whether the dialog or the flyout that holds the grid is open.
        public Signal<bool> HostOpen { get; } = Signal.Create(true);

        public Signal<DataGridCellKey<string, int>?> Current { get; } = Signal.Create<DataGridCellKey<string, int>?>(null);

        public Dictionary<(string Row, int Column), string> Values { get; } = [];

        public IReadOnlyList<string> Rows { get; } = [.. Enumerable.Range(0, 50).Select(i => $"r{i}")];

        public Element Before { get; private set; }

        public Element After { get; private set; }

        // How many times column 2's commit function ran.
        public int NoteCommits { get; set; }

        // The look the app's editor of column 2 was given last.
        public DataGridEditorLook<string>? LastLook { get; private set; }

        public ScrollState Scroll { get; private set; } = null!;

        // The error frames the grid asked for, and whether each was told to show.
        public List<(Element Frame, IReadOnlySignal<bool> Shown)> ErrorFrames { get; } = [];

        // The grid is in the window's root, or in an open dialog or flyout (whose anchor is the box after the grid's place). With
        // wide, that many columns 100 wide that only show their cells (keys 100 and on) follow the others.
        public static async Task<Scene> StartAsync(bool kinds = false, Host host = Host.Root, int wide = 0)
        {
            var scene = new Scene();
            foreach (string row in scene.Rows)
            {
                scene.Values[(row, 0)] = "n" + row[1..];
                scene.Values[(row, 2)] = "t" + row[1..];
                scene.Values[(row, 3)] = "a";
            }

            IDataGridColumn<string, int>[] columns =
            [
                new DataGridColumn<string, int, string>(
                    0,
                    () => Box().Height(20),
                    row => scene.Values[(row, 0)],
                    Signal.Create(ColumnWidth.Fixed(100))
                )
                {
                    Commit = (row, value) =>
                    {
                        scene.Values[(row, 0)] = value;
                        return null;
                    },
                },
                new TableColumn<string, int>(1, () => Box().Height(20), item => scene.Made(item.Get(), 1), Signal.Create(ColumnWidth.Fixed(100))),
                new DataGridColumn<string, int, string>(
                    2,
                    () => Box().Height(20),
                    row => scene.Values[(row, 2)],
                    Signal.Create(ColumnWidth.Fixed(100))
                )
                {
                    Commit = (row, value) =>
                    {
                        scene.NoteCommits++;
                        if (value.Length == 0)
                        {
                            return "Required";
                        }

                        scene.Values[(row, 2)] = value;
                        return null;
                    },
                    Editor = look =>
                    {
                        scene.LastLook = look;
                        return Box().Width(100).Height(20).Focusable();
                    },
                },
            ];
            if (kinds)
            {
                // Column 3 ("Kind"), whose editor is a select of "a", "b", and "c", which opens its list in a popup.
                columns =
                [
                    .. columns,
                    new DataGridColumn<string, int, string>(
                        3,
                        () => Box().Height(20),
                        row => scene.Values[(row, 3)],
                        Signal.Create(ColumnWidth.Fixed(100))
                    )
                    {
                        Commit = (row, value) =>
                        {
                            scene.Values[(row, 3)] = value;
                            return null;
                        },
                        Editor = look => Select(look.Value, ["a", "b", "c"], kind => Box().Width(60).Height(20)).Width(100),
                    },
                ];
            }

            for (int i = 0; i < wide; i++)
            {
                columns =
                [
                    .. columns,
                    new TableColumn<string, int>(
                        100 + i,
                        () => Box().Height(20),
                        _ => Box().Width(100).Height(20),
                        Signal.Create(ColumnWidth.Fixed(100))
                    ),
                ];
            }

            var options = new DataGridOptions<string, string, int>
            {
                CurrentCell = scene.Current,
                ErrorFrame = shown =>
                {
                    Element frame = Box().Absolute(0, 0, 0, 0);
                    scene.ErrorFrames.Add((frame, shown));
                    return frame;
                },
            };
            scene.App = await HeadlessApp.StartAsync(() =>
            {
                scene.Before = Box().Width(50).Height(20).Focusable();
                scene.After = Box().Width(50).Height(20).Focusable();
                Element grid = DataGrid(
                        Signal.Create(scene.Rows),
                        s => s,
                        Signal.Create<IReadOnlyList<IDataGridColumn<string, int>>>(columns),
                        scene.Selection,
                        options
                    )
                    .Width(400)
                    .Height(300);
                return host switch
                {
                    Host.Dialog => Column(scene.Before, Dialog(scene.HostOpen, () => grid), scene.After),
                    Host.Flyout => Column(scene.Before, scene.After.Flyout(scene.HostOpen, () => grid)),
                    _ => Column(scene.Before, grid, scene.After),
                };
            });
            _ = scene.App.PumpAndSettle();
            scene.Scroll = scene.App.Tree.ScrollStateOf(scene.App.Tree.Nodes.GetRef(scene.RowOf("r0")).Parent)!;
            return scene;
        }

        public ValueTask DisposeAsync() => App.DisposeAsync();

        public void Press(Key key, KeyModifiers modifiers = KeyModifiers.None)
        {
            _ = App.Keyboard.Press(key, modifiers);
            _ = App.PumpAndSettle();
        }

        public void Type(string text)
        {
            _ = App.Keyboard.Type(text);
            _ = App.PumpAndSettle();
        }

        public void Click(Element element)
        {
            App.Pointer.Click(element);
            _ = App.PumpAndSettle();
        }

        public void FocusRow(string row)
        {
            _ = App.Focus(RowElement(row));
            _ = App.PumpAndSettle();
        }

        // A cell of the row: column 1's content, which the scene makes, or the cell node a grid's cell is (the nearest node with the
        // role GridCell above column 1's content, at the column's place).
        public Element Cell(string row, int column)
        {
            NodeHandle shown = _cells[(row, 1)].Node;
            NodeHandle rowNode = RowOf(row);
            AccessibilityTree tree = App.AccessibilityTree();
            for (NodeHandle child = App.Tree.Nodes.GetRef(rowNode).FirstChild; !child.IsNone; child = App.Tree.Nodes.GetRef(child).NextSibling)
            {
                if (tree.Find(child) is { Role: SemanticsRole.GridCell, ColumnIndex: var index } && index == column)
                {
                    return new Element(App.Tree, child);
                }
            }

            return column == 1 ? _cells[(row, 1)] : throw new InvalidOperationException($"No cell ({row}, {column}) is made; {shown}.");
        }

        // A row's node: the nearest node with the role Row above its column-1 content.
        public NodeHandle RowOf(string row)
        {
            for (NodeHandle at = _cells[(row, 1)].Node; ; at = App.Tree.Nodes.GetRef(at).Parent)
            {
                if (App.AccessibilityTree().Find(at) is { Role: SemanticsRole.Row })
                {
                    return at;
                }
            }
        }

        public Element RowElement(string row) => new(App.Tree, RowOf(row));

        // Whether the focus is in the row and not on the row itself: on its editor.
        public bool EditorHasFocus(string row)
        {
            NodeHandle rowNode = RowOf(row);
            NodeHandle focused = App.Tree.MainWindow.Focus.Focused;
            if (focused == rowNode)
            {
                return false;
            }

            for (NodeHandle at = focused; !at.IsNone && App.Tree.Nodes.IsAlive(at); at = App.Tree.Nodes.GetRef(at).Parent)
            {
                if (at == rowNode)
                {
                    return true;
                }
            }

            return false;
        }

        private Element Made(string row, int column)
        {
            Element cell = Box().Width(100).Height(20);
            _cells[(row, column)] = cell;
            return cell;
        }
    }
}
