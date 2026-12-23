using System.Text;

namespace XylemUI.Testing.Tests;

// The text form of a key binding's step (design §7, "Shortcuts and actions", row KM1b): what is read, what a step matches, and
// what a menu shows for it.
public sealed class KeystrokeTests
{
    /// <summary>
    /// A step's text gives the logical key and the modifiers, whatever the case and the order of the modifiers.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - None.
    ///
    /// Steps:
    /// - Parse each text.
    ///
    /// Expected:
    /// - The key and the modifiers of the row; the step is not a character step.
    /// </remarks>
    /// <param name="text">The text.</param>
    /// <param name="key">The logical key.</param>
    /// <param name="modifiers">The modifiers.</param>
    [Theory]
    [InlineData("p", Key.P, KeyModifiers.None)]
    [InlineData("ctrl-shift-p", Key.P, KeyModifiers.Control | KeyModifiers.Shift)]
    [InlineData("Shift-Ctrl-P", Key.P, KeyModifiers.Control | KeyModifiers.Shift)]
    [InlineData("alt-7", Key.D7, KeyModifiers.Alt)]
    [InlineData("win-enter", Key.Enter, KeyModifiers.Meta)]
    [InlineData("cmd-enter", Key.Enter, KeyModifiers.Meta)]
    [InlineData("super-enter", Key.Enter, KeyModifiers.Meta)]
    [InlineData("meta-enter", Key.Enter, KeyModifiers.Meta)]
    [InlineData("escape", Key.Escape, KeyModifiers.None)]
    [InlineData("shift-tab", Key.Tab, KeyModifiers.Shift)]
    [InlineData("space", Key.Space, KeyModifiers.None)]
    [InlineData("backspace", Key.Back, KeyModifiers.None)]
    [InlineData("delete", Key.Delete, KeyModifiers.None)]
    [InlineData("insert", Key.Insert, KeyModifiers.None)]
    [InlineData("home", Key.Home, KeyModifiers.None)]
    [InlineData("end", Key.End, KeyModifiers.None)]
    [InlineData("pageup", Key.PageUp, KeyModifiers.None)]
    [InlineData("pagedown", Key.PageDown, KeyModifiers.None)]
    [InlineData("left", Key.Left, KeyModifiers.None)]
    [InlineData("right", Key.Right, KeyModifiers.None)]
    [InlineData("up", Key.Up, KeyModifiers.None)]
    [InlineData("down", Key.Down, KeyModifiers.None)]
    [InlineData("menu", Key.Apps, KeyModifiers.None)]
    [InlineData("back", Key.BrowserBack, KeyModifiers.None)]
    [InlineData("f1", Key.F1, KeyModifiers.None)]
    [InlineData("ctrl-F12", Key.F12, KeyModifiers.Control)]
    [InlineData("f24", Key.F24, KeyModifiers.None)]
    public void Parse_AKeyWithModifiers_GivesTheLogicalKey(string text, Key key, KeyModifiers modifiers)
    {
        Keystroke keystroke = Keystroke.Parse(text);

        Assert.Equal(key, keystroke.Key);
        Assert.Equal(modifiers, keystroke.Modifiers);
        Assert.False(keystroke.IsCharacter);
    }

    /// <summary>
    /// <c>secondary</c> is Control on Windows and Linux and the command key on macOS.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The OS the test runs on.
    ///
    /// Steps:
    /// - Parse <c>secondary-s</c>.
    ///
    /// Expected:
    /// - The key S, with <c>Meta</c> on macOS and <c>Control</c> elsewhere.
    /// </remarks>
    [Fact]
    public void Parse_Secondary_IsTheCommandModifierOfTheOs()
    {
        Keystroke keystroke = Keystroke.Parse("secondary-s");

        Assert.Equal(Key.S, keystroke.Key);
        Assert.Equal(OperatingSystem.IsMacOS() ? KeyModifiers.Meta : KeyModifiers.Control, keystroke.Modifiers);
    }

    /// <summary>
    /// A key written as a symbol is a character step, and Shift is not part of it: the character already says whether Shift made
    /// it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - None.
    ///
    /// Steps:
    /// - Parse <c>ctrl-?</c>, <c>-</c>, <c>ctrl--</c>, <c>shift-+</c>, and <c>é</c>.
    ///
    /// Expected:
    /// - Character steps of <c>?</c> with Control, <c>-</c> with none, <c>-</c> with Control, <c>+</c> with none (Shift dropped),
    ///   and <c>é</c> with none.
    /// </remarks>
    [Fact]
    public void Parse_ASymbol_IsACharacterStepWithoutShift()
    {
        Assert.Equal(new Keystroke(new Rune('?'), KeyModifiers.Control), Keystroke.Parse("ctrl-?"));
        Assert.Equal(new Keystroke(new Rune('-')), Keystroke.Parse("-"));
        Assert.Equal(new Keystroke(new Rune('-'), KeyModifiers.Control), Keystroke.Parse("ctrl--"));
        Assert.Equal(new Keystroke(new Rune('+')), Keystroke.Parse("shift-+"));
        Assert.Equal(new Keystroke(new Rune('é')), Keystroke.Parse("é"));
        Assert.True(Keystroke.Parse("ctrl-?").IsCharacter);
        Assert.Equal(KeyModifiers.None, Keystroke.Parse("shift-+").Modifiers);
    }

    /// <summary>
    /// Text that is not a step is refused: <c>TryParse</c> returns false and <c>Parse</c> throws.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - None.
    ///
    /// Steps:
    /// - Parse each text: empty; an unknown modifier; a modifier written twice; a modifier with no key; a key of two characters
    ///   that is no name; <c>f0</c> and <c>f25</c>; a space; a control character; a modifier's own key; no key; a key's number and a
    ///   list of keys; the enum's name of a key with a name of its own.
    ///
    /// Expected:
    /// - <c>TryParse</c> is false and <c>Parse</c> throws <see cref="FormatException"/>.
    /// </remarks>
    /// <param name="text">The text.</param>
    [Theory]
    [InlineData("")]
    [InlineData("hyper-a")]
    [InlineData("ctrl-ctrl-a")]
    [InlineData("ctrl-")]
    [InlineData("ab")]
    [InlineData("f0")]
    [InlineData("f25")]
    [InlineData(" ")]
    [InlineData("\u0007")]
    [InlineData("leftshift")]
    [InlineData("ctrl-rwin")]
    [InlineData("none")]
    [InlineData("75")]
    [InlineData("add,clear")]
    [InlineData("d1")]
    [InlineData("browserback")]
    public void Parse_NotAStep_IsRefused(string text)
    {
        Assert.False(Keystroke.TryParse(text, out _));
        _ = Assert.Throws<FormatException>(() => Keystroke.Parse(text));
    }

    /// <summary>
    /// A key step matches its logical key with exactly its modifiers; a character step matches the character the key types with
    /// its modifiers, whether or not Shift is down.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The steps <c>ctrl-s</c> and <c>ctrl-?</c>.
    ///
    /// Steps:
    /// - Match keys that went down against them.
    ///
    /// Expected:
    /// - <c>ctrl-s</c>: S with Control matches; S with Control and Shift, S with none, and D with Control do not; a key that types
    ///   "s" on another logical key does not. <c>ctrl-?</c>: a key that types "?" with Control matches with and without Shift, on
    ///   any logical key; with Control and Alt it does not; a key that types "/" does not; a key that types nothing does not.
    /// </remarks>
    [Fact]
    public void Matches_KeyStepsByKey_CharacterStepsByCharacter()
    {
        Keystroke save = Keystroke.Parse("ctrl-s");
        Assert.True(save.Matches(Key.S, new Rune('s'), KeyModifiers.Control));
        Assert.False(save.Matches(Key.S, new Rune('S'), KeyModifiers.Control | KeyModifiers.Shift));
        Assert.False(save.Matches(Key.S, new Rune('s'), KeyModifiers.None));
        Assert.False(save.Matches(Key.D, new Rune('d'), KeyModifiers.Control));
        Assert.False(save.Matches(Key.OemSemicolon, new Rune('s'), KeyModifiers.Control));

        Keystroke help = Keystroke.Parse("ctrl-?");
        Assert.True(help.Matches(Key.OemQuestion, new Rune('?'), KeyModifiers.Control | KeyModifiers.Shift));
        Assert.True(help.Matches(Key.OemComma, new Rune('?'), KeyModifiers.Control));
        Assert.False(help.Matches(Key.OemQuestion, new Rune('?'), KeyModifiers.Control | KeyModifiers.Alt));
        Assert.False(help.Matches(Key.OemQuestion, new Rune('/'), KeyModifiers.Control));
        Assert.False(help.Matches(Key.OemQuestion, default, KeyModifiers.Control));
    }

    /// <summary>
    /// A step's text form reads back as the same step, with the modifiers in the order ctrl, alt, shift, win.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - None.
    ///
    /// Steps:
    /// - Parse each text; write it back; parse what was written.
    ///
    /// Expected:
    /// - The text form of the row, which parses to an equal step. What a menu shows is the primitives' (design §7, "キーの表示";
    ///   <c>KeyDisplayExtensionsTests</c>).
    /// </remarks>
    /// <param name="text">The text parsed.</param>
    /// <param name="roundTrip">The text form written back.</param>
    [Theory]
    [InlineData("win-shift-alt-ctrl-p", "ctrl-alt-shift-win-p")]
    [InlineData("ctrl-s", "ctrl-s")]
    [InlineData("shift-f5", "shift-f5")]
    [InlineData("escape", "escape")]
    [InlineData("ctrl-pageup", "ctrl-pageup")]
    [InlineData("pagedown", "pagedown")]
    [InlineData("space", "space")]
    [InlineData("alt-enter", "alt-enter")]
    [InlineData("back", "back")]
    [InlineData("ctrl-0", "ctrl-0")]
    [InlineData("ctrl-?", "ctrl-?")]
    [InlineData("ctrl--", "ctrl--")]
    public void ToString_WritesTheStepParseReads(string text, string roundTrip)
    {
        Keystroke keystroke = Keystroke.Parse(text);

        Assert.Equal(roundTrip, keystroke.ToString());
        Assert.Equal(keystroke, Keystroke.Parse(keystroke.ToString()));
    }

    /// <summary>
    /// Every key has a text form that reads back, but a modifier's own, which is no step.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - None.
    ///
    /// Steps:
    /// - Write a step of each value of <see cref="Key"/> with Control and Shift, and parse the text.
    ///
    /// Expected:
    /// - The texts that do not parse to their step are those of no key and of the eight modifiers. The number pad's 1 is
    ///   <c>ctrl-shift-numpad1</c>.
    /// </remarks>
    [Fact]
    public void ToString_EveryKey_ReadsBackUnlessItIsAModifier()
    {
        const KeyModifiers modifiers = KeyModifiers.Control | KeyModifiers.Shift;

        Key[] refused =
        [
            .. Enum.GetValues<Key>()
                .Where(key =>
                    !Keystroke.TryParse(new Keystroke(key, modifiers).ToString(), out Keystroke read) || read != new Keystroke(key, modifiers)
                ),
        ];

        Assert.Equal([Key.None, Key.LWin, Key.RWin, Key.LeftShift, Key.RightShift, Key.LeftCtrl, Key.RightCtrl, Key.LeftAlt, Key.RightAlt], refused);
        Assert.Equal("ctrl-shift-numpad1", new Keystroke(Key.NumPad1, modifiers).ToString());
    }
}
