using XylemUI.RecordTextSwitches.Primitives;

namespace XylemUI.Primitives;

/// <summary>
/// The trigger characters, the word rule, the tags, and the list's filter, place, and look of a field that offers candidates after a
/// trigger such as <c>@</c> (design §13.1, "文字の入力の組", "`@` の欄とトークンの欄").
/// </summary>
/// <typeparam name="T">The type of a candidate.</typeparam>
public sealed record MentionFieldOptions<T>
{
    private readonly float _maxDropDownHeight = 200;
    private readonly IReadOnlyList<char> _triggers = ['@'];

    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "MentionFieldOptions";
        }

        var text = RecordText.Begin("MentionFieldOptions");
        return RecordText.End(text, PrintMembers(text));
    }

    /// <summary>
    /// Gets the characters that start a word of the default rule; <c>@</c> by default, and <c>#</c> and <c>/</c> may join it. A word
    /// starts at a trigger at the start of the text, after a white space, or after <c>(</c>, <c>[</c>, or <c>{</c>, when no white space
    /// follows the trigger, and ends at the next white space.
    /// </summary>
    /// <exception cref="ArgumentNullException">The list is <see langword="null"/>.</exception>
    public IReadOnlyList<char> Triggers
    {
        get => _triggers;
        init => _triggers = value ?? throw new ArgumentNullException(nameof(value));
    }

    /// <summary>
    /// Gets what finds the word at the caret in place of the default rule: given the text the field shows, the text being composed
    /// included, and the caret's position, it returns the word's range, or <see langword="null"/> for none. A range not inside the text,
    /// or that does not hold the caret, counts as none. <see langword="null"/>, the default, takes the rule of <see cref="Triggers"/>.
    /// </summary>
    public Func<string, int, TextSelection?>? FindWord { get; init; }

    /// <summary>
    /// Gets the tag of the atomic range a chosen candidate makes (<see cref="AtomicRange.Tag"/>), such as a person's id;
    /// <see langword="null"/>, the default, tags none.
    /// </summary>
    public Func<T, object?>? TagOf { get; init; }

    /// <summary>
    /// Gets what the field writes the text it shows and its atomic ranges to, which the app reads (<see cref="TextEditing.AtomicRanges"/>);
    /// <see langword="null"/>, the default, gives the field one of its own.
    /// </summary>
    public TextEditing? Editing { get; init; }

    /// <summary>
    /// Gets whether a candidate stays in the list for the word at the caret, its trigger included (<c>"@ya"</c>);
    /// <see langword="null"/>, the default, keeps every candidate.
    /// </summary>
    public Func<string, T, bool>? Filter { get; init; }

    /// <summary>
    /// Gets the text shown while the field is empty; <see langword="null"/> for none.
    /// </summary>
    public string? Placeholder { get; init; }

    /// <summary>
    /// Gets a value indicating whether the field holds many lines (<see cref="TextFieldOptions.Multiline"/>); <see langword="false"/> by
    /// default. Up and Down move the selected candidate while the list shows candidates, and the caret otherwise.
    /// </summary>
    public bool Multiline { get; init; }

    /// <summary>
    /// Gets what colors the field's text, such as its mentions (<see cref="TextFieldOptions.Decorate"/>); <see langword="null"/>, the
    /// default, colors nothing.
    /// </summary>
    public TextDecorator? Decorate { get; init; }

    /// <summary>
    /// Gets where the list is placed against the word; <see cref="PopupPlacement.Below"/> by default, which goes above when it does not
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
}
