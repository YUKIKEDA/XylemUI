using XylemUI.RecordTextSwitches.Primitives;

namespace XylemUI.Primitives;

/// <summary>
/// The second value, the prompt, the characters taken, and the problems of a masked text box (design §13.1, "文字の入力の組",
/// "MaskedTextBox").
/// </summary>
public sealed record MaskedTextBoxOptions
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "MaskedTextBoxOptions";
        }

        var text = RecordText.Begin("MaskedTextBoxOptions");
        return RecordText.End(text, PrintMembers(text));
    }

    /// <summary>
    /// Gets the signal the box writes its formatted text to: the text with the mask's literals, up to its last filled position, a
    /// space for each empty position below it, and no prompt character; <see langword="null"/>, the default, for none. The box writes
    /// it after each change of its text; it reads no value the app writes to it.
    /// </summary>
    public Signal<string>? Formatted { get; init; }

    /// <summary>
    /// Gets the character that shows each edit position not filled; <c>_</c> by default (WinForms' PromptChar). A typed or pasted
    /// prompt character leaves its position empty, as a space does.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is a control character or a surrogate.</exception>
    public char PromptChar
    {
        get;
        init =>
            field =
                char.IsControl(value) || char.IsSurrogate(value)
                    ? throw new ArgumentOutOfRangeException(nameof(PromptChar), value, "The PromptChar of a masked text box is a character shown.")
                    : value;
    } = '_';

    /// <summary>
    /// Gets a value indicating whether the box shows a space for each edit position not filled while it has no focus; <see langword="false"/>
    /// by default, which shows the prompt character at all times (WinForms' HidePromptOnLeave).
    /// </summary>
    public bool HidePromptOnLeave { get; init; }

    /// <summary>
    /// Gets a value indicating whether the letters and the characters the mask takes are ASCII only; <see langword="false"/> by default,
    /// which takes Unicode's letters (WinForms' AsciiOnly).
    /// </summary>
    public bool AsciiOnly { get; init; }

    /// <summary>
    /// Gets a value indicating whether an empty box is a problem; <see langword="false"/> by default. A form field's
    /// <see cref="FieldOptions.Required"/> makes it one too.
    /// </summary>
    public bool Required { get; init; }

    /// <summary>
    /// Gets the ISO 4217 code of the currency whose symbol, in the window's locale, the mask's <c>$</c> stands for; <see langword="null"/>,
    /// the default, keeps <c>$</c> as it is.
    /// </summary>
    /// <exception cref="ArgumentException">The value is not three upper-case ASCII letters.</exception>
    public string? CurrencyCode
    {
        get;
        init =>
            field =
                value is null
                || (value.Length == 3 && char.IsAsciiLetterUpper(value[0]) && char.IsAsciiLetterUpper(value[1]) && char.IsAsciiLetterUpper(value[2]))
                    ? value
                    : throw new ArgumentException("The CurrencyCode of a masked text box is three upper-case ASCII letters.", nameof(CurrencyCode));
    }

    /// <summary>
    /// Gets the function told of each character the box drops, typed, pasted, committed by the input method, or set by assistive
    /// technology, with its position and why; <see langword="null"/>, the default, for none (WinForms' MaskInputRejected). The box makes
    /// no sound and has nothing read out.
    /// </summary>
    public Action<MaskRejection>? OnRejected { get; init; }

    /// <summary>
    /// Gets the function a theme gives the field's frame, which it dresses (design §13.1, "テーマ").
    /// </summary>
    internal TextFieldDress? Dress { get; init; }

    /// <summary>
    /// Gets the signal the box writes whether the field is invalid to, which a theme reads to draw its error.
    /// </summary>
    internal Signal<bool>? Invalid { get; init; }
}

/// <summary>
/// A character a masked text box dropped (design §13.1, "MaskedTextBox", question 77; WinForms' MaskInputRejectedEventArgs).
/// </summary>
/// <param name="Position">The position of the mask, from 0, where the character was to go: each of the mask's literal characters and
/// edit positions is one position.</param>
/// <param name="Reason">Why the position did not take it.</param>
public readonly record struct MaskRejection(int Position, MaskRejectionReason Reason)
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "MaskRejection";
        }

        var text = RecordText.Begin("MaskRejection");
        return RecordText.End(text, PrintMembers(text));
    }
}

/// <summary>
/// Why a masked text box dropped a character: the failures of WinForms' MaskedTextResultHint that the mask's grammar makes.
/// </summary>
public enum MaskRejectionReason : byte
{
    /// <summary>
    /// The position takes a digit: <c>0</c> or <c>9</c>.
    /// </summary>
    DigitExpected,

    /// <summary>
    /// The position takes a letter: <c>L</c> or <c>?</c>.
    /// </summary>
    LetterExpected,

    /// <summary>
    /// The position takes a letter or a digit: <c>A</c> or <c>a</c>.
    /// </summary>
    AlphanumericExpected,

    /// <summary>
    /// The position takes a digit, <c>+</c>, or <c>-</c>: <c>#</c>.
    /// </summary>
    SignedDigitExpected,

    /// <summary>
    /// The box takes ASCII only (<see cref="MaskedTextBoxOptions.AsciiOnly"/>).
    /// </summary>
    AsciiExpected,

    /// <summary>
    /// The character is not printable: no letter, digit, punctuation, symbol, or space.
    /// </summary>
    InvalidInput,

    /// <summary>
    /// No edit position is left for it, or the filled positions after it have no room to move into.
    /// </summary>
    NoEditPosition,
}
