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
        byte role = Win32Accessibility.RoleOf(scene.App.Tree.Accessibility.Find(scene.Field.Node)!);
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

        Assert.Equal((0, "ch", true), (scene.App.Popups.Count, scene.Text.Peek(), scene.App.Tree.Focus.Focused == scene.After.Node));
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
            after = scene.App.Tree.Focus.Focused == scene.After.Node;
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
        (bool, string[]) opened = (scene.App.Tree.Focus.Focused == scene.Field.Node, scene.Shown());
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
    /// When the typed text leaves no candidate, the list is open and hidden, and the first press of the open button or of Alt+Down
    /// shows every candidate rather than closing the hidden list: Flutter's dropdown menu shows all its entries when its button opens
    /// it (material/dropdown_menu.dart, lines 1098 to 1112), WinUI's editable combo box opens on Alt+Down while it shows no list
    /// (ComboBox_Partial.cpp, lines 3098 to 3123), and Fluent v9's expand icon opens the listbox (useCombobox.tsx, lines 145 to 186).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An editable combo box of four fruits filtered by their start, with the focus.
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
        await using Scene scene = await Scene.StartAsync(new AutoCompleteOptions<string> { Filter = ByStart, DropDownButton = true });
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
            App.Tree.Focus.Lose(Field.Node);
            _ = App.PumpAndSettle();
            await App.DisposeAsync();
        }
    }
}
