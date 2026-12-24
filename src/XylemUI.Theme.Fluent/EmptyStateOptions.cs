using XylemUI.Primitives;
using XylemUI.RecordTextSwitches.ThemeFluent;

namespace XylemUI.Theme.Fluent;

/// <summary>
/// What a Fluent empty state says and shows (design §13.1, "残りの 5 つのテーマだけの部品"): its title, its description, and its picture,
/// an icon in a circle or the app's own element. It has no default words: the reason a place is empty differs from place to place
/// (the owner's decision of question 8, 2026-12-21).
/// </summary>
/// <param name="Title">The title, which names the empty state for assistive technology; not empty.</param>
public sealed record EmptyStateOptions(string Title)
{
    /// <summary>
    /// Gets the description under the title, which describes the empty state for assistive technology; <see langword="null"/> for
    /// none.
    /// </summary>
    public string? Description { get; init; }

    /// <summary>
    /// Gets the icon drawn at 32 in a circle of 64; <see langword="null"/> for none. <see cref="Image"/> comes first when both are
    /// given.
    /// </summary>
    public IconGlyph? Icon { get; init; }

    /// <summary>
    /// Gets what makes the picture in place of the icon, once, when the empty state is made: a node of the current tree with no
    /// parent, kept out of the accessibility tree; <see langword="null"/> for none.
    /// </summary>
    public Func<Element>? Image { get; init; }

    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "EmptyStateOptions";
        }

        var text = RecordText.Begin("EmptyStateOptions");
        return RecordText.End(text, PrintMembers(text));
    }
}
