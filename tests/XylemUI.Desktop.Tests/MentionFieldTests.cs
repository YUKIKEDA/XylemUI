using XylemUI.Platform.Windows;
using XylemUI.Primitives;
using XylemUI.Testing;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;

namespace XylemUI.Desktop.Tests;

// The @ field (row B9, design §13.1, "文字の入力の組", "`@` の欄とトークンの欄") in a headless window of the "en" locale: its role, the word
// that opens and filters the list, the moves that close it, choosing a candidate as an atomic range, and the word rule the app gives.
// A focusable box comes after the field.
public sealed class MentionFieldTests
{
    private static readonly Person[] People = [new("yamada", 1), new("yamamoto", 2), new("suzuki", 3)];

    // The word with its trigger, against the "@" and the name.
    private static readonly Func<string, Person, bool> ByWord = static (word, p) => ("@" + p.Name).StartsWith(word, StringComparison.Ordinal);

    /// <summary>
    /// The field is a combo box the user types in; a trigger at a boundary opens the list, which the word filters, its trigger
    /// included; a trigger after a letter opens nothing; a space after the word closes the list.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A @ field of three people filtered by the word against "@" and the name, with the focus, its filter recording the words.
    ///
    /// Steps:
    /// - Read the combo boxes. Type "hi @yama"; read the shown rows, the field's expansion, and the last word filtered. Type " ";
    ///   read the popups. Type "mail@ya"; read the popups.
    ///
    /// Expected:
    /// - One combo box; "yamada" and "yamamoto", expanded, "@yama"; none; none.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Word_OpensAndFiltersTheList_AndASpaceClosesIt()
    {
        string? last = null;
        await using Scene scene = await Scene.StartAsync(
            new MentionFieldOptions<Person>
            {
                Filter = (word, p) =>
                {
                    last = word;
                    return ByWord(word, p);
                },
            }
        );
        int boxes = scene.App.FindByRole(SemanticsRole.ComboBox).Count;
        _ = scene.App.Keyboard.Type("hi @yama");
        _ = scene.App.PumpAndSettle();
        string[] shown = scene.Shown();
        bool? expanded = scene.App.AccessibilityOf(scene.Field).IsExpanded;
        _ = scene.App.Keyboard.Type(" ");
        _ = scene.App.PumpAndSettle();
        int afterSpace = scene.App.Popups.Count;
        _ = scene.App.Keyboard.Type("mail@ya");
        _ = scene.App.PumpAndSettle();

        Assert.Equal(1, boxes);
        Assert.Equal(["yamada", "yamamoto"], shown);
        Assert.Equal((bool?)true, expanded);
        Assert.Equal("@yama", last);
        Assert.Equal(0, afterSpace);
        Assert.Empty(scene.App.Popups);
    }

    /// <summary>
    /// The list is placed at the word: a word further in the text puts it further right.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A @ field of three people with no filter, with the focus.
    ///
    /// Steps:
    /// - Type "@"; read the list's left. Press Esc, type "aaaaaaaaaa @"; read it.
    ///
    /// Expected:
    /// - The second left is more than 30 px right of the first.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task List_IsPlacedAtTheWord()
    {
        await using Scene scene = await Scene.StartAsync(new MentionFieldOptions<Person>());
        _ = scene.App.Keyboard.Type("@");
        _ = scene.App.PumpAndSettle();
        float first = scene.ListLeft();
        _ = scene.App.Keyboard.Press(Key.Escape);
        _ = scene.App.Keyboard.Type("aaaaaaaaaa @");
        _ = scene.App.PumpAndSettle();
        float later = scene.ListLeft();

        Assert.True(later > first + 30, $"The list at {first}, then at {later}.");
    }

    /// <summary>
    /// A caret moved with no edit closes the list, Left and Right inside the word too, and a press in the field; the next keystroke
    /// in a word opens it again.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A @ field of three people with no filter, with the focus.
    ///
    /// Steps:
    /// - Type "@ya"; press Left; read the popups. Type "m"; read them. Press Right; read them. Type "a"; press Home; read them. Type
    ///   "@"; click the field; read them.
    ///
    /// Expected:
    /// - None; one; none; none; none.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task CaretMovedWithNoEdit_ClosesTheList()
    {
        await using Scene scene = await Scene.StartAsync(new MentionFieldOptions<Person>());
        _ = scene.App.Keyboard.Type("@ya");
        _ = scene.App.PumpAndSettle();
        _ = scene.App.Keyboard.Press(Key.Left);
        _ = scene.App.PumpAndSettle();
        int left = scene.App.Popups.Count;
        _ = scene.App.Keyboard.Type("m");
        _ = scene.App.PumpAndSettle();
        int typed = scene.App.Popups.Count;
        _ = scene.App.Keyboard.Press(Key.Right);
        _ = scene.App.PumpAndSettle();
        int right = scene.App.Popups.Count;
        _ = scene.App.Keyboard.Type("a");
        _ = scene.App.Keyboard.Press(Key.Home);
        _ = scene.App.PumpAndSettle();
        int home = scene.App.Popups.Count;
        _ = scene.App.Keyboard.Press(Key.End);
        _ = scene.App.Keyboard.Type(" @");
        _ = scene.App.PumpAndSettle();
        int open = scene.App.Popups.Count;
        scene.App.Pointer.Click(scene.Field);
        _ = scene.App.PumpAndSettle();

        Assert.Equal((0, 1, 0, 0, 1), (left, typed, right, home, open));
        Assert.Empty(scene.App.Popups);
    }

    /// <summary>
    /// Choosing a candidate replaces the word with its text as an atomic range with its tag and a space after it, puts the caret after
    /// the space, and closes the list without opening it again; Backspace then deletes the space, and the next Backspace the mention
    /// whole.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A @ field of three people filtered by the word, tagged by their ids, with its TextEditing and the focus.
    ///
    /// Steps:
    /// - Type "hi @yam", press Down and Enter; read the ranges and the popups. Type "x"; read the text. Press Backspace three times;
    ///   read the text and the ranges.
    ///
    /// Expected:
    /// - One range at 3 of 9 tagged 2, no popup; "hi @yamamoto x"; "hi ", none.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Choosing_InsertsAnAtomicRange_WithASpace()
    {
        var editing = new TextEditing();
        await using Scene scene = await Scene.StartAsync(
            new MentionFieldOptions<Person>
            {
                Filter = ByWord,
                TagOf = static p => p.Id,
                Editing = editing,
            }
        );
        Choose(scene, "hi @yam");
        (AtomicRange[], int) chosen = ([.. editing.AtomicRanges.Get()], scene.App.Popups.Count);
        _ = scene.App.Keyboard.Type("x");
        _ = scene.App.PumpAndSettle();
        string typed = scene.Text.Peek();
        _ = scene.App.Keyboard.Press(Key.Back);
        _ = scene.App.Keyboard.Press(Key.Back);
        _ = scene.App.Keyboard.Press(Key.Back);
        _ = scene.App.PumpAndSettle();

        Assert.Equal([new AtomicRange(3, 9, 2)], chosen.Item1);
        Assert.Equal(0, chosen.Item2);
        Assert.Equal("hi @yamamoto x", typed);
        Assert.Equal(("hi ", 0), (scene.Text.Peek(), editing.AtomicRanges.Get().Count));
    }

    /// <summary>
    /// Choosing a candidate is one edit: one undo brings back the word with no range.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A @ field of three people filtered by the word, with its TextEditing and the focus.
    ///
    /// Steps:
    /// - Type "hi @yam", press Down and Enter, press Ctrl+Z; read the text and the ranges.
    ///
    /// Expected:
    /// - "hi @yam", none.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Choosing_IsUndoneAsOneEdit()
    {
        var editing = new TextEditing();
        await using Scene scene = await Scene.StartAsync(new MentionFieldOptions<Person> { Filter = ByWord, Editing = editing });
        Choose(scene, "hi @yam");
        _ = scene.App.Keyboard.Press(Key.Z, KeyModifiers.Control);
        _ = scene.App.PumpAndSettle();

        Assert.Equal(("hi @yam", 0), (scene.Text.Peek(), editing.AtomicRanges.Get().Count));
    }

    /// <summary>
    /// A word that a white space follows is replaced to its end with no space added; with no tag, the range's tag is null.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A @ field of three people with no filter and no tag, with its TextEditing, holding " there", the caret at its start, and
    ///   the focus.
    ///
    /// Steps:
    /// - Press Home, type "@su", press Enter (the first candidate); read the text and the ranges.
    ///
    /// Expected:
    /// - "@yamada there", one range at 0 of 7 with no tag.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task WordBeforeASpace_IsReplaced_WithNoSpaceAdded()
    {
        var editing = new TextEditing();
        await using Scene scene = await Scene.StartAsync(new MentionFieldOptions<Person> { Editing = editing }, " there");
        _ = scene.App.Keyboard.Press(Key.Home);
        _ = scene.App.Keyboard.Type("@su");
        _ = scene.App.PumpAndSettle();
        _ = scene.App.Keyboard.Press(Key.Enter);
        _ = scene.App.PumpAndSettle();

        Assert.Equal("@yamada there", scene.Text.Peek());
        Assert.Equal([new AtomicRange(0, 7, null)], editing.AtomicRanges.Get());
    }

    /// <summary>
    /// The triggers given replace "@"; the text being composed is in the word, and opens the list.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A @ field of three people with the triggers "#" alone, with the focus.
    ///
    /// Steps:
    /// - Type "@ya"; read the popups. Type " "; compose "#や" with the caret after it; read the popups.
    ///
    /// Expected:
    /// - None; one.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Triggers_ReplaceTheAt_AndCompositionOpensTheList()
    {
        await using Scene scene = await Scene.StartAsync(new MentionFieldOptions<Person> { Triggers = ['#'] });
        _ = scene.App.Keyboard.Type("@ya");
        _ = scene.App.PumpAndSettle();
        int at = scene.App.Popups.Count;
        _ = scene.App.Keyboard.Type(" ");

        // Japanese: the hiragana "ya" being composed after the trigger.
        _ = scene.App.Ime.Compose("#や", cursor: 2);
        _ = scene.App.PumpAndSettle();

        Assert.Equal((0, 1), (at, scene.App.Popups.Count));
        _ = scene.App.Ime.Cancel();
    }

    /// <summary>
    /// The app's word rule replaces the default one: the range it returns is the word, which choosing replaces; a range that does not
    /// hold the caret, or is outside the text, is none.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A @ field of three people whose word rule returns the whole text while it starts with "to:", 0 to 1 while it starts with "x",
    ///   and 0 to 100 while it starts with "y", with the focus.
    ///
    /// Steps:
    /// - Type "to:ya"; read the popups; press Enter; read the text. Select all and type "xyz"; read the popups. Select all and type
    ///   "yz"; read the popups.
    ///
    /// Expected:
    /// - One, "@yamada "; none; none.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task FindWord_ReplacesTheDefaultRule()
    {
        await using Scene scene = await Scene.StartAsync(
            new MentionFieldOptions<Person>
            {
                FindWord = static (text, caret) =>
                    text.StartsWith("to:", StringComparison.Ordinal) ? new TextSelection(0, text.Length)
                    : text.StartsWith('x') ? new TextSelection(0, 1)
                    : text.StartsWith('y') ? new TextSelection(0, 100)
                    : null,
            }
        );
        _ = scene.App.Keyboard.Type("to:ya");
        _ = scene.App.PumpAndSettle();
        int found = scene.App.Popups.Count;
        _ = scene.App.Keyboard.Press(Key.Enter);
        _ = scene.App.PumpAndSettle();
        string chosen = scene.Text.Peek();
        _ = scene.App.Keyboard.Press(Key.A, KeyModifiers.Control);
        _ = scene.App.Keyboard.Type("xyz");
        _ = scene.App.PumpAndSettle();
        int past = scene.App.Popups.Count;
        _ = scene.App.Keyboard.Press(Key.A, KeyModifiers.Control);
        _ = scene.App.Keyboard.Type("yz");
        _ = scene.App.PumpAndSettle();

        Assert.Equal((1, "@yamada "), (found, chosen));
        Assert.Equal((0, 0), (past, scene.App.Popups.Count));
    }

    /// <summary>
    /// Esc closes the list alone and keeps the text; Tab closes it and moves the focus on, choosing nothing.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A @ field of three people with no filter, with the focus.
    ///
    /// Steps:
    /// - Type "@y"; press Esc; read the popups and the text. Type "a"; press Tab; read the popups, the text, and the focus.
    ///
    /// Expected:
    /// - None, "@y"; none, "@ya", the box after the field.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task EscapeAndTab_CloseTheList_ChoosingNothing()
    {
        await using Scene scene = await Scene.StartAsync(new MentionFieldOptions<Person>());
        _ = scene.App.Keyboard.Type("@y");
        _ = scene.App.PumpAndSettle();
        _ = scene.App.Keyboard.Press(Key.Escape);
        _ = scene.App.PumpAndSettle();
        (int, string) escaped = (scene.App.Popups.Count, scene.Text.Peek());
        _ = scene.App.Keyboard.Type("a");
        _ = scene.App.PumpAndSettle();
        _ = scene.App.Keyboard.Press(Key.Tab);
        _ = scene.App.PumpAndSettle();

        Assert.Equal((0, "@y"), escaped);
        Assert.Equal((0, "@ya"), (scene.App.Popups.Count, scene.Text.Peek()));
        Assert.Equal(scene.After.Node, scene.App.Tree.MainWindow.Focus.Focused);
    }

    /// <summary>
    /// The function and the options check their arguments: null ones, and a height that is not positive.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - None.
    ///
    /// Steps:
    /// - Make options with null triggers and with a most height of 0.
    ///
    /// Expected:
    /// - ArgumentNullException and ArgumentOutOfRangeException.
    /// </remarks>
    [Fact]
    public void Options_CheckTheirValues()
    {
        _ = Assert.Throws<ArgumentNullException>(() => new MentionFieldOptions<int> { Triggers = null! });
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => new MentionFieldOptions<int> { MaxDropDownHeight = 0 });
    }

    // Types the text, then chooses the second candidate.
    private static void Choose(Scene scene, string typed)
    {
        _ = scene.App.Keyboard.Type(typed);
        _ = scene.App.PumpAndSettle();
        _ = scene.App.Keyboard.Press(Key.Down);
        _ = scene.App.Keyboard.Press(Key.Enter);
        _ = scene.App.PumpAndSettle();
    }

    private static Element Row(IReadOnlySignal<Person> p) => Box(Elements.Text(() => p.Get().Name)).Height(20);

    private sealed record Person(string Name, int Id);

    // A @ field 300 wide with the focus, and a focusable box after it.
    private sealed class Scene : IAsyncDisposable
    {
        private Scene(HeadlessApp app, Element after, Signal<string> text)
        {
            (App, After, Text) = (app, after, text);
            Field = App.FindByRole(SemanticsRole.ComboBox)[0];
        }

        public HeadlessApp App { get; }

        public Element Field { get; }

        public Element After { get; }

        public Signal<string> Text { get; }

        public static async Task<Scene> StartAsync(MentionFieldOptions<Person> options, string text = "")
        {
            Element after = default;
            Signal<string> signal = Signal.Create(text);
            HeadlessApp app = await HeadlessApp.StartAsync(
                () =>
                {
                    Element made = MentionField(signal, Signal.Create<IReadOnlyList<Person>>(People), Row, static p => "@" + p.Name, options)
                        .Width(300);
                    after = Box().Width(20).Height(20).Focusable();
                    return Column(made, after);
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
            var scene = new Scene(app, after, signal);
            Assert.True(app.Focus(scene.Field));
            _ = app.PumpAndSettle();
            _ = app.Keyboard.Press(Key.End);
            return scene;
        }

        // The left of the open list's frame, in the window.
        public float ListLeft() => App.Tree.Nodes.GetRef(App.Tree.Nodes.GetRef(App.Popups[^1].Node).FirstChild).Layout.Rect.X;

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
            App.Tree.MainWindow.Focus.Lose(Field.Node);
            _ = App.PumpAndSettle();
            await App.DisposeAsync();
        }
    }
}
