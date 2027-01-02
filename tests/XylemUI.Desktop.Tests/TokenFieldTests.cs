using XylemUI.Platform.Windows;
using XylemUI.Primitives;
using XylemUI.Testing;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;

namespace XylemUI.Desktop.Tests;

// The token field (row B9, design §13.1, "文字の入力の組", "`@` の欄とトークンの欄") in a headless window of the "en" locale: its
// roles and names, choosing and making values, the separators, the keys between the text and the chips, and removing chips. A
// focusable box comes after the field, which a Field labelled "To" holds.
public sealed class TokenFieldTests
{
    private static readonly string[] Fruits = ["apple", "apricot", "banana", "cherry"];

    private static readonly Func<string, string, bool> ByStart = static (typed, c) => c.StartsWith(typed, StringComparison.Ordinal);

    // Any text but "bad" is a value.
    private static readonly TokenFromText<string> Make = static (string text, out string value) =>
    {
        value = text;
        return text != "bad";
    };

    /// <summary>
    /// The text is a combo box; the chips are a horizontal list box that selects more than one, named "Selected items" and the label
    /// of the field around it, of selected items named by NameOf; the remove buttons are left out.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A token field holding "apple" and "banana", named with a "#" before the value.
    ///
    /// Steps:
    /// - Read the combo boxes, the list box, its items, and the buttons.
    ///
    /// Expected:
    /// - One combo box; one list box named "Selected items To", horizontal, multiselectable; two selected items "#apple" and "#banana";
    ///   no button.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Roles_AndNames()
    {
        await using Scene scene = await Scene.StartAsync(new TokenFieldOptions<string> { NameOf = static v => "#" + v }, ["apple", "banana"]);
        IReadOnlyList<Element> lists = scene.App.FindByRole(SemanticsRole.ListBox);
        AccessibilityNodeInfo list = scene.App.AccessibilityOf(lists[0]);
        AccessibilityNodeInfo[] chips = [.. scene.Chips().Select(scene.App.AccessibilityOf)];

        Assert.Single(scene.App.FindByRole(SemanticsRole.ComboBox));
        Assert.Single(lists);
        Assert.Equal("Selected items To", list.Name);
        Assert.Equal(SemanticsOrientation.Horizontal, list.Orientation);
        Assert.True((list.States & SemanticsStates.Multiselectable) != 0);
        Assert.Equal(["#apple", "#banana"], chips.Select(static c => c.Name));
        Assert.All(chips, static c => Assert.True((c.States & SemanticsStates.Selected) != 0));
        Assert.Empty(scene.App.FindByRole(SemanticsRole.Button));
    }

    /// <summary>
    /// Each chip has its place among the chips and the list their count (Fluent v9's tag picker group is a listbox of options,
    /// useTagPickerGroup.ts line 42, whose places a browser counts); the places and the count follow a chip removed.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A token field of "apple", "banana", and "cherry".
    ///
    /// Steps:
    /// - Read the chips' places and the list's count. Focus the first chip and press Backspace; read them again.
    ///
    /// Expected:
    /// - 1, 2, 3 of 3; after the removal "banana" and "cherry" are 1 and 2 of 2.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Places_FollowARemovedChip()
    {
        await using Scene scene = await Scene.StartAsync(new TokenFieldOptions<string> { NameOf = static v => v }, ["apple", "banana", "cherry"]);
        (string, int)[] before = scene.Places();
        int countBefore = scene.Count();

        Assert.True(scene.App.Focus(scene.Chips()[0]));
        _ = scene.App.PumpAndSettle();
        _ = scene.App.Keyboard.Press(Key.Back);
        _ = scene.App.PumpAndSettle();

        Assert.Equal([("apple", 1), ("banana", 2), ("cherry", 3)], before);
        Assert.Equal(3, countBefore);
        Assert.Equal([("banana", 1), ("cherry", 2)], scene.Places());
        Assert.Equal(2, scene.Count());
    }

    /// <summary>
    /// The list opens as the user types and filters; Enter makes a chip of the selected candidate, empties the text, and closes the
    /// list; a candidate already in the values is not added again.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An empty token field of the fruits filtered by their start, with the focus.
    ///
    /// Steps:
    /// - Type "ap"; read the shown rows. Press Down and Enter; read the values, the text, and the popups. Type "apr", press Enter; read
    ///   the values.
    ///
    /// Expected:
    /// - "apple" and "apricot"; ["apricot"], "", none; ["apricot"].
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Choosing_AddsAChip_Once()
    {
        await using Scene scene = await Scene.StartAsync(new TokenFieldOptions<string> { NameOf = static v => v, Filter = ByStart });
        _ = scene.App.Keyboard.Type("ap");
        _ = scene.App.PumpAndSettle();
        string[] shown = scene.Shown();
        _ = scene.App.Keyboard.Press(Key.Down);
        _ = scene.App.Keyboard.Press(Key.Enter);
        _ = scene.App.PumpAndSettle();
        (string, string, int) chosen = (string.Join(",", scene.Values.Peek()), scene.TextOfField(), scene.App.Popups.Count);
        _ = scene.App.Keyboard.Type("apr");
        _ = scene.App.PumpAndSettle();
        _ = scene.App.Keyboard.Press(Key.Enter);
        _ = scene.App.PumpAndSettle();

        Assert.Equal(["apple", "apricot"], shown);
        Assert.Equal(("apricot", string.Empty, 0), chosen);
        Assert.Equal(["apricot"], scene.Values.Peek());
    }

    /// <summary>
    /// Enter while no candidate shows makes a chip with FromText, trimmed, and empties the text; text FromText makes no value of stays
    /// and Enter goes on to the field's submit, as it does with no FromText.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An empty token field of the fruits filtered by their start, with FromText taking all but "bad", the focus, and a submit
    ///   counter; and one with no FromText.
    ///
    /// Steps:
    /// - Type " kiwi ", press Enter; read the values and the text. Type "bad", press Enter; read the values, the text, and the
    ///   submits. In the second, type "kiwi", press Enter; read the values, the text, and the submits.
    ///
    /// Expected:
    /// - ["kiwi"], ""; ["kiwi"], "bad", 1; [], "kiwi", 1.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Enter_MakesAChipFromTheText_ElseSubmits()
    {
        (string, string) made;
        (string, string, int) rejected;
        await using (
            Scene scene = await Scene.StartAsync(
                new TokenFieldOptions<string>
                {
                    NameOf = static v => v,
                    Filter = ByStart,
                    FromText = Make,
                }
            )
        )
        {
            _ = scene.App.Keyboard.Type(" kiwi ");
            _ = scene.App.PumpAndSettle();
            _ = scene.App.Keyboard.Press(Key.Enter);
            _ = scene.App.PumpAndSettle();
            made = (string.Join(",", scene.Values.Peek()), scene.TextOfField());
            _ = scene.App.Keyboard.Type("bad");
            _ = scene.App.PumpAndSettle();
            _ = scene.App.Keyboard.Press(Key.Enter);
            _ = scene.App.PumpAndSettle();
            rejected = (string.Join(",", scene.Values.Peek()), scene.TextOfField(), scene.Submits);
        }

        await using Scene none = await Scene.StartAsync(new TokenFieldOptions<string> { NameOf = static v => v, Filter = ByStart });
        _ = none.App.Keyboard.Type("kiwi");
        _ = none.App.PumpAndSettle();
        _ = none.App.Keyboard.Press(Key.Enter);
        _ = none.App.PumpAndSettle();

        Assert.Equal(("kiwi", string.Empty), made);
        Assert.Equal(("kiwi", "bad", 1), rejected);
        Assert.Equal((0, "kiwi", 1), (none.Values.Peek().Count, none.TextOfField(), none.Submits));
    }

    /// <summary>
    /// A separator typed or pasted makes chips of the parts before it that FromText makes values of; a part it makes no value of stays
    /// with its separator, and so does the text after the last separator; with no FromText, a separator is text.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An empty token field of the fruits with the separators "," and ";" and FromText taking all but "bad", with the focus; and one
    ///   with the separators and no FromText.
    ///
    /// Steps:
    /// - Type "kiwi,"; read the values and the text. Paste "lime; bad,fig;pe"; read the values and the text. In the second, type
    ///   "kiwi,"; read the values and the text.
    ///
    /// Expected:
    /// - ["kiwi"], ""; ["kiwi", "lime", "fig"], " bad,pe"; [], "kiwi,".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Separators_SplitTheTextIntoChips()
    {
        (string, string) typed;
        (string, string) pasted;
        await using (
            Scene scene = await Scene.StartAsync(
                new TokenFieldOptions<string>
                {
                    NameOf = static v => v,
                    Separators = [',', ';'],
                    FromText = Make,
                }
            )
        )
        {
            _ = scene.App.Keyboard.Type("kiwi,");
            _ = scene.App.PumpAndSettle();
            typed = (string.Join(",", scene.Values.Peek()), scene.TextOfField());
            scene.App.Clipboard.Text = "lime; bad,fig;pe";
            _ = scene.App.Keyboard.Press(Key.V, KeyModifiers.Control);
            _ = scene.App.PumpAndSettle();
            pasted = (string.Join(",", scene.Values.Peek()), scene.TextOfField());
        }

        await using Scene none = await Scene.StartAsync(new TokenFieldOptions<string> { NameOf = static v => v, Separators = [','] });
        _ = none.App.Keyboard.Type("kiwi,");
        _ = none.App.PumpAndSettle();

        Assert.Equal(("kiwi", string.Empty), typed);
        Assert.Equal(("kiwi,lime,fig", " bad,pe"), pasted);
        Assert.Equal((0, "kiwi,"), (none.Values.Peek().Count, none.TextOfField()));
    }

    /// <summary>
    /// An edit that makes a chip forgets the undo, whether a chosen candidate, Enter, or a separator makes it: Ctrl+Z after it brings
    /// back neither the text before it nor the chip's text, also when the value is in the list already and no chip is added, and a
    /// paste that makes chips does the same. An edit that makes no chip is undone as any other (design §13.1, "区切りの字").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An empty token field of the fruits filtered by their start, with the separator "," and FromText taking all but "bad", with
    ///   the focus.
    ///
    /// Steps:
    /// - Type "ch", press Enter (the candidate "cherry"), press Ctrl+Z; read the values and the text. Type "fig", press Enter, press
    ///   Ctrl+Z; read them. Type "lime", press End (which ends the group of undo), type ",", press Ctrl+Z; read them. Type "fig" (a
    ///   value in the list already), press End, type ",", press Ctrl+Z; read them. Type "bad,", press Ctrl+Z; read the text. Type
    ///   "zz", press Ctrl+A, paste "a,b,c"; read the values and the text; press Ctrl+Z; read them again.
    ///
    /// Expected:
    /// - ["cherry"], ""; ["cherry", "fig"], ""; ["cherry", "fig", "lime"], ""; the same; ""; ["cherry", "fig", "lime", "a", "b"], "c"
    ///   before and after Ctrl+Z.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Separators_ThatMakeAChip_ForgetTheUndo()
    {
        await using Scene scene = await Scene.StartAsync(
            new TokenFieldOptions<string>
            {
                NameOf = static v => v,
                Filter = ByStart,
                Separators = [','],
                FromText = Make,
            }
        );
        _ = scene.App.Keyboard.Type("ch");
        _ = scene.App.PumpAndSettle();
        _ = scene.App.Keyboard.Press(Key.Enter);
        _ = scene.App.PumpAndSettle();
        _ = scene.App.Keyboard.Press(Key.Z, KeyModifiers.Control);
        _ = scene.App.PumpAndSettle();
        (string, string) chosen = (string.Join(",", scene.Values.Peek()), scene.TextOfField());

        _ = scene.App.Keyboard.Type("fig");
        _ = scene.App.PumpAndSettle();
        _ = scene.App.Keyboard.Press(Key.Enter);
        _ = scene.App.PumpAndSettle();
        _ = scene.App.Keyboard.Press(Key.Z, KeyModifiers.Control);
        _ = scene.App.PumpAndSettle();
        (string, string) entered = (string.Join(",", scene.Values.Peek()), scene.TextOfField());

        _ = scene.App.Keyboard.Type("lime");
        _ = scene.App.Keyboard.Press(Key.End);
        _ = scene.App.Keyboard.Type(",");
        _ = scene.App.PumpAndSettle();
        _ = scene.App.Keyboard.Press(Key.Z, KeyModifiers.Control);
        _ = scene.App.PumpAndSettle();
        (string, string) typed = (string.Join(",", scene.Values.Peek()), scene.TextOfField());

        _ = scene.App.Keyboard.Type("fig");
        _ = scene.App.Keyboard.Press(Key.End);
        _ = scene.App.Keyboard.Type(",");
        _ = scene.App.PumpAndSettle();
        _ = scene.App.Keyboard.Press(Key.Z, KeyModifiers.Control);
        _ = scene.App.PumpAndSettle();
        (string, string) again = (string.Join(",", scene.Values.Peek()), scene.TextOfField());

        _ = scene.App.Keyboard.Type("bad,");
        _ = scene.App.PumpAndSettle();
        _ = scene.App.Keyboard.Press(Key.Z, KeyModifiers.Control);
        _ = scene.App.PumpAndSettle();
        string kept = scene.TextOfField();

        _ = scene.App.Keyboard.Type("zz");
        _ = scene.App.Keyboard.Press(Key.A, KeyModifiers.Control);
        scene.App.Clipboard.Text = "a,b,c";
        _ = scene.App.Keyboard.Press(Key.V, KeyModifiers.Control);
        _ = scene.App.PumpAndSettle();
        (string, string) pasted = (string.Join(",", scene.Values.Peek()), scene.TextOfField());
        _ = scene.App.Keyboard.Press(Key.Z, KeyModifiers.Control);
        _ = scene.App.PumpAndSettle();
        (string, string) undone = (string.Join(",", scene.Values.Peek()), scene.TextOfField());

        Assert.Equal(("cherry", string.Empty), chosen);
        Assert.Equal(("cherry,fig", string.Empty), entered);
        Assert.Equal(("cherry,fig,lime", string.Empty), typed);
        Assert.Equal(("cherry,fig,lime", string.Empty), again);
        Assert.Equal(string.Empty, kept);
        Assert.Equal(("cherry,fig,lime,a,b", "c"), pasted);
        Assert.Equal(("cherry,fig,lime,a,b", "c"), undone);
    }

    /// <summary>
    /// Backspace or Left at the start of the text with no selection moves the focus to the last chip; elsewhere they edit and move
    /// the caret, and with no chip they do too.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A token field holding "apple" and "banana", with the focus.
    ///
    /// Steps:
    /// - Type "ab", press Backspace; read the text and the focus. Press Left; read the focus. Press Left; read the focus. Press Right
    ///   (back to the text), Ctrl+A, and Left; read the focus. Press Backspace; read the focus.
    ///
    /// Expected:
    /// - "a", the text; the text; the last chip; the text; the last chip.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task BackspaceAndLeftAtTheStart_FocusTheLastChip()
    {
        await using Scene scene = await Scene.StartAsync(new TokenFieldOptions<string> { NameOf = static v => v }, ["apple", "banana"]);
        _ = scene.App.Keyboard.Type("ab");
        _ = scene.App.Keyboard.Press(Key.Back);
        _ = scene.App.PumpAndSettle();
        (string, bool) deleted = (scene.TextOfField(), scene.Focused(scene.Field));
        _ = scene.App.Keyboard.Press(Key.Left);
        _ = scene.App.PumpAndSettle();
        bool moved = scene.Focused(scene.Field);
        _ = scene.App.Keyboard.Press(Key.Left);
        _ = scene.App.PumpAndSettle();
        bool left = scene.Focused(scene.Chips()[1]);
        _ = scene.App.Keyboard.Press(Key.Right);
        _ = scene.App.Keyboard.Press(Key.A, KeyModifiers.Control);
        _ = scene.App.Keyboard.Press(Key.Left);
        _ = scene.App.PumpAndSettle();
        bool selection = scene.Focused(scene.Field);
        _ = scene.App.Keyboard.Press(Key.Back);
        _ = scene.App.PumpAndSettle();

        Assert.Equal(("a", true), deleted);
        Assert.True(moved);
        Assert.True(left);
        Assert.True(selection);
        Assert.True(scene.Focused(scene.Chips()[1]));
    }

    /// <summary>
    /// Left moves the focus to the last chip from the end of the text that is beside the chips: its start, or the end of a text read
    /// right to left, where Left goes on in the text. Right never does, and Backspace does from the start of either.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A token field holding "apple" and "banana", with the focus and the text of the case typed.
    ///
    /// Steps:
    /// - Press each key of the case: H and E Home and End, L and R the left and the right arrow, B Backspace. Read the caret after each, or
    ///   "c" while the last chip has the focus.
    ///
    /// Expected:
    /// - The places of the case.
    /// </remarks>
    /// <param name="text">The text; an empty one has no direction of its own.</param>
    /// <param name="keys">The keys.</param>
    /// <param name="places">The caret or the chip after each key.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData("ab", "HRRRLLL", "012210c")]
    [InlineData("ab", "HB", "0c")]
    [InlineData("\u05D0\u05D1", "HRLLL", "0012c")]
    [InlineData("\u05D0\u05D1", "ERRRL", "21001")]
    [InlineData("\u05D0\u05D1", "HB", "0c")]
    [InlineData("", "RL", "0c")]
    public async Task Left_FocusesTheLastChipFromTheEndBesideIt(string text, string keys, string places)
    {
        await using Scene scene = await Scene.StartAsync(new TokenFieldOptions<string> { NameOf = static v => v }, ["apple", "banana"]);
        _ = scene.App.Keyboard.Type(text);
        _ = scene.App.PumpAndSettle();

        string read = string.Empty;
        foreach (char key in keys)
        {
            _ = scene.App.Keyboard.Press(
                key switch
                {
                    'H' => Key.Home,
                    'E' => Key.End,
                    'L' => Key.Left,
                    'R' => Key.Right,
                    _ => Key.Back,
                }
            );
            _ = scene.App.PumpAndSettle();
            read += scene.FocusedPlace() == 1 ? "c" : scene.App.Tree.TextInputClientOf(scene.Field.Node)!.Selection.Caret;
        }

        Assert.Equal(places, read);
        Assert.Equal(text, scene.TextOfField());
    }

    /// <summary>
    /// On a chip, Left and Up move to the chip before, stopping at the first; Right and Down to the chip after, and from the last to
    /// the text.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A token field holding "apple", "banana", and "cherry", with the focus on the last chip.
    ///
    /// Steps:
    /// - Press Left, Up, Left; read the focus after each. Press Down, Right, Right; read the focus after each.
    ///
    /// Expected:
    /// - Chips 1, 0, 0; chips 1, 2, the text.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Arrows_MoveAmongTheChips()
    {
        await using Scene scene = await Scene.StartAsync(new TokenFieldOptions<string> { NameOf = static v => v }, ["apple", "banana", "cherry"]);
        _ = scene.App.Keyboard.Press(Key.Left);
        _ = scene.App.PumpAndSettle();
        var at = new List<int>();
        foreach (Key key in (Key[])[Key.Left, Key.Up, Key.Left, Key.Down, Key.Right, Key.Right])
        {
            _ = scene.App.Keyboard.Press(key);
            _ = scene.App.PumpAndSettle();
            at.Add(scene.FocusedPlace());
        }

        Assert.Equal([1, 0, 0, 1, 2, -1], at);
    }

    /// <summary>
    /// Backspace or Delete on a chip removes it, the focus going to the next chip, the previous chip, or the text, the first there is.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A token field holding "apple", "banana", and "cherry", with the focus on the middle chip.
    ///
    /// Steps:
    /// - Press Delete; read the values and the focus. Press Backspace; read them. Press Delete; read them.
    ///
    /// Expected:
    /// - ["apple", "cherry"], chip 1 ("cherry"); ["apple"], chip 0; [], the text.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task RemovingAChip_MovesTheFocusOn()
    {
        await using Scene scene = await Scene.StartAsync(new TokenFieldOptions<string> { NameOf = static v => v }, ["apple", "banana", "cherry"]);
        _ = scene.App.Keyboard.Press(Key.Left);
        _ = scene.App.Keyboard.Press(Key.Left);
        _ = scene.App.PumpAndSettle();
        var steps = new List<(string, int)>();
        foreach (Key key in (Key[])[Key.Delete, Key.Back, Key.Delete])
        {
            _ = scene.App.Keyboard.Press(key);
            _ = scene.App.PumpAndSettle();
            steps.Add((string.Join(",", scene.Values.Peek()), scene.FocusedPlace()));
        }

        Assert.Equal([("apple,cherry", 1), ("apple", 0), (string.Empty, -1)], steps);
    }

    /// <summary>
    /// A press on a chip's remove button removes it and leaves the focus where it was.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A token field holding "apple" and "banana", with the focus in the text.
    ///
    /// Steps:
    /// - Click the first chip's remove button (the chip's last child); read the values and the focus.
    ///
    /// Expected:
    /// - ["banana"], the text.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task RemoveButton_RemovesTheChip()
    {
        await using Scene scene = await Scene.StartAsync(new TokenFieldOptions<string> { NameOf = static v => v }, ["apple", "banana"]);
        Element chip = scene.Chips()[0];
        scene.App.Pointer.Click(new Element(scene.App.Tree, scene.App.Tree.Nodes.GetRef(chip.Node).LastChild));
        _ = scene.App.PumpAndSettle();

        Assert.Equal(["banana"], scene.Values.Peek());
        Assert.True(scene.Focused(scene.Field));
    }

    /// <summary>
    /// The chips are one tab stop: Shift+Tab from the text stops at the first chip, then the chip focused last; Tab from a chip goes
    /// to the text.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A token field holding "apple", "banana", and "cherry", with the focus in the text.
    ///
    /// Steps:
    /// - Press Shift+Tab; read the focus. Press Right; press Tab; read the focus. Press Shift+Tab; read the focus.
    ///
    /// Expected:
    /// - Chip 0; the text; chip 1.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Chips_AreOneTabStop()
    {
        await using Scene scene = await Scene.StartAsync(new TokenFieldOptions<string> { NameOf = static v => v }, ["apple", "banana", "cherry"]);
        _ = scene.App.Keyboard.Press(Key.Tab, KeyModifiers.Shift);
        _ = scene.App.PumpAndSettle();
        int first = scene.FocusedPlace();
        _ = scene.App.Keyboard.Press(Key.Right);
        _ = scene.App.Keyboard.Press(Key.Tab);
        _ = scene.App.PumpAndSettle();
        int tabbed = scene.FocusedPlace();
        _ = scene.App.Keyboard.Press(Key.Tab, KeyModifiers.Shift);
        _ = scene.App.PumpAndSettle();

        Assert.Equal((0, -1, 1), (first, tabbed, scene.FocusedPlace()));
    }

    /// <summary>
    /// The app writes the values, and the chips follow; the chip with the focus keeps it while values around it change.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A token field holding "apple" and "banana", with the focus on the last chip.
    ///
    /// Steps:
    /// - Write ["cherry", "banana"]; read the chips' names and the focus.
    ///
    /// Expected:
    /// - "cherry" and "banana", chip 1.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task AppWrites_TheChipsFollow()
    {
        await using Scene scene = await Scene.StartAsync(new TokenFieldOptions<string> { NameOf = static v => v }, ["apple", "banana"]);
        _ = scene.App.Keyboard.Press(Key.Left);
        _ = scene.App.PumpAndSettle();
        scene.Values.Set(["cherry", "banana"]);
        _ = scene.App.PumpAndSettle();

        Assert.Equal(["cherry", "banana"], scene.Chips().Select(c => scene.App.AccessibilityOf(c).Name));
        Assert.Equal(1, scene.FocusedPlace());
    }

    /// <summary>
    /// The text takes the room the chips leave on their line and keeps the chips where they are while the user types; with the chips
    /// filling the line, it goes to a line of its own below them, as wide as the field.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A token field 300 wide holding "apple" and "banana", with the focus in the text; and one holding the four fruits and eight
    ///   more values.
    ///
    /// Steps:
    /// - Read the boxes of the last chip and of the text. Type "abcdefghij"; read them again. In the second, read the boxes of the
    ///   last chip and of the text.
    ///
    /// Expected:
    /// - The text starts right of the last chip on its line and ends at the field's right; the boxes do not change with the typing.
    ///   In the second, the text starts below the last chip, at the field's left, 300 wide.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Text_TakesTheRoomTheChipsLeave()
    {
        Rect chip;
        Rect text;
        Rect chipTyped;
        Rect textTyped;
        await using (Scene scene = await Scene.StartAsync(new TokenFieldOptions<string> { NameOf = static v => v }, ["apple", "banana"]))
        {
            (chip, text) = (scene.App.AccessibilityOf(scene.Chips()[1]).Bounds, scene.App.AccessibilityOf(scene.Field).Bounds);
            _ = scene.App.Keyboard.Type("abcdefghij");
            _ = scene.App.PumpAndSettle();
            (chipTyped, textTyped) = (scene.App.AccessibilityOf(scene.Chips()[1]).Bounds, scene.App.AccessibilityOf(scene.Field).Bounds);
        }

        string[] many = [.. Fruits, "one", "two", "three", "four", "five", "six", "seven", "eight"];
        await using Scene full = await Scene.StartAsync(new TokenFieldOptions<string> { NameOf = static v => v }, many);
        Rect last = full.App.AccessibilityOf(full.Chips()[^1]).Bounds;
        Rect below = full.App.AccessibilityOf(full.Field).Bounds;

        Assert.True(text.X >= chip.X + chip.Width && text.Y < chip.Y + chip.Height, $"The chip at {chip}, the text at {text}.");
        Assert.Equal(300, text.X + text.Width, 1);
        Assert.Equal((chip, text), (chipTyped, textTyped));
        Assert.True(below.Y >= last.Y + last.Height, $"The last chip at {last}, the text at {below}.");
        Assert.Equal((0f, 300f), (below.X, below.Width));
    }

    /// <summary>
    /// The options check their values: a null separator list, a missing name, and a height that is not positive.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - None.
    ///
    /// Steps:
    /// - Make options with null separators and with a most height of 0.
    ///
    /// Expected:
    /// - ArgumentNullException and ArgumentOutOfRangeException.
    /// </remarks>
    [Fact]
    public void Options_CheckTheirValues()
    {
        _ = Assert.Throws<ArgumentNullException>(() => new TokenFieldOptions<int> { NameOf = static v => string.Empty, Separators = null! });
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => new TokenFieldOptions<int> { NameOf = static v => string.Empty, MaxDropDownHeight = 0 });
    }

    /// <summary>
    /// A candidate pressed while its word is composed becomes a chip, and nothing of the word stays in the field, whose committed text
    /// was empty all along (Issue #1164).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An empty token field with the focus, that filters by the start of the text; composing "ap".
    ///
    /// Steps:
    /// - Click the first row of the list.
    ///
    /// Expected:
    /// - The chip "apple"; the field's text is empty and composes nothing.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Choosing_WhileComposing_LeavesNoText()
    {
        await using Scene scene = await Scene.StartAsync(new TokenFieldOptions<string> { NameOf = static v => v, Filter = ByStart });
        _ = scene.App.Ime.Compose("ap", cursor: 2);
        _ = scene.App.PumpAndSettle();
        string[] shown = scene.Shown();

        NodeHandle content = scene.App.Tree.Nodes.GetRef(scene.App.Tree.Nodes.GetRef(scene.App.Popups[^1].Node).FirstChild).FirstChild;
        NodeHandle column = scene.App.Tree.Nodes.GetRef(content).FirstChild;
        NodeHandle holder = scene.App.Tree.Nodes.GetRef(scene.App.Tree.Nodes.GetRef(column).FirstChild).NextSibling;
        scene.App.Pointer.Click(new Element(scene.App.Tree, scene.App.Tree.Nodes.GetRef(holder).FirstChild));
        _ = scene.App.PumpAndSettle();

        Assert.Equal(["apple", "apricot"], shown);
        Assert.Equal(["apple"], scene.Values.Peek());
        Assert.Equal((0, false), (scene.App.Tree.TextInputClientOf(scene.Field.Node)!.Length, scene.App.Ime.IsComposing));
    }

    private static Element Row(IReadOnlySignal<string> c) => Box(Elements.Text(c.Get)).Height(20);

    // A token field 300 wide in a Field labelled "To", with the focus in its text, and a focusable box after it.
    private sealed class Scene : IAsyncDisposable
    {
        private readonly Func<int> _submits;

        private Scene(HeadlessApp app, Signal<IReadOnlyList<string>> values, Func<int> submits)
        {
            (App, Values, _submits) = (app, values, submits);
            Field = App.FindByRole(SemanticsRole.ComboBox)[0];
        }

        public HeadlessApp App { get; }

        public Element Field { get; }

        public Signal<IReadOnlyList<string>> Values { get; }

        public int Submits => _submits();

        public static async Task<Scene> StartAsync(TokenFieldOptions<string> options, string[]? values = null)
        {
            Signal<IReadOnlyList<string>> signal = Signal.Create<IReadOnlyList<string>>(values ?? []);
            int submits = 0;
            HeadlessApp app = await HeadlessApp.StartAsync(
                () =>
                    Column(
                        Field(Elements.Text("To"), () =>
                                TokenField(signal, Signal.Create<IReadOnlyList<string>>(Fruits), Row, static c => c, options)
                            )
                            .Width(300)
                            .OnAction<TextActions.Submit>((in ActionEvent<TextActions.Submit> e) => submits++),
                        Box().Width(20).Height(20).Focusable()
                    ),
                new HeadlessOptions
                {
                    SupportedLocales = [CldrLocales.En],
                    Width = 400,
                    Height = 300,
                    CaretBlink = false,
                }
            );
            _ = app.PumpAndSettle();
            var scene = new Scene(app, signal, () => submits);
            Assert.True(app.Focus(scene.Field));
            _ = app.PumpAndSettle();
            return scene;
        }

        // The chips, in order.
        public IReadOnlyList<Element> Chips() => App.FindByRole(SemanticsRole.ListBoxItem);

        // The chips' names and places, in order.
        public (string, int)[] Places() => [.. Chips().Select(App.AccessibilityOf).Select(static c => (c.Name ?? string.Empty, c.PositionInSet))];

        // The list's count of chips.
        public int Count() => App.AccessibilityOf(App.FindByRole(SemanticsRole.ListBox)[0]).SizeOfSet;

        // The field's text.
        public string TextOfField() => App.AccessibilityOf(Field).Value ?? string.Empty;

        public bool Focused(Element element) => App.Tree.MainWindow.Focus.Focused == element.Node;

        // The place of the chip with the focus; -1 for the text, -2 for elsewhere.
        public int FocusedPlace()
        {
            if (Focused(Field))
            {
                return -1;
            }

            IReadOnlyList<Element> chips = Chips();
            for (int i = 0; i < chips.Count; i++)
            {
                if (Focused(chips[i]))
                {
                    return i;
                }
            }

            return -2;
        }

        // The texts of the rows the open list shows; none while it is closed or hidden.
        public string[] Shown()
        {
            if (App.Popups.Count == 0)
            {
                return [];
            }

            NodeHandle content = App.Tree.Nodes.GetRef(App.Tree.Nodes.GetRef(App.Popups[^1].Node).FirstChild).FirstChild;
            if (App.Tree.Nodes.GetRef(content).Layout.Style.Hidden)
            {
                return [];
            }

            NodeHandle column = App.Tree.Nodes.GetRef(content).FirstChild;
            NodeHandle holder = App.Tree.Nodes.GetRef(App.Tree.Nodes.GetRef(column).FirstChild).NextSibling;
            var shown = new List<string>();
            for (NodeHandle row = App.Tree.Nodes.GetRef(holder).FirstChild; !row.IsNone; row = App.Tree.Nodes.GetRef(row).NextSibling)
            {
                if (!App.Tree.Nodes.GetRef(row).Layout.Style.Hidden)
                {
                    TextLeaf leaf = App.Tree.Nodes.GetRef(App.Tree.Nodes.GetRef(row).FirstChild).Text!;
                    shown.Add(new string(leaf.Buffer!, 0, leaf.Length));
                }
            }

            return [.. shown];
        }

        public async ValueTask DisposeAsync()
        {
            App.Tree.MainWindow.Focus.Lose(App.Tree.MainWindow.Focus.Focused);
            _ = App.PumpAndSettle();
            await App.DisposeAsync();
        }
    }
}
