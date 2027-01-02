using System.Globalization;
using XylemUI.Primitives;
using XylemUI.Testing;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;

namespace XylemUI.Desktop.Tests;

// The filter of a data grid's rows (design §13.1, "絞り込みの形"), row DG1c, over a headless window of 800 × 600. The grid is 800 × 300
// under a focusable 50 × 20 box; its rows are "r0" to "r5", 20 high, under headers 20 high, and each column is 90 wide. The columns, by
// key: 0 City (text, editable); 1 a column that only shows a box the scene makes, to find the rows by; 2 Owner (text); 3 Score (double,
// formatted with no decimals); 4 Tag (text) that cannot filter. In the rows' order the cities are "Tokyo", "Osaka", "Tokyo", null, "",
// "Osaka", the owners "Ann", "Bob", "Cid", "Ann", "Bob", "Dan", and the scores 1.0001, 1.0002, 2, 3, 2, 10. The cells, the panel's
// search field, and its list hold text, so the tests are here and not in XylemUI.Primitives.Tests (testing rule).
public sealed class DataGridFilterTests
{
    /// <summary>
    /// The app's filter hides the rows whose cell text its column hides, and the other rows keep the items' order.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The grid, with no filter.
    ///
    /// Steps:
    /// - Write a filter that hides "Osaka" in City; read the rows. Write one that also hides "Ann" in Owner; read the rows.
    ///
    /// Expected:
    /// - r0, r2, r3, r4; then r2, r4.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task AppFilter_HidesTheRowsOfTheHiddenTexts()
    {
        await using Scene scene = await Scene.StartAsync();

        scene.SetFilter(Hide(0, "Osaka"));
        string[] one = scene.Order();
        scene.SetFilter(Hide(0, "Osaka"), Hide(2, "Ann"));

        Assert.Equal(["r0", "r2", "r3", "r4"], one);
        Assert.Equal(["r2", "r4"], scene.Order());
    }

    /// <summary>
    /// The list of a column's filter holds the texts of its cells in the rows the other columns' filters leave, in the column's
    /// order, each once.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The grid, with "Osaka" hidden in City.
    ///
    /// Steps:
    /// - Open Owner's filter with Alt+Down on its header; read the list's names.
    ///
    /// Expected:
    /// - Ann, Bob, Cid: Dan's row is hidden by City, and Bob shows through r4.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ValueList_HoldsTheTextsOfTheRowsTheOtherColumnsLeave()
    {
        await using Scene scene = await Scene.StartAsync();
        scene.SetFilter(Hide(0, "Osaka"));

        scene.Open(2);

        Assert.Equal(["Ann", "Bob", "Cid"], scene.Values());
    }

    /// <summary>
    /// Values whose cell text is the same are one entry of the list, in the column's order; an empty text and a null with the default
    /// text are one "(Blanks)" entry, last.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The grid, with no filter.
    ///
    /// Steps:
    /// - Open Score's filter; read the names. Close it with Escape; open City's; read the names.
    ///
    /// Expected:
    /// - 1, 2, 3, 10 (1.0001 and 1.0002 both show 1; 10 after 3 by the numbers' order); then Osaka, Tokyo, (Blanks).
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ValueList_MergesEqualTexts_AndPutsTheBlanksLast()
    {
        await using Scene scene = await Scene.StartAsync();

        scene.Open(3);
        string[] scores = scene.Values();
        scene.Press(Key.Escape);
        scene.Open(0);

        Assert.Equal(["1", "2", "3", "10"], scores);
        Assert.Equal(["Osaka", "Tokyo", "(Blanks)"], scene.Values());
    }

    /// <summary>
    /// The panel opens with the focus in its search field and the values checked whose rows show; unchecking a value and OK hides its
    /// rows, writes the app's signal, and closes the panel with the focus back on the header.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The grid, with no filter.
    ///
    /// Steps:
    /// - Open City's filter; read the focus and the checks. Press Osaka; press OK; read the rows, the signal, the popups, and the
    ///   focus.
    ///
    /// Expected:
    /// - The search field "Search"; all three checked. r0, r2, r3, r4; [(0, {Osaka})]; none; City's header.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task UncheckAndOk_HidesTheRows_AndReturnsToTheHeader()
    {
        await using Scene scene = await Scene.StartAsync();

        scene.Open(0);
        AccessibilityNodeInfo focused = scene.Focused();
        bool[] checks = scene.Checks();
        scene.Click(scene.Value("Osaka"));
        scene.Click(scene.Button("OK"));

        Assert.Equal((SemanticsRole.Edit, "Search"), (focused.Role, focused.Name));
        Assert.Equal([true, true, true], checks);
        Assert.Equal(["r0", "r2", "r3", "r4"], scene.Order());
        Assert.Equal([Hide(0, "Osaka")], scene.Filter.Get());
        Assert.Empty(scene.App.Popups);
        Assert.True(scene.App.AccessibilityOf(scene.Header(0)).IsFocused);
    }

    /// <summary>
    /// Cancel and Escape close the panel and change nothing; the focus goes back to the header.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The grid, with no filter.
    ///
    /// Steps:
    /// - Open City's filter, uncheck Osaka, press Cancel; read the rows and the signal. Open it again, uncheck Tokyo, press Escape;
    ///   read the rows, the popups, and the focus.
    ///
    /// Expected:
    /// - All six rows and no filter, both times; no popup; City's header holds the focus.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task CancelAndEscape_ChangeNothing()
    {
        await using Scene scene = await Scene.StartAsync();

        scene.Open(0);
        scene.Click(scene.Value("Osaka"));
        scene.Click(scene.Button("Cancel"));
        string[] cancelled = scene.Order();
        int written = scene.Filter.Get().Count;
        scene.Open(0);
        scene.Click(scene.Value("Tokyo"));
        scene.Press(Key.Escape);

        Assert.Equal(Scene.AllRows, cancelled);
        Assert.Equal(0, written);
        Assert.Equal(Scene.AllRows, scene.Order());
        Assert.Empty(scene.Filter.Get());
        Assert.Empty(scene.App.Popups);
        Assert.True(scene.App.AccessibilityOf(scene.Header(0)).IsFocused);
    }

    /// <summary>
    /// The filter remembers the hidden texts, so a row with a text new to the column shows.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The grid, with "Tokyo" hidden in City, over a list signal.
    ///
    /// Steps:
    /// - Add r6 with the city "Nagoya" at the end; read the rows.
    ///
    /// Expected:
    /// - r1, r3, r4, r5, r6.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task NewText_Shows()
    {
        await using Scene scene = await Scene.StartAsync(spliced: true);
        scene.SetFilter(Hide(0, "Tokyo"));

        scene.Add("r6", "Nagoya");

        Assert.Equal(["r1", "r3", "r4", "r5", "r6"], scene.Order());
    }

    /// <summary>
    /// A search shows the values whose text holds it, all checked; OK then keeps the rows of the values it shows checked, and hides
    /// the rest of the list; emptying the search brings the checks from before it back.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The grid, with no filter.
    ///
    /// Steps:
    /// - Open Owner's filter; uncheck Cid; press the search field and type "b"; read the names and checks. Empty the search; read the
    ///   checks. Type "n"; press OK; read the rows.
    ///
    /// Expected:
    /// - Bob, checked (case ignored). Ann, Bob, Dan checked and Cid not. Ann and Dan show and are checked: r0, r3, r5.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Search_ChecksWhatItShows_AndOkKeepsOnlyThose()
    {
        await using Scene scene = await Scene.StartAsync();

        scene.Open(2);
        scene.Click(scene.Value("Cid"));
        scene.Click(scene.Search());
        scene.Type("b");
        (string[] Values, bool[] Checks) searched = (scene.Values(), scene.Checks());
        scene.Erase(1);
        bool[] restored = scene.Checks();
        scene.Type("n");
        scene.Click(scene.Button("OK"));

        Assert.Equal(["Bob"], searched.Values);
        Assert.Equal([true], searched.Checks);
        Assert.Equal([true, true, false, true], restored);
        Assert.Equal(["r0", "r3", "r5"], scene.Order());
    }

    /// <summary>
    /// "(Select All)" is mixed while some values are checked, unchecks them all from checked, and checks them all from mixed; OK is
    /// disabled while none is checked.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The grid, with no filter.
    ///
    /// Steps:
    /// - Open City's filter; read "(Select All)". Press it; read the checks and whether OK is disabled. Press Osaka; read "(Select
    ///   All)"; press it; read the checks and OK.
    ///
    /// Expected:
    /// - Checked. None checked and OK disabled. Mixed; all checked and OK enabled.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task SelectAll_TogglesTheValues_AndOkNeedsOne()
    {
        await using Scene scene = await Scene.StartAsync();

        scene.Open(0);
        SemanticsStates all = scene.App.AccessibilityOf(scene.SelectAll()).States;
        scene.Click(scene.SelectAll());
        (bool[] Checks, bool Disabled) none = (scene.Checks(), scene.App.AccessibilityOf(scene.Button("OK")).IsDisabled);
        scene.Click(scene.Value("Osaka"));
        SemanticsStates some = scene.App.AccessibilityOf(scene.SelectAll()).States;
        scene.Click(scene.SelectAll());

        Assert.True(all.HasFlag(SemanticsStates.Checked));
        Assert.Equal([false, false, false], none.Checks);
        Assert.True(none.Disabled);
        Assert.True(some.HasFlag(SemanticsStates.Mixed));
        Assert.Equal([true, true, true], scene.Checks());
        Assert.False(scene.App.AccessibilityOf(scene.Button("OK")).IsDisabled);
    }

    /// <summary>
    /// A row the filter hides leaves the selection, and the current cell goes to the row that takes its place, at the same column.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The grid, with r1 selected and its City cell current.
    ///
    /// Steps:
    /// - Write a filter that hides "Osaka"; read the selection and the current cell. Write none; read the selection.
    ///
    /// Expected:
    /// - Nothing selected; the current cell is (r2, City), the row after r1's place. Still nothing selected.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task HiddenRow_LeavesTheSelection_AndTheCurrentCellMovesOn()
    {
        await using Scene scene = await Scene.StartAsync();
        scene.MakeCurrent("r1", 0);

        scene.SetFilter(Hide(0, "Osaka"));
        (int, DataGridCellKey<string, int>?) hidden = (scene.Selection.Count, scene.Current.Get());
        scene.SetFilter();

        Assert.Equal(0, hidden.Item1);
        Assert.Equal(new DataGridCellKey<string, int>("r2", 0), hidden.Item2);
        Assert.Equal(0, scene.Selection.Count);
    }

    /// <summary>
    /// When the filter leaves no row, the grid says so; the header of a filtered column reads "Filtered"; and a change of the filter
    /// tells assistive technology how many rows show.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The grid, with no filter.
    ///
    /// Steps:
    /// - Open City's filter, uncheck Osaka, press OK; read the last announcement and City's header description. Write a filter that
    ///   also hides Ann, Bob, and Cid in Owner (Dan's row is in Osaka); read the rows and whether "No matching rows" shows.
    ///
    /// Expected:
    /// - "4 of 6 rows"; "Filtered". No row; the text shows.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Filtering_TellsTheCount_MarksTheHeader_AndSaysWhenNoneMatch()
    {
        await using Scene scene = await Scene.StartAsync();

        scene.Open(0);
        scene.Click(scene.Value("Osaka"));
        scene.Click(scene.Button("OK"));
        string told = scene.App.Announcements[^1].Message;
        string? mark = scene.App.AccessibilityOf(scene.Header(0)).Description;
        scene.SetFilter(Hide(0, "Osaka"), Hide(2, "Ann", "Bob", "Cid"));

        Assert.Equal("4 of 6 rows", told);
        Assert.Equal("Filtered", mark);
        Assert.Empty(scene.Order());
        Assert.Single(scene.App.FindAll("No matching rows"));
    }

    /// <summary>
    /// A column that cannot filter has no filter button and Alt+Down on its header opens nothing; a column that can has a button
    /// named "Filter" that is no tab stop and opens its filter.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The grid, with no filter.
    ///
    /// Steps:
    /// - Count the buttons named "Filter"; Tab from City's header and read the focused node's role. Press Alt+Down on Tag's header and
    ///   count the popups. Press City's button; read the list.
    ///
    /// Expected:
    /// - Three (City, Owner, Score: the marker column has no text to filter by); Tab stops at none of them. No popup. City's list.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task CanFilter_DecidesTheButtonAndTheKey()
    {
        await using Scene scene = await Scene.StartAsync();

        IReadOnlyList<Element> buttons = scene.App.FindByRole(SemanticsRole.Button, "Filter");
        _ = scene.App.Focus(scene.Header(0));
        scene.Press(Key.Tab);
        SemanticsRole tabbed = scene.Focused().Role;
        _ = scene.App.Focus(scene.Header(4));
        scene.Press(Key.Down, KeyModifiers.Alt);
        int opened = scene.App.Popups.Count;
        scene.Click(buttons[0]);

        Assert.Equal(3, buttons.Count);
        Assert.NotEqual(SemanticsRole.Button, tabbed);
        Assert.Equal(0, opened);
        Assert.Equal(["Osaka", "Tokyo", "(Blanks)"], scene.Values());
    }

    /// <summary>
    /// The column menu's actions clear one column's filter or all of them.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The grid, with "Osaka" hidden in City and "Ann" in Owner.
    ///
    /// Steps:
    /// - Focus City's header and run ClearFilter; read the signal. Focus Owner's header and run ClearAllFilters; read the signal and
    ///   the rows.
    ///
    /// Expected:
    /// - [(2, {Ann})]; then none and all six rows.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ClearActions_ClearOneColumnOrAll()
    {
        await using Scene scene = await Scene.StartAsync();
        scene.SetFilter(Hide(0, "Osaka"), Hide(2, "Ann"));

        scene.Run(0, new DataGridActions.ClearFilter());
        DataGridFilter<int>[] one = [.. scene.Filter.Get()];
        scene.Run(2, new DataGridActions.ClearAllFilters());

        Assert.Equal([Hide(2, "Ann")], one);
        Assert.Empty(scene.Filter.Get());
        Assert.Equal(Scene.AllRows, scene.Order());
    }

    /// <summary>
    /// A value committed in a filtered column filters its row again, and a row whose new text is hidden leaves; clearing the filter
    /// while a cell edits commits first, and a value the column refuses keeps the filter and the editing.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The grid, filtered by City hiding Tokyo; City refuses "bad".
    ///
    /// Steps:
    /// - Make (r1, City) current; F2; type "Tokyo"; Enter; read the rows. Make (r5, City) current; F2; type "Kobe"; clear every filter
    ///   from Owner's header; read the filter and r5's city. Hide Tokyo again; make (r4, City) current; F2; type "bad"; clear every
    ///   filter again; read the filter and r4's city.
    ///
    /// Expected:
    /// - r3, r4, r5. No filter and "Kobe". The filter unchanged and r4's empty city.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Commit_FiltersTheRowAgain_AndAFilterCommitsFirst()
    {
        await using Scene scene = await Scene.StartAsync();
        scene.SetFilter(Hide(0, "Tokyo"));

        scene.MakeCurrent("r1", 0);
        scene.Press(Key.F2);
        scene.ReplaceText("Tokyo");
        scene.Press(Key.Enter);
        string[] left = scene.Order();
        scene.MakeCurrent("r5", 0);
        scene.Press(Key.F2);
        scene.ReplaceText("Kobe");
        scene.Run(2, new DataGridActions.ClearAllFilters());
        (DataGridFilter<int>[] Filter, string? City) committed = ([.. scene.Filter.Get()], scene.City("r5"));
        scene.SetFilter(Hide(0, "Tokyo"));
        scene.MakeCurrent("r4", 0);
        scene.Press(Key.F2);
        scene.ReplaceText("bad");
        scene.Run(2, new DataGridActions.ClearAllFilters());

        Assert.Equal(["r3", "r4", "r5"], left);
        Assert.Empty(committed.Filter);
        Assert.Equal("Kobe", committed.City);
        Assert.Equal([Hide(0, "Tokyo")], scene.Filter.Get());
        Assert.Equal(string.Empty, scene.City("r4"));
    }

    /// <summary>
    /// A column that leaves the app's list of columns leaves the filter, and its hidden rows show; the other columns' filters stay.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The grid, filtered by City hiding Osaka and by Owner hiding Ann.
    ///
    /// Steps:
    /// - Write the list of columns without City; read the filter and the rows.
    ///
    /// Expected:
    /// - Owner's filter alone; the rows but Ann's: r1, r2, r4, r5.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task RemovedColumn_LeavesTheFilter()
    {
        await using Scene scene = await Scene.StartAsync();
        scene.SetFilter(Hide(0, "Osaka"), Hide(2, "Ann"));

        scene.Columns.Set([.. scene.Columns.Get().Where(column => column.Key != 0)]);
        _ = scene.App.PumpAndSettle();

        Assert.Equal([Hide(2, "Ann")], scene.Filter.Get());
        Assert.Equal(["r1", "r2", "r4", "r5"], scene.Order());
    }

    /// <summary>
    /// The app's row filter hides the rows it refuses before the columns' filters, and its value lists leave them out too.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The grid, with a row filter that refuses the rows of Dan.
    ///
    /// Steps:
    /// - Read the rows; open Owner's filter; read the list.
    ///
    /// Expected:
    /// - r0 to r4; Ann, Bob, Cid.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task RowFilter_HidesRowsBeforeTheColumns()
    {
        await using Scene scene = await Scene.StartAsync(rowFilter: true);

        string[] rows = scene.Order();
        scene.Open(2);

        Assert.Equal(["r0", "r1", "r2", "r3", "r4"], rows);
        Assert.Equal(["Ann", "Bob", "Cid"], scene.Values());
    }

    /// <summary>
    /// The app's FilterRows and FilterValues take the place of the grid's: the grid shows the rows FilterRows gives, in its order, and
    /// the list holds the texts FilterValues gives, with the empty text last as "(Blanks)". Their tasks are complete, and apply at once.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The grid with a FilterRows that gives r5 then r0 while any filter is set, and a FilterValues that gives "", "z", "y".
    ///
    /// Steps:
    /// - Write a filter on City; read the rows, and the filters FilterRows took; open Owner's filter; read the list.
    ///
    /// Expected:
    /// - r5, r0; the filter written; z, y, (Blanks).
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task AppFunctions_TakeThePlaceOfTheGrids()
    {
        await using Scene scene = await Scene.StartAsync(appFunctions: true);

        scene.SetFilter(Hide(0, "Osaka"));
        string[] rows = scene.Order();
        scene.Open(2);

        Assert.Equal(["r5", "r0"], rows);
        Assert.Equal([Hide(0, "Osaka")], scene.Taken);
        Assert.Equal(["z", "y", "(Blanks)"], scene.Values());
    }

    /// <summary>
    /// While the app's FilterRows has not answered, the grid shows the rows it showed; the answer, when it comes, shows (the owner's
    /// decision on Issue #1822's comment 8302238371).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The grid with a FilterRows whose answer waits, and a FilterValues.
    ///
    /// Steps:
    /// - Write a filter on City; read the rows and whether City shows as filtered. Answer r5, r0; read the rows.
    ///
    /// Expected:
    /// - All six rows, and City's header "Filtered"; then r5, r0.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task PendingRows_KeepTheRowsShown_UntilTheyAnswer()
    {
        await using Scene scene = await Scene.StartAsync(appFunctions: true);
        var answer = new TaskCompletionSource<IReadOnlyList<int>>();
        scene.RowsAnswer = _ => answer.Task;

        scene.SetFilter(Hide(0, "Osaka"));
        (string[] Rows, string? Mark) waiting = (scene.Order(), scene.App.AccessibilityOf(scene.Header(0)).Description);
        answer.SetResult([5, 0]);
        _ = scene.App.PumpAndSettle();

        Assert.Equal(Scene.AllRows, waiting.Rows);
        Assert.Equal("Filtered", waiting.Mark);
        Assert.Equal(["r5", "r0"], scene.Order());
    }

    /// <summary>
    /// A new filter cancels the ask of the one before it, and the late answer of the cancelled ask is dropped.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The grid with a FilterRows whose answers wait.
    ///
    /// Steps:
    /// - Write a filter on City; write another; read whether the first token is cancelled. Answer the first with r1; read the rows.
    ///   Answer the second with r0; read the rows.
    ///
    /// Expected:
    /// - Cancelled; all six rows; then r0.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task SecondFilter_CancelsTheFirstAsk()
    {
        await using Scene scene = await Scene.StartAsync(appFunctions: true);
        var first = new TaskCompletionSource<IReadOnlyList<int>>();
        var second = new TaskCompletionSource<IReadOnlyList<int>>();
        scene.RowsAnswer = _ => first.Task;
        scene.SetFilter(Hide(0, "Osaka"));
        scene.RowsAnswer = _ => second.Task;

        scene.SetFilter(Hide(0, "Tokyo"));
        bool cancelled = scene.Tokens[0].IsCancellationRequested;
        first.SetResult([1]);
        _ = scene.App.PumpAndSettle();
        string[] late = scene.Order();
        second.SetResult([0]);
        _ = scene.App.PumpAndSettle();

        Assert.True(cancelled);
        Assert.Equal(Scene.AllRows, late);
        Assert.Equal(["r0"], scene.Order());
    }

    /// <summary>
    /// What the app's FilterRows throws goes to ErrorReporting, and the filter goes back to the one the rows show, as a failed sort's
    /// does.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The grid with a FilterRows whose answer waits; a handler of ErrorReporting that keeps the reports.
    ///
    /// Steps:
    /// - Write a filter on City; fail the answer; read the reports, the filter, and the rows.
    ///
    /// Expected:
    /// - The exception, from Dispatch; no filter; all six rows.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task FailedRows_AreReported_AndTheFilterGoesBack()
    {
        var reports = new List<ErrorReport>();
        Action<ErrorReport> handler = ErrorReporting.Handler;
        ErrorReporting.Handler = reports.Add;
        try
        {
            await using Scene scene = await Scene.StartAsync(appFunctions: true);
            var answer = new TaskCompletionSource<IReadOnlyList<int>>();
            scene.RowsAnswer = _ => answer.Task;
            var thrown = new InvalidOperationException("The database is gone.");

            scene.SetFilter(Hide(0, "Osaka"));
            answer.SetException(thrown);
            _ = scene.App.PumpAndSettle();

            Assert.Equal([(thrown, ExceptionSource.Dispatch)], reports.Select(r => (r.Exception, r.Source)));
            Assert.Empty(scene.Filter.Peek());
            Assert.Equal(Scene.AllRows, scene.Order());
        }
        finally
        {
            ErrorReporting.Handler = handler;
        }
    }

    /// <summary>
    /// Removing the grid cancels the ask of the app's FilterRows that waits.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The grid with a FilterRows whose answer waits.
    ///
    /// Steps:
    /// - Write a filter on City; end the app; read whether the token is cancelled.
    ///
    /// Expected:
    /// - Not before; cancelled after.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task RemovedGrid_CancelsTheAsk()
    {
        Scene scene = await Scene.StartAsync(appFunctions: true);
        scene.RowsAnswer = _ => new TaskCompletionSource<IReadOnlyList<int>>().Task;
        scene.SetFilter(Hide(0, "Osaka"));
        bool before = scene.Tokens[0].IsCancellationRequested;

        await scene.DisposeAsync();

        Assert.False(before);
        Assert.True(scene.Tokens[0].IsCancellationRequested);
    }

    /// <summary>
    /// While the app's FilterValues has not answered, the list shows "Loading…" from 400 ms on, and then the texts of the answer.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The grid with a FilterValues whose answer waits.
    ///
    /// Steps:
    /// - Open City's filter; after 399 ms, read the texts "Loading…"; after 1 ms more, read them and the list. Answer "b", "a"; read
    ///   them and the list.
    ///
    /// Expected:
    /// - None; one, and an empty list; none, and b, a.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task PendingValues_ShowLoading_UntilTheyAnswer()
    {
        await using Scene scene = await Scene.StartAsync(appFunctions: true);
        var answer = new TaskCompletionSource<IReadOnlyList<string>>();
        scene.ValuesAnswer = () => answer.Task;

        _ = scene.App.Focus(scene.Header(0));
        _ = scene.App.PumpAndSettle();
        _ = scene.App.Keyboard.Press(Key.Down, KeyModifiers.Alt);
        scene.App.Pump(LoadingDelay - TimeSpan.FromMilliseconds(1));
        int early = scene.Loading();
        scene.App.Pump(TimeSpan.FromMilliseconds(1));
        (int Rows, string[] Values) waited = (scene.Loading(), scene.Values());
        answer.SetResult(["b", "a"]);
        _ = scene.App.PumpAndSettle();

        Assert.Equal(0, early);
        Assert.Equal(1, waited.Rows);
        Assert.Empty(waited.Values);
        Assert.Equal(0, scene.Loading());
        Assert.Equal(["b", "a"], scene.Values());
    }

    /// <summary>
    /// Values of the app's FilterValues that come late keep the values the column hides unchecked, when a filtered column's list
    /// opens again.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The grid with a FilterValues whose answer waits; a filter that hides "Osaka" in City.
    ///
    /// Steps:
    /// - Open City's filter; answer "Tokyo", "Osaka", ""; read the list and its checks.
    ///
    /// Expected:
    /// - Tokyo, Osaka, (Blanks); checked, unchecked, checked.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task LateValues_KeepTheHiddenValuesUnchecked()
    {
        await using Scene scene = await Scene.StartAsync(appFunctions: true);
        scene.SetFilter(Hide(0, "Osaka"));
        var answer = new TaskCompletionSource<IReadOnlyList<string>>();
        scene.ValuesAnswer = () => answer.Task;

        scene.Open(0);
        answer.SetResult(["Tokyo", "Osaka", string.Empty]);
        _ = scene.App.PumpAndSettle();

        Assert.Equal(["Tokyo", "Osaka", "(Blanks)"], scene.Values());
        Assert.Equal([true, false, true], scene.Checks());
    }

    /// <summary>
    /// The list of the grid's own values, which waits for the app's FilterRows to answer the other columns' filter, keeps the values
    /// the column hides unchecked when it opens again.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The grid with a FilterRows and no FilterValues; a filter that hides "Osaka" in City and "Ann" in Owner, answered at once;
    ///   then a FilterRows whose answer waits.
    ///
    /// Steps:
    /// - Open City's filter; answer r1, r2, r4, r5 (the rows without Ann); read the list and its checks.
    ///
    /// Expected:
    /// - Osaka, Tokyo, (Blanks); unchecked, checked, checked.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task LateRowsOfTheList_KeepTheHiddenValuesUnchecked()
    {
        await using Scene scene = await Scene.StartAsync(appFunctions: true, appValues: false);
        scene.SetFilter(Hide(0, "Osaka"), Hide(2, "Ann"));
        var answer = new TaskCompletionSource<IReadOnlyList<int>>();
        scene.RowsAnswer = _ => answer.Task;

        scene.Open(0);
        answer.SetResult([1, 2, 4, 5]);
        _ = scene.App.PumpAndSettle();

        Assert.Equal(["Osaka", "Tokyo", "(Blanks)"], scene.Values());
        Assert.Equal([false, true, true], scene.Checks());
    }

    /// <summary>
    /// OK before the app's values came changes no filter, and the values that come after it change nothing either.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The grid with a FilterValues whose answer waits; a filter that hides "Osaka" in City.
    ///
    /// Steps:
    /// - Open City's filter; press Enter, the key of OK; answer "Tokyo", "Osaka", ""; read the filter.
    ///
    /// Expected:
    /// - The filter that hides "Osaka" in City.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task OkBeforeTheValues_KeepsTheFilter()
    {
        await using Scene scene = await Scene.StartAsync(appFunctions: true);
        scene.SetFilter(Hide(0, "Osaka"));
        var answer = new TaskCompletionSource<IReadOnlyList<string>>();
        scene.ValuesAnswer = () => answer.Task;

        scene.Open(0);
        scene.Press(Key.Enter);
        answer.SetResult(["Tokyo", "Osaka", string.Empty]);
        _ = scene.App.PumpAndSettle();

        Assert.Equal([Hide(0, "Osaka")], scene.Filter.Peek());
    }

    private static DataGridFilter<int> Hide(int column, params string[] texts) => new(column, new HashSet<string>(texts, StringComparer.Ordinal));

    private sealed class Scene : IAsyncDisposable
    {
        public static readonly string[] AllRows = ["r0", "r1", "r2", "r3", "r4", "r5"];

        private readonly Dictionary<string, Element> _markers = [];
        private readonly Dictionary<int, Element> _headers = [];
        private readonly Dictionary<string, string?> _cities = [];
        private readonly Dictionary<string, string> _owners = [];
        private readonly Dictionary<string, double> _scores = [];
        private ListSignal<string, string>? _list;

        public HeadlessApp App { get; private set; } = null!;

        public Signal<DataGridCellKey<string, int>?> Current { get; } = Signal.Create<DataGridCellKey<string, int>?>(null);

        public Signal<IReadOnlyList<DataGridFilter<int>>> Filter { get; } = Signal.Create<IReadOnlyList<DataGridFilter<int>>>([]);

        public SelectionModel<string> Selection { get; private set; } = null!;

        public IReadOnlyList<DataGridFilter<int>> Taken { get; private set; } = [];

        public Signal<IReadOnlyList<IDataGridColumn<string, int>>> Columns { get; private set; } = null!;

        // What the app's FilterRows and FilterValues answer, by default at once: the last row and the first; "", "z", and "y".
        public Func<IReadOnlyList<string>, Task<IReadOnlyList<int>>> RowsAnswer { get; set; } =
            static items => Task.FromResult<IReadOnlyList<int>>([items.Count - 1, 0]);

        public Func<Task<IReadOnlyList<string>>> ValuesAnswer { get; set; } =
            static () => Task.FromResult<IReadOnlyList<string>>([string.Empty, "z", "y"]);

        // The tokens the app's functions were given, in the order of the asks.
        public List<CancellationToken> Tokens { get; } = [];

        public static async Task<Scene> StartAsync(bool spliced = false, bool rowFilter = false, bool appFunctions = false, bool appValues = true)
        {
            var scene = new Scene();
            string?[] cities = ["Tokyo", "Osaka", "Tokyo", null, string.Empty, "Osaka"];
            string[] owners = ["Ann", "Bob", "Cid", "Ann", "Bob", "Dan"];
            double[] scores = [1.0001, 1.0002, 2, 3, 2, 10];
            for (int i = 0; i < AllRows.Length; i++)
            {
                (scene._cities[AllRows[i]], scene._owners[AllRows[i]], scene._scores[AllRows[i]]) = (cities[i], owners[i], scores[i]);
            }

            Signal<IReadOnlyList<IDataGridColumn<string, int>>> columns = Signal.Create<IReadOnlyList<IDataGridColumn<string, int>>>([
                new DataGridColumn<string, int, string?>(0, () => scene.MakeHeader(0), row => scene._cities[row], Width())
                {
                    Commit = (row, value) =>
                    {
                        if (value == "bad")
                        {
                            return "Not a city";
                        }

                        scene._cities[row] = value;
                        return null;
                    },
                },
                new TableColumn<string, int>(1, () => scene.MakeHeader(1), item => scene.MakeMarker(item.Get()), Width()),
                new DataGridColumn<string, int, string>(2, () => scene.MakeHeader(2), row => scene._owners[row], Width()),
                new DataGridColumn<string, int, double>(3, () => scene.MakeHeader(3), row => scene._scores[row], Width())
                {
                    Format = value => value.ToString("0", CultureInfo.InvariantCulture),
                },
                new DataGridColumn<string, int, string>(4, () => scene.MakeHeader(4), row => "t" + row, Width()) { CanFilter = false },
            ]);
            scene.Columns = columns;
            var options = new DataGridOptions<string, string, int>
            {
                CurrentCell = scene.Current,
                Filter = scene.Filter,

                // The buttons' content has a size, so that a press can reach them.
                FilterButtonContent = _ => Box().Width(12).Height(12),
                RowFilter = rowFilter ? Signal.Create<Func<string, bool>?>(row => scene._owners[row] != "Dan") : null,
                FilterRows = appFunctions
                    ? (items, filters, token) =>
                    {
                        scene.Taken = filters;
                        scene.Tokens.Add(token);
                        return scene.RowsAnswer(items);
                    }
                    : null,
                FilterValues =
                    appFunctions && appValues
                        ? (_, _, _, token) =>
                        {
                            scene.Tokens.Add(token);
                            return scene.ValuesAnswer();
                        }
                        : null,
            };
            scene.App = await HeadlessApp.StartAsync(() =>
            {
                scene.Selection = new SelectionModel<string>(SelectionMode.Single);
                Element grid = spliced
                    ? DataGrid(scene._list = Signal.CreateList<string, string>([.. AllRows], s => s), columns, scene.Selection, options)
                    : DataGrid(Signal.Create<IReadOnlyList<string>>([.. AllRows]), s => s, columns, scene.Selection, options);
                return Column(Box().Width(50).Height(20).Focusable(), grid.Width(800).Height(300));
            });
            _ = scene.App.PumpAndSettle();
            return scene;
        }

        public ValueTask DisposeAsync() => App.DisposeAsync();

        public void SetFilter(params DataGridFilter<int>[] filters)
        {
            Filter.Set(filters);
            _ = App.PumpAndSettle();
        }

        public void Add(string row, string city)
        {
            (_cities[row], _owners[row], _scores[row]) = (city, "Eve", 4);
            _list!.Splice(_list.Count, 0, [row]);
            _ = App.PumpAndSettle();
        }

        public void Press(Key key, KeyModifiers modifiers = KeyModifiers.None)
        {
            _ = App.Keyboard.Press(key, modifiers);
            _ = App.PumpAndSettle();
        }

        public string? City(string row) => _cities[row];

        public void ReplaceText(string text)
        {
            _ = App.Keyboard.Press(Key.A, KeyModifiers.Control);
            _ = App.Keyboard.Press(Key.Back);
            _ = App.Keyboard.Type(text);
            _ = App.PumpAndSettle();
        }

        public void Type(string text)
        {
            _ = App.Keyboard.Type(text);
            _ = App.PumpAndSettle();
        }

        public void Erase(int count)
        {
            for (int i = 0; i < count; i++)
            {
                _ = App.Keyboard.Press(Key.Back);
            }

            _ = App.PumpAndSettle();
        }

        public void Click(Element element)
        {
            App.Pointer.Click(element);
            _ = App.PumpAndSettle();
        }

        // Opens a column's filter with Alt+Down on its header.
        public void Open(int column)
        {
            _ = App.Focus(Header(column));
            _ = App.PumpAndSettle();
            Press(Key.Down, KeyModifiers.Alt);
        }

        // Runs an action on a column's header, as its menu does: the menu opens from the focused header.
        public void Run(int column, IAction action)
        {
            _ = App.Focus(Header(column));
            _ = App.PumpAndSettle();
            _ = Header(column).Dispatch(action);
            _ = App.PumpAndSettle();
        }

        public void MakeCurrent(string row, int column)
        {
            _ = App.Focus(new Element(App.Tree, RowOf(row)));
            _ = App.PumpAndSettle();
            Current.Set(new DataGridCellKey<string, int>(row, column));
            _ = App.PumpAndSettle();
        }

        public AccessibilityNodeInfo Focused() => App.AccessibilityOf(new Element(App.Tree, App.Tree.MainWindow.Focus.Focused));

        // The names of the values the open panel lists, from the top.
        public string[] Values() => [.. App.FindByRole(SemanticsRole.ListBoxItem).Select(item => App.AccessibilityOf(item).Name ?? string.Empty)];

        // Whether each value the open panel lists is checked, from the top.
        public bool[] Checks() =>
            [.. App.FindByRole(SemanticsRole.ListBoxItem).Select(item => App.AccessibilityOf(item).States.HasFlag(SemanticsStates.Selected))];

        public Element Value(string name) => App.FindByRole(SemanticsRole.ListBoxItem, name).Single();

        public Element Button(string name) => App.FindByRole(SemanticsRole.Button, name).Single();

        public Element Search() => App.FindByRole(SemanticsRole.Edit, "Search").Single();

        // The number of texts "Loading…" the tree shows.
        public int Loading() => App.FindByRole(SemanticsRole.Text, "Loading…").Count;

        public Element SelectAll() => App.FindByRole(SemanticsRole.CheckBox, "(Select All)").Single();

        public string[] Order() =>
            [
                .. _markers
                    .Where(pair => App.Tree.Nodes.IsAlive(pair.Value.Node))
                    .OrderBy(pair => App.AccessibilityOf(new Element(App.Tree, RowOf(pair.Key))).RowIndex)
                    .Select(pair => pair.Key),
            ];

        public Element Header(int column)
        {
            for (NodeHandle at = _headers[column].Node; ; at = App.Tree.Nodes.GetRef(at).Parent)
            {
                if (App.AccessibilityTree().Find(at) is { Role: SemanticsRole.ColumnHeader })
                {
                    return new Element(App.Tree, at);
                }
            }
        }

        private static Signal<ColumnWidth> Width() => Signal.Create(ColumnWidth.Fixed(90));

        private NodeHandle RowOf(string row)
        {
            for (NodeHandle at = _markers[row].Node; ; at = App.Tree.Nodes.GetRef(at).Parent)
            {
                if (App.AccessibilityTree().Find(at) is { Role: SemanticsRole.Row })
                {
                    return at;
                }
            }
        }

        private Element MakeHeader(int column) => _headers[column] = Box().Height(20).Width(10);

        private Element MakeMarker(string row) => _markers[row] = Box().Height(20);
    }
}
