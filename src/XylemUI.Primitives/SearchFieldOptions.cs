using XylemUI.RecordTextSwitches.Primitives;

namespace XylemUI.Primitives;

/// <summary>
/// The text, the submit, the text being composed, and the look of a search field's button that clears it (design §13.1, "文字の入力の組",
/// "検索の欄").
/// </summary>
public sealed record SearchFieldOptions
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "SearchFieldOptions";
        }

        var text = RecordText.Begin("SearchFieldOptions");
        return RecordText.End(text, PrintMembers(text));
    }

    /// <summary>
    /// Gets the text shown while the field is empty; <see langword="null"/> for none.
    /// </summary>
    public string? Placeholder { get; init; }

    /// <summary>
    /// Gets what Enter runs with the text, and what runs with the text a candidate chosen from a candidate list attached to the
    /// field left; <see langword="null"/> for nothing, and Enter goes on.
    /// </summary>
    public Action<string>? OnSubmit { get; init; }

    /// <summary>
    /// Gets a value indicating whether the user cannot change the text; <see langword="false"/> by default. A read-only field shows no
    /// clear button, and Esc goes on to its ancestors.
    /// </summary>
    public bool ReadOnly { get; init; }

    /// <summary>
    /// Gets what the field writes the text it shows to, the text being composed included (design §4.7); <see langword="null"/> for
    /// none. A candidate list attached to the field with <c>CandidateList</c> takes it.
    /// </summary>
    public TextEditing? Editing { get; init; }

    /// <summary>
    /// Gets the look of the button that clears the text: it takes the button and returns what shows it; <see langword="null"/>, the
    /// default, shows the button as it is.
    /// </summary>
    public Func<Element, Element>? ClearButton { get; init; }

    /// <summary>
    /// Gets what runs with the text field once it is made and is a search box to assistive technology: a property grid names it
    /// (design §13.1, "PropertyGrid").
    /// </summary>
    internal Action<Element>? FieldMade { get; init; }
}
