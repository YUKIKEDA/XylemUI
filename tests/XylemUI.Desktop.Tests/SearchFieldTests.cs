using System.Runtime.CompilerServices;
using XylemUI.Platform.Windows;
using XylemUI.Primitives;
using XylemUI.Testing;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;

namespace XylemUI.Desktop.Tests;

// The search field (row B9, design §13.1, "文字の入力の組", "検索の欄") in a headless window of the "en" locale: its role, its clear
// button, Esc, Enter, and a candidate list attached to it. A focusable box comes before the field and one after it; the column around
// them counts the Esc and the submits that reach it.
public sealed class SearchFieldTests
{
    private static readonly string[] Fruits = ["apple", "apricot", "banana", "cherry"];

    /// <summary>
    /// The field is a search box to assistive technology, with its placeholder and its text as its value, and no node below it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A search field holding "pear", its placeholder "Find".
    ///
    /// Steps:
    /// - Read the search boxes and the edits of the tree; read the field's name, value, and count of children.
    ///
    /// Expected:
    /// - One search box, no edit; no name, the value "pear", no child.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Role_IsSearchBox_WithItsTextAsValue()
    {
        Signal<string> text = Signal.Create("pear");
        await using Scene scene = await Scene.StartAsync(() => SearchField(text, new SearchFieldOptions { Placeholder = "Find" }));
        AccessibilityNodeInfo field = scene.App.AccessibilityOf(scene.Field());

        Assert.Equal((1, 0), (scene.App.FindByRole(SemanticsRole.SearchBox).Count, scene.App.FindByRole(SemanticsRole.Edit).Count));
        Assert.Equal(((string?)null, "pear", 0), (field.Name, field.Value, field.ChildCount));
        Assert.Equal("Find", scene.App.Tree.PartAccessibilityOf(scene.Field().Node)!.Placeholder);
    }

    /// <summary>
    /// The clear button shows only while the field has the focus and holds text: an app's text with the focus elsewhere hides it,
    /// the focus shows it, an emptied field hides it, typing shows it again, and the focus leaving hides it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A search field holding "pear"; the box before it has the focus.
    ///
    /// Steps:
    /// - Count the buttons named "Clear text". Focus the field; count. Press Control+A and Backspace; count. Type "x"; count. Focus
    ///   the box after the field; count.
    ///
    /// Expected:
    /// - 0, 1, 0, 1, 0.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ClearButton_ShowsWhileFocusedWithText()
    {
        Signal<string> text = Signal.Create("pear");
        await using Scene scene = await Scene.StartAsync(() => SearchField(text));
        var seen = new List<int>();
        _ = scene.App.Focus(scene.Before);
        seen.Add(scene.Buttons());
        _ = scene.App.Focus(scene.Field());
        seen.Add(scene.Buttons());
        _ = scene.App.Keyboard.Press(Key.A, KeyModifiers.Control);
        _ = scene.App.Keyboard.Press(Key.Back);
        seen.Add(scene.Buttons());
        _ = scene.App.Keyboard.Type("x");
        seen.Add(scene.Buttons());
        _ = scene.App.Focus(scene.After);
        seen.Add(scene.Buttons());

        Assert.Equal([0, 1, 0, 1, 0], seen);
    }

    /// <summary>
    /// A press on the clear button empties the text as the user's edit, which one undo takes back, and keeps the focus in the field;
    /// the button takes no focus from Tab, which goes from the field to the box after it, nor from Shift+Tab back.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An empty search field.
    ///
    /// Steps:
    /// - Focus the field and type "kiwi"; click the button; read the text and whether the field has the focus. Press Control+Z; read
    ///   the text. Press Tab; read whether the box after has the focus. Press Shift+Tab; read whether the field has it.
    ///
    /// Expected:
    /// - "" and focused; "kiwi"; the box after; the field.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ClearButton_EmptiesAsTheUsersEdit_AndTakesNoFocus()
    {
        Signal<string> text = Signal.Create(string.Empty);
        await using Scene scene = await Scene.StartAsync(() => SearchField(text));
        _ = scene.App.Focus(scene.Field());
        _ = scene.App.Keyboard.Type("kiwi");
        _ = scene.App.PumpAndSettle();
        scene.App.Pointer.Click(scene.Button());
        _ = scene.App.PumpAndSettle();
        (string, bool) cleared = (text.Peek(), scene.Focused(scene.Field()));
        _ = scene.App.Keyboard.Press(Key.Z, KeyModifiers.Control);
        string undone = text.Peek();
        _ = scene.App.Keyboard.Press(Key.Tab);
        bool after = scene.Focused(scene.After);
        _ = scene.App.Keyboard.Press(Key.Tab, KeyModifiers.Shift);

        Assert.Equal((string.Empty, true), cleared);
        Assert.Equal("kiwi", undone);
        Assert.True(after);
        Assert.True(scene.Focused(scene.Field()));
    }

    /// <summary>
    /// The look gets the clear button once, and what it returns is what shows and hides.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A search field holding "pear" with a ClearButton look that counts its calls and puts the button in a box.
    ///
    /// Steps:
    /// - Read the calls and whether the box is hidden; focus the field; read whether the box is hidden.
    ///
    /// Expected:
    /// - 1 and hidden; shown.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ClearButton_TheLookGetsTheButton()
    {
        int looks = 0;
        Element wrapper = default;
        Signal<string> text = Signal.Create("pear");
        await using Scene scene = await Scene.StartAsync(() =>
            SearchField(
                text,
                new SearchFieldOptions
                {
                    ClearButton = button =>
                    {
                        looks++;
                        wrapper = Box(button);
                        return wrapper;
                    },
                }
            )
        );
        bool before = scene.App.Tree.Nodes.GetRef(wrapper.Node).Layout.Style.Hidden;
        _ = scene.App.Focus(scene.Field());
        _ = scene.App.PumpAndSettle();

        Assert.Equal((1, true), (looks, before));
        Assert.False(scene.App.Tree.Nodes.GetRef(wrapper.Node).Layout.Style.Hidden);
    }

    /// <summary>
    /// The clear button is a button named by the strings, in Japanese too.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A search field holding "pear" with the focus, in a window of the locale "ja".
    ///
    /// Steps:
    /// - Read the buttons of the tree.
    ///
    /// Expected:
    /// - One, named 「テキストを消去」.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ClearButton_IsNamedByTheStrings()
    {
        Signal<string> text = Signal.Create("pear");
        await using Scene scene = await Scene.StartAsync(() => SearchField(text), CldrLocales.Ja);
        _ = scene.App.Focus(scene.Field());
        _ = scene.App.PumpAndSettle();
        IReadOnlyList<Element> buttons = scene.App.FindByRole(SemanticsRole.Button);

        Assert.Equal(["テキストを消去"], buttons.Select(b => scene.App.AccessibilityOf(b).Name));
    }

    /// <summary>
    /// Esc empties the text as the clear button does and stops; with no text, it goes on to the field's ancestors.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An empty search field with the focus.
    ///
    /// Steps:
    /// - Type "fig"; press Esc; read the text and the Esc the column saw. Press Control+Z; read the text. Press Control+A, Backspace,
    ///   and Esc; read the count.
    ///
    /// Expected:
    /// - "" and none; "fig"; one.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Escape_EmptiesTheText_ElseGoesOn()
    {
        Signal<string> text = Signal.Create(string.Empty);
        await using Scene scene = await Scene.StartAsync(() => SearchField(text));
        _ = scene.App.Focus(scene.Field());
        _ = scene.App.Keyboard.Type("fig");
        _ = scene.App.Keyboard.Press(Key.Escape);
        (string, int) cleared = (text.Peek(), scene.Escapes);
        _ = scene.App.Keyboard.Press(Key.Z, KeyModifiers.Control);
        string undone = text.Peek();
        _ = scene.App.Keyboard.Press(Key.A, KeyModifiers.Control);
        _ = scene.App.Keyboard.Press(Key.Back);
        _ = scene.App.Keyboard.Press(Key.Escape);

        Assert.Equal((string.Empty, 0), cleared);
        Assert.Equal("fig", undone);
        Assert.Equal(1, scene.Escapes);
    }

    /// <summary>
    /// A read-only field shows no clear button, and Esc leaves its text and goes on to its ancestors.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A read-only search field holding "pear".
    ///
    /// Steps:
    /// - Focus the field; count the buttons. Press Esc; read the text and the Esc the column saw.
    ///
    /// Expected:
    /// - No button; "pear" and one.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ReadOnly_ShowsNoButton_AndEscapeGoesOn()
    {
        Signal<string> text = Signal.Create("pear");
        await using Scene scene = await Scene.StartAsync(() => SearchField(text, new SearchFieldOptions { ReadOnly = true }));
        _ = scene.App.Focus(scene.Field());
        int buttons = scene.Buttons();
        _ = scene.App.Keyboard.Press(Key.Escape);

        Assert.Equal(0, buttons);
        Assert.Equal(("pear", 1), (text.Peek(), scene.Escapes));
    }

    /// <summary>
    /// While text is being composed, the clear button hides and Esc leaves the text to the field and its input method, which take the
    /// key; the commit shows the button again.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A search field holding "pear" with the focus.
    ///
    /// Steps:
    /// - Count the buttons. Compose "と"; count. Press Esc; read the text and the Esc the column saw. Commit "と"; count.
    ///
    /// Expected:
    /// - 1; 0; "pear" and none; 1.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Composing_HidesTheButton_AndEscapeLeavesTheText()
    {
        Signal<string> text = Signal.Create("pear");
        await using Scene scene = await Scene.StartAsync(() => SearchField(text));
        _ = scene.App.Focus(scene.Field());
        int before = scene.Buttons();
        _ = scene.App.Ime.Compose("と", cursor: 1);
        int composing = scene.Buttons();
        _ = scene.App.Keyboard.Press(Key.Escape);
        (string, int) escaped = (text.Peek(), scene.Escapes);
        _ = scene.App.Ime.Commit("と");
        int committed = scene.Buttons();

        Assert.Equal((1, 0, 1), (before, composing, committed));
        Assert.Equal(("pear", 0), escaped);
    }

    /// <summary>
    /// The text Enter sends is the text the field shows: a user's edit is cut by MaxLength before the signal takes it, and an app's
    /// write in the same batch as the submit, which no formatter cuts, is sent and shown whole.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A text field with MaxLength 3 and a submit that records its text, with the focus.
    ///
    /// Steps:
    /// - Type "abcd" and press Enter. In one batch, write "uvwxyz" to the text and dispatch Submit to the field; settle; read the
    ///   field's value.
    ///
    /// Expected:
    /// - "abc" then "uvwxyz" sent; the value "uvwxyz".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Submit_SendsTheTextTheFieldShows()
    {
        var sent = new List<string>();
        Signal<string> text = Signal.Create(string.Empty);
        await using Scene scene = await Scene.StartAsync(() => TextField(text, new TextFieldOptions { MaxLength = 3, OnSubmit = sent.Add }));
        Element field = scene.App.FindByRole(SemanticsRole.Edit)[0];
        _ = scene.App.Focus(field);
        _ = scene.App.Keyboard.Type("abcd");
        _ = scene.App.Keyboard.Press(Key.Enter);
        ReactiveRuntime.Batch(() =>
        {
            text.Set("uvwxyz");
            _ = field.Dispatch(new TextActions.Submit());
        });
        _ = scene.App.PumpAndSettle();

        Assert.Equal(["abc", "uvwxyz"], sent);
        Assert.Equal("uvwxyz", scene.App.AccessibilityOf(field).Value);
    }

    /// <summary>
    /// Enter runs the submit with the text and stops; with no submit, it goes on to the field's ancestors.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Two search fields, the first with a submit that records its text, the second with none.
    ///
    /// Steps:
    /// - Focus the first, type "plum", press Enter; read the texts sent and the submits the column saw. Focus the second, type "x",
    ///   press Enter; read the count.
    ///
    /// Expected:
    /// - ["plum"] and none; one.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Enter_Submits_ElseGoesOn()
    {
        var sent = new List<string>();
        Signal<string> first = Signal.Create(string.Empty);
        Signal<string> second = Signal.Create(string.Empty);
        await using Scene scene = await Scene.StartAsync(() =>
            Column(SearchField(first, new SearchFieldOptions { OnSubmit = sent.Add }), SearchField(second))
        );
        _ = scene.App.Focus(scene.Field());
        _ = scene.App.Keyboard.Type("plum");
        _ = scene.App.Keyboard.Press(Key.Enter);
        string[] submitted = [.. sent];
        int reached = scene.Submits;
        _ = scene.App.Focus(scene.Field(1));
        _ = scene.App.Keyboard.Type("x");
        _ = scene.App.Keyboard.Press(Key.Enter);

        Assert.Equal(["plum"], submitted);
        Assert.Equal((0, 1), (reached, scene.Submits));
    }

    /// <summary>
    /// A candidate list attached to the field makes it a combo box the user types in: its text stays its value and not its name, it
    /// has no node below it, it is expanded while the list shows candidates, and Windows gives AccessKit an editable combo box that
    /// takes a text from SetValue.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An empty search field with the focus, its placeholder "Find", with a candidate list of four fruits filtered by their start.
    ///
    /// Steps:
    /// - Read the search boxes and the combo boxes. Type "a"; read the field's role, name, value, children, and expansion, its part's
    ///   placeholder, and its AccessKit role and whether Windows' SetValue writes its text.
    ///
    /// Expected:
    /// - No search box, one combo box; a combo box with no name, the value "a", no child, expanded, the placeholder "Find",
    ///   <c>ACCESSKIT_ROLE_EDITABLE_COMBO_BOX</c>, and a text that SetValue writes.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task WithCandidateList_IsAComboBoxTheUserTypesIn()
    {
        await using Searching scene = await Searching.StartAsync(placeholder: "Find");
        (int, int) roles = (scene.App.FindByRole(SemanticsRole.SearchBox).Count, scene.App.FindByRole(SemanticsRole.ComboBox).Count);
        _ = scene.App.Keyboard.Type("a");
        _ = scene.App.PumpAndSettle();
        AccessibilityNodeInfo field = scene.App.AccessibilityOf(scene.Field);
        AccessibilityNode node = scene.App.Tree.MainWindow.Accessibility.Find(scene.Field.Node)!;

        Assert.Equal((0, 1), roles);
        Assert.Equal(
            (SemanticsRole.ComboBox, (string?)null, "a", 0, (bool?)true),
            (field.Role, field.Name, field.Value, field.ChildCount, field.IsExpanded)
        );
        Assert.Equal("Find", scene.App.Tree.PartAccessibilityOf(scene.Field.Node)!.Placeholder);
        Assert.Equal(AccessKit.RoleEditableComboBox, Win32Accessibility.RoleOf(node));
        Assert.True(Win32Accessibility.TakesText(node));
    }

    /// <summary>
    /// While the list shows candidates, Esc closes it alone and leaves the text; once it is closed, Esc empties the text.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An empty search field with the focus, with a candidate list of four fruits filtered by their start.
    ///
    /// Steps:
    /// - Type "a"; read the popups. Press Esc; read the popups and the text. Press Esc; read the text and the Esc the column saw.
    ///
    /// Expected:
    /// - One popup; none and "a"; "" and none.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task WithCandidateList_EscapeClosesTheListFirst_ThenEmpties()
    {
        await using Searching scene = await Searching.StartAsync();
        _ = scene.App.Keyboard.Type("a");
        _ = scene.App.PumpAndSettle();
        int open = scene.App.Popups.Count;
        _ = scene.App.Keyboard.Press(Key.Escape);
        _ = scene.App.PumpAndSettle();
        (int, string) closed = (scene.App.Popups.Count, scene.Text.Peek());
        _ = scene.App.Keyboard.Press(Key.Escape);
        _ = scene.App.PumpAndSettle();

        Assert.Equal(1, open);
        Assert.Equal((0, "a"), closed);
        Assert.Equal((string.Empty, 0), (scene.Text.Peek(), scene.Escapes));
    }

    /// <summary>
    /// Choosing a candidate, by Enter or by a press on its row, writes its text, calls onChoose, and then runs the submit with the text
    /// the choice left (design §13.1, "候補を選んだ時"); the submit's Enter does not reach the column.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An empty search field with the focus and a submit that records its text, with a candidate list of four fruits filtered by
    ///   their start, whose TextOf is the fruit and whose onChoose records the fruit.
    ///
    /// Steps:
    /// - Type "ap", press Down and Enter; read the record and the submits the column saw. Select all, type "b", and click the first
    ///   row; read the record.
    ///
    /// Expected:
    /// - "choose apricot", "submit apricot", and none; then "choose banana", "submit banana" after them.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task WithCandidateList_ChoosingSubmitsTheTextItLeft()
    {
        var log = new List<string>();
        await using Searching scene = await Searching.StartAsync(log: log);
        _ = scene.App.Keyboard.Type("ap");
        _ = scene.App.PumpAndSettle();
        _ = scene.App.Keyboard.Press(Key.Down);
        _ = scene.App.Keyboard.Press(Key.Enter);
        _ = scene.App.PumpAndSettle();
        string[] entered = [.. log];
        int reached = scene.Submits;
        _ = scene.App.Keyboard.Press(Key.A, KeyModifiers.Control);
        _ = scene.App.Keyboard.Type("b");
        _ = scene.App.PumpAndSettle();
        scene.App.Pointer.Click(new Element(scene.App.Tree, scene.FirstRow()));
        _ = scene.App.PumpAndSettle();

        Assert.Equal(["choose apricot", "submit apricot"], entered);
        Assert.Equal(0, reached);
        Assert.Equal(["choose apricot", "submit apricot", "choose banana", "submit banana"], log);
        Assert.Equal("banana", scene.Text.Peek());
    }

    /// <summary>
    /// Tab while the list shows candidates closes it without choosing, leaves the text, and moves the focus on; nothing is sent.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An empty search field with the focus and a submit that records its text, with a candidate list of four fruits filtered by
    ///   their start whose onChoose records the fruit.
    ///
    /// Steps:
    /// - Type "ch"; press Tab; read the popups, the text, the record, and whether the box after has the focus.
    ///
    /// Expected:
    /// - No popup, "ch", nothing recorded, the box after.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task WithCandidateList_TabClosesWithoutChoosing()
    {
        var log = new List<string>();
        await using Searching scene = await Searching.StartAsync(log: log);
        _ = scene.App.Keyboard.Type("ch");
        _ = scene.App.PumpAndSettle();
        _ = scene.App.Keyboard.Press(Key.Tab);
        _ = scene.App.PumpAndSettle();

        Assert.Equal(
            (0, "ch", 0, true),
            (scene.App.Popups.Count, scene.Text.Peek(), log.Count, scene.App.Tree.MainWindow.Focus.Focused == scene.After.Node)
        );
    }

    /// <summary>
    /// The list is placed against the row that holds the field and its clear button, at its left and below it, and is at least as
    /// wide as the row; a press on the clear button while the list is open leaves the focus in the field.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An empty search field 300 wide with the focus, with a candidate list of four fruits filtered by their start.
    ///
    /// Steps:
    /// - Type "a"; read the row's box, the popup frame's box, and the list's least width. Click the clear button; read the text and
    ///   whether the field has the focus.
    ///
    /// Expected:
    /// - The frame at the row's left, at the row's bottom; the least width the row's; "" and focused.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task WithCandidateList_IsPlacedAgainstTheRow()
    {
        await using Searching scene = await Searching.StartAsync();
        _ = scene.App.Keyboard.Type("a");
        _ = scene.App.PumpAndSettle();
        Rect row = scene.App.Frames.WindowBox(scene.Row.Node);
        Rect frame = scene.FrameRect();
        Length least = scene.ListMinWidth();
        Element button = scene.App.FindByRole(SemanticsRole.Button, "Clear text")[0];
        scene.App.Pointer.Click(button);
        _ = scene.App.PumpAndSettle();

        Assert.Equal((row.X, row.Y + row.Height), (frame.X, frame.Y));
        Assert.Equal(Length.Px(row.Width), least);
        Assert.Equal((string.Empty, true), (scene.Text.Peek(), scene.App.Tree.MainWindow.Focus.Focused == scene.Field.Node));
    }

    // A search field between two focusable boxes, in a column that counts the Esc and the submits that reach it.
    private sealed class Scene : IAsyncDisposable
    {
        private readonly StrongBox<int> _escapes;
        private readonly StrongBox<int> _submits;

        private Scene(HeadlessApp app, Element before, Element after, StrongBox<int> escapes, StrongBox<int> submits) =>
            (App, Before, After, _escapes, _submits) = (app, before, after, escapes, submits);

        public HeadlessApp App { get; }

        public Element Before { get; }

        public Element After { get; }

        public int Escapes => _escapes.Value;

        public int Submits => _submits.Value;

        public static async Task<Scene> StartAsync(Func<Element> field, LocaleData? locale = null)
        {
            Element before = default;
            Element after = default;
            var escapes = new StrongBox<int>();
            var submits = new StrongBox<int>();
            HeadlessApp app = await HeadlessApp.StartAsync(
                () =>
                {
                    before = Box().Width(20).Height(20).Focusable();
                    Element made = field();
                    after = Box().Width(20).Height(20).Focusable();
                    return Column(before, made, after)
                        .On(KeyEventKind.Down, EventPhase.Bubble, (in KeyEvent e) =>
                        {
                            if (e.Key == Key.Escape)
                            {
                                escapes.Value++;
                            }
                        })
                        .OnAction<TextActions.Submit>((in ActionEvent<TextActions.Submit> e) => submits.Value++);
                },
                new HeadlessOptions
                {
                    SupportedLocales = [locale ?? CldrLocales.En],
                    Width = 900,
                    Height = 700,
                    CaretBlink = false,
                }
            );
            _ = app.PumpAndSettle();
            return new Scene(app, before, after, escapes, submits);
        }

        // The search fields' edits in the order of the tree.
        public Element Field(int index = 0) => App.FindByRole(SemanticsRole.SearchBox)[index];

        // The buttons that clear the text, which assistive technology finds while they show.
        public int Buttons()
        {
            _ = App.PumpAndSettle();
            return App.FindByRole(SemanticsRole.Button, "Clear text").Count;
        }

        public Element Button() => App.FindByRole(SemanticsRole.Button, "Clear text")[0];

        public bool Focused(Element element) => App.Tree.MainWindow.Focus.Focused == element.Node;

        public ValueTask DisposeAsync()
        {
            _ = App.PumpAndSettle();
            return App.DisposeAsync();
        }
    }

    // A search field 300 wide with a candidate list of the fruits filtered by their start, whose TextOf is the fruit, with the focus;
    // a focusable box after it; a column that counts the Esc and the submits that reach it. The record takes "choose …" from onChoose
    // and "submit …" from the submit.
    private sealed class Searching : IAsyncDisposable
    {
        private readonly StrongBox<int> _escapes;
        private readonly StrongBox<int> _submits;

        private Searching(HeadlessApp app, Element row, Element after, Signal<string> text, StrongBox<int> escapes, StrongBox<int> submits)
        {
            (App, Row, After, Text, _escapes, _submits) = (app, row, after, text, escapes, submits);
            Field = App.FindByRole(SemanticsRole.ComboBox)[0];
        }

        public HeadlessApp App { get; }

        public Element Row { get; }

        public Element Field { get; }

        public Element After { get; }

        public Signal<string> Text { get; }

        public int Escapes => _escapes.Value;

        public int Submits => _submits.Value;

        public static async Task<Searching> StartAsync(List<string>? log = null, string? placeholder = null)
        {
            Signal<string> text = Signal.Create(string.Empty);
            Element row = default;
            Element after = default;
            var escapes = new StrongBox<int>();
            var submits = new StrongBox<int>();
            HeadlessApp app = await HeadlessApp.StartAsync(
                () =>
                {
                    var editing = new TextEditing();
                    row = SearchField(
                            text,
                            new SearchFieldOptions
                            {
                                Placeholder = placeholder,
                                Editing = editing,
                                OnSubmit = log is null ? null : t => log.Add("submit " + t),
                            }
                        )
                        .Width(300)
                        .CandidateList(
                            Signal.Create<IReadOnlyList<string>>(Fruits),
                            c => Box(Elements.Text(() => c.Get())).Height(20),
                            c => log?.Add("choose " + c),
                            new CandidateListOptions<string>(editing)
                            {
                                Filter = static (typed, c) => c.StartsWith(typed, StringComparison.Ordinal),
                                TextOf = static c => c,
                            }
                        );
                    after = Box().Width(20).Height(20).Focusable();
                    return Column(row, after)
                        .On(KeyEventKind.Down, EventPhase.Bubble, (in KeyEvent e) =>
                        {
                            if (e.Key == Key.Escape)
                            {
                                escapes.Value++;
                            }
                        })
                        .OnAction<TextActions.Submit>((in ActionEvent<TextActions.Submit> e) => submits.Value++);
                },
                new HeadlessOptions
                {
                    SupportedLocales = [CldrLocales.En],
                    Width = 400,
                    Height = 300,
                    CaretBlink = false,
                }
            );
            _ = app.PumpAndSettle();
            var scene = new Searching(app, row, after, text, escapes, submits);
            Assert.True(app.Focus(scene.Field));
            _ = app.PumpAndSettle();
            return scene;
        }

        // The popup's frame: the root's child that holds the content, placed against the anchor.
        public Rect FrameRect() => App.Tree.Nodes.GetRef(Frame()).Layout.Rect;

        // The least width of the list box, which the popup's content is.
        public Length ListMinWidth() => App.Tree.Nodes.GetRef(App.Tree.Nodes.GetRef(Frame()).FirstChild).Layout.Style.MinWidth;

        // The first row of the list: the list box's column, its middle child, and that one's first child.
        public NodeHandle FirstRow()
        {
            NodeHandle list = App.Tree.Nodes.GetRef(Frame()).FirstChild;
            NodeHandle column = App.Tree.Nodes.GetRef(list).FirstChild;
            NodeHandle holder = App.Tree.Nodes.GetRef(App.Tree.Nodes.GetRef(column).FirstChild).NextSibling;
            return App.Tree.Nodes.GetRef(holder).FirstChild;
        }

        public async ValueTask DisposeAsync()
        {
            App.Tree.MainWindow.Focus.Lose(Field.Node);
            _ = App.PumpAndSettle();
            await App.DisposeAsync();
        }

        private NodeHandle Frame() => App.Tree.Nodes.GetRef(App.Popups[^1].Node).FirstChild;
    }
}
