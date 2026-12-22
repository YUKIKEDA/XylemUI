using XylemUI.Primitives;
using XylemUI.RecordTextSwitches.ThemeFluent;

namespace XylemUI.Theme.Fluent;

/// <summary>
/// What a Fluent result screen says and shows (design §13.1, "残りの 5 つのテーマだけの部品"): its title, its description, its severity,
/// and its picture, the severity's icon unless the app gives its own.
/// </summary>
/// <param name="Title">The title, which names the result for assistive technology and says what happened; not empty.</param>
public sealed record ResultOptions(string Title)
{
    /// <summary>
    /// Gets the description under the title, which describes the result for assistive technology; <see langword="null"/> for none.
    /// </summary>
    public string? Description { get; init; }

    /// <summary>
    /// Gets the severity, which picks the icon and its color; <see cref="InfoSeverity.Informational"/> by default. It does not change
    /// the role assistive technology reads (the owner's decision of question 9, 2026-12-21).
    /// </summary>
    public InfoSeverity Severity { get; init; }

    /// <summary>
    /// Gets the icon drawn at 48 in the severity's color in place of the severity's own; <see langword="null"/> for the severity's.
    /// <see cref="Image"/> comes first when both are given.
    /// </summary>
    public IconGlyph? Icon { get; init; }

    /// <summary>
    /// Gets what makes the picture in place of the icon, once, when the result is made: a node of the current tree with no parent,
    /// kept out of the accessibility tree; <see langword="null"/> for none.
    /// </summary>
    public Func<Element>? Image { get; init; }

    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "ResultOptions";
        }

        var text = RecordText.Begin("ResultOptions");
        return RecordText.End(text, PrintMembers(text));
    }
}
