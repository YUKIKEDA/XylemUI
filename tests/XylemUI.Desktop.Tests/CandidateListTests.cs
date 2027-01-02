using System.Numerics;
using XylemUI.Primitives;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;

namespace XylemUI.Desktop.Tests;

// The popup attached to a field that keeps the focus, and the candidate list on it (row PP1's second implementation PR, design §7.3,
// "The three kinds of popup", and §13.1, "The candidate list"): PopupShowMode.Attached leaves the focus and the input method in the
// field, takes no focus, closes on a press outside its field, on the field's loss of the focus, and on the window's deactivation,
// is passed over by popup::Dismiss, follows its anchor's scroll, and is placed against a range of the field's text. The candidate
// list opens on the user's edits, filters by the text the field shows, keeps its rows, and has its keys while it shows candidates.
// The window is 400 × 300, and each row is 20 high.
public sealed class CandidateListTests
{
    private static readonly string[] Fruits = ["apple", "apricot", "banana", "blueberry", "cherry", "grape"];

    /// <summary>
    /// Typing opens the list against the field with the focus still in the field, filters it by the text as it is typed, selects the
    /// first candidate, and marks the field open and expanded; the app's write of the text opens nothing.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An empty field of one line with a candidate list of six fruits filtered by their start, and the focus.
    ///
    /// Steps:
    /// - Write "a" to the text signal and settle; read the popups. Type "a" and settle; read the shown rows. Type "p" and settle;
    ///   read the shown rows and the selected one.
    ///
    /// Expected:
    /// - The app's write opens no popup. After "a": one popup, the focus on the field, the field open and expanded, the rows
    ///   "apple" and "apricot" shown. After "ap": the same two, the first selected.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Typing_OpensAndFilters_AndAnAppWriteDoesNot()
    {
        await using Candidates list = await Candidates.StartAsync();

        list.Text.Set("a");
        _ = list.App.PumpAndSettle();
        int afterWrite = list.App.Popups.Count;
        list.Text.Set(string.Empty);
        _ = list.App.PumpAndSettle();
        _ = list.App.Keyboard.Type("a");
        _ = list.App.PumpAndSettle();
        (int, bool, bool, bool?) opened = (
            list.App.Popups.Count,
            list.App.Tree.MainWindow.Focus.Focused == list.Field.Node,
            list.Has(list.Field.Node, PseudoState.Open),
            list.App.AccessibilityOf(list.Field).IsExpanded
        );
        string[] afterA = list.Shown();
        _ = list.App.Keyboard.Type("p");
        _ = list.App.PumpAndSettle();

        Assert.Equal(0, afterWrite);
        Assert.Equal((1, true, true, (bool?)true), opened);
        Assert.Equal(["apple", "apricot"], afterA);
        Assert.Equal(["apple", "apricot"], list.Shown());
        Assert.Equal("apple", list.Selected());
    }

    /// <summary>
    /// The app's InsertAtomic is no user's edit and opens nothing; assistive technology's SetValue is the user's and opens the list
    /// (design §13.1, "不可分の範囲の API", "a11y の SetValue"; PR #1212's questions 4 and 7).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An empty field of one line with a candidate list of six fruits filtered by their start, and the focus.
    ///
    /// Steps:
    /// - InsertAtomic "a" at 0 and settle; read the popups. SetValue "b" as assistive technology does and settle.
    ///
    /// Expected:
    /// - After InsertAtomic the text "a" and no popup; after SetValue the text "b", one popup, the rows "banana" and "blueberry".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task InsertAtomic_OpensNothing_AndSetValueOpens()
    {
        await using Candidates list = await Candidates.StartAsync();

        list.Editing.InsertAtomic(new TextSelection(0, 0), "a", null);
        _ = list.App.PumpAndSettle();
        (string, int) inserted = (list.Text.Get(), list.App.Popups.Count);
        Assert.True(list.App.Tree.SetAccessibilityValueFromOutside(list.Field.Node, "b"));
        _ = list.App.PumpAndSettle();

        Assert.Equal(("a", 0), inserted);
        Assert.Equal(("b", 1), (list.Text.Get(), list.App.Popups.Count));
        Assert.Equal(["banana", "blueberry"], list.Shown());
    }

    /// <summary>
    /// The keys move the selection and stop at the ends, Enter chooses: the list closes, the field's text takes the candidate's text,
    /// onChoose hears of it, and the write does not open the list again.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A field with a candidate list of six fruits with no filter and TextOf, open after typing "x".
    ///
    /// Steps:
    /// - Press Down twice, Up, Control+End, Down, Control+Home, Up, PageDown, PageUp, reading the selected candidate after each;
    ///   press Down and Enter.
    ///
    /// Expected:
    /// - The selection after each key: apricot, banana, apricot, grape, grape, apple, apple, grape, apple (six rows fit in the most
    ///   height, so a page reaches an end); after Enter, no popup, the text "apricot", the chosen "apricot", the caret at the end, and
    ///   the focus on the field.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Keys_MoveTheSelection_AndEnterChooses()
    {
        string? chosen = null;
        await using Candidates list = await Candidates.StartAsync(filter: false, textOf: true, choose: c => chosen = c);
        _ = list.App.Keyboard.Type("x");
        _ = list.App.PumpAndSettle();

        var seen = new List<string?>();
        (Key, KeyModifiers)[] keys =
        [
            (Key.Down, KeyModifiers.None),
            (Key.Down, KeyModifiers.None),
            (Key.Up, KeyModifiers.None),
            (Key.End, KeyModifiers.Control),
            (Key.Down, KeyModifiers.None),
            (Key.Home, KeyModifiers.Control),
            (Key.Up, KeyModifiers.None),
            (Key.PageDown, KeyModifiers.None),
            (Key.PageUp, KeyModifiers.None),
        ];
        foreach ((Key key, KeyModifiers modifiers) in keys)
        {
            _ = list.App.Keyboard.Press(key, modifiers);
            _ = list.App.PumpAndSettle();
            seen.Add(list.Selected());
        }

        _ = list.App.Keyboard.Press(Key.Down);
        _ = list.App.Keyboard.Press(Key.Enter);
        _ = list.App.PumpAndSettle();

        // Six rows of 20 fit in the most height of 200: a page is all of them, which stops at the ends.
        Assert.Equal(["apricot", "banana", "apricot", "grape", "grape", "apple", "apple", "grape", "apple"], seen);
        Assert.Empty(list.App.Popups);
        Assert.Equal(("apricot", "apricot"), (list.Text.Get(), chosen));
        Assert.Equal(TextSelection.Collapsed(7), list.Client.Selection);
        Assert.Equal(list.Field.Node, list.App.Tree.MainWindow.Focus.Focused);
    }

    /// <summary>
    /// With no candidate left, the list hides with its popup open: the field is no longer expanded, and Enter goes to the field's
    /// submit; the next keystroke that leaves candidates shows the same popup with the same rows.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A field with OnSubmit and a candidate list of six fruits filtered by their start, open after typing "a".
    ///
    /// Steps:
    /// - Type "z" and settle; read the popups, the content's hidden state, the field's open state and its a11y expanded state, and
    ///   press Enter. Press Back and settle; read again.
    ///
    /// Expected:
    /// - After "az": one popup, its content hidden, the field neither open nor expanded, the submit heard "az". After Back: the same
    ///   popup root, the content shown, the field open and expanded, the rows the same nodes as before.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task NoCandidate_HidesTheList_AndTheKeysGoToTheField()
    {
        string? submitted = null;
        await using Candidates list = await Candidates.StartAsync(submit: s => submitted = s);
        _ = list.App.Keyboard.Type("a");
        _ = list.App.PumpAndSettle();
        NodeHandle root = list.App.Popups[0].Node;
        NodeHandle[] rows = list.Rows();

        _ = list.App.Keyboard.Type("z");
        _ = list.App.PumpAndSettle();
        (int, bool, bool, bool?) hidden = (
            list.App.Popups.Count,
            list.ContentHidden(),
            list.Has(list.Field.Node, PseudoState.Open),
            list.App.AccessibilityOf(list.Field).IsExpanded
        );
        _ = list.App.Keyboard.Press(Key.Enter);
        _ = list.App.Keyboard.Press(Key.Back);
        _ = list.App.PumpAndSettle();

        Assert.Equal((1, true, false, false), hidden);
        Assert.Equal("az", submitted);
        Assert.Equal(root, list.App.Popups[0].Node);
        Assert.False(list.ContentHidden());
        Assert.True(list.Has(list.Field.Node, PseudoState.Open));
        Assert.True(list.App.AccessibilityOf(list.Field).IsExpanded);
        Assert.Equal(rows, list.Rows());
    }

    /// <summary>
    /// Esc closes the list first, and the next Esc reaches the popup the field is in: popup::Dismiss passes the attached popup over.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A button whose standard popup holds the field with a candidate list; the popup is open, and the list open after typing "a".
    ///
    /// Steps:
    /// - Press Escape and settle; read the popups and the standard popup's signal. Press Escape and settle.
    ///
    /// Expected:
    /// - After the first: one popup, the standard one still open, the focus on the field. After the second: no popup.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Escape_ClosesTheListFirst_ThenTheStandardPopupAround()
    {
        var outer = Signal.Create(true);
        await using Candidates list = await Candidates.StartAsync(inPopup: outer);
        _ = list.App.Keyboard.Type("a");
        _ = list.App.PumpAndSettle();
        Assert.Equal(2, list.App.Popups.Count);

        _ = list.App.Keyboard.Press(Key.Escape);
        _ = list.App.PumpAndSettle();
        (int, bool, bool) first = (list.App.Popups.Count, outer.Get(), list.App.Tree.MainWindow.Focus.Focused == list.Field.Node);
        _ = list.App.Keyboard.Press(Key.Escape);
        _ = list.App.PumpAndSettle();

        Assert.Equal((1, true, true), first);
        Assert.Empty(list.App.Popups);
    }

    /// <summary>
    /// A press on the field keeps the list, a press on a row chooses with the focus kept in the field, and a press elsewhere closes the
    /// list and reaches the node under it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A field with a candidate list of six fruits filtered by their start, a focusable box beside it, and the focus on the field.
    ///
    /// Steps:
    /// - Type "b" and settle; click the field; read the popups. Click the second row; read the chosen candidate, the popups, and the
    ///   focus. Type "c" and settle; click the box.
    ///
    /// Expected:
    /// - The click on the field keeps one popup. The click on the row chooses "blueberry", closes the list, and leaves the focus on
    ///   the field. The click on the box closes the list and gives the box the focus.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Presses_TheFieldKeeps_ARowChooses_ElsewhereCloses()
    {
        string? chosen = null;
        await using Candidates list = await Candidates.StartAsync(choose: c => chosen = c);
        _ = list.App.Keyboard.Type("b");
        _ = list.App.PumpAndSettle();

        list.App.Pointer.Click(list.Field);
        _ = list.App.PumpAndSettle();
        int afterField = list.App.Popups.Count;
        list.App.Pointer.Click(new Element(list.App.Tree, list.Rows()[1]));
        _ = list.App.PumpAndSettle();
        (string?, int, bool) afterRow = (chosen, list.App.Popups.Count, list.App.Tree.MainWindow.Focus.Focused == list.Field.Node);
        _ = list.App.Keyboard.Type("c");
        _ = list.App.PumpAndSettle();
        _ = Assert.Single(list.App.Popups);
        list.App.Pointer.Click(list.Other);
        _ = list.App.PumpAndSettle();

        Assert.Equal(1, afterField);
        Assert.Equal(("blueberry", 0, true), afterRow);
        Assert.Empty(list.App.Popups);
        Assert.Equal(list.Other.Node, list.App.Tree.MainWindow.Focus.Focused);
    }

    /// <summary>
    /// The list closes when the focus leaves the field and when the window stops being active, and its rows take no focus.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A field with a candidate list of six fruits filtered by their start, a focusable box beside it, and the focus on the field.
    ///
    /// Steps:
    /// - Type "a" and settle; try to focus the first row; press Tab and settle; read the popups. Focus the field, type "p", and
    ///   settle; make the window inactive and settle.
    ///
    /// Expected:
    /// - The row cannot take the focus; Tab moves the focus to the box and closes the list; the inactive window closes it too.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task FocusLossAndDeactivation_Close_AndTheRowsTakeNoFocus()
    {
        await using Candidates list = await Candidates.StartAsync();
        _ = list.App.Keyboard.Type("a");
        _ = list.App.PumpAndSettle();

        bool rowTook = list.App.Tree.MainWindow.Focus.Focus(list.Rows()[0]);
        _ = list.App.Keyboard.Press(Key.Tab);
        _ = list.App.PumpAndSettle();
        (int, bool) afterTab = (list.App.Popups.Count, list.App.Tree.MainWindow.Focus.Focused == list.Other.Node);
        Assert.True(list.App.Focus(list.Field));
        _ = list.App.Keyboard.Type("p");
        _ = list.App.PumpAndSettle();
        _ = Assert.Single(list.App.Popups);
        list.App.SetActive(false);
        _ = list.App.PumpAndSettle();

        Assert.False(rowTook);
        Assert.Equal((0, true), afterTab);
        Assert.Empty(list.App.Popups);
    }

    /// <summary>
    /// The text being composed filters the list and keeps it open, while the keys of the composition go to the input method and not
    /// to the list; the TextEditing value has the composition's range, and the text signal the committed text only.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An empty field with a candidate list of "とうきょう", "とやま", and "なごや" filtered by their start, and the focus.
    ///
    /// Steps:
    /// - Compose "と" and settle; read the shown rows. Press Down and settle; read the selection. Compose "とう" and settle; read the
    ///   shown rows, the value, and the signal. Commit "とう" and settle.
    ///
    /// Expected:
    /// - "と" shows "とうきょう" and "とやま"; Down, which the input method takes while it composes, leaves "とうきょう" selected
    ///   with "とやま" below it; "とう" shows "とうきょう" with the value ("とう", 0 to 2) and an empty signal; after the commit, the
    ///   list still shows "とうきょう" and the signal is "とう".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Composition_FiltersTheList_AndItsKeysStayTheInputMethods()
    {
        await using Candidates list = await Candidates.StartAsync(items: ["とうきょう", "とやま", "なごや"]);

        _ = list.App.Ime.Compose("と", cursor: 1);
        _ = list.App.PumpAndSettle();
        string[] one = list.Shown();
        _ = list.App.Keyboard.Press(Key.Down);
        _ = list.App.PumpAndSettle();
        string? selected = list.Selected();
        _ = list.App.Ime.Compose("とう", cursor: 2);
        _ = list.App.PumpAndSettle();
        string[] two = list.Shown();
        (TextEditingValue, string) values = (list.Editing.Value.Get(), list.Text.Get());
        _ = list.App.Ime.Commit("とう");
        _ = list.App.PumpAndSettle();

        Assert.Equal(["とうきょう", "とやま"], one);
        Assert.Equal(["とうきょう"], two);
        Assert.Equal((new TextEditingValue("とう", new TextSelection(0, 2)), string.Empty), values);
        Assert.Equal("とうきょう", selected);
        Assert.Equal(["とうきょう"], list.Shown());
        Assert.Equal("とう", list.Text.Get());
    }

    /// <summary>
    /// A composition longer than the field's MaxLength filters the list whole, as the field shows it; the commit cuts it, and the list
    /// filters by what is left.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An empty field with a MaxLength of 2 and a candidate list of "とうきょう" and "とうか" filtered by their start, and the focus.
    ///
    /// Steps:
    /// - Compose "とうき" and settle; read the value and the shown rows. Commit "とうき" and settle; read the signal and the shown rows.
    ///
    /// Expected:
    /// - While composing, the value is "とうき" (0 to 3) and the list shows "とうきょう"; after the commit, the signal is "とう" and the
    ///   list shows "とうきょう" and "とうか".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task CompositionPastMaxLength_FiltersWhole_AndTheCommitCuts()
    {
        await using Candidates list = await Candidates.StartAsync(items: ["とうきょう", "とうか"], maxLength: 2);

        _ = list.App.Ime.Compose("とうき", cursor: 3);
        _ = list.App.PumpAndSettle();
        (TextEditingValue, string[]) composing = (list.Editing.Value.Get(), list.Shown());
        _ = list.App.Ime.Commit("とうき");
        _ = list.App.PumpAndSettle();

        Assert.Equal(new TextEditingValue("とうき", new TextSelection(0, 3)), composing.Item1);
        Assert.Equal(["とうきょう"], composing.Item2);
        Assert.Equal("とう", list.Text.Get());
        Assert.Equal(["とうきょう", "とうか"], list.Shown());
    }

    /// <summary>
    /// PageDown and PageUp move the selection by the rows the list's viewport shows, not by all the candidates.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A field with a candidate list of 100 items "item 0" to "item 99" with no filter, rows 20 high in the most height of 200,
    ///   open after typing "x".
    ///
    /// Steps:
    /// - Press PageDown twice and PageUp once, reading the selected candidate after each.
    ///
    /// Expected:
    /// - "item 10", "item 20", "item 10": a page is 10 rows (200 / 20).
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task PageKeys_MoveByTheRowsTheViewportShows()
    {
        string[] many = new string[100];
        for (int i = 0; i < many.Length; i++)
        {
            many[i] = "item " + i;
        }

        await using Candidates list = await Candidates.StartAsync(items: many, filter: false);
        _ = list.App.Keyboard.Type("x");
        _ = list.App.PumpAndSettle();
        var seen = new List<string?>();
        foreach (Key key in new[] { Key.PageDown, Key.PageDown, Key.PageUp })
        {
            _ = list.App.Keyboard.Press(key);
            _ = list.App.PumpAndSettle();
            seen.Add(list.Selected());
        }

        Assert.Equal(["item 10", "item 20", "item 10"], seen);
    }

    /// <summary>
    /// The list puts a vertical bar over its rows, as its options say; a press on the bar scrolls the rows and leaves the focus in
    /// the field and the list open.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A field with a candidate list of 100 items "item 0" to "item 99" with no filter, rows 20 high in the most height of 200
    ///   (largest position 1,800), open after typing "x": with no bar options, with a bar that never shows, and with one that always
    ///   shows.
    ///
    /// Steps:
    /// - Read the scroll bars in the accessibility tree, and whether the first is a child of the list. With the bar that always
    ///   shows, press the track 10 above the bar's bottom (below the thumb, which is 30 long at the top), release it, and settle;
    ///   read the list's position, the focus, and the popups.
    ///
    /// Expected:
    /// - No options: one bar, a child of the list. Never: none. Always: one bar; after the press the position is 160 (a page of 0.8
    ///   times the 200 viewport), the field has the focus, and the list is open.
    /// </remarks>
    /// <param name="visibility">The visibility the options give, or <see langword="null"/> for no options.</param>
    /// <param name="bars">The scroll bars expected in the accessibility tree.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(null, 1)]
    [InlineData(ScrollBarVisibility.Never, 0)]
    [InlineData(ScrollBarVisibility.Always, 1)]
    public async Task ScrollBars_OverTheRows_AsTheOptionsSay(ScrollBarVisibility? visibility, int bars)
    {
        string[] many = new string[100];
        for (int i = 0; i < many.Length; i++)
        {
            many[i] = "item " + i;
        }

        ScrollBarOptions? options = visibility is { } v ? new ScrollBarOptions { Visibility = v } : null;
        await using Candidates list = await Candidates.StartAsync(items: many, filter: false, bars: options);
        _ = list.App.Keyboard.Type("x");
        _ = list.App.PumpAndSettle();
        IReadOnlyList<Element> found = list.App.FindByRole(SemanticsRole.ScrollBar);
        Element box = list.App.FindByRole(SemanticsRole.ListBox)[0];

        Assert.Equal(bars, found.Count);
        if (bars == 0)
        {
            return;
        }

        Assert.Equal(box.Node, list.App.Tree.Nodes.GetRef(found[0].Node).Parent);
        if (visibility != ScrollBarVisibility.Always)
        {
            return;
        }

        Rect bar = list.App.AccessibilityOf(found[0]).Bounds;
        list.App.Pointer.Move((int)(bar.X + (bar.Width / 2)), (int)(bar.Y + bar.Height - 10));
        list.App.Pointer.Down();
        list.App.Pointer.Up();
        _ = list.App.PumpAndSettle();

        Assert.Equal(160, list.App.Tree.ScrollOffsetOf(box.Node).Y);
        Assert.Equal(list.Field.Node, list.App.Tree.MainWindow.Focus.Focused);
        Assert.Single(list.App.Popups);
    }

    /// <summary>
    /// With no candidate left, Esc is not the list's: it reaches the popup the field is in, which closes with the list.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A button whose standard popup holds the field with a candidate list of six fruits filtered by their start; the popup is open,
    ///   and the list open after typing "a".
    ///
    /// Steps:
    /// - Type "z" and settle (no candidate); press Escape and settle.
    ///
    /// Expected:
    /// - No popup: the standard popup closed, and the list with it.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task NoCandidate_EscapeReachesThePopupAround()
    {
        var around = Signal.Create(true);
        await using Candidates list = await Candidates.StartAsync(inPopup: around);
        _ = list.App.Keyboard.Type("a");
        _ = list.App.PumpAndSettle();
        _ = list.App.Keyboard.Type("z");
        _ = list.App.PumpAndSettle();
        int before = list.App.Popups.Count;

        _ = list.App.Keyboard.Press(Key.Escape);
        _ = list.App.PumpAndSettle();

        Assert.Equal(2, before);
        Assert.Empty(list.App.Popups);
        Assert.False(around.Get());
    }

    /// <summary>
    /// The field controls the list only while it is open: closing the list takes the relation away, and opening it again names the
    /// new list.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A field with a candidate list of six fruits filtered by their start, and the focus.
    ///
    /// Steps:
    /// - Type "a" and settle; read the field's controls. Press Escape and settle; read them. Type "p" and settle; read them.
    ///
    /// Expected:
    /// - One list box; none; one list box again, the open popup's list.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Accessibility_TheControlsRelation_LastsWhileTheListIsOpen()
    {
        await using Candidates list = await Candidates.StartAsync();
        _ = list.App.Keyboard.Type("a");
        _ = list.App.PumpAndSettle();
        int open = list.App.AccessibilityOf(list.Field).Controls.Count;
        _ = list.App.Keyboard.Press(Key.Escape);
        _ = list.App.PumpAndSettle();
        int closed = list.App.AccessibilityOf(list.Field).Controls.Count;
        _ = list.App.Keyboard.Type("p");
        _ = list.App.PumpAndSettle();
        Element again = Assert.Single(list.App.AccessibilityOf(list.Field).Controls);

        Assert.Equal((1, 0), (open, closed));
        Assert.Equal(SemanticsRole.ListBox, list.App.AccessibilityOf(again).Role);
        Assert.Single(list.App.Popups);
    }

    /// <summary>
    /// The field controls the open list and has the selected row as its active descendant, which follows the selection; the rows are
    /// list box items, the selected one selected and with the pseudo-state Selected.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A field with a candidate list of six fruits filtered by their start, and the focus.
    ///
    /// Steps:
    /// - Type "a" and settle; read the field's controls and active descendant, and the rows' states. Press Down and settle; read the
    ///   active descendant and the rows' states.
    ///
    /// Expected:
    /// - The field controls the list box; the active descendant is the first row, then the second; the selected row alone has
    ///   Selected and the selected state.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Accessibility_ControlsTheList_AndTheActiveDescendantFollows()
    {
        await using Candidates list = await Candidates.StartAsync();
        _ = list.App.Keyboard.Type("a");
        _ = list.App.PumpAndSettle();
        NodeHandle[] rows = list.Rows();

        AccessibilityNodeInfo field = list.App.AccessibilityOf(list.Field);
        Element controlled = Assert.Single(field.Controls);
        SemanticsRole role = list.App.AccessibilityOf(controlled).Role;
        (NodeHandle, bool, bool) first = (
            field.ActiveDescendant.Node,
            list.Has(rows[0], PseudoState.Selected),
            list.Has(rows[1], PseudoState.Selected)
        );
        _ = list.App.Keyboard.Press(Key.Down);
        _ = list.App.PumpAndSettle();
        AccessibilityNodeInfo second = list.App.AccessibilityOf(new Element(list.App.Tree, rows[1]));

        Assert.Equal(SemanticsRole.ListBox, role);
        Assert.Equal((rows[0], true, false), first);
        Assert.Equal(rows[1], list.App.AccessibilityOf(list.Field).ActiveDescendant.Node);
        Assert.Equal(SemanticsRole.ListBoxItem, second.Role);
        Assert.True((second.States & SemanticsStates.Selected) != 0);
        Assert.False(list.Has(rows[0], PseudoState.Selected));
    }

    /// <summary>
    /// The list tells assistive technology the number of the candidates the filter keeps, not of the rows made, and each row its place
    /// among them, which follows the filter and the scroll (design §4.4.1, "Level, place, and count"; Issue #1611).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A field with a candidate list of 100 items "item 0" to "item 99" filtered by containing the text, whose most height shows ten
    ///   rows, and the focus.
    ///
    /// Steps:
    /// - Type "item " and settle; read the list's count and the place of the active descendant, now and after Down. Press Control+End
    ///   and settle; read them, and the places of the rows. Type "7" and settle; read them.
    ///
    /// Expected:
    /// - 1 and then 2 of 100; 100 of 100, in rows 90 to 100 (11 rows); 1 of 11, item 7 and items 70 to 79.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Accessibility_TheRowsPlaces_AreAmongTheCandidatesKept()
    {
        await using Candidates list = await Candidates.StartAsync(items: [.. Enumerable.Range(0, 100).Select(i => "item " + i)], contains: true);

        (int Place, int Count) Read()
        {
            _ = list.App.PumpAndSettle();
            AccessibilityNodeInfo field = list.App.AccessibilityOf(list.Field);
            return (
                list.App.AccessibilityOf(field.ActiveDescendant).PositionInSet,
                list.App.AccessibilityOf(Assert.Single(field.Controls)).SizeOfSet
            );
        }

        _ = list.App.Keyboard.Type("item ");
        (int, int) opened = Read();
        _ = list.App.Keyboard.Press(Key.Down);
        (int, int) next = Read();
        _ = list.App.Keyboard.Press(Key.End, KeyModifiers.Control);
        (int, int) last = Read();
        int[] places = [.. list.Rows().Select(row => list.App.AccessibilityOf(new Element(list.App.Tree, row)).PositionInSet)];
        _ = list.App.Keyboard.Type("7");
        (int, int) filtered = Read();

        Assert.Equal(((1, 100), (2, 100), (100, 100)), (opened, next, last));
        Assert.Equal(Enumerable.Range(90, 11), places);
        Assert.Equal((1, 11), filtered);
    }

    /// <summary>
    /// With more candidates than the most height shows, the list keeps a row for each that shows and one more, gives them other
    /// candidates as the selection scrolls, and makes no row for a keystroke.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A field with a candidate list of 100 items "item 0" to "item 99" filtered by containing the text, and the focus.
    ///
    /// Steps:
    /// - Type "i" and settle; read the rows. Press Control+End and settle; read the selected candidate and the rows. Type "t" and
    ///   settle; read the rows and the selected candidate.
    ///
    /// Expected:
    /// - 11 rows (200 / 20 + 1); Control+End selects "item 99" in the same rows; "it" keeps the same rows and selects "item 0".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ManyCandidates_KeepTheRows_AsTheSelectionScrollsAndTheTextChanges()
    {
        string[] many = new string[100];
        for (int i = 0; i < many.Length; i++)
        {
            many[i] = "item " + i;
        }

        await using Candidates list = await Candidates.StartAsync(items: many, contains: true);
        _ = list.App.Keyboard.Type("i");
        _ = list.App.PumpAndSettle();
        NodeHandle[] rows = list.Rows();

        _ = list.App.Keyboard.Press(Key.End, KeyModifiers.Control);
        _ = list.App.PumpAndSettle();
        (string?, bool) last = (list.Selected(), rows.SequenceEqual(list.Rows()));
        _ = list.App.Keyboard.Type("t");
        _ = list.App.PumpAndSettle();

        Assert.Equal(11, rows.Length);
        Assert.Equal(("item 99", true), last);
        Assert.Equal(rows, list.Rows());
        Assert.Equal("item 0", list.Selected());
    }

    /// <summary>
    /// An attached popup with a range is placed below that range of the field's text and follows it as the range changes; with no
    /// range it is placed below the field's box.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A field 300 wide at the window's left with the text "hello world" and a candidate list placed against a range signal, null
    ///   at first, with no filter.
    ///
    /// Steps:
    /// - Press End, type "!", and settle; read the frame's left. Set the range to 6 to 6 and settle; read it. Set it to 11 to 11 and settle; read
    ///   it.
    ///
    /// Expected:
    /// - With no range, the frame's left is the field's, 0; at 6 it is the left of the caret box at 6, more than 0; at 11 it is
    ///   further right.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task AnchorRange_PlacesTheListAtTheRange_AndFollowsIt()
    {
        var range = Signal.Create<TextSelection?>(null);
        await using Candidates list = await Candidates.StartAsync(filter: false, range: range, text: "hello world");
        _ = list.App.Keyboard.Press(Key.End);
        _ = list.App.Keyboard.Type("!");
        _ = list.App.PumpAndSettle();

        float boxLeft = list.FrameRect().X;
        range.Set(TextSelection.Collapsed(6));
        _ = list.App.PumpAndSettle();
        Rect atSix = list.FrameRect();
        Assert.True(list.Client.BoundsOf(6, 6, out Rect six));
        range.Set(TextSelection.Collapsed(11));
        _ = list.App.PumpAndSettle();
        float atEleven = list.FrameRect().X;
        Assert.True(list.Client.BoundsOf(11, 11, out Rect eleven));

        Assert.Equal(0, boxLeft);
        Assert.Equal((six.X, six.Y + six.Height), (atSix.X, atSix.Y));
        static Rect All(ITextInputClient client) => client.BoundsOf(0, client.Length, out Rect all) ? all : default;

        Assert.True(
            atSix.X > 0 && atEleven > atSix.X,
            $"At 6 {atSix}, at 11 {atEleven} (the range at 11 {eleven}; the text \"{list.Text.Get()}\", all of it {All(list.Client)})."
        );
    }

    /// <summary>
    /// A scroll of the field's scroll container moves the list with the field and keeps it open, and the list hides while the field
    /// is out of the container's view.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A field at the top of a 100 high scroll container holding 400 of content, with a candidate list with no filter.
    ///
    /// Steps:
    /// - Type "a" and settle; read the frame's top. Scroll by 10 and settle; read the popups and the frame's top. Scroll to 200 and
    ///   settle; read the popups and the frame's hidden state. Scroll to 0 and settle.
    ///
    /// Expected:
    /// - At 10 the list is open and 10 higher; at 200 it is open and hidden; at 0 it shows again.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task AnchorScroll_MovesTheList_AndHidesItOutOfView()
    {
        var scroll = new ScrollState();
        await using Candidates list = await Candidates.StartAsync(filter: false, scroll: scroll);
        _ = list.App.Keyboard.Type("a");
        _ = list.App.PumpAndSettle();
        float top = list.FrameRect().Y;

        scroll.ScrollTo(new Vector2(0, 10));
        _ = list.App.PumpAndSettle();
        (int, float) moved = (list.App.Popups.Count, list.FrameRect().Y);
        scroll.ScrollTo(new Vector2(0, 200));
        _ = list.App.PumpAndSettle();
        (int, bool) away = (list.App.Popups.Count, list.FrameHidden());
        scroll.ScrollTo(Vector2.Zero);
        _ = list.App.PumpAndSettle();

        Assert.Equal((1, top - 10), moved);
        Assert.Equal((1, true), away);
        Assert.False(list.FrameHidden());
    }

    /// <summary>
    /// An IsOpen the app passes opens the list when the app writes true to it, closes it when the app writes false, and hears false
    /// when the list closes by itself and true when typing opens it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An empty field with a candidate list of six fruits filtered by their start and an IsOpen signal, and the focus.
    ///
    /// Steps:
    /// - Write true to IsOpen and settle; read the popups and the shown rows. Press Escape and settle; read IsOpen and the popups.
    ///   Type "b" and settle; read IsOpen. Write false to IsOpen and settle; read the popups and the field's open state.
    ///
    /// Expected:
    /// - After true: one popup that shows the six fruits. After Escape: IsOpen false, no popup. After "b": IsOpen true. After false:
    ///   no popup, the field not open.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task IsOpen_TheAppOpensAndCloses_AndHearsTheListsOwnChanges()
    {
        var isOpen = Signal.Create(false);
        await using Candidates list = await Candidates.StartAsync(isOpen: isOpen);

        isOpen.Set(true);
        _ = list.App.PumpAndSettle();
        int openedPopups = list.App.Popups.Count;
        string[] opened = list.Shown();
        _ = list.App.Keyboard.Press(Key.Escape);
        _ = list.App.PumpAndSettle();
        (bool, int) escaped = (isOpen.Get(), list.App.Popups.Count);
        _ = list.App.Keyboard.Type("b");
        _ = list.App.PumpAndSettle();
        bool typed = isOpen.Get();
        isOpen.Set(false);
        _ = list.App.PumpAndSettle();

        Assert.Equal(1, openedPopups);
        Assert.Equal(Fruits, opened);
        Assert.Equal((false, 0), escaped);
        Assert.True(typed);
        Assert.Empty(list.App.Popups);
        Assert.False(list.Has(list.Field.Node, PseudoState.Open));
    }

    /// <summary>
    /// The panel the app gives wraps the list: it is the popup's content, and it is what hides when no candidate is left.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A field with a candidate list of six fruits filtered by their start and a panel that puts the list in a box with a padding
    ///   of 4, and the focus.
    ///
    /// Steps:
    /// - Type "a" and settle; read the popup's content, the panel's height, and its first child's height. Type "z" and settle; read
    ///   whether the content is hidden.
    ///
    /// Expected:
    /// - The content is the panel's node; the panel is 8 higher than the list in it (two rows of 20); after "az" the panel is hidden.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Panel_WrapsTheList_AndHidesWithIt()
    {
        NodeHandle panel = default;
        await using Candidates list = await Candidates.StartAsync(panel: inner =>
        {
            Element box = Box(inner).Padding(4);
            panel = box.Node;
            return box;
        });

        _ = list.App.Keyboard.Type("a");
        _ = list.App.PumpAndSettle();
        NodeHandle content = list.ContentNode();
        float panelHeight = list.App.Tree.Nodes.GetRef(content).Layout.Rect.Height;
        float listHeight = list.App.Tree.Nodes.GetRef(list.App.Tree.Nodes.GetRef(content).FirstChild).Layout.Rect.Height;
        _ = list.App.Keyboard.Type("z");
        _ = list.App.PumpAndSettle();

        Assert.Equal(panel, content);
        Assert.Equal((48f, 40f), (panelHeight, listHeight));
        Assert.True(list.ContentHidden());
    }

    /// <summary>
    /// The default placement, below the field, goes above it when the list does not fit below (design §13.1, "Placement and height").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A field below a box 270 high in the 300 high window, with a candidate list of six fruits filtered by their start, and the
    ///   focus.
    ///
    /// Steps:
    /// - Type "a" and settle; read the frame and the field's box.
    ///
    /// Expected:
    /// - The frame's bottom is the field's top, with no gap (design §7.3, "Placement": a popup keeps no margin), its left is the
    ///   field's, and its top is in the window.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Placement_GoesAbove_WhenTheListDoesNotFitBelow()
    {
        await using Candidates list = await Candidates.StartAsync(top: 270);
        _ = list.App.Keyboard.Type("a");
        _ = list.App.PumpAndSettle();
        Rect frame = list.FrameRect();
        Rect field = list.App.Frames.WindowBox(list.Field.Node);

        Assert.Equal((field.X, field.Y), (frame.X, frame.Y + frame.Height));
        Assert.True(frame.Y >= 0, $"The frame {frame}, the field {field}.");
    }

    /// <summary>
    /// A list that fits neither below the field nor above it stays below and slides into the window (design §7.3, "Placement": a
    /// flip is taken only when the flipped place fits; a slide moves the popup into the bounds).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A field below a box 100 high in the 300 high window, with a candidate list of 100 candidates and no filter, and the focus.
    ///
    /// Steps:
    /// - Type "x" and settle; read the frame and the field's box.
    ///
    /// Expected:
    /// - The frame is 200 high (the list's greatest height), its bottom is the window's bottom, 300, so that it covers the field, and
    ///   its left is the field's.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Placement_FitsNeitherSide_SlidesIntoTheWindow()
    {
        string[] many = new string[100];
        for (int i = 0; i < many.Length; i++)
        {
            many[i] = "item " + i;
        }

        await using Candidates list = await Candidates.StartAsync(items: many, filter: false, top: 100);
        _ = list.App.Keyboard.Type("x");
        _ = list.App.PumpAndSettle();
        Rect frame = list.FrameRect();
        Rect field = list.App.Frames.WindowBox(list.Field.Node);

        Assert.Equal(new Rect(field.X, 100, frame.Width, 200), frame);
        Assert.True(frame.Y <= field.Y && frame.Y + frame.Height >= field.Y + field.Height, $"The frame {frame}, the field {field}.");
    }

    /// <summary>
    /// A new list of candidates while the list is open filters again in the same popup: the rows show the new candidates the text
    /// keeps, more rows are made for a longer list, and the first is selected.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A field with a candidate list of six fruits filtered by their start, open after typing "a", and the focus.
    ///
    /// Steps:
    /// - Read the popup's root. Write a new list of eight candidates, seven of them starting with "a", and settle; read the popup's
    ///   root, the shown rows, and the selected one.
    ///
    /// Expected:
    /// - The same popup root; the seven candidates that start with "a", in their order; the first selected.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Items_ReplacedWhileOpen_FilterAgainInTheSamePopup()
    {
        var source = Signal.Create<IReadOnlyList<string>>(Fruits);
        await using Candidates list = await Candidates.StartAsync(source: source);
        _ = list.App.Keyboard.Type("a");
        _ = list.App.PumpAndSettle();
        Element root = list.App.Popups[0];

        source.Set(["avocado", "apple", "acai", "banana", "almond", "apricot", "anise", "artichoke"]);
        _ = list.App.PumpAndSettle();

        Assert.Equal([root], list.App.Popups);
        Assert.Equal(["avocado", "apple", "acai", "almond", "apricot", "anise", "artichoke"], list.Shown());
        Assert.Equal("avocado", list.Selected());
    }

    /// <summary>
    /// The list follows the rule of siblings as a standard popup does (design §7.3, "Siblings and parent"): a standard popup that
    /// opens beside it closes it, and it closes a standard popup beside it when it opens; the focus stays in the field.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A field with a candidate list of six fruits filtered by their start and an IsOpen signal, a box beside it with a standard
    ///   popup of no focusable content, and the focus on the field.
    ///
    /// Steps:
    /// - Type "a" and settle. Write true to the standard popup's signal and settle; read the popups, IsOpen, and the focus. Type "p"
    ///   and settle; read the popups, the standard popup's signal, IsOpen, and the focus.
    ///
    /// Expected:
    /// - After the standard popup opens: one popup, IsOpen false, the focus on the field. After "p": one popup, the standard popup's
    ///   signal false, IsOpen true, the focus on the field.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Siblings_AStandardPopupAndTheListCloseEachOther()
    {
        var isOpen = Signal.Create(false);
        var sibling = Signal.Create(false);
        await using Candidates list = await Candidates.StartAsync(isOpen: isOpen, sibling: sibling);
        _ = list.App.Keyboard.Type("a");
        _ = list.App.PumpAndSettle();
        Assert.True(isOpen.Get());

        sibling.Set(true);
        _ = list.App.PumpAndSettle();
        (int, bool, bool) standardOpened = (list.App.Popups.Count, isOpen.Get(), list.App.Tree.MainWindow.Focus.Focused == list.Field.Node);
        _ = list.App.Keyboard.Type("p");
        _ = list.App.PumpAndSettle();
        (int, bool, bool, bool) listOpened = (
            list.App.Popups.Count,
            sibling.Get(),
            isOpen.Get(),
            list.App.Tree.MainWindow.Focus.Focused == list.Field.Node
        );

        Assert.Equal((1, false, true), standardOpened);
        Assert.Equal((1, false, true, true), listOpened);
    }

    /// <summary>
    /// The options refuse what they cannot take: a TextEditing given to a second field, and a most height that is not positive.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A TextEditing.
    ///
    /// Steps:
    /// - Make two fields with it in one root; make options with a most height of 0 and of NaN.
    ///
    /// Expected:
    /// - The second field throws InvalidOperationException, which the app's start reports; each height throws
    ///   ArgumentOutOfRangeException.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Options_RefuseASharedEditing_AndAHeightNotPositive()
    {
        var editing = new TextEditing();
        Exception? thrown = null;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
        {
            var options = new TextFieldOptions { Editing = editing };
            Element first = TextField(Signal.Create(string.Empty), options);
            thrown = Record.Exception(() => TextField(Signal.Create(string.Empty), options));
            return first;
        });

        Assert.IsType<InvalidOperationException>(thrown);
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => new CandidateListOptions<string>(editing) { MaxDropDownHeight = 0 });
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => new CandidateListOptions<string>(editing) { MaxDropDownHeight = float.NaN });
    }

    // A field with a candidate list in a headless app, and what the tests read of it.
    private sealed class Candidates : IAsyncDisposable
    {
        private Candidates(HeadlessApp app, Element field, Element other, Signal<string> text, TextEditing editing)
        {
            App = app;
            Field = field;
            Other = other;
            Text = text;
            Editing = editing;
        }

        public HeadlessApp App { get; }

        public Element Field { get; }

        public Element Other { get; }

        public Signal<string> Text { get; }

        public TextEditing Editing { get; }

        public ITextInputClient Client => App.Tree.TextInputClientOf(Field.Node)!;

        public static async Task<Candidates> StartAsync(
            string[]? items = null,
            bool filter = true,
            bool contains = false,
            bool textOf = false,
            Action<string>? choose = null,
            Action<string>? submit = null,
            Signal<bool>? inPopup = null,
            IReadOnlySignal<TextSelection?>? range = null,
            string text = "",
            ScrollState? scroll = null,
            int? maxLength = null,
            Signal<bool>? isOpen = null,
            Func<Element, Element>? panel = null,
            float top = 0,
            IReadOnlySignal<IReadOnlyList<string>>? source = null,
            Signal<bool>? sibling = null,
            ScrollBarOptions? bars = null
        )
        {
            var value = Signal.Create(text);
            TextEditing editing = null!;
            Element field = default;
            Element other = default;
            source ??= Signal.Create<IReadOnlyList<string>>(items ?? Fruits);
            Func<string, string, bool>? match =
                !filter ? null
                : contains ? static (typed, c) => c.Contains(typed, StringComparison.Ordinal)
                : static (typed, c) => c.StartsWith(typed, StringComparison.Ordinal);
            HeadlessApp app = await HeadlessApp.StartAsync(
                () =>
                {
                    editing = new TextEditing();
                    field = TextField(
                            value,
                            new TextFieldOptions
                            {
                                Editing = editing,
                                OnSubmit = submit,
                                MaxLength = maxLength,
                            }
                        )
                        .Width(300)
                        .CandidateList(
                            source,
                            c => Box(Elements.Text(() => c.Get())).Height(20),
                            choose ?? (_ => { }),
                            new CandidateListOptions<string>(editing)
                            {
                                Filter = match,
                                TextOf = textOf ? static c => c : null,
                                AnchorRange = range,
                                IsOpen = isOpen,
                                Panel = panel,
                                ScrollBars = bars,
                            }
                        );
                    other = Box().Width(20).Height(20).Focusable();
                    if (scroll is not null)
                    {
                        return Box(Column(field, Box().Height(400))).Height(100).Overflow(Overflow.Visible, Overflow.Scroll).ScrollState(scroll);
                    }

                    if (top > 0)
                    {
                        return Column(Box().Height(top), Row(field, other));
                    }

                    if (sibling is not null)
                    {
                        return Column(
                            Row(field, other),
                            Box().Width(50).Height(20).Popup(sibling, () => Box().Width(50).Height(20), new PopupOptions())
                        );
                    }

                    return inPopup is null
                        ? Column(Row(field, other))
                        : Column(Box().Width(100).Height(20).Popup(inPopup, () => Column(field), new PopupOptions()), other);
                },
                new HeadlessOptions
                {
                    Width = 400,
                    Height = 300,
                    CaretBlink = false,
                }
            );

            _ = app.PumpAndSettle();
            Assert.True(app.Focus(field));
            _ = app.PumpAndSettle();
            return new Candidates(app, field, other, value, editing);
        }

        // The list's rows, in their order: the children of the node that holds them.
        public NodeHandle[] Rows()
        {
            var rows = new List<NodeHandle>();
            NodeHandle holder = Holder();
            for (NodeHandle row = App.Tree.Nodes.GetRef(holder).FirstChild; !row.IsNone; row = App.Tree.Nodes.GetRef(row).NextSibling)
            {
                rows.Add(row);
            }

            return [.. rows];
        }

        // The texts of the rows that show.
        public string[] Shown()
        {
            var shown = new List<string>();
            foreach (NodeHandle row in Rows())
            {
                if (!App.Tree.Nodes.GetRef(row).Layout.Style.Hidden)
                {
                    shown.Add(RowText(row));
                }
            }

            return [.. shown];
        }

        // The text of the row that has the pseudo-state Selected; null for none.
        public string? Selected()
        {
            foreach (NodeHandle row in Rows())
            {
                if (Has(row, PseudoState.Selected))
                {
                    return RowText(row);
                }
            }

            return null;
        }

        public bool Has(NodeHandle node, PseudoState state) => (App.Tree.Nodes.GetRef(node).Pseudo & state) != 0;

        // Whether the popup's content, the list, is hidden.
        public bool ContentHidden() => App.Tree.Nodes.GetRef(Content()).Layout.Style.Hidden;

        // The popup's frame: the root's child that holds the content, placed against the anchor.
        public Rect FrameRect() => App.Tree.Nodes.GetRef(Frame()).Layout.Rect;

        public bool FrameHidden() => App.Tree.Nodes.GetRef(Frame()).Layout.Style.Hidden;

        public async ValueTask DisposeAsync()
        {
            App.Tree.MainWindow.Focus.Lose(Field.Node);
            _ = App.PumpAndSettle();
            await App.DisposeAsync();
        }

        private NodeHandle Frame() => App.Tree.Nodes.GetRef(App.Popups[^1].Node).FirstChild;

        // The popup's content: the list, or the app's panel around it.
        public NodeHandle ContentNode() => Content();

        private NodeHandle Content() => App.Tree.Nodes.GetRef(Frame()).FirstChild;

        // The list box (the content), its column, and the column's middle child, which holds the rows.
        private NodeHandle Holder()
        {
            NodeHandle column = App.Tree.Nodes.GetRef(Content()).FirstChild;
            return App.Tree.Nodes.GetRef(App.Tree.Nodes.GetRef(column).FirstChild).NextSibling;
        }

        private string RowText(NodeHandle row)
        {
            TextLeaf leaf = App.Tree.Nodes.GetRef(App.Tree.Nodes.GetRef(row).FirstChild).Text!;
            return new string(leaf.Buffer!, 0, leaf.Length);
        }
    }
}
