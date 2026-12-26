using XylemUI.RecordTextSwitches.Primitives;

namespace XylemUI.Primitives;

/// <summary>
/// The placeholder, the filter, the open button, and the list's place and look of an auto-complete field (design §13.1, "文字の入力の組",
/// "打てる ComboBox").
/// </summary>
/// <typeparam name="T">The type of a candidate.</typeparam>
public sealed record AutoCompleteOptions<T>
{
    private readonly float _maxDropDownHeight = 200;

    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "AutoCompleteOptions";
        }

        var text = RecordText.Begin("AutoCompleteOptions");
        return RecordText.End(text, PrintMembers(text));
    }

    /// <summary>
    /// Gets the text shown while the field is empty; <see langword="null"/> for none.
    /// </summary>
    public string? Placeholder { get; init; }

    /// <summary>
    /// Gets whether a candidate stays in the list for the text the field shows, the text being composed included;
    /// <see langword="null"/>, the default, keeps every candidate (<see cref="CandidateListOptions{T}.Filter"/>).
    /// </summary>
    public Func<string, T, bool>? Filter { get; init; }

    /// <summary>
    /// Gets a value indicating whether the field has a button after its text that opens the list with every candidate, which makes
    /// it an editable combo box; <see langword="false"/> by default. The button takes no focus, and Alt+Down, Alt+Up, and F4 open
    /// and close the list too, as they do a select's.
    /// </summary>
    public bool DropDownButton { get; init; }

    /// <summary>
    /// Gets a value indicating whether the list selects its first candidate when it opens and when it filters again
    /// (<see cref="CandidateListOptions{T}.SelectsFirst"/>); <see langword="true"/> by default. With <see langword="false"/>, no
    /// candidate is selected until an arrow key moves, and Enter with none selected closes the list and sends the text the user
    /// typed to <see cref="OnSubmit"/>. A list the open button opens with every candidate follows it too.
    /// </summary>
    public bool SelectsFirst { get; init; } = true;

    /// <summary>
    /// Gets what runs with the field's text when Enter sends it (design §13.1, "文字の入力の組", "先頭を選ばない AutoComplete と、打った文字の
    /// 確定"; <see cref="TextFieldOptions.OnSubmit"/>): Enter while the list is closed, while it is hidden with no candidate, while it
    /// selects none, and while it shows "No results found" or the loading row, which closes it first. Enter that chooses a candidate
    /// does not run it. <see langword="null"/>, the default, lets Enter go on to the field's ancestors, as a closed field's Enter
    /// does, and leaves a list that shows a row in place of the candidates open.
    /// </summary>
    public Action<string>? OnSubmit { get; init; }

    /// <summary>
    /// Gets where the list is placed against the field; <see cref="PopupPlacement.Below"/> by default, which goes above when it does
    /// not fit below.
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
    /// Gets the look of the list: given the list, it returns a node that holds it, or the list itself with a look;
    /// <see langword="null"/>, the default, shows the list with no look (<see cref="CandidateListOptions{T}.Panel"/>).
    /// </summary>
    public Func<Element, Element>? Panel { get; init; }

    /// <summary>
    /// Gets when the scroll bars of the list show, how thick they are, and what draws them; <see langword="null"/> for the defaults
    /// (<see cref="CandidateListOptions{T}.ScrollBars"/>).
    /// </summary>
    public ScrollBarOptions? ScrollBars { get; init; }

    /// <summary>
    /// Gets the text of the row the open list shows while no candidate matches and nothing loads (design §13.1, "文字の入力の組", "合う候補が
    /// 無い時"): a row that cannot be chosen and that the arrow keys pass, read politely as it shows; <see langword="null"/>, the
    /// default, for the strings' "No results found"; an empty text shows no row, and the list hides as it does with no candidate.
    /// </summary>
    public string? NoResultsText { get; init; }

    /// <summary>
    /// Gets whether the app loads the candidates (design §13.1, "文字の入力の組", "読み込み中"): while it is <see langword="true"/> and no
    /// candidate matches, the open list shows the loading row in place of "No results found", 400 ms after that began; the
    /// candidates it shows while a load begins stay. <see langword="null"/>, the default, for a field that never loads.
    /// </summary>
    public IReadOnlySignal<bool>? Loading { get; init; }

    /// <summary>
    /// Gets the text of the loading row (<see cref="Loading"/>): a row that cannot be chosen and that the arrow keys pass, not read as
    /// it shows; <see langword="null"/>, the default, for the strings' "Loading…"; an empty text shows no row, and the list stays
    /// hidden while it loads.
    /// </summary>
    public string? LoadingText { get; init; }

    /// <summary>
    /// Gets the look of the open button: it takes the button and returns what shows it; <see langword="null"/>, the default, shows
    /// the button as it is. Read only while <see cref="DropDownButton"/> is <see langword="true"/>.
    /// </summary>
    public Func<Element, Element>? DropDownButtonLook { get; init; }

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
    /// Gets what gives a theme's look to the row of <see cref="NoResultsText"/> or <see cref="LoadingText"/>: it takes the row's text
    /// and returns the row; <see langword="null"/> shows the text as it is.
    /// </summary>
    internal Func<Element, Element>? StatusLook { get; init; }

    /// <summary>
    /// Gets what makes the content of the open button; <see langword="null"/> for the part's own mark. A theme gives its icon here.
    /// </summary>
    internal Func<Element>? DropDownContent { get; init; }
}
