namespace XylemUI;

/// <summary>
/// One value of the group "Style" in the tools' window (design §12.6, "画面で値を試す"): its field's text and what is wrong with it.
/// </summary>
/// <param name="state">The state whose look it is, or none.</param>
/// <param name="value">Which value it is.</param>
internal sealed class StyleEntry(PseudoState state, StyleValue value)
{
    private readonly Signal<string?> _problem = Signal.Create<string?>(null);
    private readonly Signal<bool> _isTried = Signal.Create(false);

    /// <summary>
    /// Gets the state whose look it is, or none.
    /// </summary>
    public PseudoState State { get; } = state;

    /// <summary>
    /// Gets which value it is.
    /// </summary>
    public StyleValue Value { get; } = value;

    /// <summary>
    /// Gets the field's text, which the user writes too.
    /// </summary>
    public Signal<string> Text { get; } = Signal.Create(string.Empty);

    /// <summary>
    /// Gets why the text is no value; <see langword="null"/> when it is one.
    /// </summary>
    public IReadOnlySignal<string?> Problem => _problem;

    /// <summary>
    /// Gets whether a value is tried in place of the app's.
    /// </summary>
    public IReadOnlySignal<bool> IsTried => _isTried;

    /// <summary>
    /// Gets the text that the tools wrote or took last: another one is the user's.
    /// </summary>
    public string Known { get; private set; } = string.Empty;

    /// <summary>
    /// Shows what the part has.
    /// </summary>
    /// <param name="text">The value.</param>
    /// <param name="isTried">Whether it is tried.</param>
    public void Show(string text, bool isTried)
    {
        Known = text;
        Text.Set(text);
        _problem.Set(null);
        _isTried.Set(isTried);
    }

    /// <summary>
    /// Takes what the user wrote.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="problem">Why it is no value, or <see langword="null"/>.</param>
    /// <param name="isTried">Whether a value is tried now.</param>
    public void Take(string text, string? problem, bool isTried)
    {
        Known = text;
        _problem.Set(problem);
        _isTried.Set(isTried);
    }
}
