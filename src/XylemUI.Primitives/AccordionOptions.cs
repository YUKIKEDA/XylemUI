using XylemUI.RecordTextSwitches.Primitives;

namespace XylemUI.Primitives;

/// <summary>
/// How an accordion's sections open and close, and what assistive technology reads of their headers (design §13.1, "The container
/// group").
/// </summary>
public sealed record AccordionOptions
{
    /// <summary>
    /// Gets the level of the heading each header is in, from 1; <see langword="null"/>, the default, puts the headers in no heading.
    /// </summary>
    public int? HeadingLevel { get; init; }

    /// <summary>
    /// Gets a value indicating whether, in an accordion that opens one section, a press on the open section's header closes it;
    /// <see langword="true"/> by default. When it does not, assistive technology reads that header as one that cannot be pressed,
    /// and it keeps the focus (design §13.1, round 1's question 12).
    /// </summary>
    public bool Collapsible { get; init; } = true;

    /// <summary>
    /// Gets how a section's content opens and closes; <see langword="null"/>, the default, opens and closes it at once.
    /// </summary>
    public ExpandMotion? Motion { get; init; }

    /// <summary>
    /// Gets the function that makes the frame of the header of each section of an accordion, inside the node that takes the focus and the press, around
    /// <see cref="DisclosureParts.Header"/>; <see langword="null"/>, the default, puts the header there alone. A theme sets it
    /// (design §13.1, "実装の 7b の作り").
    /// </summary>
    internal Func<DisclosureParts, Element>? Frame { get; init; }

    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "AccordionOptions";
        }

        var text = RecordText.Begin("AccordionOptions");
        return RecordText.End(text, PrintMembers(text));
    }
}
