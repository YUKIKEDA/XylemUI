using XylemUI.RecordTextSwitches.Primitives;

namespace XylemUI.Primitives;

/// <summary>
/// The text, the submit, and the look of a password field's button (design §13.1, "文字の入力の組", "パスワードの欄").
/// </summary>
public sealed record PasswordFieldOptions
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "PasswordFieldOptions";
        }

        var text = RecordText.Begin("PasswordFieldOptions");
        return RecordText.End(text, PrintMembers(text));
    }

    /// <summary>
    /// Gets the text shown while the field is empty; <see langword="null"/> for none.
    /// </summary>
    public string? Placeholder { get; init; }

    /// <summary>
    /// Gets what Enter runs with the text; <see langword="null"/> for nothing, and Enter goes on.
    /// </summary>
    public Action<string>? OnSubmit { get; init; }

    /// <summary>
    /// Gets the most UTF-16 code units the text takes; <see langword="null"/>, the default, for no limit.
    /// </summary>
    public int? MaxLength { get; init; }

    /// <summary>
    /// Gets the look of the button that shows the text: it takes the button and returns what shows it; <see langword="null"/>, the
    /// default, shows the button as it is.
    /// </summary>
    public Func<Element, Element>? RevealButton { get; init; }
}
