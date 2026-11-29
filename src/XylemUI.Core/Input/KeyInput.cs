using System.Text;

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
internal readonly record struct KeyInput(
    KeyEventKind Kind,
    Key Key,
    PhysicalKey PhysicalKey,
    Rune KeyChar,
    KeyModifiers Modifiers,
    bool IsRepeat,
    TimeSpan Timestamp,
    bool PrefersCharacter = false
)
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!global::XylemUI.RecordTextSwitches.Core.RecordText.IsEnabled)
        {
            return "KeyInput";
        }

        var text = global::XylemUI.RecordTextSwitches.Core.RecordText.Begin("KeyInput");
        return global::XylemUI.RecordTextSwitches.Core.RecordText.End(text, PrintMembers(text));
    }
}
