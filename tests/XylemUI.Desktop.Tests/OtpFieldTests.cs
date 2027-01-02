using System.Text;
using XylemUI.Primitives;
using XylemUI.Testing;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;

namespace XylemUI.Desktop.Tests;

// The one-time code field (row B9, design §13.1, "文字の入力の組", "OTP の欄", questions 51 to 54, 75, and 76) in a headless window:
// the slots and the calls of their function, the paste, typing over a full field, the focus's selection, the moves back, a press
// on a slot, OnComplete, Enter, the input method, the groups, and the accessibility. A focusable box comes before the field.
public sealed class OtpFieldTests
{
    /// <summary>
    /// The slots show the field's text, the caret's slot, and the fake caret of an empty active slot; a keystroke calls the slot's
    /// function again only for the slots whose state changed.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A field of 6 slots whose function counts its calls.
    ///
    /// Steps:
    /// - Read the slots made; focus the field and read the slots made again; type "1" and read them.
    ///
    /// Expected:
    /// - 6 slots, empty and not active; slot 0 again, active with the fake caret; slot 0 with "1" and slot 1 active with the fake
    ///   caret, and no other slot.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Slots_FollowTheText_AndOnlyTheChangedOnesAreMadeAgain()
    {
        await using Scene scene = await Scene.StartAsync(6, new OtpFieldOptions { Slot = Scene.Slot });
        OtpSlot[] made = [.. scene.Made];

        scene.Made.Clear();
        _ = scene.App.Focus(scene.Field());
        _ = scene.App.PumpAndSettle();
        OtpSlot[] focused = [.. scene.Made];
        scene.Made.Clear();
        _ = scene.App.Keyboard.Type("1");

        Assert.Equal([.. Enumerable.Range(0, 6).Select(i => new OtpSlot(i, null, false, false, null))], made);
        Assert.Equal([new OtpSlot(0, null, true, true, null)], focused);
        Assert.Equal([new OtpSlot(0, new Rune('1'), false, false, null), new OtpSlot(1, null, true, true, null)], scene.Made.OrderBy(s => s.Index));
    }

    /// <summary>
    /// A paste drops the characters that are not digits, then is cut to the length; Allow takes other characters.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A field of 6 digits, and a field of 4 that allows the ASCII upper-case letters.
    ///
    /// Steps:
    /// - Paste "123-4567" into the first; paste "ab-CDEF1" into the second; read the texts.
    ///
    /// Expected:
    /// - "123456"; "CDEF".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Paste_DropsThenCuts()
    {
        Signal<string> digits = Signal.Create(string.Empty);
        Signal<string> letters = Signal.Create(string.Empty);
        await using Scene scene = await Scene.StartAsync(() =>
            Column(
                OtpField(digits, 6, new OtpFieldOptions { Slot = Scene.Slot }),
                OtpField(letters, 4, new OtpFieldOptions { Slot = Scene.Slot, Allow = static rune => rune.Value is >= 'A' and <= 'Z' })
            )
        );

        _ = scene.App.Focus(scene.Field(0));
        Paste(scene, "123-4567");
        _ = scene.App.Focus(scene.Field(1));
        Paste(scene, "ab-CDEF1");

        Assert.Equal(("123456", "CDEF"), (digits.Get(), letters.Get()));
    }

    /// <summary>
    /// The focus coming selects from the last slot's place to the end; a caret that is not at the end selects the character after
    /// it, which typing replaces, moving on; at the end of a full field, the last character.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A field of 4 slots holding "12", and one holding "1234".
    ///
    /// Steps:
    /// - Focus the first; read the selection. Focus the second; read it. Press Home; read it. Type "9"; read the text and the
    ///   selection. Press End; read the selection; type "8"; read the text and the selection.
    ///
    /// Expected:
    /// - The caret at 2; 3 to 4; 0 to 1; "9234" and 1 to 2; 3 to 4; "9238" and 3 to 4.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Typing_OnAFullField_ReplacesTheSelectedCharacter()
    {
        Signal<string> half = Signal.Create("12");
        Signal<string> full = Signal.Create("1234");
        await using Scene scene = await Scene.StartAsync(() =>
            Column(OtpField(half, 4, new OtpFieldOptions { Slot = Scene.Slot }), OtpField(full, 4, new OtpFieldOptions { Slot = Scene.Slot }))
        );

        _ = scene.App.Focus(scene.Field(0));
        TextSelection halfFocused = scene.Selection(0);
        _ = scene.App.Focus(scene.Field(1));
        TextSelection fullFocused = scene.Selection(1);
        _ = scene.App.Keyboard.Press(Key.Home);
        TextSelection home = scene.Selection(1);
        _ = scene.App.Keyboard.Type("9");
        (string, TextSelection) typed = (full.Get(), scene.Selection(1));
        _ = scene.App.Keyboard.Press(Key.End);
        TextSelection end = scene.Selection(1);
        _ = scene.App.Keyboard.Type("8");

        Assert.Equal(TextSelection.Collapsed(2), halfFocused);
        Assert.Equal(new TextSelection(3, 4), fullFocused);
        Assert.Equal(new TextSelection(0, 1), home);
        Assert.Equal(("9234", new TextSelection(1, 2)), typed);
        Assert.Equal(new TextSelection(3, 4), end);
        Assert.Equal(("9238", new TextSelection(3, 4)), (full.Get(), scene.Selection(1)));
    }

    /// <summary>
    /// Left from a selected character selects the one before it, and Right the one after it; Backspace takes the selected character
    /// out and selects the one before it; at the end of a field that is not full, the caret stays, where typing adds.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A field of 4 slots holding "1234", focused (3 to 4 selected).
    ///
    /// Steps:
    /// - Press Left; read the selection. Press Right; read it. Press Left, Backspace; read the text and the selection. Press End and
    ///   Backspace; read the text and the selection.
    ///
    /// Expected:
    /// - 2 to 3; 3 to 4; "124" and 1 to 2; "12" and the caret at 2.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task MovesBack_SelectTheCharacterBefore()
    {
        Signal<string> text = Signal.Create("1234");
        await using Scene scene = await Scene.StartAsync(() => OtpField(text, 4, new OtpFieldOptions { Slot = Scene.Slot }));
        _ = scene.App.Focus(scene.Field());

        _ = scene.App.Keyboard.Press(Key.Left);
        TextSelection left = scene.Selection();
        _ = scene.App.Keyboard.Press(Key.Right);
        TextSelection right = scene.Selection();
        _ = scene.App.Keyboard.Press(Key.Left);
        _ = scene.App.Keyboard.Press(Key.Back);
        (string, TextSelection) deleted = (text.Get(), scene.Selection());
        _ = scene.App.Keyboard.Press(Key.End);
        _ = scene.App.Keyboard.Press(Key.Back);

        Assert.Equal(new TextSelection(2, 3), left);
        Assert.Equal(new TextSelection(3, 4), right);
        Assert.Equal(("124", new TextSelection(1, 2)), deleted);
        Assert.Equal(("12", TextSelection.Collapsed(2)), (text.Get(), scene.Selection()));
    }

    /// <summary>
    /// A press on a slot focuses the field and selects the slot's character; a press past the text puts the caret at its end.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A field of 6 slots holding "123", with no focus.
    ///
    /// Steps:
    /// - Press slot 1; read the focus and the selection. Press slot 5; read the selection.
    ///
    /// Expected:
    /// - The field focused and 1 to 2; the caret at 3.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task PressOnASlot_SelectsItsCharacter()
    {
        await using Scene scene = await Scene.StartAsync(() => OtpField(Signal.Create("123"), 6, new OtpFieldOptions { Slot = Scene.Slot }));

        scene.Press(1);
        (bool, TextSelection) first = (scene.App.Tree.MainWindow.Focus.Focused == scene.Field().Node, scene.Selection());
        scene.Press(5);

        Assert.Equal((true, new TextSelection(1, 2)), first);
        Assert.Equal(TextSelection.Collapsed(3), scene.Selection());
    }

    /// <summary>
    /// The user's edit that fills the last slot calls OnComplete with the text, once; the app's write does not, nor an edit of a full
    /// field. Enter goes to OnSubmit with the text.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A field of 4 slots that records OnComplete and OnSubmit.
    ///
    /// Steps:
    /// - Type "123", then "4"; type "5" (over the last character); write "" and then "6789" from the app; press Enter.
    ///
    /// Expected:
    /// - OnComplete with "1234" only; OnSubmit with "6789".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task OnComplete_IsTheUsersEditThatFillsTheField()
    {
        Signal<string> text = Signal.Create(string.Empty);
        var completed = new List<string>();
        var submitted = new List<string>();
        await using Scene scene = await Scene.StartAsync(() =>
            OtpField(
                text,
                4,
                new OtpFieldOptions
                {
                    Slot = Scene.Slot,
                    OnComplete = completed.Add,
                    OnSubmit = submitted.Add,
                }
            )
        );
        _ = scene.App.Focus(scene.Field());

        _ = scene.App.Keyboard.Type("123");
        int before = completed.Count;
        _ = scene.App.Keyboard.Type("4");
        _ = scene.App.Keyboard.Type("5");
        text.Set(string.Empty);
        _ = scene.App.PumpAndSettle();
        text.Set("6789");
        _ = scene.App.PumpAndSettle();
        _ = scene.App.Keyboard.Press(Key.Enter);

        Assert.Equal(0, before);
        Assert.Equal(["1234"], completed);
        Assert.Equal(["6789"], submitted);
    }

    /// <summary>
    /// The text being composed shows in the slots and passes the formatters at the commit.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A field of 4 slots, focused.
    ///
    /// Steps:
    /// - Compose "1a"; read the slots' characters and the text. Commit "1a"; read them.
    ///
    /// Expected:
    /// - "1", "a", none, none and ""; "1", none, none, none and "1".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task InputMethod_ShowsTheComposition_AndFormatsTheCommit()
    {
        Signal<string> text = Signal.Create(string.Empty);
        await using Scene scene = await Scene.StartAsync(4, new OtpFieldOptions { Slot = Scene.Slot }, text);
        _ = scene.App.Focus(scene.Field());

        _ = scene.App.Ime.Compose("1a", cursor: 2);
        string?[] composed = scene.Characters(4);
        string whileComposing = text.Get();
        _ = scene.App.Ime.Commit("1a");

        Assert.Equal(["1", "a", null, null], composed);
        Assert.Equal(string.Empty, whileComposing);
        Assert.Equal(["1", null, null, null], scene.Characters(4));
        Assert.Equal("1", text.Get());
    }

    /// <summary>
    /// The field is one edit whose value is the text without the separators, which are out of the accessibility tree with the slots;
    /// its description is the number of characters remaining, in the window locale's strings. The placeholder shows a character in
    /// each slot of an empty field.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A field of 6 slots in groups of 3 and 3, with a separator of text "-" and the placeholder "000000", holding "12", in "en"
    ///   and in "ja".
    ///
    /// Steps:
    /// - Read the edits found, the field's value and description, and the separator's node in the accessibility tree; type "3456"
    ///   and read the description. Read the description in "ja". Read the slots' placeholders of an empty field.
    ///
    /// Expected:
    /// - One edit, "12", "4 characters remaining", the separator drawn but not in the tree; "No characters remaining". "残り 4 文字（半角相当）". "0" in each slot.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Accessibility_IsOneEdit_DescribedByTheCharactersRemaining()
    {
        var options = new OtpFieldOptions
        {
            Slot = Scene.Slot,
            Groups = [3, 3],
            GroupSeparator = () => Elements.Text("-"),
            Placeholder = "000000",
        };
        string? ja;
        await using (Scene japanese = await Scene.StartAsync(6, options, Signal.Create("12"), CldrLocales.Ja))
        {
            ja = japanese.App.AccessibilityOf(japanese.Field()).Description;
        }

        string?[] placeholders;
        await using (Scene empty = await Scene.StartAsync(6, options))
        {
            placeholders = [.. empty.Made.OrderBy(s => s.Index).Select(s => s.Placeholder)];
        }

        await using Scene scene = await Scene.StartAsync(6, options, Signal.Create("12"));
        IReadOnlyList<Element> edits = scene.App.FindByRole(SemanticsRole.Edit);
        AccessibilityNodeInfo info = scene.App.AccessibilityOf(scene.Field());
        IReadOnlyList<Element> separators = scene.App.FindAll("-");
        Exception? read = Record.Exception(() => scene.App.AccessibilityOf(separators[0]));
        _ = scene.App.Focus(scene.Field());
        _ = scene.App.Keyboard.Press(Key.End);
        _ = scene.App.Keyboard.Type("3456");

        Assert.Equal((1, "12", "4 characters remaining", 1), (edits.Count, info.Value, info.Description, separators.Count));
        Assert.IsType<InvalidOperationException>(read);
        Assert.Equal("No characters remaining", scene.App.AccessibilityOf(scene.Field()).Description);
        Assert.Equal("残り 4 文字（半角相当）", ja);
        Assert.Equal(["0", "0", "0", "0", "0", "0"], placeholders);
    }

    /// <summary>
    /// The field's placeholder is the edit's placeholder to assistive technology as well as each empty slot's (design §13.1, "OTP
    /// の欄", PR #1507's question 9; input-otp's input.tsx lines 434 and 491 to 492).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An empty field of 6 slots with the placeholder "000000", and one with no placeholder.
    ///
    /// Steps:
    /// - Read the placeholder of each field's edit in the accessibility tree.
    ///
    /// Expected:
    /// - "000000", and none.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Placeholder_IsTheEditsPlaceholder()
    {
        string? none;
        await using (Scene plain = await Scene.StartAsync(6, new OtpFieldOptions { Slot = Scene.Slot }))
        {
            none = plain.App.Tree.PartAccessibilityOf(plain.Field().Node)?.Placeholder;
        }

        await using Scene scene = await Scene.StartAsync(6, new OtpFieldOptions { Slot = Scene.Slot, Placeholder = "000000" });

        Assert.Equal(("000000", (string?)null), (scene.App.Tree.PartAccessibilityOf(scene.Field().Node)?.Placeholder, none));
    }

    /// <summary>
    /// A field with no <see cref="OtpFieldOptions.Allow"/> tells the input method and the on-screen keyboard that it takes numbers,
    /// and one with it that it takes text (design §13.1, "OTP の欄", PR #1507's question 10; input-otp's input.tsx lines 23 and 432).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A field of 4 slots with no Allow, and one that allows the capital letters.
    ///
    /// Steps:
    /// - Read the kind of each field's text input client.
    ///
    /// Expected:
    /// - Number, and Text.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task InputKind_IsNumberWithoutAllow_AndTextWithIt()
    {
        TextInputKind digits;
        await using (Scene plain = await Scene.StartAsync(4, new OtpFieldOptions { Slot = Scene.Slot }))
        {
            digits = plain.App.Tree.TextInputClientOf(plain.Field().Node)!.Kind;
        }

        await using Scene scene = await Scene.StartAsync(
            4,
            new OtpFieldOptions { Slot = Scene.Slot, Allow = static rune => rune.Value is >= 'A' and <= 'Z' }
        );

        Assert.Equal((TextInputKind.Number, TextInputKind.Text), (digits, scene.App.Tree.TextInputClientOf(scene.Field().Node)!.Kind));
    }

    /// <summary>
    /// A length below 1 and groups that do not hold the length, or that have an empty group, are refused.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - None.
    ///
    /// Steps:
    /// - Make fields of length 0, of length 6 in groups of 3 and 2, and of length 3 in groups of 3 and 0.
    ///
    /// Expected:
    /// - ArgumentOutOfRangeException, ArgumentException, and ArgumentException.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Arguments_OutsideTheShapes_AreRefused()
    {
        var seen = new List<Exception?>();
        await using Scene scene = await Scene.StartAsync(() =>
        {
            var slot = new OtpFieldOptions { Slot = Scene.Slot };
            seen.Add(Record.Exception(() => OtpField(Signal.Create(string.Empty), 0, slot)));
            seen.Add(Record.Exception(() => OtpField(Signal.Create(string.Empty), 6, slot with { Groups = [3, 2] })));
            seen.Add(Record.Exception(() => OtpField(Signal.Create(string.Empty), 3, slot with { Groups = [3, 0] })));
            return Box();
        });

        Assert.Collection(
            seen,
            e => Assert.IsType<ArgumentOutOfRangeException>(e),
            e => Assert.IsType<ArgumentException>(e),
            e => Assert.IsType<ArgumentException>(e)
        );
    }

    private static void Paste(Scene scene, string text)
    {
        scene.App.Clipboard.Text = text;
        _ = scene.App.Keyboard.Press(Key.V, KeyModifiers.Control);
    }

    private sealed class Scene : IAsyncDisposable
    {
        [ThreadStatic]
        private static Scene? _current;

        private readonly Dictionary<int, Element> _slots = [];

        public HeadlessApp App { get; private set; } = null!;

        // The slots' states the slots' function was called with, in the order of the calls.
        public List<OtpSlot> Made { get; } = [];

        // A slot of 20 by 20 that records its state; the last element made for each slot.
        public static Element Slot(OtpSlot slot)
        {
            Scene scene = _current!;
            scene.Made.Add(slot);
            Element box = Box().Width(20).Height(20);
            scene._slots[slot.Index] = box;
            return box;
        }

        public static Task<Scene> StartAsync(int length, OtpFieldOptions options, Signal<string>? text = null, LocaleData? locale = null) =>
            StartAsync(() => OtpField(text ?? Signal.Create(string.Empty), length, options), locale);

        public static async Task<Scene> StartAsync(Func<Element> field, LocaleData? locale = null)
        {
            var scene = new Scene();
            _current = scene;
            scene.App = await HeadlessApp.StartAsync(
                () => Column(Box().Width(20).Height(20).Focusable(), field()),
                new HeadlessOptions
                {
                    SupportedLocales = [locale ?? CldrLocales.En],
                    Width = 900,
                    Height = 700,
                    CaretBlink = false,
                }
            );
            _ = scene.App.PumpAndSettle();
            return scene;
        }

        public Element Field(int index = 0) => App.FindByRole(SemanticsRole.Edit)[index];

        public TextSelection Selection(int index = 0) => App.Tree.TextInputClientOf(Field(index).Node)!.Selection;

        // The characters of the slots last made, in their order.
        public string?[] Characters(int length)
        {
            var characters = new string?[length];
            foreach (OtpSlot slot in Made)
            {
                characters[slot.Index] = slot.Char?.ToString();
            }

            return characters;
        }

        // Presses and releases the left button on a slot.
        public void Press(int index)
        {
            (int x, int y) = App.CenterOf(_slots[index]);
            App.Pointer.Move(x, y);
            App.Pointer.Down();
            App.Pointer.Up();
            _ = App.PumpAndSettle();
        }

        public ValueTask DisposeAsync()
        {
            if (_current == this)
            {
                _current = null;
            }

            _ = App.PumpAndSettle();
            return App.DisposeAsync();
        }
    }
}
