namespace XylemUI.Theme.Fluent;

/// <summary>
/// The size of a Fluent accordion's headers (design §13.1, "Accordion の値", row B3's Q3): Fluent v9's <c>size</c> of the
/// <c>AccordionHeader</c> (react-accordion's AccordionHeader.types.ts line 5), which sets the header's least height and its text.
/// It is apart from the density: the headers keep their size in <see cref="Density.Compact"/>.
/// </summary>
public enum AccordionSize : byte
{
    /// <summary>
    /// The small headers: at least 32 high, with text of 12 on lines of 20.
    /// </summary>
    Small,

    /// <summary>
    /// The medium headers, the default: at least 44 high, with the text of <see cref="FluentTypography.Body1"/>.
    /// </summary>
    Medium,

    /// <summary>
    /// The large headers: at least 44 high, with text of 16 on lines of 22.
    /// </summary>
    Large,

    /// <summary>
    /// The extra-large headers: at least 44 high, with text of 20 on lines of 28.
    /// </summary>
    ExtraLarge,
}
