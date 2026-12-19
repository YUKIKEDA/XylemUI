using XylemUI.RecordTextSwitches.Primitives;

namespace XylemUI.Primitives;

/// <summary>
/// Which way an expander opens (design §13.1, "Expander"; WinUI's <c>ExpandDirection</c>, <c>Expander.idl</c> lines 46 to 50).
/// </summary>
public enum ExpandDirection : byte
{
    /// <summary>The content opens below the header.</summary>
    Down,

    /// <summary>The content opens above the header.</summary>
    Up,
}

/// <summary>
/// How an expander opens and what assistive technology reads of its header (design §13.1, "The container group").
/// </summary>
public sealed record ExpanderOptions
{
    /// <summary>
    /// Gets which way the content opens; <see cref="ExpandDirection.Down"/> by default.
    /// </summary>
    public ExpandDirection Direction { get; init; }

    /// <summary>
    /// Gets the level of the heading the header is in, from 1; <see langword="null"/>, the default, puts the header in no heading.
    /// </summary>
    public int? HeadingLevel { get; init; }

    /// <summary>
    /// Gets how the content opens and closes; <see langword="null"/>, the default, opens and closes it at once.
    /// </summary>
    public ExpandMotion? Motion { get; init; }

    /// <summary>
    /// Gets the function that makes the frame of the header of an expander, inside the node that takes the focus and the press, around
    /// <see cref="DisclosureParts.Header"/>; <see langword="null"/>, the default, puts the header there alone. A theme sets it
    /// (design §13.1, "実装の 7b の作り").
    /// </summary>
    internal Func<DisclosureParts, Element>? Frame { get; init; }

    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "ExpanderOptions";
        }

        var text = RecordText.Begin("ExpanderOptions");
        return RecordText.End(text, PrintMembers(text));
    }
}
