using System.Runtime.CompilerServices;
using XylemUI.Primitives;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;

namespace XylemUI.Desktop.Tests;

// The candidate list that selects no first candidate (Issue #1975, design §13.1, "The candidate list", "選んでいる候補", "先頭を選ばない
// 一覧"): CandidateListOptions.SelectsFirst off selects none when the list opens and filters again; Up and Down go from none to the
// last and the first and back to none past the ends; Ctrl+Home, Ctrl+End, PageUp, and PageDown stop at the ends; Enter with none
// selected closes the list and goes on to the field's submit; and the field has no active descendant while none is selected. The
// window is 400 × 300, each row is 20 high, and a column around the field counts the submits that reach it.
public sealed class CandidateListNoFirstChoiceTests
{
    private static readonly string[] Fruits = ["apple", "apricot", "banana", "blueberry", "cherry", "grape"];

    /// <summary>
    /// The list opens with no candidate selected: no row has the pseudo-state Selected or the selected state, and the field is
    /// expanded and controls the list but has no active descendant (design §7.3, "種類 2", a11y).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A field with a candidate list of six fruits filtered by their start, which selects no first candidate, and the focus.
    ///
    /// Steps:
    /// - Type "a" and settle; read the selected row, the rows' selected states, and the field's expansion, controls, and active
    ///   descendant.
    ///
    /// Expected:
    /// - No selected row and no row in the selected state; expanded, controlling the list box, no active descendant.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Opening_SelectsNone_AndTheFieldHasNoActiveDescendant()
    {
        await using Scene list = await Scene.StartAsync();
        _ = list.App.Keyboard.Type("a");
        _ = list.App.PumpAndSettle();
        AccessibilityNodeInfo field = list.App.AccessibilityOf(list.Field);
        bool anySelected = list.Rows().Any(row => (list.App.AccessibilityOf(new Element(list.App.Tree, row)).States & SemanticsStates.Selected) != 0);

        Assert.Null(list.Selected());
        Assert.False(anySelected);
        Assert.Equal((bool?)true, field.IsExpanded);
        Assert.Equal(SemanticsRole.ListBox, list.App.AccessibilityOf(Assert.Single(field.Controls)).Role);
        Assert.True(field.ActiveDescendant.IsNone);
    }

    /// <summary>
    /// From none, Down selects the first and Up the last; Up on the first and Down on the last go back to none. The active
    /// descendant follows: the selected row, and none again with no selection, while the field stays expanded.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A field with a candidate list of six fruits with no filter, which selects no first candidate, open after typing "x".
    ///
    /// Steps:
    /// - Press Down, Up, Up, Down, Down, Down, Up, Up, reading after each the selected candidate, the text of the active descendant
    ///   (null for none), and the field's expansion.
    ///
    /// Expected:
    /// - apple, none, grape, none, apple, apricot, apple, none; the active descendant the same each time; expanded each time.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Arrows_GoFromNone_ToAnEnd_AndPastAnEnd_BackToNone()
    {
        await using Scene list = await Scene.StartAsync(filter: false);
        _ = list.App.Keyboard.Type("x");
        _ = list.App.PumpAndSettle();
        Key[] keys = [Key.Down, Key.Up, Key.Up, Key.Down, Key.Down, Key.Down, Key.Up, Key.Up];
        var selected = new List<string?>();
        var active = new List<string?>();
        var expanded = new List<bool?>();
        foreach (Key key in keys)
        {
            _ = list.App.Keyboard.Press(key);
            _ = list.App.PumpAndSettle();
            selected.Add(list.Selected());
            active.Add(list.ActiveText());
            expanded.Add(list.App.AccessibilityOf(list.Field).IsExpanded);
        }

        string?[] expected = ["apple", null, "grape", null, "apple", "apricot", "apple", null];
        Assert.Equal(expected, selected);
        Assert.Equal(expected, active);
        Assert.All(expanded, e => Assert.Equal((bool?)true, e));
    }

    /// <summary>
    /// From none, Ctrl+Home selects the first and Ctrl+End the last.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A field with a candidate list of six fruits with no filter, which selects no first candidate, open after typing "x".
    ///
    /// Steps:
    /// - Press Control+Home; read the selected candidate. Press Up (back to none) and Control+End; read it.
    ///
    /// Expected:
    /// - apple; grape.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ControlHomeAndEnd_FromNone_SelectTheFirstAndTheLast()
    {
        await using Scene list = await Scene.StartAsync(filter: false);
        _ = list.App.Keyboard.Type("x");
        _ = list.App.PumpAndSettle();
        _ = list.App.Keyboard.Press(Key.Home, KeyModifiers.Control);
        _ = list.App.PumpAndSettle();
        string? first = list.Selected();
        _ = list.App.Keyboard.Press(Key.Up);
        _ = list.App.PumpAndSettle();
        string? none = list.Selected();
        _ = list.App.Keyboard.Press(Key.End, KeyModifiers.Control);
        _ = list.App.PumpAndSettle();

        Assert.Equal(("apple", (string?)null, "grape"), (first, none, list.Selected()));
    }

    /// <summary>
    /// From none, PageDown selects the candidate a page on from before the first and PageUp the first; the pages stop at the ends and
    /// never go back to none.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A field with a candidate list of 100 items "item 0" to "item 99" with no filter, which selects no first candidate, rows 20
    ///   high in the most height of 200 (a page of 10), open after typing "x".
    ///
    /// Steps:
    /// - Press PageDown, PageUp, PageUp, Control+End, PageDown, then Up from "item 0" after Control+Home, and PageUp, reading the
    ///   selected candidate after each page key and after Up.
    ///
    /// Expected:
    /// - item 9, item 0, item 0, item 99; none after Up; item 0.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task PageKeys_FromNone_AndAtTheEnds_StopAndNeverGoBackToNone()
    {
        string[] many = [.. Enumerable.Range(0, 100).Select(i => "item " + i)];
        await using Scene list = await Scene.StartAsync(items: many, filter: false);
        _ = list.App.Keyboard.Type("x");
        _ = list.App.PumpAndSettle();
        var seen = new List<string?>();

        void Press(Key key, KeyModifiers modifiers = KeyModifiers.None, bool read = true)
        {
            _ = list.App.Keyboard.Press(key, modifiers);
            _ = list.App.PumpAndSettle();
            if (read)
            {
                seen.Add(list.Selected());
            }
        }

        Press(Key.PageDown);
        Press(Key.PageUp);
        Press(Key.PageUp);
        Press(Key.End, KeyModifiers.Control, read: false);
        Press(Key.PageDown);
        Press(Key.Home, KeyModifiers.Control, read: false);
        Press(Key.Up);
        Press(Key.PageUp);

        Assert.Equal(["item 9", "item 0", "item 0", "item 99", null, "item 0"], seen);
    }

    /// <summary>
    /// Going back to none from the last candidate of a list that scrolls scrolls it to its top, so that the next Down selects a first
    /// candidate in view.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A field with a candidate list of 100 items with no filter, which selects no first candidate, open after typing "x".
    ///
    /// Steps:
    /// - Press Control+End and settle; read the list's scroll position. Press Down and settle; read it and the selected candidate.
    ///
    /// Expected:
    /// - More than 0; 0 and none.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task BackToNone_ScrollsTheListToItsTop()
    {
        string[] many = [.. Enumerable.Range(0, 100).Select(i => "item " + i)];
        await using Scene list = await Scene.StartAsync(items: many, filter: false);
        _ = list.App.Keyboard.Type("x");
        _ = list.App.PumpAndSettle();
        _ = list.App.Keyboard.Press(Key.End, KeyModifiers.Control);
        _ = list.App.PumpAndSettle();
        float bottom = list.ScrollY();
        _ = list.App.Keyboard.Press(Key.Down);
        _ = list.App.PumpAndSettle();

        Assert.True(bottom > 0);
        Assert.Equal((0f, (string?)null), (list.ScrollY(), list.Selected()));
    }

    /// <summary>
    /// Enter with none selected closes the list first, then goes on to the field's submit with the text typed: the field's OnSubmit
    /// hears it with the list already closed, and nothing is chosen. With no OnSubmit, the closed list's Enter goes on to the field's
    /// ancestors, as a closed field's Enter does. Enter with a candidate selected chooses it and sends nothing.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A field with OnSubmit and a candidate list of six fruits filtered by their start, which selects no first candidate, with
    ///   TextOf and an IsOpen signal; and the same field with no OnSubmit. A column around each counts the submits that reach it.
    ///
    /// Steps:
    /// - In the first, type "ap", press Enter, and settle; read whether the list was open when OnSubmit ran, the submits, the
    ///   choices, the popups, the text, and the column's count. Type "r", press Down and Enter; read the submits, the choices, and the
    ///   text. In the second, type "ap" and press Enter; read the popups and the column's count.
    ///
    /// Expected:
    /// - Closed, "ap", none, no popup, "ap", 0; "ap" alone, "apricot", "apricot". No popup, 1.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Enter_WithNoneSelected_ClosesTheList_ThenSubmitsTheText()
    {
        var submitted = new List<string>();
        var chosen = new List<string>();
        bool? openAtSubmit = null;
        Signal<bool> isOpen = Signal.Create(false);
        await using (
            Scene list = await Scene.StartAsync(
                submit: s =>
                {
                    openAtSubmit = isOpen.Peek();
                    submitted.Add(s);
                },
                choose: chosen.Add,
                isOpen: isOpen
            )
        )
        {
            _ = list.App.Keyboard.Type("ap");
            _ = list.App.PumpAndSettle();
            _ = Assert.Single(list.App.Popups);
            _ = list.App.Keyboard.Press(Key.Enter);
            _ = list.App.PumpAndSettle();
            (bool?, int, int, string, int) first = (openAtSubmit, chosen.Count, list.App.Popups.Count, list.Text.Peek(), list.Submits);
            _ = list.App.Keyboard.Type("r");
            _ = list.App.PumpAndSettle();
            _ = list.App.Keyboard.Press(Key.Down);
            _ = list.App.Keyboard.Press(Key.Enter);
            _ = list.App.PumpAndSettle();

            Assert.Equal(((bool?)false, 0, 0, "ap", 0), first);
            Assert.Equal(["ap"], submitted);
            Assert.Equal(["apricot"], chosen);
            Assert.Equal("apricot", list.Text.Peek());
        }

        await using Scene plain = await Scene.StartAsync();
        _ = plain.App.Keyboard.Type("ap");
        _ = plain.App.PumpAndSettle();
        _ = plain.App.Keyboard.Press(Key.Enter);
        _ = plain.App.PumpAndSettle();

        Assert.Equal((0, 1), (plain.App.Popups.Count, plain.Submits));
    }

    /// <summary>
    /// The selection goes back to none when the list filters again, when the candidates change, and when the list opens again.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A field with a candidate list of six fruits filtered by their start from a signal, which selects no first candidate, and the
    ///   focus.
    ///
    /// Steps:
    /// - Type "a", press Down; read the selected candidate. Type "p"; read it. Press Down; give the candidates "apple" and "apex";
    ///   read it. Press Down and Esc; read the popups. Press Back; read the popups, the shown rows, and the selected candidate.
    ///
    /// Expected:
    /// - apple; none; none; no popup; one popup, "apple" and "apex", and none.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task OpeningAndFilteringAgain_SelectNone()
    {
        Signal<IReadOnlyList<string>> source = Signal.Create<IReadOnlyList<string>>(Fruits);
        await using Scene list = await Scene.StartAsync(source: source);
        _ = list.App.Keyboard.Type("a");
        _ = list.App.PumpAndSettle();
        _ = list.App.Keyboard.Press(Key.Down);
        _ = list.App.PumpAndSettle();
        string? moved = list.Selected();
        _ = list.App.Keyboard.Type("p");
        _ = list.App.PumpAndSettle();
        string? filtered = list.Selected();
        _ = list.App.Keyboard.Press(Key.Down);
        _ = list.App.PumpAndSettle();
        source.Set(["apple", "apex"]);
        _ = list.App.PumpAndSettle();
        string? replaced = list.Selected();
        _ = list.App.Keyboard.Press(Key.Down);
        _ = list.App.Keyboard.Press(Key.Escape);
        _ = list.App.PumpAndSettle();
        int closed = list.App.Popups.Count;
        _ = list.App.Keyboard.Press(Key.Back);
        _ = list.App.PumpAndSettle();

        Assert.Equal(("apple", (string?)null, (string?)null, 0), (moved, filtered, replaced, closed));
        _ = Assert.Single(list.App.Popups);
        Assert.Equal(["apple", "apex"], list.Shown());
        Assert.Null(list.Selected());
    }

    /// <summary>
    /// A press on a row chooses its candidate while none is selected.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A field with a candidate list of six fruits filtered by their start, which selects no first candidate, and the focus.
    ///
    /// Steps:
    /// - Type "b" and settle; click the second row; read the chosen candidate and the popups.
    ///
    /// Expected:
    /// - blueberry; no popup.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Press_OnARow_ChoosesIt()
    {
        string? chosen = null;
        await using Scene list = await Scene.StartAsync(choose: c => chosen = c);
        _ = list.App.Keyboard.Type("b");
        _ = list.App.PumpAndSettle();
        list.App.Pointer.Click(new Element(list.App.Tree, list.Rows()[1]));
        _ = list.App.PumpAndSettle();

        Assert.Equal(("blueberry", 0), (chosen, list.App.Popups.Count));
    }

    /// <summary>
    /// A search field with a candidate list that selects no first candidate takes the same setting: Enter with none selected closes
    /// the list and sends the text to the search field's OnSubmit (design §13.1, "先頭を選ばない AutoComplete と、打った文字の確定").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A search field with OnSubmit and a candidate list of six fruits filtered by their start, which selects no first candidate,
    ///   and the focus.
    ///
    /// Steps:
    /// - Type "ch", press Enter, and settle; read the submits, the choices, and the popups.
    ///
    /// Expected:
    /// - "ch"; none; no popup.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task SearchField_EnterWithNoneSelected_Submits()
    {
        var submitted = new List<string>();
        var chosen = new List<string>();
        Signal<string> text = Signal.Create(string.Empty);
        Element field = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
            {
                var editing = new TextEditing();
                field = SearchField(text, new SearchFieldOptions { Editing = editing, OnSubmit = submitted.Add })
                    .Width(300)
                    .CandidateList(
                        Signal.Create<IReadOnlyList<string>>(Fruits),
                        c => Box(Elements.Text(() => c.Get())).Height(20),
                        chosen.Add,
                        new CandidateListOptions<string>(editing)
                        {
                            Filter = static (typed, c) => c.StartsWith(typed, StringComparison.Ordinal),
                            TextOf = static c => c,
                            SelectsFirst = false,
                        }
                    );
                return Column(field);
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
        Assert.True(app.Focus(app.FindByRole(SemanticsRole.ComboBox)[0]));
        _ = app.PumpAndSettle();
        _ = app.Keyboard.Type("ch");
        _ = app.PumpAndSettle();
        _ = Assert.Single(app.Popups);
        _ = app.Keyboard.Press(Key.Enter);
        _ = app.PumpAndSettle();

        Assert.Equal(["ch"], submitted);
        Assert.Empty(chosen);
        Assert.Empty(app.Popups);
        app.Tree.MainWindow.Focus.Lose(app.Tree.MainWindow.Focus.Focused);
        _ = app.PumpAndSettle();
    }

    // A text field 300 wide with a candidate list that selects no first candidate, a focusable box beside it, and a column that counts
    // the submits that reach it.
    private sealed class Scene : IAsyncDisposable
    {
        private readonly StrongBox<int> _submits;

        private Scene(HeadlessApp app, Element field, Signal<string> text, StrongBox<int> submits)
        {
            (App, Field, Text, _submits) = (app, field, text, submits);
        }

        public HeadlessApp App { get; }

        public Element Field { get; }

        public Signal<string> Text { get; }

        // The submits that reached the column: those the field did not handle.
        public int Submits => _submits.Value;

        public static async Task<Scene> StartAsync(
            string[]? items = null,
            bool filter = true,
            Action<string>? submit = null,
            Action<string>? choose = null,
            Signal<bool>? isOpen = null,
            IReadOnlySignal<IReadOnlyList<string>>? source = null
        )
        {
            Signal<string> value = Signal.Create(string.Empty);
            Element field = default;
            var submits = new StrongBox<int>();
            source ??= Signal.Create<IReadOnlyList<string>>(items ?? Fruits);
            HeadlessApp app = await HeadlessApp.StartAsync(
                () =>
                {
                    var editing = new TextEditing();
                    field = TextField(value, new TextFieldOptions { Editing = editing, OnSubmit = submit })
                        .Width(300)
                        .CandidateList(
                            source,
                            c => Box(Elements.Text(() => c.Get())).Height(20),
                            choose ?? (_ => { }),
                            new CandidateListOptions<string>(editing)
                            {
                                Filter = filter ? static (typed, c) => c.StartsWith(typed, StringComparison.Ordinal) : null,
                                TextOf = static c => c,
                                IsOpen = isOpen,
                                SelectsFirst = false,
                            }
                        );
                    Element other = Box().Width(20).Height(20).Focusable();
                    return Column(Row(field, other)).OnAction<TextActions.Submit>((in ActionEvent<TextActions.Submit> e) => submits.Value++);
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
            return new Scene(app, field, value, submits);
        }

        // The list's rows, in their order: the children of the node that holds them.
        public NodeHandle[] Rows()
        {
            var rows = new List<NodeHandle>();
            for (NodeHandle row = App.Tree.Nodes.GetRef(Holder()).FirstChild; !row.IsNone; row = App.Tree.Nodes.GetRef(row).NextSibling)
            {
                rows.Add(row);
            }

            return [.. rows];
        }

        // The texts of the rows that show.
        public string[] Shown() => [.. Rows().Where(row => !App.Tree.Nodes.GetRef(row).Layout.Style.Hidden).Select(RowText)];

        // The text of the row that has the pseudo-state Selected; null for none.
        public string? Selected()
        {
            foreach (NodeHandle row in Rows())
            {
                if ((App.Tree.Nodes.GetRef(row).Pseudo & PseudoState.Selected) != 0)
                {
                    return RowText(row);
                }
            }

            return null;
        }

        // The text of the field's active descendant; null for none.
        public string? ActiveText()
        {
            Element active = App.AccessibilityOf(Field).ActiveDescendant;
            return active.IsNone ? null : RowText(active.Node);
        }

        // The vertical scroll position of the list box.
        public float ScrollY() => App.Tree.ScrollOffsetOf(Content()).Y;

        public async ValueTask DisposeAsync()
        {
            App.Tree.MainWindow.Focus.Lose(Field.Node);
            _ = App.PumpAndSettle();
            await App.DisposeAsync();
        }

        // The popup's content: the list box.
        private NodeHandle Content() => App.Tree.Nodes.GetRef(App.Tree.Nodes.GetRef(App.Popups[^1].Node).FirstChild).FirstChild;

        // The list box's column, and the column's middle child, which holds the rows.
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
