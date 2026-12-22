using XylemUI.RecordTextSwitches.Primitives;

namespace XylemUI.Primitives;

/// <summary>
/// The chips' names, the separators, the values made from text, and the list's filter, place, and look of a token field (design
/// §13.1, "文字の入力の組", "`@` の欄とトークンの欄").
/// </summary>
/// <typeparam name="T">The type of a value.</typeparam>
public sealed record TokenFieldOptions<T>
{
    private readonly float _maxDropDownHeight = 200;
    private readonly IReadOnlyList<char> _separators = [];

    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "TokenFieldOptions";
        }

        var text = RecordText.Begin("TokenFieldOptions");
        return RecordText.End(text, PrintMembers(text));
    }

    /// <summary>
    /// Gets the name of a value's chip, which assistive technology reads.
    /// </summary>
    public required Func<T, string> NameOf { get; init; }

    /// <summary>
    /// Gets the characters that split the text typed or pasted into chips, each part through <see cref="FromText"/>; none by default.
    /// Enter always makes a chip. Read only while <see cref="FromText"/> is given.
    /// </summary>
    /// <exception cref="ArgumentNullException">The list is <see langword="null"/>.</exception>
    public IReadOnlyList<char> Separators
    {
        get => _separators;
        init => _separators = value ?? throw new ArgumentNullException(nameof(value));
    }

    /// <summary>
    /// Gets what makes a chip's value from the text typed, when no candidate is shown; <see langword="null"/>, the default, makes chips
    /// only of the candidates chosen.
    /// </summary>
    public TokenFromText<T>? FromText { get; init; }

    /// <summary>
    /// Gets whether a candidate stays in the list for the text the field shows, the text being composed included;
    /// <see langword="null"/>, the default, keeps every candidate (<see cref="CandidateListOptions{T}.Filter"/>).
    /// </summary>
    public Func<string, T, bool>? Filter { get; init; }

    /// <summary>
    /// Gets the text shown while the field is empty; <see langword="null"/> for none.
    /// </summary>
    public string? Placeholder { get; init; }

    /// <summary>
    /// Gets the look of a chip: given the signal of its value and its remove button, it returns the chip, the node that takes the
    /// focus, with the button in it; <see langword="null"/>, the default, makes a row of the value's look by <c>item</c> and the button.
    /// </summary>
    public Func<IReadOnlySignal<T>, Element, Element>? Chip { get; init; }

    /// <summary>
    /// Gets where the list is placed against the field; <see cref="PopupPlacement.Below"/> by default, which goes above when it does not
    /// fit below.
    /// </summary>
    public PopupPlacement Placement { get; init; } = PopupPlacement.Below;

    /// <summary>
    /// Gets the most height of the list, in logical pixels, past which it scrolls; 200 by default.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The height is not positive, or is not a number.</exception>
    public float MaxDropDownHeight
    {
        get => _maxDropDownHeight;
        init => (_maxDropDownHeight, HasMaxDropDownHeight) = (Positive(value), true);
    }

    // The most height, when it is a positive, finite number.
    private static float Positive(float value) =>
        value > 0 && !float.IsPositiveInfinity(value)
            ? value
            : throw new ArgumentOutOfRangeException(
                nameof(value),
                value,
                "The most height of a candidate list is a positive, finite number of pixels."
            );

    /// <summary>
    /// Gets the look of the list (<see cref="CandidateListOptions{T}.Panel"/>); <see langword="null"/>, the default, shows the list with
    /// no look.
    /// </summary>
    public Func<Element, Element>? Panel { get; init; }

    /// <summary>
    /// Gets when the scroll bars of the list show, how thick they are, and what draws them; <see langword="null"/> for the defaults
    /// (<see cref="CandidateListOptions{T}.ScrollBars"/>).
    /// </summary>
    public ScrollBarOptions? ScrollBars { get; init; }

    /// <summary>
    /// Gets a value indicating whether the app gave <see cref="MaxDropDownHeight"/>: a theme gives its own height to a list that has
    /// none (design §13.1, "文字の入力の組", "テーマ", question 60).
    /// </summary>
    internal bool HasMaxDropDownHeight { get; private init; }

    /// <summary>
    /// Gets what a theme runs to give the field its look (<see cref="TextFieldOptions"/>); <see langword="null"/> for none.
    /// </summary>
    internal TextFieldDress? Dress { get; init; }

    /// <summary>
    /// Gets what makes the content of a chip's remove button; <see langword="null"/> for the part's own mark. A theme gives its icon
    /// here.
    /// </summary>
    internal Func<Element>? RemoveContent { get; init; }

    /// <summary>
    /// Gets what a theme runs to give the row of chips its look (its room and the gap between the chips) once it is made;
    /// <see langword="null"/> for none.
    /// </summary>
    internal Action<Element>? ChipsDress { get; init; }
}
