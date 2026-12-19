namespace XylemUI.Theme.Fluent;

/// <summary>
/// Where a Fluent accordion's chevron lies in its header (design §13.1, "Accordion の値", row B3's Q3): Fluent v9's
/// <c>expandIconPosition</c> (react-accordion's AccordionHeader.types.ts line 6).
/// </summary>
public enum ExpandIconPosition : byte
{
    /// <summary>
    /// Before the header's content, the default: the chevron points to the end while closed and down while open.
    /// </summary>
    Start,

    /// <summary>
    /// At the header's end: the chevron points down while closed and up while open.
    /// </summary>
    End,
}
