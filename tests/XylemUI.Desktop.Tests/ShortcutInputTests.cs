using System.Text;
using XylemUI.Primitives;
using XylemUI.Testing;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;

namespace XylemUI.Desktop.Tests;

/// <summary>
/// The shortcut input (row B8, design §13.1, "ショートカットの入力").
/// </summary>
public sealed class ShortcutInputTests
{
    private const string Recording = "Recording. Press Esc three times to stop.";

    /// <summary>
    /// A recording keeps the keys by the table of the design: up to three steps, a key after them begins again, Esc changes nothing in
    /// a full field, and the three presses of Esc that end the recording are not kept.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A shortcut input holding <c>f5</c>, with the focus.
    ///
    /// Steps:
    /// - Press Enter, then the keys, one after another.
    ///
    /// Expected:
    /// - The field holds the steps of the result, and it records unless the last three keys are Esc.
    /// </remarks>
    /// <param name="keys">The keys pressed, as the text of a key binding.</param>
    /// <param name="result">The steps held after them.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData("", "")]
    [InlineData("ctrl-k", "ctrl-k")]
    [InlineData("ctrl-k ctrl-s", "ctrl-k ctrl-s")]
    [InlineData("tab alt-f4 alt-space", "tab alt-f4 alt-space")]
    [InlineData("escape escape a", "escape escape a")]
    [InlineData("x escape escape a", "a")]
    [InlineData("x y escape escape escape", "x y")]
    [InlineData("x y z escape escape escape", "x y z")]
    [InlineData("x y z escape escape a", "a")]
    [InlineData("x y z a", "a")]
    [InlineData("escape escape escape", "")]
    [InlineData("ctrl-k escape escape escape", "ctrl-k")]
    [InlineData("ctrl-k shift-escape escape", "ctrl-k shift-escape escape")]
    public async Task Record_Keys_KeepsTheStepsOfTheTable(string keys, string result)
    {
        await using Scene scene = await Scene.StartAsync("f5");
        string[] pressed = keys.Split(' ', StringSplitOptions.RemoveEmptyEntries);

        _ = scene.App.Keyboard.Press(Key.Enter);
        foreach (string key in pressed)
        {
            var step = Keystroke.Parse(key);
            Assert.True(scene.App.Keyboard.Press(step.Key, step.Modifiers));
        }

        Assert.Equal(result, scene.Held);
        Assert.Equal(pressed is not [.., "escape", "escape", "escape"], scene.IsRecording);
    }

    /// <summary>
    /// Esc, Shift, and three presses of Esc record Esc alone, with the keyboard only; a modifier key alone is shown while it is held and
    /// is not recorded.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An empty shortcut input with the focus, whose look keeps its view.
    ///
    /// Steps:
    /// - Press Enter; press Esc; hold and release Shift; press Esc three times. Press Enter; hold Control, then Alt with it, reading the
    ///   modifiers held; release Alt; press K; hold Shift with Control; release both.
    ///
    /// Expected:
    /// - <c>escape</c>, and the recording ended. Then Control; Control and Alt; Control; none after K; Control and Shift; none; and the
    ///   field holds <c>ctrl-k</c>.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Record_ModifierAlone_IsShownAndNotRecorded()
    {
        await using Scene scene = await Scene.StartAsync();
        HeadlessKeyboard keyboard = scene.App.Keyboard;

        _ = keyboard.Press(Key.Enter);
        _ = keyboard.Press(Key.Escape);
        _ = keyboard.Down(Key.LeftShift, KeyModifiers.Shift);
        _ = keyboard.Up(Key.LeftShift);
        _ = keyboard.Press(Key.Escape);
        _ = keyboard.Press(Key.Escape);
        _ = keyboard.Press(Key.Escape);
        Assert.Equal(("escape", false), (scene.Held, scene.IsRecording));

        var held = new List<KeyModifiers>();
        void Read() => held.Add(scene.View.HeldModifiers.Get());
        _ = keyboard.Press(Key.Enter);
        _ = keyboard.Down(Key.LeftCtrl, KeyModifiers.Control);
        Read();
        _ = keyboard.Down(Key.LeftAlt, KeyModifiers.Control | KeyModifiers.Alt);
        Read();
        _ = keyboard.Up(Key.LeftAlt, KeyModifiers.Control);
        Read();
        _ = keyboard.Press(Key.K, KeyModifiers.Control);
        Read();
        _ = keyboard.Down(Key.LeftShift, KeyModifiers.Control | KeyModifiers.Shift);
        Read();
        _ = keyboard.Up(Key.LeftShift, KeyModifiers.Control);
        _ = keyboard.Up(Key.LeftCtrl);
        Read();

        Assert.Equal(
            [
                KeyModifiers.Control,
                KeyModifiers.Control | KeyModifiers.Alt,
                KeyModifiers.Control,
                KeyModifiers.None,
                KeyModifiers.Control | KeyModifiers.Shift,
                KeyModifiers.None,
            ],
            held
        );
        Assert.Equal("ctrl-k", scene.Held);
    }

    /// <summary>
    /// A press on the field starts a recording; the button that stops it, the focus leaving, and the window becoming inactive end it and
    /// keep an Esc recorded, and each end calls the app once with the steps.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A shortcut input holding <c>f5</c> beside a focusable box, and a list of what <c>OnRecorded</c> gets.
    ///
    /// Steps:
    /// - Click the field; press A and Esc; click the stop button. Click the field; press B; focus the box. Click the field; press C;
    ///   make the window inactive and active again.
    ///
    /// Expected:
    /// - <c>a escape</c>, <c>b</c>, and <c>c</c>, each kept and given to the app once; the field does not record after any of them. The
    ///   press on the stop button does not start a recording again.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Record_ThreeOtherEnds_KeepTheSteps()
    {
        await using Scene scene = await Scene.StartAsync("f5");
        HeadlessApp app = scene.App;
        var held = new List<(string, bool)>();
        void Read() => held.Add((scene.Held, scene.IsRecording));

        scene.Click();
        _ = app.Keyboard.Press(Key.A);
        _ = app.Keyboard.Press(Key.Escape);
        _ = app.PumpAndSettle();
        app.Pointer.Click(scene.Button("Stop recording"));
        Read();
        scene.Click();
        _ = app.Keyboard.Press(Key.B);
        Assert.True(app.Focus(scene.Other));
        Read();
        scene.Click();
        _ = app.Keyboard.Press(Key.C);
        app.SetActive(false);
        Read();
        app.SetActive(true);
        Read();

        Assert.Equal([("a escape", false), ("b", false), ("c", false), ("c", false)], held);
        Assert.Equal(["a escape", "b", "c"], scene.Recorded);
    }

    /// <summary>
    /// Delete and the clear button empty the field while it does not record; with nothing to empty, Delete goes on to the ancestors.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A shortcut input holding <c>f5</c>, with the focus.
    ///
    /// Steps:
    /// - Press Delete twice. Set the value to <c>f6</c>; pump; click the clear button; pump. Press Enter and Delete.
    ///
    /// Expected:
    /// - Empty, the first Delete handled and the second not; empty, and no recording started by the click; then <c>delete</c> recorded.
    ///   The buttons show one at a time: the clear button while the field holds keys, the stop button while it records.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Clear_KeyAndButton_EmptyTheField()
    {
        await using Scene scene = await Scene.StartAsync("f5");
        HeadlessApp app = scene.App;

        Assert.Equal(["Clear shortcut"], scene.Buttons());
        Assert.True(app.Keyboard.Press(Key.Delete));
        Assert.Equal(string.Empty, scene.Held);
        Assert.False(app.Keyboard.Press(Key.Delete));
        _ = app.PumpAndSettle();
        Assert.Empty(scene.Buttons());

        scene.Value.Set([Keystroke.Parse("f6")]);
        _ = app.PumpAndSettle();
        app.Pointer.Click(scene.Button("Clear shortcut"));
        Assert.Equal((string.Empty, false), (scene.Held, scene.IsRecording));

        _ = app.Keyboard.Press(Key.Enter);
        _ = app.Keyboard.Press(Key.Delete);
        _ = app.PumpAndSettle();
        Assert.Equal("delete", scene.Held);
        Assert.Equal(["Stop recording"], scene.Buttons());
    }

    /// <summary>
    /// To assistive technology the field is an edit whose value is the keys as a menu shows them and whose description, while it
    /// records, says how to end it; the same words show below the field, which shows a hint while it is empty.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An empty shortcut input with no look, in a field labelled "Save", with the focus.
    ///
    /// Steps:
    /// - Pump, and read the field's accessibility and its text; press Enter, pump, and read; press Control+K and Control+S, pump, and
    ///   read; press Esc three times, pump, and read.
    ///
    /// Expected:
    /// - An edit named "Save": no value and no description, with the hint shown; no value, with the recording's words as the description
    ///   and shown; "Ctrl+K Ctrl+S" shown, with both; and the keys alone, with no popup.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Accessibility_WhileRecording_SaysTheKeysAndHowToEnd()
    {
        await using Scene scene = await Scene.StartAsync(look: false);
        HeadlessApp app = scene.App;
        var read = new List<(string Value, string Description)>();
        void Read(string shown)
        {
            _ = app.PumpAndSettle();
            AccessibilityNodeInfo info = app.AccessibilityOf(scene.Field);
            Assert.Equal((SemanticsRole.Edit, "Save"), (info.Role, info.Name));
            read.Add((info.Value ?? string.Empty, info.Description ?? string.Empty));
            _ = app.Find(shown);
        }

        Read("Press a shortcut");
        _ = app.Keyboard.Press(Key.Enter);
        Read(Recording);
        _ = app.Find("Press a shortcut");
        _ = app.Keyboard.Press(Key.K, KeyModifiers.Control);
        _ = app.Keyboard.Press(Key.S, KeyModifiers.Control);
        Read("Ctrl+K Ctrl+S");
        _ = app.Find(Recording);
        _ = app.Keyboard.Press(Key.Escape);
        _ = app.Keyboard.Press(Key.Escape);
        _ = app.Keyboard.Press(Key.Escape);
        Read("Ctrl+K Ctrl+S");
        Assert.Empty(app.Tree.MainWindow.Popups.Opened);

        Assert.Equal([(string.Empty, string.Empty), (string.Empty, Recording), ("Ctrl+K Ctrl+S", Recording), ("Ctrl+K Ctrl+S", string.Empty)], read);
    }

    /// <summary>
    /// The words below the field stay while it records when the field scrolls, and go with the field; a press on them is a press on what
    /// is under them.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A box of 300 by 100 that scrolls, holding an empty shortcut input with no look 40 below its top, and a focusable box of 300 by
    ///   300 under it. The field records.
    ///
    /// Steps:
    /// - Read how far the words are below the field; scroll by 20 and read it again; click the words.
    ///
    /// Expected:
    /// - The same distance, 4 below the field, both times, with the field 20 higher; after the click the box under the words has the
    ///   focus, and no words show.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Words_WhileTheFieldScrolls_StayBelowIt()
    {
        Element under = default;
        var scroll = new ScrollState();
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                Box(
                        Column(
                            Box().Height(40).FlexShrink(0),
                            ShortcutInput(Signal.Create<IReadOnlyList<Keystroke>>([])),
                            under = Box().Width(300).Height(300).FlexShrink(0).Focusable()
                        )
                    )
                    .Width(300)
                    .Height(100)
                    .Overflow(Overflow.Visible, Overflow.Scroll)
                    .ScrollState(scroll),
            new HeadlessOptions { Width = 300, Height = 100 }
        );
        _ = app.PumpAndSettle();
        Element field = Assert.Single(app.FindByRole(SemanticsRole.Edit));
        _ = app.Focus(field);
        _ = app.Keyboard.Press(Key.Enter);

        (float Top, float Gap) before = Read();
        scroll.ScrollTo(new System.Numerics.Vector2(0, 20));
        (float Top, float Gap) after = Read();
        app.Pointer.Click(app.Find(Recording));
        _ = app.PumpAndSettle();

        Assert.Equal((before.Top - 20, 4f, 4f), (after.Top, before.Gap, after.Gap));
        Assert.Equal(under.Node, app.Tree.MainWindow.Focus.Focused);
        Assert.Empty(app.Tree.MainWindow.Popups.Opened);

        (float Top, float Gap) Read()
        {
            _ = app.PumpAndSettle();
            Rect box = app.Frames.WindowBox(field.Node);
            Rect words = app.Frames.WindowBox(Assert.Single(app.Tree.MainWindow.Popups.Opened).Frame);
            return (box.Y, MathF.Round(words.Y - box.Y - box.Height, 3));
        }
    }

    /// <summary>
    /// A symbol is recorded as the character it types, so that the step is the same text in every layout, with Control too, with which
    /// Windows gives no character; a key that types none, a digit, and a key of the number pad are recorded as the key. Each step matches the key that made it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An empty shortcut input with the focus, that takes five steps.
    ///
    /// Steps:
    /// - Press Enter; send Shift+"/" typing "?", Control+"/" typing none but "/" without Control, a symbol's key typing none at all,
    ///   Shift+1 typing "!", the number pad's 1, and the repeat of it.
    ///
    /// Expected:
    /// - The character "?", the character "/" with Control, the key Oem8, the key D1 with Shift, and the key NumPad1,
    ///   once.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Record_Symbol_IsTheCharacterItTypes()
    {
        await using Scene scene = await Scene.StartAsync(max: 5);
        _ = scene.App.Keyboard.Press(Key.Enter);

        void Send(Key key, char character, KeyModifiers modifiers, bool repeat = false, char without = '\0')
        {
            static Rune Of(char typed) => typed == '\0' ? default : new Rune(typed);
            var input = new KeyInput(
                KeyEventKind.Down,
                key,
                PhysicalKey.None,
                Of(character),
                modifiers,
                repeat,
                TimeSpan.Zero,
                CharWithoutModifiers: Of(without)
            );
            _ = scene.App.Input.Handle(input);
            Assert.True(scene.Value.Peek()[^1].Matches(key, input.BindingChar, modifiers));
        }

        Send(Key.OemQuestion, '?', KeyModifiers.Shift);
        Send(Key.OemQuestion, '\0', KeyModifiers.Control, without: '/');
        Send(Key.Oem8, '\0', KeyModifiers.None);
        Send(Key.D1, '!', KeyModifiers.Shift);
        Send(Key.NumPad1, '1', KeyModifiers.None);
        Send(Key.NumPad1, '1', KeyModifiers.None, repeat: true);

        Assert.Equal(
            [
                new Keystroke(new Rune('?')),
                new Keystroke(new Rune('/'), KeyModifiers.Control),
                new Keystroke(Key.Oem8),
                new Keystroke(Key.D1, KeyModifiers.Shift),
                new Keystroke(Key.NumPad1),
            ],
            scene.Value.Peek()
        );
    }

    /// <summary>
    /// Whatever key is pressed, what the field records is a text a keymap reads back as the same step, and matches the press; a key that
    /// has no such text is not recorded.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An empty shortcut input with the focus, that takes one step, so that each key replaces the one before.
    ///
    /// Steps:
    /// - Press Enter. For each value of <see cref="Key"/> but Escape and the modifiers, with no modifier, Shift, and Control with Alt:
    ///   send its down typing nothing, then, for the symbols' keys and a key without a name, typing "@", "é", "a", and a no-break space.
    ///
    /// Expected:
    /// - Each press but those of no key that type nothing, or the space, is the one step held: it matches the press, and
    ///   <c>Keystroke.Parse</c> of its text is equal to it. The others leave what was held.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Record_EveryKey_ReadsBackFromItsText()
    {
        await using Scene scene = await Scene.StartAsync(max: 1);
        _ = scene.App.Keyboard.Press(Key.Enter);
        var wrong = new List<string>();
        var ignored = new HashSet<(Key, char)>();
        int sent = 0;
        foreach (Key key in Enum.GetValues<Key>())
        {
            if (key is Key.Escape or (>= Key.LeftShift and <= Key.RightAlt) or Key.LWin or Key.RWin)
            {
                continue;
            }

            string typed = key is Key.None or (>= Key.OemSemicolon and <= Key.OemBackslash) ? "\0@éa\u00A0" : "\0";
            foreach (KeyModifiers modifiers in (KeyModifiers[])[KeyModifiers.None, KeyModifiers.Shift, KeyModifiers.Control | KeyModifiers.Alt])
            {
                foreach (char character in typed)
                {
                    Rune rune = character == '\0' ? default : new Rune(character);
                    var input = new KeyInput(
                        KeyEventKind.Down,
                        key,
                        PhysicalKey.None,
                        rune,
                        modifiers,
                        IsRepeat: false,
                        TimeSpan.Zero,
                        CharWithoutModifiers: rune
                    );
                    IReadOnlyList<Keystroke> before = scene.Value.Peek();
                    _ = scene.App.Input.Handle(input);
                    sent++;
                    IReadOnlyList<Keystroke> after = scene.Value.Peek();
                    if (ReferenceEquals(before, after))
                    {
                        _ = ignored.Add((key, character));
                        continue;
                    }

                    Keystroke step = Assert.Single(after);
                    if (!step.Matches(key, input.BindingChar, modifiers) || !Keystroke.TryParse(step.ToString(), out Keystroke read) || read != step)
                    {
                        wrong.Add($"{modifiers} {key} '{character}': {step}");
                    }
                }
            }
        }

        Assert.Empty(wrong);
        Assert.Equal([(Key.None, '\0'), (Key.None, 'a'), (Key.None, '\u00A0')], ignored.Order());
        Assert.True(sent > 400, $"{sent} presses sent.");
    }

    // A shortcut input beside a focusable box, in a headless window.
    private sealed class Scene : IAsyncDisposable
    {
        public required HeadlessApp App { get; init; }

        public required Signal<IReadOnlyList<Keystroke>> Value { get; init; }

        public required List<string> Recorded { get; init; }

        public Element Field { get; private set; }

        public Element Other { get; private set; }

        public ShortcutInputView View { get; private set; } = null!;

        public string Held => Text(Value.Peek());

        public bool IsRecording => View.IsRecording.Get();

        public static async Task<Scene> StartAsync(string held = "", bool look = true, int max = 3)
        {
            Signal<IReadOnlyList<Keystroke>> value = Signal.Create<IReadOnlyList<Keystroke>>([
                .. held.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(step => Keystroke.Parse(step)),
            ]);
            var recorded = new List<string>();
            Element other = default;
            ShortcutInputView? view = null;
            HeadlessApp app = await HeadlessApp.StartAsync(
                () =>
                {
                    var options = new ShortcutInputOptions
                    {
                        MaxKeystrokes = max,
                        OnRecorded = steps => recorded.Add(Text(steps)),
                        Look = look
                            ? made =>
                            {
                                view = made;
                                return Box().Width(100).Height(20);
                            }
                            : null,
                    };
                    Element field = Primitive.Field(Elements.Text("Save"), () => ShortcutInput(value, options));
                    other = Box().Width(20).Height(20).Focusable();
                    return Row(field, other);
                },
                new HeadlessOptions { Width = 600, Height = 100 }
            );
            _ = app.PumpAndSettle();
            Element field = Assert.Single(app.FindByRole(SemanticsRole.Edit));
            Assert.True(app.Focus(field));
            return new Scene
            {
                App = app,
                Value = value,
                Recorded = recorded,
                Field = field,
                Other = other,
                View = view!,
            };
        }

        public void Click()
        {
            _ = App.PumpAndSettle();
            App.Pointer.Click(Field);
        }

        public Element Button(string name) => Assert.Single(App.FindByRole(SemanticsRole.Button, name));

        public string?[] Buttons() => [.. App.FindByRole(SemanticsRole.Button).Select(button => App.AccessibilityOf(button).Name)];

        public async ValueTask DisposeAsync()
        {
            _ = App.PumpAndSettle();
            await App.DisposeAsync();
        }

        private static string Text(IReadOnlyList<Keystroke> steps) => string.Join(' ', steps);
    }
}
