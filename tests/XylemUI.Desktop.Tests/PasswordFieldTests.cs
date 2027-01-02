using XylemUI.Primitives;
using XylemUI.Testing;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;

namespace XylemUI.Desktop.Tests;

// The password field (row B9, design §13.1, "文字の入力の組", "パスワードの欄") in a headless window of the "en" locale: when its
// button shows, what showing the text changes and keeps, Alt+F8, the policy, and its accessibility. A focusable box comes after the
// field.
public sealed class PasswordFieldTests
{
    /// <summary>
    /// The button shows only while the field has the focus and holds text the user started typing from empty during that focus;
    /// a text the app wrote, a focus that comes back, and an emptied field hide it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A password field holding "saved".
    ///
    /// Steps:
    /// - Focus the field; count the buttons. Type "x" (the text not empty before); count. Select all, Backspace, type "ab"; count.
    ///   Press Backspace twice; count. Type "c"; move the focus away and back; count. Type "d"; write "new" to the text from the
    ///   app; count.
    ///
    /// Expected:
    /// - 0, 0, 1, 0, 0, 0.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Button_ShowsOnlyAfterTypingFromEmpty()
    {
        Signal<string> text = Signal.Create("saved");
        await using Scene scene = await Scene.StartAsync(() => PasswordField(text));
        var seen = new List<int>();
        _ = scene.App.Focus(scene.Field());
        seen.Add(scene.Buttons());
        _ = scene.App.Keyboard.Type("x");
        seen.Add(scene.Buttons());
        _ = scene.App.Keyboard.Press(Key.A, KeyModifiers.Control);
        _ = scene.App.Keyboard.Press(Key.Back);
        _ = scene.App.Keyboard.Type("ab");
        seen.Add(scene.Buttons());
        _ = scene.App.Keyboard.Press(Key.Back);
        _ = scene.App.Keyboard.Press(Key.Back);
        seen.Add(scene.Buttons());
        _ = scene.App.Keyboard.Type("c");
        _ = scene.App.Focus(scene.After);
        _ = scene.App.Focus(scene.Field());
        seen.Add(scene.Buttons());
        _ = scene.App.Keyboard.Press(Key.A, KeyModifiers.Control);
        _ = scene.App.Keyboard.Press(Key.Back);
        _ = scene.App.Keyboard.Type("d");
        text.Set("new");
        _ = scene.App.PumpAndSettle();
        seen.Add(scene.Buttons());

        Assert.Equal([0, 0, 1, 0, 0, 0], seen);
    }

    /// <summary>
    /// A user's edit that leaves the text as it was does not make the app's next write count as the user's: that write hides the
    /// button.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An empty password field.
    ///
    /// Steps:
    /// - Focus the field and type "ab"; count the buttons. Select the "b" with Shift+Left and type "b"; count. Write "new" to the
    ///   text from the app; count.
    ///
    /// Expected:
    /// - 1, 1, 0.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Button_AnEditToTheSameText_LeavesTheAppsWriteTheApps()
    {
        Signal<string> text = Signal.Create(string.Empty);
        await using Scene scene = await Scene.StartAsync(() => PasswordField(text));
        var seen = new List<int>();
        _ = scene.App.Focus(scene.Field());
        _ = scene.App.Keyboard.Type("ab");
        seen.Add(scene.Buttons());
        _ = scene.App.Keyboard.Press(Key.Left, KeyModifiers.Shift);
        _ = scene.App.Keyboard.Type("b");
        seen.Add(scene.Buttons());
        text.Set("new");
        _ = scene.App.PumpAndSettle();
        seen.Add(scene.Buttons());

        Assert.Equal([1, 1, 0], seen);
    }

    /// <summary>
    /// The button shows the text and hides it again; shown, the text is not copied or cut and assistive technology reads no value;
    /// the button is a toggle named "Show password" whatever its state, takes no focus, and keeps the focus in the field. The text
    /// hides again when the focus leaves.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An empty password field; the clipboard holding "before".
    ///
    /// Steps:
    /// - Focus the field, type "pw"; read the shown text and the button's state; click the button; read the shown text, the focus,
    ///   the button's name and state, and the field's value; press Control+A; ask whether Copy and Cut can run; press Control+C,
    ///   Control+X; read the clipboard and the text.
    ///   Click the button; read the shown text. Click it again; press Tab; read the shown text; focus the field and type; read the
    ///   shown text.
    ///
    /// Expected:
    /// - "●●" and not checked; "pw", the field focused, "Show password" checked, no value; neither can run; "before" and "pw";
    ///   "●●"; "●●●" after the focus came back and the text hid.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Button_ShowsTheTextAsAPassword()
    {
        Signal<string> text = Signal.Create(string.Empty);
        await using Scene scene = await Scene.StartAsync(() => PasswordField(text));
        scene.App.Clipboard.Text = "before";
        _ = scene.App.Focus(scene.Field());
        _ = scene.App.Keyboard.Type("pw");
        (string, SemanticsStates) hidden = (scene.Shown(), scene.ButtonStates());
        scene.App.Pointer.Click(scene.Button());
        _ = scene.App.PumpAndSettle();
        AccessibilityNodeInfo button = scene.App.AccessibilityOf(scene.Button());
        (string, bool, string?, SemanticsStates, string?) shown = (
            scene.Shown(),
            scene.Focused(scene.Field()),
            button.Name,
            scene.ButtonStates(),
            scene.App.AccessibilityOf(scene.Field()).Value
        );
        _ = scene.App.Keyboard.Press(Key.A, KeyModifiers.Control);
        Element field = scene.Field();
        (bool, bool) can = (field.CanDispatch(new TextActions.Copy()), field.CanDispatch(new TextActions.Cut()));
        _ = scene.App.Keyboard.Press(Key.C, KeyModifiers.Control);
        _ = scene.App.Keyboard.Press(Key.X, KeyModifiers.Control);
        (string?, string) copied = (scene.App.Clipboard.Text, text.Get());
        scene.App.Pointer.Click(scene.Button());
        _ = scene.App.PumpAndSettle();
        string again = scene.Shown();
        scene.App.Pointer.Click(scene.Button());
        _ = scene.App.PumpAndSettle();
        _ = scene.App.Keyboard.Press(Key.Tab);
        _ = scene.App.Focus(scene.Field());
        _ = scene.App.Keyboard.Press(Key.End);
        _ = scene.App.Keyboard.Type("q");

        SemanticsStates toggle = SemanticsStates.Checkable;
        Assert.Equal(("●●", toggle), hidden);
        Assert.Equal(("pw", true, "Show password", toggle | SemanticsStates.Checked, null), shown);
        Assert.Equal((false, false), can);
        Assert.Equal(("before", "pw"), copied);
        Assert.Equal("●●", again);
        Assert.Equal("●●●", scene.Shown());
    }

    /// <summary>
    /// Alt+F8 presses the button while it shows; otherwise it goes on. The policy hides the button and Alt+F8 does nothing; its
    /// change while the text shows hides the text.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An empty password field.
    ///
    /// Steps:
    /// - Focus the field; press Alt+F8; read the shown text. Type "ab"; press Alt+F8; read it. Set the policy; read it and count
    ///   the buttons; press Alt+F8; read it. Clear the policy; count the buttons.
    ///
    /// Expected:
    /// - ""; "ab"; "●●" and 0; "●●"; 1.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task AltF8AndPolicy_ToggleAndForbid()
    {
        Signal<string> text = Signal.Create(string.Empty);
        await using Scene scene = await Scene.StartAsync(() => PasswordField(text));
        _ = scene.App.Focus(scene.Field());
        _ = scene.App.Keyboard.Press(Key.F8, KeyModifiers.Alt);
        string empty = scene.Shown();
        _ = scene.App.Keyboard.Type("ab");
        _ = scene.App.Keyboard.Press(Key.F8, KeyModifiers.Alt);
        string shown = scene.Shown();
        scene.App.SetPasswordRevealDisabled(true);
        _ = scene.App.PumpAndSettle();
        (string, int) forbidden = (scene.Shown(), scene.Buttons());
        _ = scene.App.Keyboard.Press(Key.F8, KeyModifiers.Alt);
        string pressed = scene.Shown();
        scene.App.SetPasswordRevealDisabled(false);
        _ = scene.App.PumpAndSettle();

        Assert.Equal((string.Empty, "ab"), (empty, shown));
        Assert.Equal(("●●", 0), forbidden);
        Assert.Equal("●●", pressed);
        Assert.Equal(1, scene.Buttons());
    }

    /// <summary>
    /// The options reach the field: the placeholder, the most characters, and Enter's submit; the look gets the button.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A password field with the placeholder "Password", MaxLength 3, an OnSubmit that records the text, and a RevealButton look
    ///   that counts its calls.
    ///
    /// Steps:
    /// - Read the field's placeholder and the look's calls; focus the field, type "abcd", press Enter.
    ///
    /// Expected:
    /// - "Password" and 1; the text "abc" submitted.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Options_ReachTheField()
    {
        string? submitted = null;
        int looks = 0;
        var options = new PasswordFieldOptions
        {
            Placeholder = "Password",
            MaxLength = 3,
            OnSubmit = t => submitted = t,
            RevealButton = button =>
            {
                looks++;
                return button;
            },
        };
        await using Scene scene = await Scene.StartAsync(() => PasswordField(Signal.Create(string.Empty), options));
        string? placeholder = scene.App.Tree.PartAccessibilityOf(scene.Field().Node)?.Placeholder;
        _ = scene.App.Focus(scene.Field());
        _ = scene.App.Keyboard.Type("abcd");
        _ = scene.App.Keyboard.Press(Key.Enter);

        Assert.Equal(("Password", 1), (placeholder, looks));
        Assert.Equal("abc", submitted);
    }

    private sealed class Scene : IAsyncDisposable
    {
        private Scene(HeadlessApp app, Element after) => (App, After) = (app, after);

        public HeadlessApp App { get; }

        public Element After { get; }

        public static async Task<Scene> StartAsync(Func<Element> field)
        {
            Element after = default;
            HeadlessApp app = await HeadlessApp.StartAsync(
                () =>
                {
                    Element made = field();
                    after = Box().Width(20).Height(20).Focusable();
                    return Column(made, after);
                },
                new HeadlessOptions
                {
                    SupportedLocales = [CldrLocales.En],
                    Width = 900,
                    Height = 700,
                }
            );
            _ = app.PumpAndSettle();
            return new Scene(app, after);
        }

        public Element Field() => App.FindByRole(SemanticsRole.Edit)[0];

        // The button that shows the text, which assistive technology finds while it shows.
        public int Buttons()
        {
            _ = App.PumpAndSettle();
            return App.FindByRole(SemanticsRole.Button, "Show password").Count;
        }

        public Element Button() => App.FindByRole(SemanticsRole.Button, "Show password")[0];

        public SemanticsStates ButtonStates() => App.AccessibilityOf(Button()).States & (SemanticsStates.Checkable | SemanticsStates.Checked);

        public bool Focused(Element element) => App.Tree.MainWindow.Focus.Focused == element.Node;

        // The text the field's leaf shows: the text or its bullets.
        public string Shown()
        {
            _ = App.PumpAndSettle();
            NodeHandle node = Field().Node;
            while (App.Tree.Nodes.GetRef(node).Text is null)
            {
                node = App.Tree.Nodes.GetRef(node).FirstChild;
            }

            TextLeaf leaf = App.Tree.Nodes.GetRef(node).Text!;
            return leaf.Length == 0 ? string.Empty : new string(leaf.Buffer!, 0, leaf.Length);
        }

        public ValueTask DisposeAsync()
        {
            _ = App.PumpAndSettle();
            return App.DisposeAsync();
        }
    }
}
