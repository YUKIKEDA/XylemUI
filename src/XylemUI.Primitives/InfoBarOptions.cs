using XylemUI.RecordTextSwitches.Primitives;

namespace XylemUI.Primitives;

/// <summary>
/// The look of an info bar (design §13.1, "The status and notification group", "InfoBar").
/// </summary>
public sealed record InfoBarOptions
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "InfoBarOptions";
        }

        var text = RecordText.Begin("InfoBarOptions");
        return RecordText.End(text, PrintMembers(text));
    }

    /// <summary>
    /// Gets what lays out and paints the parts the info bar made, once, when the info bar is made: a node of the current tree with no
    /// parent, which holds each part given; <see langword="null"/> puts them in a row with no paint, which a theme replaces.
    /// </summary>
    public Func<InfoBarParts, Element>? Panel { get; init; }
}
