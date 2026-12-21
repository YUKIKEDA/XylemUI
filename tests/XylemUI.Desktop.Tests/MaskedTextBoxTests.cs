using System.Runtime.CompilerServices;
using XylemUI.Primitives;
using XylemUI.Testing;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;

namespace XylemUI.Desktop.Tests;

// The masked text box (row B9, design §13.1, "文字の入力の組", "MaskedTextBox", questions 41, 42, and 55 to 58, and 77) in a
// headless window: typing, Backspace, the paste, the input method, assistive technology's SetValue, the two values, the app's
// write, the locale's separators, the prompt, the problems, and the accessibility. A focusable box comes before the masked box and
// one after it, in a column that counts the Enter that reaches it.
public sealed class MaskedTextBoxTests
{
    private const string Date = "00/00/0000";

    /// <summary>
    /// Typing passes the mask: a character goes to the next edit position, a typed literal passes it, a character the position does
    /// not take is dropped and told; the raw text, the formatted text, and the value assistive technology reads follow.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A date box "00/00/0000" with a formatted signal and a rejection list.
    ///
    /// Steps:
    /// - Focus it; type "12", "x", "/", and "3"; read the raw text, the formatted text, the accessibility value, the leaf's text, and
    ///   the rejections.
    ///
    /// Expected:
    /// - "123", "12/3", "12/3", the leaf "12/3_/____" (the prompt after the text), and one DigitExpected at position 3, where the
    ///   "x" tried to go.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Typing_PassesTheMask_AndTheValuesFollow()
    {
        Signal<string> raw = Signal.Create(string.Empty);
        Signal<string> formatted = Signal.Create(string.Empty);
        var rejections = new List<MaskRejection>();
        await using Scene scene = await Scene.StartAsync(() =>
            MaskedTextBox(Date, raw, new MaskedTextBoxOptions { Formatted = formatted, OnRejected = rejections.Add })
        );

        _ = scene.App.Focus(scene.Field());
        _ = scene.App.Keyboard.Type("12x/3");

        Assert.Equal(("123", "12/3", "12/3"), (raw.Get(), formatted.Get(), scene.Value()));
        Assert.Equal("12/3_/____", scene.Shown());
        Assert.Equal([new MaskRejection(3, MaskRejectionReason.DigitExpected)], rejections);
    }

    /// <summary>
    /// Backspace after a literal moves the caret before it and leaves the text; the next Backspace takes the character out, and the
    /// characters after it move left.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A date box holding the raw text "1234".
    ///
    /// Steps:
    /// - Focus it, press End and Left twice (the caret after the "/"), press Backspace; read the raw text and the caret. Press
    ///   Backspace again; read the raw text, the formatted text, and the caret.
    ///
    /// Expected:
    /// - "1234" and 2; "134", "13/4", and 1.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Backspace_AfterALiteral_MovesTheCaretOnly()
    {
        Signal<string> raw = Signal.Create("1234");
        await using Scene scene = await Scene.StartAsync(() => MaskedTextBox(Date, raw));

        _ = scene.App.Focus(scene.Field());
        _ = scene.App.Keyboard.Press(Key.End);
        _ = scene.App.Keyboard.Press(Key.Left);
        _ = scene.App.Keyboard.Press(Key.Left);
        _ = scene.App.Keyboard.Press(Key.Back);
        (string, int) moved = (raw.Get(), scene.Caret());
        _ = scene.App.Keyboard.Press(Key.Back);

        Assert.Equal(("1234", 2), moved);
        Assert.Equal(("134", "13/4", 1), (raw.Get(), scene.Value(), scene.Caret()));
    }

    /// <summary>
    /// A paste passes one character at a time: the formatted and the bare number both fill the mask, and each character dropped is
    /// told on its own.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A phone box "000-0000-0000" with a rejection list.
    ///
    /// Steps:
    /// - Paste "090-1234-5678"; read the raw text. Select all and paste "09012345678"; read the raw and formatted text. Select all and
    ///   paste "0a9b"; read the raw text and the rejections.
    ///
    /// Expected:
    /// - "09012345678" both times and "090-1234-5678"; "09" with DigitExpected at 1 and at 2 (the "a" and the "b").
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Paste_PassesEachCharacter()
    {
        Signal<string> raw = Signal.Create(string.Empty);
        var rejections = new List<MaskRejection>();
        await using Scene scene = await Scene.StartAsync(() =>
            MaskedTextBox("000-0000-0000", raw, new MaskedTextBoxOptions { OnRejected = rejections.Add })
        );
        _ = scene.App.Focus(scene.Field());

        Paste(scene, "090-1234-5678");
        string formatted = raw.Get();
        _ = scene.App.Keyboard.Press(Key.A, KeyModifiers.Control);
        Paste(scene, "09012345678");
        (string, string?) bare = (raw.Get(), scene.Value());
        _ = scene.App.Keyboard.Press(Key.A, KeyModifiers.Control);
        Paste(scene, "0a9b");

        Assert.Equal("09012345678", formatted);
        Assert.Equal(("09012345678", "090-1234-5678"), bare);
        Assert.Equal("09", raw.Get());
        Assert.Equal([new MaskRejection(1, MaskRejectionReason.DigitExpected), new MaskRejection(2, MaskRejectionReason.DigitExpected)], rejections);
    }

    /// <summary>
    /// The text being composed is shown as the input method writes it and does not pass the mask; the commit passes it. SetValue
    /// from assistive technology passes it too.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A date box, focused.
    ///
    /// Steps:
    /// - Compose "1x2"; read the field's text and the raw text. Commit "1x2"; read them. SetValue "1231a2026" as assistive technology
    ///   does; read the raw text and the accessibility value.
    ///
    /// Expected:
    /// - "1x2" and ""; "12" and "12"; "12312026" and "12/31/2026".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task InputMethodAndSetValue_PassTheMaskAtTheCommit()
    {
        Signal<string> raw = Signal.Create(string.Empty);
        await using Scene scene = await Scene.StartAsync(() => MaskedTextBox(Date, raw));
        _ = scene.App.Focus(scene.Field());

        _ = scene.App.Ime.Compose("1x2", cursor: 3);
        (string, string) composing = (scene.Text(), raw.Get());
        _ = scene.App.Ime.Commit("1x2");
        (string, string) committed = (scene.Text(), raw.Get());
        Assert.True(scene.App.Tree.SetAccessibilityValueFromOutside(scene.Field().Node, "1231a2026"));
        _ = scene.App.PumpAndSettle();

        Assert.Equal(("1x2", string.Empty), composing);
        Assert.Equal(("12", "12"), committed);
        Assert.Equal(("12312026", "12/31/2026"), (raw.Get(), scene.Value()));
    }

    /// <summary>
    /// The app's raw text is placed in the edit positions in order; a character its position does not take is dropped without a
    /// call of <see cref="MaskedTextBoxOptions.OnRejected"/>, which tells of the user's input only, and the box writes the raw text
    /// it placed back. A space leaves a position empty (design §13.1, "MaskedTextBox", PR #1507's question 4).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A box "(999) 000-0000" with a formatted signal and a list of the rejections, empty.
    ///
    /// Steps:
    /// - Write "12a3456" to the raw text; read the raw text, the formatted text, and the rejections. Write "1 3"; read them.
    ///
    /// Expected:
    /// - "123456", "(123) 456", and no rejection; "1 3" and "(1 3", and still no rejection.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task AppWrite_IsPlacedInTheMask_AndWrittenBack()
    {
        Signal<string> raw = Signal.Create(string.Empty);
        Signal<string> formatted = Signal.Create(string.Empty);
        var rejections = new List<MaskRejection>();
        await using Scene scene = await Scene.StartAsync(() =>
            MaskedTextBox("(999) 000-0000", raw, new MaskedTextBoxOptions { Formatted = formatted, OnRejected = rejections.Add })
        );

        raw.Set("12a3456");
        _ = scene.App.PumpAndSettle();
        (string, string, int) dropped = (raw.Get(), formatted.Get(), rejections.Count);
        raw.Set("1 3");
        _ = scene.App.PumpAndSettle();

        Assert.Equal(("123456", "(123) 456", 0), dropped);
        Assert.Equal(("1 3", "(1 3", 0), (raw.Get(), formatted.Get(), rejections.Count));
    }

    /// <summary>
    /// The box only writes the formatted signal: a value the app writes to it changes neither the raw text nor the field's text,
    /// and the box's next edit writes it over (design §13.1, "MaskedTextBox", PR #1507's question 5).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A box "000-0000" with a formatted signal, holding the raw text "123", focused with the caret at the end.
    ///
    /// Steps:
    /// - Write "999-9999" to the formatted signal; read the raw text and the accessibility value. Type "4"; read the formatted text.
    ///
    /// Expected:
    /// - "123" and "123"; "123-4".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task FormattedWrite_IsNotRead()
    {
        Signal<string> raw = Signal.Create("123");
        Signal<string> formatted = Signal.Create(string.Empty);
        await using Scene scene = await Scene.StartAsync(() => MaskedTextBox("000-0000", raw, new MaskedTextBoxOptions { Formatted = formatted }));
        _ = scene.App.Focus(scene.Field());
        _ = scene.App.Keyboard.Press(Key.End);

        formatted.Set("999-9999");
        _ = scene.App.PumpAndSettle();
        (string, string?) kept = (raw.Get(), scene.Value());
        _ = scene.App.Keyboard.Type("4");

        Assert.Equal(("123", "123"), kept);
        Assert.Equal("123-4", formatted.Get());
    }

    /// <summary>
    /// The mask's separators are the window locale's, and the currency's symbol is the one of the options' code; a change of the
    /// locale places the raw text again in the new separators.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A box "$ 0.00 00/00 00:00" with the currency EUR, holding the raw text "123456789", under a locale signal of "en".
    ///
    /// Steps:
    /// - Read the accessibility value; set the locale to "de"; read it and the raw text.
    ///
    /// Expected:
    /// - "€ 1.23 45/67 89", then "€ 1,23 45.67 89" and the same raw text.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Separators_AreTheWindowLocales()
    {
        Signal<string> raw = Signal.Create("123456789");
        Signal<LocaleData> locale = Signal.Create(CldrLocales.En);
        await using Scene scene = await Scene.StartAsync(() =>
            Localization.Data.Provide(locale, () => MaskedTextBox("$ 0.00 00/00 00:00", raw, new MaskedTextBoxOptions { CurrencyCode = "EUR" }))
        );
        string? en = scene.Value();

        locale.Set(CldrLocales.De);
        _ = scene.App.PumpAndSettle();

        Assert.Equal("€ 1.23 45/67 89", en);
        Assert.Equal(("€ 1,23 45.67 89", "123456789"), (scene.Value(), raw.Get()));
    }

    /// <summary>
    /// The prompt is drawn after the text and is no part of it; it shows without the focus by default, and HidePromptOnLeave hides
    /// it while the field has none. The prompt character is the options'.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A box "00:00" holding "1", and a box "00:00" with HidePromptOnLeave and the prompt character "*" holding "1".
    ///
    /// Steps:
    /// - Read both leaves' texts with no focus; focus the second; read its leaf's text and its value.
    ///
    /// Expected:
    /// - "1_:__" and "1 :  "; "1*:**" and "1".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Prompt_IsAGhostText_HiddenOnLeaveWhenAsked()
    {
        await using Scene scene = await Scene.StartAsync(() =>
            Column(
                MaskedTextBox("00:00", Signal.Create("1")),
                MaskedTextBox("00:00", Signal.Create("1"), new MaskedTextBoxOptions { HidePromptOnLeave = true, PromptChar = '*' })
            )
        );
        (string, string) unfocused = (scene.Shown(0), scene.Shown(1));

        _ = scene.App.Focus(scene.Field(1));
        _ = scene.App.PumpAndSettle();

        Assert.Equal(("1_:__", "1 :  "), unfocused);
        Assert.Equal(("1*:**", "1"), (scene.Shown(1), scene.Value(1)));
    }

    /// <summary>
    /// Enter and the focus leaving a box with a required position empty make it invalid, and a form field shows the problem in the
    /// window locale's strings; an edit that completes the mask clears it. An empty box is no problem, unless it is required. Enter
    /// goes on to the ancestors.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A date box in a form field, and a required one in a form field after it.
    ///
    /// Steps:
    /// - In the first, press Enter while empty and read its states; type "12" and press Enter; read its states, its description, and
    ///   the Enter the column saw; type "312026"; read its states. Focus the second and press Tab; read its states and description.
    ///
    /// Expected:
    /// - No state; Invalid, "Enter every required character.", 2 Enters; none. Invalid and Required, "This field is required.".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Incomplete_OnEnterOrLeaving_IsTheFieldsProblem()
    {
        await using Scene scene = await Scene.StartAsync(() =>
            Column(
                Field(Elements.Text("Date"), () => MaskedTextBox(Date, Signal.Create(string.Empty))),
                Field(Elements.Text("Code"), () => MaskedTextBox(Date, Signal.Create(string.Empty), new MaskedTextBoxOptions { Required = true }))
            )
        );
        _ = scene.App.Focus(scene.Field());

        _ = scene.App.Keyboard.Press(Key.Enter);
        SemanticsStates empty = scene.States();
        _ = scene.App.Keyboard.Type("12");
        _ = scene.App.Keyboard.Press(Key.Enter);
        (SemanticsStates, string?, int) incomplete = (scene.States(), scene.Problem(), scene.Enters);
        _ = scene.App.Keyboard.Type("312026");
        SemanticsStates complete = scene.States();
        _ = scene.App.Focus(scene.Field(1));
        _ = scene.App.Keyboard.Press(Key.Tab);

        Assert.Equal(SemanticsStates.None, empty);
        Assert.Equal((SemanticsStates.Invalid, "Enter every required character.", 2), incomplete);
        Assert.Equal(SemanticsStates.None, complete);
        Assert.Equal((SemanticsStates.Invalid | SemanticsStates.Required, "This field is required."), (scene.States(1), scene.Problem(1)));
    }

    /// <summary>
    /// A box outside a form field marks itself invalid and shows no text; the problem is in the window locale's strings in Japanese.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A date box outside a form field, and one in a form field, under the locale "ja".
    ///
    /// Steps:
    /// - Type "1" in each and press Enter; read their states and descriptions.
    ///
    /// Expected:
    /// - Invalid and no description; Invalid and "必要な文字をすべて入力してください。".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Problem_OutsideAField_IsInvalidOnly()
    {
        await using Scene scene = await Scene.StartAsync(
            () =>
                Column(
                    MaskedTextBox(Date, Signal.Create(string.Empty)),
                    Field(Elements.Text("日付"), () => MaskedTextBox(Date, Signal.Create(string.Empty)))
                ),
            CldrLocales.Ja
        );

        foreach (int index in new[] { 0, 1 })
        {
            _ = scene.App.Focus(scene.Field(index));
            _ = scene.App.Keyboard.Type("1");
            _ = scene.App.Keyboard.Press(Key.Enter);
        }

        Assert.Equal((SemanticsStates.Invalid, null), (scene.States(0), scene.Problem(0)));
        Assert.Equal((SemanticsStates.Invalid, "必要な文字をすべて入力してください。"), (scene.States(1), scene.Problem(1)));
    }

    /// <summary>
    /// The box is an edit to assistive technology, required when its options say so, whose value is the formatted text without the
    /// prompt; a mask with no edit position, a prompt that is a control character, and a currency code that is not one are refused.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A required date box holding "12".
    ///
    /// Steps:
    /// - Read its role, states, and value. Make a box of the mask "--", options with the prompt "\n", and options with the currency
    ///   "eur".
    ///
    /// Expected:
    /// - Edit, Required, "12"; ArgumentException, ArgumentOutOfRangeException, and ArgumentException.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Accessibility_IsAnEditOfTheFormattedText()
    {
        Exception? noEdit = null;
        await using Scene scene = await Scene.StartAsync(() =>
        {
            noEdit = Record.Exception(() => MaskedTextBox("--", Signal.Create(string.Empty)));
            return MaskedTextBox(Date, Signal.Create("12"), new MaskedTextBoxOptions { Required = true });
        });

        AccessibilityNodeInfo info = scene.App.AccessibilityOf(scene.Field());

        Assert.Equal((SemanticsRole.Edit, SemanticsStates.Required, "12"), (info.Role, scene.States(), info.Value));
        Assert.IsType<ArgumentException>(noEdit);
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => new MaskedTextBoxOptions { PromptChar = '\n' });
        _ = Assert.Throws<ArgumentException>(() => new MaskedTextBoxOptions { CurrencyCode = "eur" });
    }

    private static void Paste(Scene scene, string text)
    {
        scene.App.Clipboard.Text = text;
        _ = scene.App.Keyboard.Press(Key.V, KeyModifiers.Control);
    }

    private sealed class Scene : IAsyncDisposable
    {
        private readonly StrongBox<int> _enters;

        private Scene(HeadlessApp app, StrongBox<int> enters) => (App, _enters) = (app, enters);

        public HeadlessApp App { get; }

        // The Enter keys that reached the column around the box.
        public int Enters => _enters.Value;

        public static async Task<Scene> StartAsync(Func<Element> box, LocaleData? locale = null)
        {
            var enters = new StrongBox<int>();
            HeadlessApp app = await HeadlessApp.StartAsync(
                () =>
                    Column(Box().Width(20).Height(20).Focusable(), box(), Box().Width(20).Height(20).Focusable())
                        .OnAction<TextActions.Submit>((in ActionEvent<TextActions.Submit> e) => enters.Value++),
                new HeadlessOptions
                {
                    SupportedLocales = [locale ?? CldrLocales.En],
                    Width = 900,
                    Height = 700,
                    CaretBlink = false,
                }
            );
            _ = app.PumpAndSettle();
            return new Scene(app, enters);
        }

        // The boxes' fields in the order of the tree.
        public Element Field(int index = 0) => App.FindByRole(SemanticsRole.Edit)[index];

        public string? Value(int index = 0) => App.AccessibilityOf(Field(index)).Value;

        public string? Problem(int index = 0) => App.AccessibilityOf(Field(index)).Description;

        public SemanticsStates States(int index = 0) =>
            App.AccessibilityOf(Field(index)).States & (SemanticsStates.Invalid | SemanticsStates.Required);

        public int Caret(int index = 0) => App.Tree.TextInputClientOf(Field(index).Node)!.Selection.Caret;

        // The field's text, the text being composed included.
        public string Text(int index = 0)
        {
            ITextInputClient client = App.Tree.TextInputClientOf(Field(index).Node)!;
            var chars = new char[client.Length];
            client.CopyText(0, chars);
            return new string(chars);
        }

        // The text the field's leaf draws: the text and the prompt after it.
        public string Shown(int index = 0)
        {
            NodeHandle edit = Field(index).Node;
            NodeHandle leaf = App.Tree.Nodes.GetRef(App.Tree.Nodes.GetRef(edit).FirstChild).FirstChild;
            return App.Tree.Nodes.GetRef(leaf).Text!.Text.ToString();
        }

        public ValueTask DisposeAsync()
        {
            _ = App.PumpAndSettle();
            return App.DisposeAsync();
        }
    }
}
