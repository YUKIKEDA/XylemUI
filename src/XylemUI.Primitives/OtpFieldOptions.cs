using System.Text;
using XylemUI.RecordTextSwitches.Primitives;

namespace XylemUI.Primitives;

/// <summary>
/// The slots, the groups, the characters taken, and the completion of a one-time code field (design §13.1, "文字の入力の組", "OTP の欄").
/// </summary>
public sealed record OtpFieldOptions
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "OtpFieldOptions";
        }

        var text = RecordText.Begin("OtpFieldOptions");
        return RecordText.End(text, PrintMembers(text));
    }

    /// <summary>
    /// Gets the function that draws a slot from its state (design §13.1, question 51). The field calls it again for a slot whose state
    /// changed, and for no other.
    /// </summary>
    public required Func<OtpSlot, Element> Slot { get; init; }

    /// <summary>
    /// Gets the numbers of slots of the groups, in order, between which the field puts <see cref="GroupSeparator"/>; <see langword="null"/>,
    /// the default, for one group. Their sum is the field's length.
    /// </summary>
    public IReadOnlyList<int>? Groups { get; init; }

    /// <summary>
    /// Gets the function that makes the element between two groups, which is left out of the accessibility tree; <see langword="null"/>,
    /// the default, for none.
    /// </summary>
    public Func<Element>? GroupSeparator { get; init; }

    /// <summary>
    /// Gets the test of the characters the field takes; <see langword="null"/>, the default, for the ASCII digits (<see cref="TextFormatters.DigitsOnly"/>).
    /// The field drops the other characters of an edit before it cuts the text to its length, so that a pasted "123-456" is "123456".
    /// </summary>
    public Func<Rune, bool>? Allow { get; init; }

    /// <summary>
    /// Gets the function the field calls when the user's edit fills its last slot, with the text; <see langword="null"/>, the default,
    /// for none. The field sends nothing itself.
    /// </summary>
    public Action<string>? OnComplete { get; init; }

    /// <summary>
    /// Gets the function Enter calls with the text; <see langword="null"/>, the default, lets Enter go on, to a dialog's default
    /// button.
    /// </summary>
    public Action<string>? OnSubmit { get; init; }

    /// <summary>
    /// Gets the text whose grapheme clusters the empty field's slots show as their <see cref="OtpSlot.Placeholder"/>, one each, in
    /// order, and that assistive technology reads as the field's placeholder; <see langword="null"/>, the default, for none
    /// (input-otp's placeholder, input.tsx lines 434 and 491 to 492).
    /// </summary>
    public string? Placeholder { get; init; }
}

/// <summary>
/// The state of a slot of a one-time code field, which its <see cref="OtpFieldOptions.Slot"/> draws (design §13.1, question 51;
/// input-otp's SlotProps).
/// </summary>
/// <param name="Index">The slot's place, from 0.</param>
/// <param name="Char">The character in the slot, the first of its grapheme cluster; <see langword="null"/> for none.</param>
/// <param name="IsActive">Whether the field has the focus and its caret or its selection is at the slot.</param>
/// <param name="HasFakeCaret">Whether the slot is active and empty, where it shows a caret.</param>
/// <param name="Placeholder">The slot's grapheme cluster of <see cref="OtpFieldOptions.Placeholder"/> while the field is empty;
/// <see langword="null"/> otherwise.</param>
public readonly record struct OtpSlot(int Index, Rune? Char, bool IsActive, bool HasFakeCaret, string? Placeholder)
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "OtpSlot";
        }

        var text = RecordText.Begin("OtpSlot");
        return RecordText.End(text, PrintMembers(text));
    }
}
