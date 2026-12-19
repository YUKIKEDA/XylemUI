namespace XylemUI.Primitives;

/// <summary>
/// The parts of an expander's header or of an accordion section's header that a theme dresses (design §13.1, "実装の 7b の作り"):
/// the node that takes the focus and the press, the box the app's header goes in, whether the content is open, and the motion of
/// its height. A theme's <see cref="ExpanderOptions.Frame"/> or <see cref="AccordionOptions.Frame"/> receives them once for each
/// header and returns the frame it puts around <see cref="Header"/>.
/// </summary>
internal sealed class DisclosureParts
{
    /// <summary>
    /// Initializes a new instance of the <see cref="DisclosureParts"/> class.
    /// </summary>
    /// <param name="button">The node that takes the focus and the press.</param>
    /// <param name="header">The box the app's header goes in.</param>
    /// <param name="isOpen">Whether the content is open, as the part reads it.</param>
    /// <param name="stays">Whether the section is open and cannot be closed; <see langword="null"/> for an expander.</param>
    public DisclosureParts(Element button, Element header, IReadOnlySignal<bool> isOpen, IReadOnlySignal<bool>? stays)
    {
        (Button, Header, IsOpen, Stays) = (button, header, isOpen, stays);
    }

    /// <summary>
    /// Gets the node that takes the focus and the press: the frame is its only child.
    /// </summary>
    public Element Button { get; }

    /// <summary>
    /// Gets the box the app's header goes in, which the frame holds.
    /// </summary>
    public Element Header { get; }

    /// <summary>
    /// Gets whether the content is open: true from the press that opens it, false from the press that closes it.
    /// </summary>
    public IReadOnlySignal<bool> IsOpen { get; }

    /// <summary>
    /// Gets whether an accordion's section is open and cannot be closed, which disables its header; <see langword="null"/> for an
    /// expander.
    /// </summary>
    public IReadOnlySignal<bool>? Stays { get; }

    /// <summary>
    /// Gets or sets the function called with the factor of the content's height, from 0 closed to 1 open, each time it changes;
    /// <see langword="null"/> for none.
    /// </summary>
    public Action<float>? Moved { get; set; }
}
