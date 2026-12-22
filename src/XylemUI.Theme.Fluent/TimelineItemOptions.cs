using XylemUI.Primitives;
using XylemUI.RecordTextSwitches.ThemeFluent;

namespace XylemUI.Theme.Fluent;

/// <summary>
/// What a Fluent timeline item says and shows (design §13.1, "残りの 5 つのテーマだけの部品"): its title, its time, its content, and
/// its marker, as Ant Design's timeline item has its title, content, icon, and color.
/// </summary>
/// <param name="Title">The title; not empty.</param>
public sealed record TimelineItemOptions(string Title)
{
    /// <summary>
    /// Gets the time's text, which the app writes (with <c>DateFormatter</c>, design §4.11); <see langword="null"/> for none.
    /// </summary>
    public string? Time { get; init; }

    /// <summary>
    /// Gets what makes the content under the title, once, when the item is made: a node of the current tree with no parent;
    /// <see langword="null"/> for none.
    /// </summary>
    public Func<Element>? Content { get; init; }

    /// <summary>
    /// Gets the icon drawn at 16 in the marker's place; <see langword="null"/> for the dot of 10.
    /// </summary>
    public IconGlyph? Icon { get; init; }

    /// <summary>
    /// Gets the severity whose color the marker takes; <see langword="null"/> for the brand's color. The color is a look alone: the
    /// title says what it means.
    /// </summary>
    public InfoSeverity? Severity { get; init; }

    /// <summary>
    /// Gets where the time goes; <see cref="TimelineTimePosition.Above"/> by default.
    /// </summary>
    public TimelineTimePosition TimePosition { get; init; }

    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "TimelineItemOptions";
        }

        var text = RecordText.Begin("TimelineItemOptions");
        return RecordText.End(text, PrintMembers(text));
    }
}
