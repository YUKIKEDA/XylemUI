using System.Runtime.CompilerServices;
using XylemUI.Platform.Windows;
using XylemUI.Primitives;
using XylemUI.Testing;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;

namespace XylemUI.Desktop.Tests;

// The auto-complete field and the editable combo box (row B9, design §13.1, "文字の入力の組", "打てる ComboBox") in a headless window of
// the "en" locale: its role, its filter, choosing, the candidate its text names, its open button, and its keys. A focusable box comes
// after the field; the column around them counts the Esc that reaches it.
public sealed class AutoCompleteTests
{
    private static readonly string[] Fruits = ["apple", "apricot", "banana", "cherry"];

    private static readonly Func<string, string, bool> ByStart = static (typed, c) => c.StartsWith(typed, StringComparison.Ordinal);

    /// <summary>
    /// The field is a combo box the user types in, with no name from its text, its text as its value, and no child; typing opens the
    /// list with the candidates the filter keeps, and the field is expanded while it shows them.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An auto-complete field of four fruits filtered by their start, its placeholder "Fruit", with the focus.
    ///
    /// Steps:
    /// - Read the edits and the combo boxes, and the field's AccessKit role. Type "ap"; read the shown rows, the field's name, value,
    ///   children, and expansion.
    ///
    /// Expected:
    /// - No edit and one combo box, <c>ACCESSKIT_ROLE_EDITABLE_COMBO_BOX</c>; "apple" and "apricot", no name, "ap", no child,
    ///   expanded.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Typing_FiltersTheList_OfAComboBoxTheUserTypesIn()
    {
        await using Scene scene = await Scene.StartAsync(new AutoCompleteOptions<string> { Placeholder = "Fruit", Filter = ByStart });
        (int, int) roles = (scene.App.FindByRole(SemanticsRole.Edit).Count, scene.App.FindByRole(SemanticsRole.ComboBox).Count);
        byte role = Win32Accessibility.RoleOf(scene.App.Tree.MainWindow.Accessibility.Find(scene.Field.Node)!);
        _ = scene.App.Keyboard.Type("ap");
        _ = scene.App.PumpAndSettle();
        AccessibilityNodeInfo field = scene.App.AccessibilityOf(scene.Field);

        Assert.Equal(((0, 1), AccessKit.RoleEditableComboBox), (roles, role));
        Assert.Equal(["apple", "apricot"], scene.Shown());
        Assert.Equal(((string?)null, "ap", 0, (bool?)true), (field.Name, field.Value, field.ChildCount, field.IsExpanded));
        Assert.Equal("Fruit", scene.App.Tree.PartAccessibilityOf(scene.Field.Node)!.Placeholder);
    }

    /// <summary>
    /// With no filter, typing opens the list with every candidate.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An auto-complete field of four fruits with no filter, with the focus.
    ///
    /// Steps:
    /// - Type "x"; read the shown rows.
    ///
    /// Expected:
    /// - All four fruits.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task NoFilter_KeepsEveryCandidate()
    {
        await using Scene scene = await Scene.StartAsync(new AutoCompleteOptions<string>());
        _ = scene.App.Keyboard.Type("x");
        _ = scene.App.PumpAndSettle();

        Assert.Equal(Fruits, scene.Shown());
    }

    /// <summary>
    /// Choosing a candidate writes its text and closes the list; the candidate the text names follows the text, of a reference type:
    /// the first whose text is the field's, compared ordinally, and null when none is.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An auto-complete field of four fruits filtered by their start with its chosen candidate, with the focus.
    ///
    /// Steps:
    /// - Read the chosen candidate. Type "ap", press Down and Enter; read the text, the popups, and the chosen candidate. Type "X";
    ///   read the chosen candidate. Write "Banana" to the text, then "banana"; read the chosen candidate after each.
    ///
    /// Expected:
    /// - null; "apricot", no popup, "apricot"; null; null, "banana".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Choosing_WritesTheText_AndTheTextNamesTheCandidate()
    {
        Signal<string?> selected = Signal.Create<string?>(null);
        Signal<string> text = Signal.Create(string.Empty);
        await using Scene scene = await Scene.StartAsync(
            () =>
                AutoComplete(
                    text,
                    selected,
                    Signal.Create<IReadOnlyList<string>>(Fruits),
                    Row,
                    static c => c,
                    new AutoCompleteOptions<string> { Filter = ByStart }
                ),
            text
        );
        string? first = selected.Peek();
        _ = scene.App.Keyboard.Type("ap");
        _ = scene.App.PumpAndSettle();
        _ = scene.App.Keyboard.Press(Key.Down);
        _ = scene.App.Keyboard.Press(Key.Enter);
        _ = scene.App.PumpAndSettle();
        (string, int, string?) chosen = (text.Peek(), scene.App.Popups.Count, selected.Peek());
        _ = scene.App.Keyboard.Type("X");
        string? typed = selected.Peek();
        text.Set("Banana");
        _ = scene.App.PumpAndSettle();
        string? cased = selected.Peek();
        text.Set("banana");
        _ = scene.App.PumpAndSettle();

        Assert.Null(first);
        Assert.Equal(("apricot", 0, (string?)"apricot"), chosen);
        Assert.Equal(((string?)null, (string?)null), (typed, cased));
        Assert.Equal("banana", selected.Peek());
    }

    /// <summary>
    /// The candidate the text names, of a value type: null for none, and the number whose text the field holds; a new list of
    /// candidates names it again.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An auto-complete field of the numbers 8, 10, 12 written in digits, with its chosen candidate, holding "10".
    ///
    /// Steps:
    /// - Read the chosen candidate. Write "11"; read it. Make the candidates 11 and 12; read it.
    ///
    /// Expected:
    /// - 10; null; 11.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ValueCandidates_NameNoneAsNull()
    {
        Signal<int?> selected = Signal.Create<int?>(null);
        Signal<string> text = Signal.Create("10");
        Signal<IReadOnlyList<int>> sizes = Signal.Create<IReadOnlyList<int>>([8, 10, 12]);
        await using Scene scene = await Scene.StartAsync(
            () =>
                AutoComplete(
                    text,
                    selected,
                    sizes,
                    static c => Box(Elements.Text(() => c.Get().ToString(System.Globalization.CultureInfo.InvariantCulture))).Height(20),
                    static c => c.ToString(System.Globalization.CultureInfo.InvariantCulture)
                ),
            text
        );
        int? first = selected.Peek();
        text.Set("11");
        _ = scene.App.PumpAndSettle();
        int? none = selected.Peek();
        sizes.Set([11, 12]);
        _ = scene.App.PumpAndSettle();

        Assert.Equal(((int?)10, (int?)null, (int?)11), (first, none, selected.Peek()));
    }

    /// <summary>
    /// While the list is open, Esc closes it alone and leaves the text; while it is closed, Esc goes on to the field's ancestors and
    /// leaves the text too.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An auto-complete field of four fruits filtered by their start, with the focus.
    ///
    /// Steps:
    /// - Type "a"; press Esc; read the popups, the text, and the Esc the column saw. Press Esc; read the text and the count.
    ///
    /// Expected:
    /// - No popup, "a", none; "a", one.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Escape_ClosesTheList_ElseGoesOn()
    {
        await using Scene scene = await Scene.StartAsync(new AutoCompleteOptions<string> { Filter = ByStart });
        _ = scene.App.Keyboard.Type("a");
        _ = scene.App.PumpAndSettle();
        _ = scene.App.Keyboard.Press(Key.Escape);
        _ = scene.App.PumpAndSettle();
        (int, string, int) closed = (scene.App.Popups.Count, scene.Text.Peek(), scene.Escapes);
        _ = scene.App.Keyboard.Press(Key.Escape);

        Assert.Equal((0, "a", 0), closed);
        Assert.Equal(("a", 1), (scene.Text.Peek(), scene.Escapes));
    }

    /// <summary>
    /// Tab while the list is open closes it without choosing, leaves the text, and moves the focus on.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An auto-complete field of four fruits filtered by their start, with the focus.
    ///
    /// Steps:
    /// - Type "ch"; press Tab; read the popups, the text, and whether the box after has the focus.
    ///
    /// Expected:
    /// - No popup, "ch", the box after.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Tab_ClosesWithoutChoosing()
    {
        await using Scene scene = await Scene.StartAsync(new AutoCompleteOptions<string> { Filter = ByStart });
        _ = scene.App.Keyboard.Type("ch");
        _ = scene.App.PumpAndSettle();
        _ = scene.App.Keyboard.Press(Key.Tab);
        _ = scene.App.PumpAndSettle();

        Assert.Equal((0, "ch", true), (scene.App.Popups.Count, scene.Text.Peek(), scene.App.Tree.MainWindow.Focus.Focused == scene.After.Node));
    }

    /// <summary>
    /// The open button is a button named by the strings, in Japanese too, that takes no tab stop; with no open button there is none.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An editable combo box of four fruits in the "en" locale, one in the "ja" locale, and an auto-complete field with no open
    ///   button.
    ///
    /// Steps:
    /// - Read the buttons of each. In the first, press Tab from the field; read whether the box after has the focus.
    ///
    /// Expected:
    /// - "Open", 「開く」, none; the box after.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task OpenButton_IsNamed_AndTakesNoTabStop()
    {
        string?[] english;
        bool after;
        await using (Scene scene = await Scene.StartAsync(new AutoCompleteOptions<string> { DropDownButton = true }))
        {
            english = [.. scene.App.FindByRole(SemanticsRole.Button).Select(b => scene.App.AccessibilityOf(b).Name)];
            _ = scene.App.Keyboard.Press(Key.Tab);
            after = scene.App.Tree.MainWindow.Focus.Focused == scene.After.Node;
        }

        string?[] japanese;
        await using (Scene scene = await Scene.StartAsync(new AutoCompleteOptions<string> { DropDownButton = true }, CldrLocales.Ja))
        {
            japanese = [.. scene.App.FindByRole(SemanticsRole.Button).Select(b => scene.App.AccessibilityOf(b).Name)];
        }

        int none;
        await using (Scene scene = await Scene.StartAsync(new AutoCompleteOptions<string>()))
        {
            none = scene.App.FindByRole(SemanticsRole.Button).Count;
        }

        Assert.Equal(["Open"], english);
        Assert.Equal(["開く"], japanese);
        Assert.Equal((0, true), (none, after));
    }

    /// <summary>
    /// A press on the open button, with the focus elsewhere, moves the focus to the field and opens the list with every candidate,
    /// the filter left out; the user's next edit filters again; a second press closes the list.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An editable combo box of four fruits filtered by their start, holding "ch"; the box after it has the focus.
    ///
    /// Steps:
    /// - Click the open button; read whether the field has the focus and the shown rows. Type "e"; read the shown rows. Click the
    ///   button; read the popups.
    ///
    /// Expected:
    /// - The field, all four fruits; "cherry"; none.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task OpenButton_OpensEveryCandidate_UntilTheNextEdit()
    {
        await using Scene scene = await Scene.StartAsync(new AutoCompleteOptions<string> { Filter = ByStart, DropDownButton = true }, text: "ch");
        _ = scene.App.Focus(scene.After);
        _ = scene.App.PumpAndSettle();
        scene.App.Pointer.Click(scene.App.FindByRole(SemanticsRole.Button)[0]);
        _ = scene.App.PumpAndSettle();
        (bool, string[]) opened = (scene.App.Tree.MainWindow.Focus.Focused == scene.Field.Node, scene.Shown());
        _ = scene.App.Keyboard.Press(Key.End);
        _ = scene.App.Keyboard.Type("e");
        _ = scene.App.PumpAndSettle();
        string[] typed = scene.Shown();
        scene.App.Pointer.Click(scene.App.FindByRole(SemanticsRole.Button)[0]);
        _ = scene.App.PumpAndSettle();

        Assert.True(opened.Item1);
        Assert.Equal(Fruits, opened.Item2);
        Assert.Equal(["cherry"], typed);
        Assert.Empty(scene.App.Popups);
    }

    /// <summary>
    /// Alt+Down, Alt+Up, and F4 open the list with every candidate and close it, with the open button; with none, they leave the
    /// list closed.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An editable combo box of four fruits filtered by their start holding "ch", with the focus; and one with no open button.
    ///
    /// Steps:
    /// - In the first, press Alt+Down; read the shown rows; press Alt+Up; read the popups; press F4 twice, reading the popups after
    ///   each. In the second, press Alt+Down and F4; read the popups.
    ///
    /// Expected:
    /// - All four fruits; none; one, none; none.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Keys_ToggleTheList_OnlyWithTheOpenButton()
    {
        var popups = new List<int>();
        string[] shown;
        await using (Scene scene = await Scene.StartAsync(new AutoCompleteOptions<string> { Filter = ByStart, DropDownButton = true }, text: "ch"))
        {
            _ = scene.App.Keyboard.Press(Key.Down, KeyModifiers.Alt);
            _ = scene.App.PumpAndSettle();
            shown = scene.Shown();
            _ = scene.App.Keyboard.Press(Key.Up, KeyModifiers.Alt);
            _ = scene.App.PumpAndSettle();
            popups.Add(scene.App.Popups.Count);
            _ = scene.App.Keyboard.Press(Key.F4);
            _ = scene.App.PumpAndSettle();
            popups.Add(scene.App.Popups.Count);
            _ = scene.App.Keyboard.Press(Key.F4);
            _ = scene.App.PumpAndSettle();
            popups.Add(scene.App.Popups.Count);
        }

        await using (Scene scene = await Scene.StartAsync(new AutoCompleteOptions<string> { Filter = ByStart }, text: "ch"))
        {
            _ = scene.App.Keyboard.Press(Key.Down, KeyModifiers.Alt);
            _ = scene.App.Keyboard.Press(Key.F4);
            _ = scene.App.PumpAndSettle();
            popups.Add(scene.App.Popups.Count);
        }

        Assert.Equal(Fruits, shown);
        Assert.Equal([0, 1, 0, 0], popups);
    }

    /// <summary>
    /// When the typed text leaves no candidate and no row shows in their place, the list is open and hidden, and the first press of
    /// the open button or of Alt+Down shows every candidate rather than closing the hidden list: Flutter's dropdown menu shows all its entries when its button opens
    /// it (material/dropdown_menu.dart, lines 1098 to 1112), WinUI's editable combo box opens on Alt+Down while it shows no list
    /// (ComboBox_Partial.cpp, lines 3098 to 3123), and Fluent v9's expand icon opens the listbox (useCombobox.tsx, lines 145 to 186).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An editable combo box of four fruits filtered by their start, with an empty text for no match, with the focus.
    ///
    /// Steps:
    /// - Type "zz"; read the shown rows. Press Alt+Down; read the shown rows. Press Alt+Up; read the popups. Type "z"; click the
    ///   open button; read the shown rows.
    ///
    /// Expected:
    /// - None; all four fruits; none; all four fruits.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task NoCandidateLeft_TheFirstPressShowsEveryCandidate()
    {
        await using Scene scene = await Scene.StartAsync(
            new AutoCompleteOptions<string>
            {
                Filter = ByStart,
                DropDownButton = true,
                NoResultsText = string.Empty,
            }
        );
        _ = scene.App.Keyboard.Type("zz");
        _ = scene.App.PumpAndSettle();
        string[] typed = scene.Shown();
        _ = scene.App.Keyboard.Press(Key.Down, KeyModifiers.Alt);
        _ = scene.App.PumpAndSettle();
        string[] byKey = scene.Shown();
        _ = scene.App.Keyboard.Press(Key.Up, KeyModifiers.Alt);
        _ = scene.App.PumpAndSettle();
        int closed = scene.App.Popups.Count;
        _ = scene.App.Keyboard.Type("z");
        _ = scene.App.PumpAndSettle();
        scene.App.Pointer.Click(scene.App.FindByRole(SemanticsRole.Button)[0]);
        _ = scene.App.PumpAndSettle();

        Assert.Empty(typed);
        Assert.Equal(Fruits, byKey);
        Assert.Equal(0, closed);
        Assert.Equal(Fruits, scene.Shown());
    }

    /// <summary>
    /// A list that shows "No results found" or "Loading…" in place of the candidates is open and seen, so the open button, F4, and
    /// Alt+Up close it, as they close a list of candidates (design §13.1, "打てる ComboBox", "開くボタンとキー"; "文字の入力の組", "合う候補が
    /// 無い時", "読み込み中").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Editable combo boxes of four fruits filtered by their start, with the focus: three that do not load, and one that loads.
    ///
    /// Steps:
    /// - In each of the first three, type "z"; read the texts "No results found"; click the open button, press F4, or press Alt+Up;
    ///   read the popups. In the last, type "z"; advance 400 ms; read the texts "Loading…"; press F4; read the popups.
    ///
    /// Expected:
    /// - One text and no popup in each.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task StatusRow_TheOpenButtonAndItsKeysCloseTheList()
    {
        var after = new List<(int Rows, int Popups)>();
        foreach (
            Action<Scene> press in new Action<Scene>[]
            {
                s => s.App.Pointer.Click(s.App.FindByRole(SemanticsRole.Button)[0]),
                s => _ = s.App.Keyboard.Press(Key.F4),
                s => _ = s.App.Keyboard.Press(Key.Up, KeyModifiers.Alt),
            }
        )
        {
            await using Scene scene = await Scene.StartAsync(new AutoCompleteOptions<string> { Filter = ByStart, DropDownButton = true });
            _ = scene.App.Keyboard.Type("z");
            _ = scene.App.PumpAndSettle();
            int rows = scene.Read("No results found").Length;
            press(scene);
            _ = scene.App.PumpAndSettle();
            after.Add((rows, scene.App.Popups.Count));
        }

        Signal<bool> loading = Signal.Create(true);
        await using (
            Scene scene = await Scene.StartAsync(
                new AutoCompleteOptions<string>
                {
                    Filter = ByStart,
                    DropDownButton = true,
                    Loading = loading,
                }
            )
        )
        {
            _ = scene.App.Keyboard.Type("z");
            scene.App.Pump(TimeSpan.FromMilliseconds(400));
            int rows = scene.Read("Loading…").Length;
            _ = scene.App.Keyboard.Press(Key.F4);
            _ = scene.App.PumpAndSettle();
            after.Add((rows, scene.App.Popups.Count));
        }

        Assert.Equal([(1, 0), (1, 0), (1, 0), (1, 0)], after);
    }

    /// <summary>
    /// While no candidate matches, the open list shows "No results found" in place of the candidates: a text read politely as it
    /// shows, which is no candidate and not the field's active descendant, while the field stays expanded; it stays the same node
    /// while the user types on with no match, so it is not read again, and goes when a candidate matches (design §13.1, "文字の入力の組",
    /// "合う候補が無い時").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An auto-complete field of four fruits filtered by their start, with the focus.
    ///
    /// Steps:
    /// - Type "z"; read the texts "No results found" with their live settings, the shown rows, and the field's expansion and active
    ///   descendant. Type "z"; read the texts. Press Backspace twice and type "a"; read the texts and the shown rows.
    ///
    /// Expected:
    /// - One, polite; no row; expanded, no active descendant; the same one; none, "apple" and "apricot".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task NoMatch_ShowsTheRow_ReadOnce_Politely()
    {
        await using Scene scene = await Scene.StartAsync(new AutoCompleteOptions<string> { Filter = ByStart });
        _ = scene.App.Keyboard.Type("z");
        _ = scene.App.PumpAndSettle();
        (Element Text, SemanticsLive Live)[] none = scene.Read("No results found");
        string[] rows = scene.Shown();
        AccessibilityNodeInfo field = scene.App.AccessibilityOf(scene.Field);
        _ = scene.App.Keyboard.Type("z");
        _ = scene.App.PumpAndSettle();
        (Element Text, SemanticsLive Live)[] still = scene.Read("No results found");
        _ = scene.App.Keyboard.Press(Key.Back);
        _ = scene.App.Keyboard.Press(Key.Back);
        _ = scene.App.Keyboard.Type("a");
        _ = scene.App.PumpAndSettle();

        Assert.Equal(SemanticsLive.Polite, Assert.Single(none).Live);
        Assert.Empty(rows);
        Assert.Equal(((bool?)true, true), (field.IsExpanded, field.ActiveDescendant.IsNone));
        Assert.Equal(none, still);
        Assert.Empty(scene.Read("No results found"));
        Assert.Equal(["apple", "apricot"], scene.Shown());
    }

    /// <summary>
    /// The app's text takes the place of "No results found", the Japanese strings give theirs, and an empty text shows no row: the
    /// list hides as it does with no candidate, and the field is not expanded (design §13.1, "文字の入力の組", "合う候補が無い時").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Auto-complete fields of four fruits filtered by their start, with the focus: one with the text "Nothing here", one in the
    ///   "ja" locale, and one with an empty text.
    ///
    /// Steps:
    /// - In each, type "z"; read the texts of the row, and in the last the field's expansion.
    ///
    /// Expected:
    /// - "Nothing here"; 「一致する検索結果はありません」; no row and not expanded.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task NoResultsText_TakesTheAppsText_TheLocalesText_OrNone()
    {
        int own;
        await using (Scene scene = await Scene.StartAsync(new AutoCompleteOptions<string> { Filter = ByStart, NoResultsText = "Nothing here" }))
        {
            _ = scene.App.Keyboard.Type("z");
            _ = scene.App.PumpAndSettle();
            own = scene.Read("Nothing here").Length;
        }

        int ja;
        await using (Scene scene = await Scene.StartAsync(new AutoCompleteOptions<string> { Filter = ByStart }, CldrLocales.Ja))
        {
            _ = scene.App.Keyboard.Type("z");
            _ = scene.App.PumpAndSettle();
            ja = scene.Read("一致する検索結果はありません").Length;
        }

        await using (Scene scene = await Scene.StartAsync(new AutoCompleteOptions<string> { Filter = ByStart, NoResultsText = string.Empty }))
        {
            _ = scene.App.Keyboard.Type("z");
            _ = scene.App.PumpAndSettle();

            Assert.Equal((1, 1), (own, ja));
            Assert.Empty(scene.App.FindByRole(SemanticsRole.Text, "No results found"));
            Assert.False(scene.ContentShows());
            Assert.NotEqual(true, scene.App.AccessibilityOf(scene.Field).IsExpanded);
        }
    }

    /// <summary>
    /// While the app loads and no candidate matches, the list waits 400 ms with its content hidden, then shows "Loading…" in place of
    /// "No results found": a text not read as it shows. When the load ends with no match, "No results found" shows and is read
    /// (design §13.1, "文字の入力の組", "読み込み中").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An auto-complete field of four fruits filtered by their start, which loads, with the focus.
    ///
    /// Steps:
    /// - Type "z"; read whether the content shows, the field's expansion, and the texts "Loading…" and "No results found". Advance
    ///   399 ms; read whether the content shows. Advance 1 ms more; read the texts "Loading…" with their live settings and the
    ///   field's expansion. End the load; read the texts.
    ///
    /// Expected:
    /// - Hidden, not expanded, neither text; hidden; one "Loading…", not live, expanded; no "Loading…", one "No results found",
    ///   polite.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Loading_WaitsThenShowsTheRow_AndTheEndShowsNoMatch()
    {
        Signal<bool> loading = Signal.Create(true);
        await using Scene scene = await Scene.StartAsync(new AutoCompleteOptions<string> { Filter = ByStart, Loading = loading });
        _ = scene.App.Keyboard.Type("z");
        scene.App.Pump(TimeSpan.Zero);
        (bool, bool?, int, int) waiting = (
            scene.ContentShows(),
            scene.App.AccessibilityOf(scene.Field).IsExpanded,
            scene.Read("Loading…").Length,
            scene.Read("No results found").Length
        );
        scene.App.Pump(TimeSpan.FromMilliseconds(399));
        bool early = scene.ContentShows();
        scene.App.Pump(TimeSpan.FromMilliseconds(1));
        (Element Text, SemanticsLive Live)[] shown = scene.Read("Loading…");
        bool? expanded = scene.App.AccessibilityOf(scene.Field).IsExpanded;
        loading.Set(false);
        _ = scene.App.PumpAndSettle();

        Assert.Equal((false, false, 0, 0), (waiting.Item1, waiting.Item2 == true, waiting.Item3, waiting.Item4));
        Assert.False(early);
        Assert.Equal(SemanticsLive.Off, Assert.Single(shown).Live);
        Assert.True(expanded);
        Assert.Empty(scene.Read("Loading…"));
        Assert.Equal(SemanticsLive.Polite, Assert.Single(scene.Read("No results found")).Live);
    }

    /// <summary>
    /// A load that begins while candidates show keeps them and shows no loading row; the wait starts when no candidate is left, and
    /// the candidates that come end it at once (design §13.1, "文字の入力の組", "読み込み中").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An auto-complete field filtered by their start, of four fruits, with the focus.
    ///
    /// Steps:
    /// - Type "a"; begin the load; advance 400 ms; read the shown rows and the texts "Loading…". Type "z"; advance 400 ms; read the
    ///   texts "Loading…". Give the candidates "azure" and "apple"; read the shown rows and the texts "Loading…".
    ///
    /// Expected:
    /// - "apple" and "apricot", none; one; "azure", none.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Loading_KeepsTheCandidatesShown_AndTheirComingEndsTheRow()
    {
        Signal<bool> loading = Signal.Create(false);
        Signal<IReadOnlyList<string>> items = Signal.Create<IReadOnlyList<string>>(Fruits);
        Signal<string> text = Signal.Create(string.Empty);
        await using Scene scene = await Scene.StartAsync(
            () => AutoComplete(text, items, Row, static c => c, new AutoCompleteOptions<string> { Filter = ByStart, Loading = loading }),
            text
        );
        _ = scene.App.Keyboard.Type("a");
        _ = scene.App.PumpAndSettle();
        loading.Set(true);
        scene.App.Time.Advance(TimeSpan.FromMilliseconds(400));
        _ = scene.App.PumpAndSettle();
        (string[], int) kept = (scene.Shown(), scene.Read("Loading…").Length);
        _ = scene.App.Keyboard.Type("z");
        _ = scene.App.PumpAndSettle();
        scene.App.Time.Advance(TimeSpan.FromMilliseconds(400));
        _ = scene.App.PumpAndSettle();
        int waited = scene.Read("Loading…").Length;
        items.Set(["azure", "apple"]);
        _ = scene.App.PumpAndSettle();

        Assert.Equal(["apple", "apricot"], kept.Item1);
        Assert.Equal((0, 1), (kept.Item2, waited));
        Assert.Equal(["azure"], scene.Shown());
        Assert.Empty(scene.Read("Loading…"));
    }

    /// <summary>
    /// The app's text takes the place of "Loading…", and the Japanese strings give theirs (design §13.1, "文字の入力の組", "読み込み中").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Auto-complete fields of four fruits filtered by their start, which load, with the focus: one with the text "Fetching", one
    ///   in the "ja" locale.
    ///
    /// Steps:
    /// - In each, type "z" and advance 400 ms; read the texts of the row.
    ///
    /// Expected:
    /// - "Fetching"; 「読み込み中…」.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task LoadingText_TakesTheAppsText_OrTheLocalesText()
    {
        int own;
        var loading = Signal.Create(true);
        await using (
            Scene scene = await Scene.StartAsync(
                new AutoCompleteOptions<string>
                {
                    Filter = ByStart,
                    Loading = loading,
                    LoadingText = "Fetching",
                }
            )
        )
        {
            own = scene.TypeAndWait("z", "Fetching");
        }

        await using (Scene scene = await Scene.StartAsync(new AutoCompleteOptions<string> { Filter = ByStart, Loading = loading }, CldrLocales.Ja))
        {
            Assert.Equal((1, 1), (own, scene.TypeAndWait("z", "読み込み中…")));
        }
    }

    /// <summary>
    /// While "No results found" or the loading row shows, the list's keys stay the list's: Esc closes the list alone and goes no
    /// further, Tab closes it and moves on, and Enter, the arrows, Ctrl+Home, Ctrl+End, PageUp, and PageDown leave the list open and
    /// the text and the caret as they are (design §13.1, "文字の入力の組", "合う候補が無い時", "キー").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An auto-complete field of four fruits filtered by their start, with the focus, which loads for the loading row; a column
    ///   around it counts the Esc that reaches it, as a dialog's Esc would.
    ///
    /// Steps:
    /// - Type "zz" (and advance 400 ms for the loading row); press the key; read whether the list shows, the Esc the column saw, and
    ///   whether the box after has the focus. Type "!"; read the text.
    ///
    /// Expected:
    /// - Esc: closed, none; Tab: closed, the box after; the others: open, none, the field, and "zz!".
    /// </remarks>
    /// <param name="loads">Whether the row is the loading row.</param>
    /// <param name="key">The key.</param>
    /// <param name="modifiers">Its modifiers.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(false, Key.Escape, KeyModifiers.None)]
    [InlineData(false, Key.Tab, KeyModifiers.None)]
    [InlineData(false, Key.Enter, KeyModifiers.None)]
    [InlineData(false, Key.Up, KeyModifiers.None)]
    [InlineData(false, Key.Down, KeyModifiers.None)]
    [InlineData(false, Key.Home, KeyModifiers.Control)]
    [InlineData(false, Key.End, KeyModifiers.Control)]
    [InlineData(false, Key.PageUp, KeyModifiers.None)]
    [InlineData(false, Key.PageDown, KeyModifiers.None)]
    [InlineData(true, Key.Escape, KeyModifiers.None)]
    [InlineData(true, Key.Tab, KeyModifiers.None)]
    [InlineData(true, Key.Enter, KeyModifiers.None)]
    [InlineData(true, Key.Up, KeyModifiers.None)]
    [InlineData(true, Key.Down, KeyModifiers.None)]
    [InlineData(true, Key.Home, KeyModifiers.Control)]
    [InlineData(true, Key.End, KeyModifiers.Control)]
    [InlineData(true, Key.PageUp, KeyModifiers.None)]
    [InlineData(true, Key.PageDown, KeyModifiers.None)]
    public async Task RowInPlaceOfTheCandidates_KeepsTheListsKeys(bool loads, Key key, KeyModifiers modifiers)
    {
        await using Scene scene = await Scene.StartAsync(
            new AutoCompleteOptions<string> { Filter = ByStart, Loading = loads ? Signal.Create(true) : null }
        );
        string row = loads ? "Loading…" : "No results found";
        Assert.Equal(1, scene.TypeAndWait("zz", row));
        _ = scene.App.Keyboard.Press(key, modifiers);
        _ = scene.App.PumpAndSettle();
        (bool, int, bool) after = (scene.Read(row).Length == 1, scene.Escapes, scene.App.Tree.MainWindow.Focus.Focused == scene.After.Node);

        if (key == Key.Escape)
        {
            Assert.Equal((false, 0, false), after);
            return;
        }

        if (key == Key.Tab)
        {
            Assert.Equal((false, 0, true), after);
            return;
        }

        _ = scene.App.Keyboard.Type("!");
        _ = scene.App.PumpAndSettle();
        Assert.Equal((true, 0, false), after);
        Assert.Equal("zz!", scene.Text.Peek());
    }

    /// <summary>
    /// An editable combo box opened with every candidate by Alt+Down, with no candidate at all, shows "No results found" too (design
    /// §13.1, "文字の入力の組", "合う候補が無い時").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An editable combo box with no candidate, with the focus.
    ///
    /// Steps:
    /// - Press Alt+Down; read the texts "No results found".
    ///
    /// Expected:
    /// - One.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task OpenButton_WithNoCandidate_ShowsNoMatch()
    {
        Signal<string> text = Signal.Create(string.Empty);
        await using Scene scene = await Scene.StartAsync(
            () =>
                AutoComplete(
                    text,
                    Signal.Create<IReadOnlyList<string>>([]),
                    Row,
                    static c => c,
                    new AutoCompleteOptions<string> { DropDownButton = true }
                ),
            text
        );
        _ = scene.App.Keyboard.Press(Key.Down, KeyModifiers.Alt);
        _ = scene.App.PumpAndSettle();

        _ = Assert.Single(scene.Read("No results found"));
    }

    private static Element Row(IReadOnlySignal<string> c) => Box(Elements.Text(() => c.Get())).Height(20);

    // An auto-complete field 300 wide with the focus, a focusable box after it, and a column that counts the Esc that reaches it.
    private sealed class Scene : IAsyncDisposable
    {
        private readonly StrongBox<int> _escapes;

        private Scene(HeadlessApp app, Element after, Signal<string> text, StrongBox<int> escapes)
        {
            (App, After, Text, _escapes) = (app, after, text, escapes);
            Field = App.FindByRole(SemanticsRole.ComboBox)[0];
        }

        public HeadlessApp App { get; }

        public Element Field { get; }

        public Element After { get; }

        public Signal<string> Text { get; }

        public int Escapes => _escapes.Value;

        // A field of the fruits, with no chosen candidate.
        public static Task<Scene> StartAsync(AutoCompleteOptions<string> options, LocaleData? locale = null, string text = "")
        {
            Signal<string> signal = Signal.Create(text);
            return StartAsync(() => AutoComplete(signal, Signal.Create<IReadOnlyList<string>>(Fruits), Row, static c => c, options), signal, locale);
        }

        public static async Task<Scene> StartAsync(Func<Element> field, Signal<string> text, LocaleData? locale = null)
        {
            Element after = default;
            var escapes = new StrongBox<int>();
            HeadlessApp app = await HeadlessApp.StartAsync(
                () =>
                {
                    Element made = field().Width(300);
                    after = Box().Width(20).Height(20).Focusable();
                    return Column(made, after)
                        .On(KeyEventKind.Down, EventPhase.Bubble, (in KeyEvent e) =>
                        {
                            if (e.Key == Key.Escape)
                            {
                                escapes.Value++;
                            }
                        });
                },
                new HeadlessOptions
                {
                    SupportedLocales = [locale ?? CldrLocales.En],
                    Width = 400,
                    Height = 300,
                    CaretBlink = false,
                }
            );
            _ = app.PumpAndSettle();
            var scene = new Scene(app, after, text, escapes);
            Assert.True(app.Focus(scene.Field));
            _ = app.PumpAndSettle();
            return scene;
        }

        // The popup's content: the list, or the column that holds it.
        private NodeHandle Content() => App.Tree.Nodes.GetRef(App.Tree.Nodes.GetRef(App.Popups[^1].Node).FirstChild).FirstChild;

        // The texts of the rows the open list shows; none while it is closed or hidden.
        public string[] Shown()
        {
            if (App.Popups.Count == 0)
            {
                return [];
            }

            NodeHandle content = Content();
            if (App.Tree.Nodes.GetRef(content).Layout.Style.Hidden)
            {
                return [];
            }

            // The list, first in the column that holds the rows in place of the candidates too.
            NodeHandle list =
                App.Tree.PartAccessibilityOf(content)?.Role == SemanticsRole.ListBox ? content : App.Tree.Nodes.GetRef(content).FirstChild;
            if (App.Tree.Nodes.GetRef(list).Layout.Style.Hidden)
            {
                return [];
            }

            NodeHandle column = App.Tree.Nodes.GetRef(list).FirstChild;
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

        // Whether the open list shows its content: the candidates, or a row in their place.
        public bool ContentShows() => App.Popups.Count > 0 && !App.Tree.Nodes.GetRef(Content()).Layout.Style.Hidden;

        // The texts of the words, with their live settings.
        public (Element Text, SemanticsLive Live)[] Read(string words) =>
            [.. App.FindByRole(SemanticsRole.Text, words).Select(e => (e, App.AccessibilityOf(e).Live))];

        // Types the text, waits for the loading row, and counts the texts of the words.
        public int TypeAndWait(string text, string words)
        {
            _ = App.Keyboard.Type(text);
            _ = App.PumpAndSettle();
            App.Time.Advance(Primitive.LoadingDelay);
            _ = App.PumpAndSettle();
            return Read(words).Length;
        }

        public async ValueTask DisposeAsync()
        {
            App.Tree.MainWindow.Focus.Lose(Field.Node);
            _ = App.PumpAndSettle();
            await App.DisposeAsync();
        }
    }
}
