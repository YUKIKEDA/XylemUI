using System.Runtime.CompilerServices;
using XylemUI.Primitives;
using XylemUI.Testing;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;

namespace XylemUI.Desktop.Tests;

// The editable label (row B9, design §13.1, "文字の入力の組", "その場で編集できるラベル") in a headless window of the "en" locale:
// how the editing starts and ends, what it writes, where the focus goes, and its accessibility. A focusable box comes before the
// label and one after it; the column around them counts the Esc that reaches it.
public sealed class EditableLabelTests
{
    /// <summary>
    /// While the label is not being edited, assistive technology finds a button named by the text and no edit; while it is, an edit
    /// whose value is the text, and no button.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An editable label holding "pear".
    ///
    /// Steps:
    /// - Count the buttons named "pear" and the edits. Focus the button and press Enter; count the buttons and the edits, and read the
    ///   edit's value.
    ///
    /// Expected:
    /// - 1 and 0; 0 and 1, "pear".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Role_IsAButtonNamedByTheText_ThenAnEdit()
    {
        Signal<string> text = Signal.Create("pear");
        await using Scene scene = await Scene.StartAsync(() => EditableLabel(text));
        (int, int) viewing = scene.Count("pear");
        _ = scene.App.Focus(scene.Button("pear"));
        _ = scene.App.Keyboard.Press(Key.Enter);
        (int, int) editing = scene.Count("pear");

        Assert.Equal((1, 0), viewing);
        Assert.Equal((0, 1), editing);
        Assert.Equal("pear", scene.App.AccessibilityOf(scene.Field()).Value);
    }

    /// <summary>
    /// Enter, Space, F2, and a press of the left button each start the editing with the whole text selected and the focus in the
    /// field: a typed letter replaces the text.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An editable label holding "pear", for each way of starting.
    ///
    /// Steps:
    /// - Focus the button and press Enter, Space, or F2, or click the button; read whether the field has the focus; type "x"; read
    ///   the field's value.
    ///
    /// Expected:
    /// - Focused; "x".
    /// </remarks>
    /// <param name="start">The way of starting: "enter", "space", "f2", or "click".</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData("enter")]
    [InlineData("space")]
    [InlineData("f2")]
    [InlineData("click")]
    public async Task Start_SelectsTheWholeText_AndFocusesTheField(string start)
    {
        Signal<string> text = Signal.Create("pear");
        await using Scene scene = await Scene.StartAsync(() => EditableLabel(text));
        Element button = scene.Button("pear");
        _ = scene.App.Focus(button);
        switch (start)
        {
            case "enter":
                _ = scene.App.Keyboard.Press(Key.Enter);
                break;
            case "space":
                _ = scene.App.Keyboard.Press(Key.Space);
                break;
            case "f2":
                _ = scene.App.Keyboard.Press(Key.F2);
                break;
            default:
                scene.App.Pointer.Click(button);
                break;
        }

        _ = scene.App.PumpAndSettle();
        bool focused = scene.Focused(scene.Field());
        _ = scene.App.Keyboard.Type("x");
        _ = scene.App.PumpAndSettle();

        Assert.True(focused);
        Assert.Equal("x", scene.App.AccessibilityOf(scene.Field()).Value);
    }

    /// <summary>
    /// Enter writes the field's text and gives the focus back to the button, named by the new text; the text is not written while the
    /// user types.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An editable label holding "pear" being edited.
    ///
    /// Steps:
    /// - Type "plum"; read the text. Press Enter; read the text, the buttons named "plum", and whether that button has the focus.
    ///
    /// Expected:
    /// - "pear"; "plum", 1, focused.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Enter_WritesTheText_AndFocusesTheButton()
    {
        Signal<string> text = Signal.Create("pear");
        await using Scene scene = await Scene.StartAsync(() => EditableLabel(text));
        scene.Start("pear");
        _ = scene.App.Keyboard.Type("plum");
        string typing = text.Peek();
        _ = scene.App.Keyboard.Press(Key.Enter);
        _ = scene.App.PumpAndSettle();

        Assert.Equal("pear", typing);
        Assert.Equal("plum", text.Peek());
        Assert.True(scene.Focused(scene.Button("plum")));
    }

    /// <summary>
    /// Esc ends the editing without writing and gives the focus back to the button; the column never sees that Esc. While the label is
    /// not being edited, Esc goes on to the column.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An editable label holding "pear" being edited.
    ///
    /// Steps:
    /// - Type "plum" and press Esc; read the text, the Esc the column saw, and whether the button "pear" has the focus. Press Esc;
    ///   read the Esc the column saw.
    ///
    /// Expected:
    /// - "pear", 0, focused; 1.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Escape_EndsWithoutWriting_AndGoesOnWhileNotEditing()
    {
        Signal<string> text = Signal.Create("pear");
        await using Scene scene = await Scene.StartAsync(() => EditableLabel(text));
        scene.Start("pear");
        _ = scene.App.Keyboard.Type("plum");
        _ = scene.App.Keyboard.Press(Key.Escape);
        _ = scene.App.PumpAndSettle();
        (string, int, bool) cancelled = (text.Peek(), scene.Escapes, scene.Focused(scene.Button("pear")));
        _ = scene.App.Keyboard.Press(Key.Escape);

        Assert.Equal(("pear", 0, true), cancelled);
        Assert.Equal(1, scene.Escapes);
    }

    /// <summary>
    /// While text is being composed, Esc goes to the input method, and the editing goes on.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An editable label holding "pear" being edited.
    ///
    /// Steps:
    /// - Compose "と"; press Esc; read whether the field still shows with the focus, and the Esc the column saw.
    ///
    /// Expected:
    /// - Focused, 0.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Escape_WhileComposing_GoesToTheInputMethod()
    {
        Signal<string> text = Signal.Create("pear");
        await using Scene scene = await Scene.StartAsync(() => EditableLabel(text));
        scene.Start("pear");
        _ = scene.App.Ime.Compose("と", cursor: 1);
        _ = scene.App.Keyboard.Press(Key.Escape);
        _ = scene.App.PumpAndSettle();

        Assert.True(scene.Focused(scene.Field()));
        Assert.Equal(0, scene.Escapes);
    }

    /// <summary>
    /// The focus leaving the field writes its text at once and stays where it went.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An editable label holding "pear" being edited.
    ///
    /// Steps:
    /// - Type "plum" and press Tab; read the text, whether the box after the label has the focus, and the buttons named "plum".
    ///
    /// Expected:
    /// - "plum", focused, 1.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task FocusLeaving_WritesTheText_AndStaysWhereItWent()
    {
        Signal<string> text = Signal.Create("pear");
        await using Scene scene = await Scene.StartAsync(() => EditableLabel(text));
        scene.Start("pear");
        _ = scene.App.Keyboard.Type("plum");
        _ = scene.App.Keyboard.Press(Key.Tab);
        _ = scene.App.PumpAndSettle();

        Assert.Equal("plum", text.Peek());
        Assert.True(scene.Focused(scene.After));
        Assert.Single(scene.App.FindByRole(SemanticsRole.Button, "plum"));
    }

    /// <summary>
    /// The app's signal of the editing starts it, with the focus in the field holding the text, and ends it without writing; the
    /// label writes it back when the editing ends from the keys.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An editable label holding "pear" with IsEditing; the box before it has the focus.
    ///
    /// Steps:
    /// - Write true; read whether the field has the focus and its value. Type "plum"; write false; read the text and whether the
    ///   button "pear" has the focus. Write true; press Esc; read IsEditing.
    ///
    /// Expected:
    /// - Focused, "pear"; "pear", focused; false.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task IsEditing_StartsAndEnds_BothWays()
    {
        Signal<string> text = Signal.Create("pear");
        Signal<bool> editing = Signal.Create(false);
        await using Scene scene = await Scene.StartAsync(() => EditableLabel(text, new EditableLabelOptions { IsEditing = editing }));
        _ = scene.App.Focus(scene.Before);
        editing.Set(true);
        _ = scene.App.PumpAndSettle();
        (bool, string?) started = (scene.Focused(scene.Field()), scene.App.AccessibilityOf(scene.Field()).Value);
        _ = scene.App.Keyboard.Type("plum");
        editing.Set(false);
        _ = scene.App.PumpAndSettle();
        (string, bool) ended = (text.Peek(), scene.Focused(scene.Button("pear")));
        editing.Set(true);
        _ = scene.App.PumpAndSettle();
        _ = scene.App.Keyboard.Press(Key.Escape);

        Assert.Equal((true, "pear"), started);
        Assert.Equal(("pear", true), ended);
        Assert.False(editing.Peek());
    }

    /// <summary>
    /// The field takes the app's settings: its formatters cut what is typed, and its submit runs with the text Enter wrote.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An editable label holding "pear" whose field has MaxLength 3 and a submit that records its text, being edited.
    ///
    /// Steps:
    /// - Type "plums" and press Enter; read the text and the submits.
    ///
    /// Expected:
    /// - "plu"; one, with "plu".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Field_TakesTheAppsSettings_AndItsSubmitRunsAfterTheWrite()
    {
        Signal<string> text = Signal.Create("pear");
        var submits = new List<string>();
        var options = new EditableLabelOptions
        {
            Field = new TextFieldOptions { MaxLength = 3, OnSubmit = submits.Add },
        };
        await using Scene scene = await Scene.StartAsync(() => EditableLabel(text, options));
        scene.Start("pear");
        _ = scene.App.Keyboard.Type("plums");
        _ = scene.App.Keyboard.Press(Key.Enter);

        Assert.Equal("plu", text.Peek());
        Assert.Equal(["plu"], submits);
    }

    /// <summary>
    /// The look gets the button once, and what it returns is what shows while the label is not being edited.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An editable label holding "pear" with a Button look that counts its calls and puts the button in a box.
    ///
    /// Steps:
    /// - Read the calls and whether the box is hidden; start the editing; read whether the box is hidden.
    ///
    /// Expected:
    /// - 1 and shown; hidden.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Button_TheLookGetsTheButton()
    {
        int looks = 0;
        Element wrapper = default;
        Signal<string> text = Signal.Create("pear");
        await using Scene scene = await Scene.StartAsync(() =>
            EditableLabel(
                text,
                new EditableLabelOptions
                {
                    Button = button =>
                    {
                        looks++;
                        return wrapper = Box(button);
                    },
                }
            )
        );
        bool before = scene.App.Tree.Nodes.GetRef(wrapper.Node).Layout.Style.Hidden;
        scene.Start("pear");
        bool after = scene.App.Tree.Nodes.GetRef(wrapper.Node).Layout.Style.Hidden;

        Assert.Equal((1, false, true), (looks, before, after));
    }

    /// <summary>
    /// A field of many lines is refused.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - None.
    ///
    /// Steps:
    /// - Make an editable label whose field is of many lines.
    ///
    /// Expected:
    /// - ArgumentException.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Field_OfManyLines_IsRefused()
    {
        Exception? thrown = null;
        await using Scene scene = await Scene.StartAsync(() =>
        {
            thrown = Record.Exception(() =>
                EditableLabel(Signal.Create("pear"), new EditableLabelOptions { Field = new TextFieldOptions { Multiline = true } })
            );
            return Box();
        });

        _ = Assert.IsType<ArgumentException>(thrown);
    }

    // A headless window of 600 by 300 in the "en" locale holding a focusable box, the label, and a focusable box, in a column that
    // counts the Esc that reaches it.
    private sealed class Scene : IAsyncDisposable
    {
        private readonly StrongBox<int> _escapes;

        private Scene(HeadlessApp app, Element before, Element after, StrongBox<int> escapes) =>
            (App, Before, After, _escapes) = (app, before, after, escapes);

        public HeadlessApp App { get; }

        public Element Before { get; }

        public Element After { get; }

        public int Escapes => _escapes.Value;

        public static async Task<Scene> StartAsync(Func<Element> label)
        {
            Element before = default;
            Element after = default;
            var escapes = new StrongBox<int>();
            HeadlessApp app = await HeadlessApp.StartAsync(
                () =>
                {
                    before = Box().Width(20).Height(20).Focusable();
                    Element made = label();
                    after = Box().Width(20).Height(20).Focusable();
                    return Column(before, made, after)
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
                    SupportedLocales = [CldrLocales.En],
                    Width = 600,
                    Height = 300,
                    CaretBlink = false,
                }
            );
            _ = app.PumpAndSettle();
            return new Scene(app, before, after, escapes);
        }

        public Element Button(string name) => App.FindByRole(SemanticsRole.Button, name)[0];

        public Element Field() => App.FindByRole(SemanticsRole.Edit)[0];

        // The buttons of the name and the edits that assistive technology finds.
        public (int Buttons, int Edits) Count(string name)
        {
            _ = App.PumpAndSettle();
            return (App.FindByRole(SemanticsRole.Button, name).Count, App.FindByRole(SemanticsRole.Edit).Count);
        }

        // Focuses the button of the name and starts the editing with Enter.
        public void Start(string name)
        {
            _ = App.Focus(Button(name));
            _ = App.Keyboard.Press(Key.Enter);
            _ = App.PumpAndSettle();
        }

        public bool Focused(Element element) => App.Tree.MainWindow.Focus.Focused == element.Node;

        public ValueTask DisposeAsync()
        {
            _ = App.PumpAndSettle();
            return App.DisposeAsync();
        }
    }
}
