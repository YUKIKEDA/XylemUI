using XylemUI.Primitives;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;

namespace XylemUI.Desktop.Tests;

// The text field and the parts built on it when their window stops being active and is active again (Issue #1889, design §4.9 and §7,
// "The window's activation") in a headless app. A focusable box comes before the fields, so that Tab enters the first of them.
public sealed class TextFieldActivationTests
{
    /// <summary>
    /// A field whose window stops being active and is active again keeps its caret, or its selection, and typing goes on there; Tab
    /// into the field of one line selects all as before.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A field holding "abcdef", of one line or of several, after a focusable box that has the focus.
    ///
    /// Steps:
    /// - Tab; read the selection. Press Home and Right twice, and Shift+Right twice in the cases with a selection; make the window not
    ///   active, then active; read the selection; type "X".
    ///
    /// Expected:
    /// - Tab selects 0 to 6 in the field of one line, and leaves the caret at 6, the end of the text it was made with,
    ///   in the other. After the return, the caret at 2 or the
    ///   selection 2 to 4; the text "abXcdef" or "abXef".
    /// </remarks>
    /// <param name="multiline">Whether the field takes several lines.</param>
    /// <param name="extend">Whether two characters are selected.</param>
    /// <param name="written">The text after the character typed.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(false, false, "abXcdef")]
    [InlineData(false, true, "abXef")]
    [InlineData(true, false, "abXcdef")]
    [InlineData(true, true, "abXef")]
    public async Task Return_KeepsTheCaretAndTheSelection_AndTabStillSelectsAll(bool multiline, bool extend, string written)
    {
        var text = Signal.Create("abcdef");
        await using Scene scene = await Scene.StartAsync(() => TextField(text, new TextFieldOptions { Multiline = multiline }).Width(300));

        scene.Press(Key.Tab);
        TextSelection entered = scene.Selection;
        scene.Press(Key.Home);
        scene.Press(Key.Right);
        scene.Press(Key.Right);
        if (extend)
        {
            scene.Press(Key.Right, KeyModifiers.Shift);
            scene.Press(Key.Right, KeyModifiers.Shift);
        }

        scene.LeaveAndReturn();
        TextSelection returned = scene.Selection;
        scene.App.Keyboard.Type("X");

        Assert.Equal(new TextSelection(multiline ? 6 : 0, 6), entered);
        Assert.Equal(new TextSelection(2, extend ? 4 : 2), returned);
        Assert.Equal(written, text.Get());
    }

    /// <summary>
    /// The focus moved to another field while the window was not active enters that field when the window is active again; moved back
    /// to the field it left, it is the return of that field.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Three fields: "abcdef" and "second" of one line, and "third" of several; the first has the focus with the caret at 2.
    ///
    /// Steps:
    /// - Make the window not active; focus the second and then the first; make it active; read the selection. Do so again with the
    ///   second alone, then with the third alone.
    ///
    /// Expected:
    /// - The caret at 2 in the first; all of the second, 0 to 6; the caret at 5 in the third, the end of
    ///   the text it was made with, which entering does not change.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task FocusMovedWhileInactive_EntersTheOtherField()
    {
        Element first = default;
        Element second = default;
        Element third = default;
        await using Scene scene = await Scene.StartAsync(() =>
            Column(
                first = TextField(Signal.Create("abcdef")).Width(300),
                second = TextField(Signal.Create("second")).Width(300),
                third = TextField(Signal.Create("third"), new TextFieldOptions { Multiline = true }).Width(300)
            )
        );
        scene.Press(Key.Tab);
        scene.Press(Key.Home);
        scene.Press(Key.Right);
        scene.Press(Key.Right);

        scene.LeaveAndReturn(second, first);
        TextSelection back = scene.Selection;
        scene.LeaveAndReturn(second);
        TextSelection moved = scene.Selection;
        scene.LeaveAndReturn(third);

        Assert.Equal(TextSelection.Collapsed(2), back);
        Assert.Equal(new TextSelection(0, 6), moved);
        Assert.Equal(TextSelection.Collapsed(5), scene.Selection);
    }

    /// <summary>
    /// The parts built on the text field keep the caret, the selection, and the text when their window is active again.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A number box of 1234, an auto-complete field, a masked text box, a password field, a search field, an empty token
    ///   field, and a one-time code field of 4 digits, each after a focusable box that has the focus; each case has one of them.
    ///
    /// Steps:
    /// - Tab; read the selection. Type "abcd" in the token field. Press Home and Right; read the selection and the text; make the window not active, then active; read
    ///   them again.
    ///
    /// Expected:
    /// - The selection after the keys is not the one of entering, and it and the text are the same after the return.
    /// </remarks>
    /// <param name="part">The part.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData("number")]
    [InlineData("autoComplete")]
    [InlineData("masked")]
    [InlineData("password")]
    [InlineData("search")]
    [InlineData("token")]
    [InlineData("otp")]
    public async Task Return_InAPartOnTheField_KeepsTheSelection(string part)
    {
        await using Scene scene = await Scene.StartAsync(() => Make(part));

        scene.Press(Key.Tab);
        TextSelection entered = scene.Selection;
        if (part == "token")
        {
            scene.App.Keyboard.Type("abcd");
        }

        scene.Press(Key.Home);
        scene.Press(Key.Right);
        (TextSelection, string) left = (scene.Selection, scene.Text);
        scene.LeaveAndReturn();

        Assert.NotEqual(entered, left.Item1);
        Assert.Equal(left, (scene.Selection, scene.Text));
    }

    /// <summary>
    /// A field whose context menu is open when the window stops being active, which closes the menu, keeps its selection when the
    /// window is active again.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A field of "abcdef" with a context menu, focused, with the caret at 2.
    ///
    /// Steps:
    /// - Press Shift+F10 and settle; count the popups; make the window not active, then active; count them again and read the
    ///   selection.
    ///
    /// Expected:
    /// - One popup, then none, with the focus on the field and the caret at 2.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Return_AfterTheMenuClosedWithTheWindow_KeepsTheSelection()
    {
        await using Scene scene = await Scene.StartAsync(() =>
            TextField(Signal.Create("abcdef"), new TextFieldOptions { ContextMenu = static () => Box().Width(40).Height(20).Focusable() }).Width(300)
        );
        scene.Press(Key.Tab);
        NodeHandle field = scene.App.Tree.MainWindow.Focus.Focused;
        scene.Press(Key.Home);
        scene.Press(Key.Right);
        scene.Press(Key.Right);

        scene.Press(Key.F10, KeyModifiers.Shift);
        int opened = scene.App.Popups.Count;
        scene.LeaveAndReturn();

        Assert.Equal((1, 0), (opened, scene.App.Popups.Count));
        Assert.Equal(field, scene.App.Tree.MainWindow.Focus.Focused);
        Assert.Equal(TextSelection.Collapsed(2), scene.Selection);
    }

    /// <summary>
    /// The focus the context menu gives back keeps the text the input method committed and the caret: the field takes no write of the
    /// app then, as the signal holds none it has not read (PR #2123's review).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A field of "abcdef" bound to a text signal, with a context menu, focused, with the caret at 2.
    ///
    /// Steps:
    /// - Compose "にほ" and commit it; press Shift+F10 and count the popups; press Escape; read the signal, the field's text, and the
    ///   selection.
    ///
    /// Expected:
    /// - One popup, then none; "abにほcdef" in the signal and the field, with the caret at 4.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Return_FromTheContextMenu_KeepsTheCommittedTextAndTheCaret()
    {
        var text = Signal.Create("abcdef");
        await using Scene scene = await Scene.StartAsync(() =>
            TextField(text, new TextFieldOptions { ContextMenu = static () => Box().Width(40).Height(20).Focusable() }).Width(300)
        );
        scene.Press(Key.Tab);
        scene.Press(Key.Home);
        scene.Press(Key.Right);
        scene.Press(Key.Right);

        _ = scene.App.Ime.Compose("にほ", cursor: 2);
        _ = scene.App.Ime.Commit("にほ");
        scene.Press(Key.F10, KeyModifiers.Shift);
        int opened = scene.App.Popups.Count;
        scene.Press(Key.Escape);

        Assert.Equal((1, 0), (opened, scene.App.Popups.Count));
        Assert.Equal(("abにほcdef", "abにほcdef"), (text.Get(), scene.Text));
        Assert.Equal(TextSelection.Collapsed(4), scene.Selection);
    }

    private static Element Candidate(IReadOnlySignal<string> text) => Box(Elements.Text(() => text.Get())).Height(20);

    private static Element Make(string part)
    {
        Signal<IReadOnlyList<string>> items = Signal.Create<IReadOnlyList<string>>(["abcd", "bcde"]);
        return part switch
        {
            "number" => NumberBox(Signal.Create<double?>(1234)),
            "autoComplete" => AutoComplete(Signal.Create("abcd"), items, Candidate, static c => c),
            "masked" => MaskedTextBox("0000", Signal.Create("1234")),
            "password" => PasswordField(Signal.Create("abcd")),
            "search" => SearchField(Signal.Create("abcd")),
            "token" => TokenField(
                Signal.Create<IReadOnlyList<string>>([]),
                items,
                Candidate,
                static c => c,
                new TokenFieldOptions<string> { NameOf = static c => c }
            ),
            "otp" => OtpField(Signal.Create("1234"), 4, new OtpFieldOptions { Slot = static _ => Box().Width(20).Height(20) }),
            _ => throw new ArgumentOutOfRangeException(nameof(part)),
        };
    }

    /// <summary>
    /// Text the field the focus leaves writes to the next field's signal, as the focus moves, is taken and selected when the next
    /// field takes the focus, so that typing replaces it (design §4.9: a field of one line selects all when it takes the focus).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Two fields of one line, "first" and "second"; the first writes "written" to the second's signal when it loses the focus.
    ///
    /// Steps:
    /// - Tab twice; read the second's signal, its text, and its selection. Type "X".
    ///
    /// Expected:
    /// - "written", "written", all selected; then the signal is "X".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task WrittenAsTheFocusComes_IsKeptAndSelected()
    {
        var first = Signal.Create("first");
        var second = Signal.Create("second");
        await using Scene scene = await Scene.StartAsync(() =>
            Column(TextField(first).On(FocusEventKind.FocusOut, EventPhase.Bubble, (in FocusEvent _) => second.Set("written")), TextField(second))
        );

        scene.Press(Key.Tab);
        scene.Press(Key.Tab);
        (string Signal, string Field, TextSelection Selection) entered = (second.Get(), scene.Text, scene.Selection);
        _ = scene.App.Keyboard.Type("X");
        _ = scene.App.PumpAndSettle();

        Assert.Equal(("written", "written", new TextSelection(0, 7)), entered);
        Assert.Equal("X", second.Get());
    }

    private sealed class Scene(HeadlessApp app) : IAsyncDisposable
    {
        public HeadlessApp App => app;

        // The focused field's selection and text, as its client of the text input gives them.
        public TextSelection Selection => Client.Selection;

        public string Text
        {
            get
            {
                var chars = new char[Client.Length];
                Client.CopyText(0, chars);
                return new string(chars);
            }
        }

        private ITextInputClient Client => app.Tree.TextInputClientOf(app.Tree.MainWindow.Focus.Focused)!;

        public static async Task<Scene> StartAsync(Func<Element> content)
        {
            Element before = default;
            HeadlessApp app = await HeadlessApp.StartAsync(
                () => Column(before = Box().Width(20).Height(20).Focusable(), content()),
                new HeadlessOptions
                {
                    SupportedLocales = [CldrLocales.En],
                    Width = 400,
                    Height = 300,
                    CaretBlink = false,
                }
            );
            _ = app.PumpAndSettle();
            Assert.True(app.Focus(before));
            _ = app.PumpAndSettle();
            return new Scene(app);
        }

        public void Press(Key key, KeyModifiers modifiers = KeyModifiers.None)
        {
            _ = app.Keyboard.Press(key, modifiers);
            _ = app.PumpAndSettle();
        }

        // Makes the window not active, focuses the nodes in turn, and makes it active again.
        public void LeaveAndReturn(params Element[] focused)
        {
            app.SetActive(false);
            _ = app.PumpAndSettle();
            foreach (Element element in focused)
            {
                Assert.True(app.Focus(element));
            }

            app.SetActive(true);
            _ = app.PumpAndSettle();
        }

        public ValueTask DisposeAsync()
        {
            _ = app.PumpAndSettle();
            return app.DisposeAsync();
        }
    }
}
