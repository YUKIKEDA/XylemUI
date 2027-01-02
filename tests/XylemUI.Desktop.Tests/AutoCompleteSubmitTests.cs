using System.Runtime.CompilerServices;
using XylemUI.Primitives;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;

namespace XylemUI.Desktop.Tests;

// The auto-complete field that selects no first candidate and sends the text typed (Issue #1975, design §13.1, "文字の入力の組", "先頭を
// 選ばない AutoComplete と、打った文字の確定"): AutoCompleteOptions.SelectsFirst and OnSubmit in a headless window of the "en" locale.
// A focusable box comes after the field; the column around them counts the Esc and the submits that reach it.
public sealed class AutoCompleteSubmitTests
{
    private static readonly string[] Fruits = ["apple", "apricot", "banana", "cherry"];

    private static readonly Func<string, string, bool> ByStart = static (typed, c) => c.StartsWith(typed, StringComparison.Ordinal);

    /// <summary>
    /// With SelectsFirst off, the open list selects none and the field has no active descendant; Down selects the first. Enter with
    /// none selected closes the list and sends the text typed to OnSubmit, unchanged; Enter that chooses a candidate writes its text
    /// and sends nothing.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An auto-complete field of four fruits filtered by their start, with SelectsFirst off and OnSubmit, with the focus.
    ///
    /// Steps:
    /// - Type "ap"; read the field's active descendant. Press Enter; read the popups, the submits, and the text. Type "r", press
    ///   Down; read the active descendant's text. Press Enter; read the submits and the text.
    ///
    /// Expected:
    /// - None; no popup, "ap", "ap"; "apricot"; "ap" alone, "apricot".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task NoFirstChoice_EnterSubmitsTheText_AndAChoiceSendsNothing()
    {
        var submitted = new List<string>();
        await using Scene scene = await Scene.StartAsync(
            new AutoCompleteOptions<string>
            {
                Filter = ByStart,
                SelectsFirst = false,
                OnSubmit = submitted.Add,
            }
        );
        _ = scene.App.Keyboard.Type("ap");
        _ = scene.App.PumpAndSettle();
        bool none = scene.App.AccessibilityOf(scene.Field).ActiveDescendant.IsNone;
        _ = scene.App.Keyboard.Press(Key.Enter);
        _ = scene.App.PumpAndSettle();
        (int, string[], string) sent = (scene.App.Popups.Count, [.. submitted], scene.Text.Peek());
        _ = scene.App.Keyboard.Type("r");
        _ = scene.App.PumpAndSettle();
        _ = scene.App.Keyboard.Press(Key.Down);
        _ = scene.App.PumpAndSettle();
        string? active = scene.ActiveText();
        _ = scene.App.Keyboard.Press(Key.Enter);
        _ = scene.App.PumpAndSettle();

        Assert.True(none);
        Assert.Equal((0, "ap"), (sent.Item1, sent.Item3));
        Assert.Equal(["ap"], sent.Item2);
        Assert.Equal("apricot", active);
        Assert.Equal(["ap"], submitted);
        Assert.Equal("apricot", scene.Text.Peek());
    }

    /// <summary>
    /// With SelectsFirst on, the default, Enter while the list shows chooses the first candidate and sends nothing; OnSubmit hears
    /// the Enter of the closed field and of the list hidden with no candidate. The submits do not reach the column.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An auto-complete field of four fruits filtered by their start, with OnSubmit and an empty NoResultsText (the list hides with
    ///   no candidate), with the focus.
    ///
    /// Steps:
    /// - Read SelectsFirst of new options. Type "b", press Enter; read the text and the submits. Press Enter; read the submits. Type
    ///   "z", press Enter; read the submits, the popups, and the submits the column saw.
    ///
    /// Expected:
    /// - True; "banana", none; "banana"; "banana" and "bananaz", the hidden list's popup, none.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task FirstChoice_EnterChooses_AndTheClosedAndHiddenFieldsSubmit()
    {
        var submitted = new List<string>();
        await using Scene scene = await Scene.StartAsync(
            new AutoCompleteOptions<string>
            {
                Filter = ByStart,
                OnSubmit = submitted.Add,
                NoResultsText = string.Empty,
            }
        );
        _ = scene.App.Keyboard.Type("b");
        _ = scene.App.PumpAndSettle();
        _ = scene.App.Keyboard.Press(Key.Enter);
        _ = scene.App.PumpAndSettle();
        (string, int) chosen = (scene.Text.Peek(), submitted.Count);
        _ = scene.App.Keyboard.Press(Key.Enter);
        _ = scene.App.PumpAndSettle();
        string[] closed = [.. submitted];
        _ = scene.App.Keyboard.Type("z");
        _ = scene.App.PumpAndSettle();
        _ = scene.App.Keyboard.Press(Key.Enter);
        _ = scene.App.PumpAndSettle();

        Assert.True(new AutoCompleteOptions<string>().SelectsFirst);
        Assert.Equal(("banana", 0), chosen);
        Assert.Equal(["banana"], closed);
        Assert.Equal(["banana", "bananaz"], submitted);
        Assert.Equal((1, 0), (scene.App.Popups.Count, scene.Submits));
    }

    /// <summary>
    /// With no OnSubmit, Enter with none selected closes the list and goes on to the field's ancestors, as the closed field's Enter
    /// does.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An auto-complete field of four fruits filtered by their start, with SelectsFirst off and no OnSubmit, with the focus.
    ///
    /// Steps:
    /// - Type "a", press Enter; read the popups, the text, and the submits the column saw. Press Enter; read the submits the column
    ///   saw.
    ///
    /// Expected:
    /// - No popup, "a", one; two.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task NoFirstChoice_WithNoOnSubmit_EnterClosesAndGoesOn()
    {
        await using Scene scene = await Scene.StartAsync(new AutoCompleteOptions<string> { Filter = ByStart, SelectsFirst = false });
        _ = scene.App.Keyboard.Type("a");
        _ = scene.App.PumpAndSettle();
        _ = scene.App.Keyboard.Press(Key.Enter);
        _ = scene.App.PumpAndSettle();
        (int, string, int) closed = (scene.App.Popups.Count, scene.Text.Peek(), scene.Submits);
        _ = scene.App.Keyboard.Press(Key.Enter);
        _ = scene.App.PumpAndSettle();

        Assert.Equal((0, "a", 1), closed);
        Assert.Equal(2, scene.Submits);
    }

    /// <summary>
    /// While "No results found" or the loading row shows, Enter in a field with OnSubmit closes the list and sends the text typed
    /// (design §13.1, "合う候補が無い時", "キー", PR #1977's answer 2). With no OnSubmit, the list stays open:
    /// <c>AutoCompleteTests.RowInPlaceOfTheCandidates_KeepsTheListsKeys</c>.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An auto-complete field of four fruits filtered by their start, with OnSubmit, with the focus, which loads for the loading
    ///   row.
    ///
    /// Steps:
    /// - Type "zz" (and advance 400 ms for the loading row); read the row. Press Enter and settle; read the popups, the row, and the
    ///   submits.
    ///
    /// Expected:
    /// - One row; no popup, no row, "zz".
    /// </remarks>
    /// <param name="loads">Whether the row is the loading row.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RowInPlaceOfTheCandidates_EnterClosesThenSubmits(bool loads)
    {
        var submitted = new List<string>();
        await using Scene scene = await Scene.StartAsync(
            new AutoCompleteOptions<string>
            {
                Filter = ByStart,
                Loading = loads ? Signal.Create(true) : null,
                OnSubmit = submitted.Add,
            }
        );
        string row = loads ? "Loading…" : "No results found";
        int shown = scene.TypeAndWait("zz", row);
        _ = scene.App.Keyboard.Press(Key.Enter);
        _ = scene.App.PumpAndSettle();

        Assert.Equal(1, shown);
        Assert.Equal((0, 0), (scene.App.Popups.Count, scene.Read(row)));
        Assert.Equal(["zz"], submitted);
    }

    /// <summary>
    /// With SelectsFirst off, Tab closes the list without choosing and moves the focus on, and Esc closes it alone: the defaults'
    /// keys (questions 32 and 6).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An auto-complete field of four fruits filtered by their start, with SelectsFirst off and OnSubmit, with the focus.
    ///
    /// Steps:
    /// - Type "ch", press Tab; read the popups, the text, the submits, and whether the box after has the focus. Focus the field, press
    ///   End, type "e", press Esc; read the popups, the text, the submits, and the Esc the column saw.
    ///
    /// Expected:
    /// - No popup, "ch", none, the box after; no popup, "che", none, none.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task NoFirstChoice_TabAndEscape_CloseWithoutChoosing()
    {
        var submitted = new List<string>();
        await using Scene scene = await Scene.StartAsync(
            new AutoCompleteOptions<string>
            {
                Filter = ByStart,
                SelectsFirst = false,
                OnSubmit = submitted.Add,
            }
        );
        _ = scene.App.Keyboard.Type("ch");
        _ = scene.App.PumpAndSettle();
        _ = scene.App.Keyboard.Press(Key.Tab);
        _ = scene.App.PumpAndSettle();
        (int, string, int, bool) tab = (
            scene.App.Popups.Count,
            scene.Text.Peek(),
            submitted.Count,
            scene.App.Tree.MainWindow.Focus.Focused == scene.After.Node
        );
        Assert.True(scene.App.Focus(scene.Field));
        _ = scene.App.PumpAndSettle();
        _ = scene.App.Keyboard.Press(Key.End);
        _ = scene.App.Keyboard.Type("e");
        _ = scene.App.PumpAndSettle();
        _ = Assert.Single(scene.App.Popups);
        _ = scene.App.Keyboard.Press(Key.Escape);
        _ = scene.App.PumpAndSettle();

        Assert.Equal((0, "ch", 0, true), tab);
        Assert.Equal((0, "che", 0, 0), (scene.App.Popups.Count, scene.Text.Peek(), submitted.Count, scene.Escapes));
    }

    /// <summary>
    /// An editable combo box with SelectsFirst off opens with every candidate by Alt+Down selecting none, and Down then selects the
    /// first (design §13.1, "打てる ComboBox"; the list opened with every candidate opens too).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An editable combo box of four fruits filtered by their start, with SelectsFirst off, with the focus; and one with
    ///   SelectsFirst on.
    ///
    /// Steps:
    /// - Press Alt+Down; read the shown rows and the active descendant's text. Press Down; read it. In the second, press Alt+Down;
    ///   read it.
    ///
    /// Expected:
    /// - The four fruits, none; "apple". "apple".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task OpenButtonKeys_OpenEveryCandidate_FollowingSelectsFirst()
    {
        string? first;
        await using (Scene on = await Scene.StartAsync(new AutoCompleteOptions<string> { Filter = ByStart, DropDownButton = true }))
        {
            _ = on.App.Keyboard.Press(Key.Down, KeyModifiers.Alt);
            _ = on.App.PumpAndSettle();
            first = on.ActiveText();
        }

        await using Scene scene = await Scene.StartAsync(
            new AutoCompleteOptions<string>
            {
                Filter = ByStart,
                DropDownButton = true,
                SelectsFirst = false,
            }
        );
        _ = scene.App.Keyboard.Press(Key.Down, KeyModifiers.Alt);
        _ = scene.App.PumpAndSettle();
        string? none = scene.ActiveText();
        int shown = scene.ShownCount();
        _ = scene.App.Keyboard.Press(Key.Down);
        _ = scene.App.PumpAndSettle();

        Assert.Equal((4, (string?)null, "apple"), (shown, none, scene.ActiveText()));
        Assert.Equal("apple", first);
    }

    private static Element Row(IReadOnlySignal<string> c) => Box(Elements.Text(() => c.Get())).Height(20);

    // An auto-complete field of the fruits, 300 wide with the focus, a focusable box after it, and a column that counts the Esc and
    // the submits that reach it.
    private sealed class Scene : IAsyncDisposable
    {
        private readonly StrongBox<int> _escapes;
        private readonly StrongBox<int> _submits;

        private Scene(HeadlessApp app, Element after, Signal<string> text, StrongBox<int> escapes, StrongBox<int> submits)
        {
            (App, After, Text, _escapes, _submits) = (app, after, text, escapes, submits);
            Field = App.FindByRole(SemanticsRole.ComboBox)[0];
        }

        public HeadlessApp App { get; }

        public Element Field { get; }

        public Element After { get; }

        public Signal<string> Text { get; }

        public int Escapes => _escapes.Value;

        // The submits that reached the column: those the field did not handle.
        public int Submits => _submits.Value;

        public static async Task<Scene> StartAsync(AutoCompleteOptions<string> options)
        {
            Signal<string> text = Signal.Create(string.Empty);
            Element after = default;
            var escapes = new StrongBox<int>();
            var submits = new StrongBox<int>();
            HeadlessApp app = await HeadlessApp.StartAsync(
                () =>
                {
                    Element made = AutoComplete(text, Signal.Create<IReadOnlyList<string>>(Fruits), Row, static c => c, options).Width(300);
                    after = Box().Width(20).Height(20).Focusable();
                    return Column(made, after)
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
            var scene = new Scene(app, after, text, escapes, submits);
            Assert.True(app.Focus(scene.Field));
            _ = app.PumpAndSettle();
            return scene;
        }

        // The text of the field's active descendant, the selected row; null for none.
        public string? ActiveText()
        {
            Element active = App.AccessibilityOf(Field).ActiveDescendant;
            if (active.IsNone)
            {
                return null;
            }

            TextLeaf leaf = App.Tree.Nodes.GetRef(App.Tree.Nodes.GetRef(active.Node).FirstChild).Text!;
            return new string(leaf.Buffer!, 0, leaf.Length);
        }

        // The number of the candidates the open list keeps, which the list box tells assistive technology.
        public int ShownCount() => App.AccessibilityOf(Assert.Single(App.AccessibilityOf(Field).Controls)).SizeOfSet;

        // The texts of the words.
        public int Read(string words) => App.FindByRole(SemanticsRole.Text, words).Count;

        // Types the text, waits for the loading row, and counts the texts of the words.
        public int TypeAndWait(string text, string words)
        {
            _ = App.Keyboard.Type(text);
            _ = App.PumpAndSettle();
            App.Time.Advance(Primitive.LoadingDelay);
            _ = App.PumpAndSettle();
            return Read(words);
        }

        public async ValueTask DisposeAsync()
        {
            App.Tree.MainWindow.Focus.Lose(Field.Node);
            _ = App.PumpAndSettle();
            await App.DisposeAsync();
        }
    }
}
