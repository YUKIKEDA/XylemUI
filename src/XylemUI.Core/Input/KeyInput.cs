using System.Text;
using XylemUI.RecordTextSwitches.Core;

namespace XylemUI;

/// <summary>
/// One input of the keyboard as the platform hands it to Core (design §7, "Keys and the focus"): the entry the tests inject keys
/// through (design §12.4).
/// </summary>
/// <param name="Kind">Whether the key went down or up.</param>
/// <param name="Key">The key as the layout names it.</param>
/// <param name="PhysicalKey">Where the key is.</param>
/// <param name="KeyChar">The character the key types with the modifiers held; <see langword="default"/> for none, a dead key, or a
/// control character.</param>
/// <param name="Modifiers">The modifier keys held down.</param>
/// <param name="IsRepeat">Whether a down is the key's automatic repeat; <see langword="false"/> for an up.</param>
/// <param name="Timestamp">When the platform received the input.</param>
/// <param name="PrefersCharacter">Whether the key types another character with the modifiers held than without them, or is a dead
/// key (AltGr; design §4.9, "Text input on Windows"): a text field does not take it as a command.</param>
/// <param name="CharWithoutModifiers">The character the key types with Shift alone of the modifiers held, when <paramref name="KeyChar"/>
/// is none because of the others: Windows gives no character for Control and "/". A key binding of a symbol compares with it (Issue
/// #1661).</param>
internal readonly record struct KeyInput(
    KeyEventKind Kind,
    Key Key,
    PhysicalKey PhysicalKey,
    Rune KeyChar,
    KeyModifiers Modifiers,
    bool IsRepeat,
    TimeSpan Timestamp,
    bool PrefersCharacter = false,
    Rune CharWithoutModifiers = default
)
{
    /// <summary>
    /// Gets the character that a key binding of a symbol compares with (design §7, "The keymap").
    /// </summary>
    public Rune BindingChar => KeyChar.Value != 0 ? KeyChar : CharWithoutModifiers;

    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "KeyInput";
        }

        var text = RecordText.Begin("KeyInput");
        return RecordText.End(text, PrintMembers(text));
    }
}
