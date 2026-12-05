using XylemUI.Testing;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;

namespace XylemUI.Primitives.Tests;

// What a menu or a tooltip shows for the keys (design §7, "キーの表示"): the names of the primitives' strings, the modifiers in
// WinUI's order, and the characters of the keys that have no name, from the headless app's US layout.
public sealed class KeyDisplayExtensionsTests
{
    /// <summary>
    /// A step is written with the modifiers in the order Ctrl, Alt, Win, Shift, each followed by <c>+</c>, then the key: each
    /// named key with its name from the English strings, letters, digits, and the function keys as printed, and a step written
    /// as a character as that character.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The strings of a headless window in English, read in its root function.
    ///
    /// Steps:
    /// - Write each step: all four modifiers, and Win with Shift, both parsed from another order, so that a writer that puts
    ///   Shift before Win fails; each modifier alone; each of the 16 keys with a name; letters, digits, and function keys of one and
    ///   two digits, the first and the last; two steps written as characters.
    ///
    /// Expected:
    /// - The texts below: Flutter's English for the names it has (Esc, Space, Backspace, Del, Insert, Home, End, PgUp, PgDown, Ctrl,
    ///   Alt, Win, Shift), WinUI's for the others (Enter, Tab, Left, Right, Up, Down, Application).
    /// </remarks>
    /// <param name="text">The step's text form.</param>
    /// <param name="display">What a menu shows.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData("win-shift-alt-ctrl-p", "Ctrl+Alt+Win+Shift+P")]
    [InlineData("shift-win-p", "Win+Shift+P")]
    [InlineData("ctrl-s", "Ctrl+S")]
    [InlineData("alt-a", "Alt+A")]
    [InlineData("win-z", "Win+Z")]
    [InlineData("shift-f5", "Shift+F5")]
    [InlineData("escape", "Esc")]
    [InlineData("space", "Space")]
    [InlineData("backspace", "Backspace")]
    [InlineData("delete", "Del")]
    [InlineData("insert", "Insert")]
    [InlineData("home", "Home")]
    [InlineData("end", "End")]
    [InlineData("ctrl-pageup", "Ctrl+PgUp")]
    [InlineData("pagedown", "PgDown")]
    [InlineData("alt-enter", "Alt+Enter")]
    [InlineData("tab", "Tab")]
    [InlineData("left", "Left")]
    [InlineData("right", "Right")]
    [InlineData("up", "Up")]
    [InlineData("down", "Down")]
    [InlineData("menu", "Application")]
    [InlineData("ctrl-0", "Ctrl+0")]
    [InlineData("9", "9")]
    [InlineData("f1", "F1")]
    [InlineData("f9", "F9")]
    [InlineData("f10", "F10")]
    [InlineData("ctrl-f12", "Ctrl+F12")]
    [InlineData("f13", "F13")]
    [InlineData("f24", "F24")]
    [InlineData("ctrl-?", "Ctrl+?")]
    [InlineData("ctrl--", "Ctrl+-")]
    public async Task ToDisplayString_WritesTheStepInTheStringsNames(string text, string display)
    {
        PrimitiveStrings strings = await EnglishStrings();

        Assert.Equal(display, Keystroke.Parse(text).ToDisplayString(strings));
    }

    /// <summary>
    /// The keys of a row pressed one after another are each written as a step, with a space between them.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A headless window; the rows <c>ctrl-k ctrl-s</c> and <c>f2</c> bound in its keymap.
    ///
    /// Steps:
    /// - Write both rows with the window's strings.
    ///
    /// Expected:
    /// - "Ctrl+K Ctrl+S" and "F2".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ToDisplayString_OfARow_JoinsItsStepsWithASpace()
    {
        PrimitiveStrings strings = null!;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
        {
            strings = PrimitiveStrings.Use().Get();
            return Box();
        });

        KeyBinding two = app.Keymap.Bind("ctrl-k ctrl-s", new Ping());
        KeyBinding one = app.Keymap.Bind("f2", new Ping());

        Assert.Equal(("Ctrl+K Ctrl+S", "F2"), (two.ToDisplayString(strings), one.ToDisplayString(strings)));
    }

    /// <summary>
    /// A key with no name is written as the character it types in the keyboard layout the app gives (the headless app's US
    /// layout), and a key that types none keeps its English name (design §7, "名前の無いキー").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A headless app alive, which gives the US layout's characters.
    ///
    /// Steps:
    /// - Write steps of <see cref="Key.OemComma"/> with Ctrl, <see cref="Key.OemQuotes"/>, <see cref="Key.OemOpenBrackets"/>, and
    ///   <see cref="Key.VolumeMute"/>.
    ///
    /// Expected:
    /// - "Ctrl+,", "'", "[", and "VolumeMute".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ToDisplayString_OfAKeyWithNoName_IsTheCharacterItTypes()
    {
        PrimitiveStrings strings = null!;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
        {
            strings = PrimitiveStrings.Use().Get();
            return Box();
        });

        Assert.Equal(
            ["Ctrl+,", "'", "[", "VolumeMute"],
            new[]
            {
                new Keystroke(Key.OemComma, KeyModifiers.Control).ToDisplayString(strings),
                new Keystroke(Key.OemQuotes).ToDisplayString(strings),
                new Keystroke(Key.OemOpenBrackets).ToDisplayString(strings),
                new Keystroke(Key.VolumeMute).ToDisplayString(strings),
            }
        );
    }

    /// <summary>
    /// The number pad's digits and operators are named keys (design §7, "名前"): each is written with its name from the English
    /// strings, Flutter's "Num" names, and not as the character it types, which is the same as the top row's. The number pad's
    /// separator has no name (design §7, "名前の無いキー") and types no character in the US layout, so it keeps its English name.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A headless app alive, which gives the US layout's characters.
    ///
    /// Steps:
    /// - Write a step of each of the ten digits and five operators of the number pad, of <see cref="Key.NumPad1"/> with Ctrl, and
    ///   of <see cref="Key.Separator"/>.
    ///
    /// Expected:
    /// - "Num 0" to "Num 9", "Num +", "Num -", "Num *", "Num /", "Num .", "Ctrl+Num 1", and "Separator".
    /// </remarks>
    /// <param name="key">The key.</param>
    /// <param name="modifiers">The modifiers held with it.</param>
    /// <param name="display">What a menu shows.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(Key.NumPad0, KeyModifiers.None, "Num 0")]
    [InlineData(Key.NumPad1, KeyModifiers.None, "Num 1")]
    [InlineData(Key.NumPad2, KeyModifiers.None, "Num 2")]
    [InlineData(Key.NumPad3, KeyModifiers.None, "Num 3")]
    [InlineData(Key.NumPad4, KeyModifiers.None, "Num 4")]
    [InlineData(Key.NumPad5, KeyModifiers.None, "Num 5")]
    [InlineData(Key.NumPad6, KeyModifiers.None, "Num 6")]
    [InlineData(Key.NumPad7, KeyModifiers.None, "Num 7")]
    [InlineData(Key.NumPad8, KeyModifiers.None, "Num 8")]
    [InlineData(Key.NumPad9, KeyModifiers.None, "Num 9")]
    [InlineData(Key.Add, KeyModifiers.None, "Num +")]
    [InlineData(Key.Subtract, KeyModifiers.None, "Num -")]
    [InlineData(Key.Multiply, KeyModifiers.None, "Num *")]
    [InlineData(Key.Divide, KeyModifiers.None, "Num /")]
    [InlineData(Key.Decimal, KeyModifiers.None, "Num .")]
    [InlineData(Key.NumPad1, KeyModifiers.Control, "Ctrl+Num 1")]
    [InlineData(Key.Separator, KeyModifiers.None, "Separator")]
    public async Task ToDisplayString_OfANumberPadKey_IsItsName(Key key, KeyModifiers modifiers, string display)
    {
        PrimitiveStrings strings = null!;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
        {
            strings = PrimitiveStrings.Use().Get();
            return Box();
        });

        Assert.Equal(display, new Keystroke(key, modifiers).ToDisplayString(strings));
    }

    /// <summary>
    /// A key with no name that types no character keeps its English name (design §7, "名前の無いキー"): a modifier key itself taken
    /// as the key of a step, the default step's <see cref="Key.None"/>, and a value that is no key, which is written as its number.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A headless app alive, which gives the US layout's characters (none for these keys).
    ///
    /// Steps:
    /// - Write steps of <see cref="Key.LeftShift"/>, <see cref="Key.LeftCtrl"/> with Shift, <see cref="Key.LWin"/>, the default
    ///   <see cref="Keystroke"/>, and the key 999.
    ///
    /// Expected:
    /// - "LeftShift", "Shift+LeftCtrl", "LWin", "None", and "999".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ToDisplayString_OfAModifierKeyOrNoKey_KeepsItsEnglishName()
    {
        PrimitiveStrings strings = null!;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
        {
            strings = PrimitiveStrings.Use().Get();
            return Box();
        });

        Assert.Equal(
            ["LeftShift", "Shift+LeftCtrl", "LWin", "None", "999"],
            new[]
            {
                new Keystroke(Key.LeftShift).ToDisplayString(strings),
                new Keystroke(Key.LeftCtrl, KeyModifiers.Shift).ToDisplayString(strings),
                new Keystroke(Key.LWin).ToDisplayString(strings),
                default(Keystroke).ToDisplayString(strings),
                new Keystroke((Key)999).ToDisplayString(strings),
            }
        );
    }

    /// <summary>
    /// With no host or headless app that gives the characters, a key with no name keeps its English name.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The strings of a headless window that was disposed, so that nothing gives the characters.
    ///
    /// Steps:
    /// - Write a step of <see cref="Key.OemComma"/>.
    ///
    /// Expected:
    /// - "OemComma".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ToDisplayString_WithNoSourceOfCharacters_KeepsTheKeysName()
    {
        PrimitiveStrings strings = await EnglishStrings();

        Assert.Equal("OemComma", new Keystroke(Key.OemComma).ToDisplayString(strings));
    }

    /// <summary>
    /// Strings that override names (design §4.11, "差し替え") change the names the keys are written with: the modifiers' and the
    /// keys'.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Strings derived from the primitives' that name Ctrl "Strg" and Enter "Eingabe", made from a headless window's tables.
    ///
    /// Steps:
    /// - Write <c>ctrl-enter</c> and <c>ctrl-s</c>.
    ///
    /// Expected:
    /// - "Strg+Eingabe" and "Strg+S".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ToDisplayString_WithStringsThatOverrideNames_TakesTheirNames()
    {
        LocaleData tables = null!;
        await using (
            HeadlessApp app = await HeadlessApp.StartAsync(() =>
            {
                tables = Localization.Data.Use().Get();
                return Box();
            })
        ) { }

        var strings = new Renamed(tables);

        Assert.Equal(
            ("Strg+Eingabe", "Strg+S"),
            (Keystroke.Parse("ctrl-enter").ToDisplayString(strings), Keystroke.Parse("ctrl-s").ToDisplayString(strings))
        );
    }

    /// <summary>
    /// A menu item that names an action shows its keys in the names of the window's strings, and shows them again when the keymap
    /// gives the action other keys.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A headless window whose root has a menu item for <c>Ping</c>, whose content records the keys it is given, written with
    ///   the window's strings, in a computation; <c>ctrl-shift-p</c> bound to <c>Ping</c>.
    ///
    /// Steps:
    /// - Settle; bind <c>alt-pagedown</c> to <c>Ping</c>; settle.
    ///
    /// Expected:
    /// - The last two texts recorded are "Ctrl+Shift+P" and "Alt+PgDown".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task MenuItem_ShowsItsKeysInTheWindowsNames()
    {
        var shown = new List<string>();
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
        {
            IReadOnlySignal<PrimitiveStrings> strings = PrimitiveStrings.Use();
            return MenuItem(new Ping(), keys =>
            {
                _ = Effect.Create(() => shown.Add(keys.Get()?.ToDisplayString(strings.Get()) ?? "none"));
                return Box().Width(10).Height(10);
            });
        });
        _ = app.Keymap.Bind("ctrl-shift-p", new Ping());
        _ = app.PumpAndSettle();
        _ = app.Keymap.Bind("alt-pagedown", new Ping());
        _ = app.PumpAndSettle();

        Assert.Equal(["Ctrl+Shift+P", "Alt+PgDown"], shown[^2..]);
    }

    /// <summary>
    /// Both forms refuse no strings, and the row's form refuses no row.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The strings of a headless window.
    ///
    /// Steps:
    /// - Write a step and a row with <see langword="null"/> strings, and a <see langword="null"/> row.
    ///
    /// Expected:
    /// - <see cref="ArgumentNullException"/> for each.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ToDisplayString_WithNull_Throws()
    {
        PrimitiveStrings strings = null!;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
        {
            strings = PrimitiveStrings.Use().Get();
            return Box();
        });
        KeyBinding row = app.Keymap.Bind("ctrl-s", new Ping());

        _ = Assert.Throws<ArgumentNullException>(() => Keystroke.Parse("ctrl-s").ToDisplayString(null!));
        _ = Assert.Throws<ArgumentNullException>(() => row.ToDisplayString(null!));
        _ = Assert.Throws<ArgumentNullException>(() => ((KeyBinding)null!).ToDisplayString(strings));
    }

    // The English strings of a headless window, read in its root function; the window is disposed before they are used.
    private static async Task<PrimitiveStrings> EnglishStrings()
    {
        PrimitiveStrings strings = null!;
        await using (
            HeadlessApp app = await HeadlessApp.StartAsync(() =>
            {
                strings = PrimitiveStrings.Use().Get();
                return Box();
            })
        ) { }

        return strings;
    }

    private sealed class Ping : IAction;

    private sealed class Renamed(LocaleData tables) : PrimitiveStrings(tables)
    {
        public override string KeyboardKeyControl => "Strg";

        public override string KeyboardKeyEnter => "Eingabe";
    }
}
