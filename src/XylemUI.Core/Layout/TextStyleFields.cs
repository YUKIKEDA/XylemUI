namespace XylemUI;

/// <summary>
/// The fields of a text style that a container gives the text leaves below it, one bit each (design §3.2, "The text style a
/// container gives"): the four of the font, the size, the line height, the alignment of the lines (design §4.12), the trimming
/// (design §4.13), the spacing of punctuation (design §4.14), and the reading order (design §4.2). The color and the language are not among them.
/// </summary>
[Flags]
internal enum TextStyleFields : ushort
{
    /// <summary>
    /// No field.
    /// </summary>
    None = 0,

    /// <summary>
    /// The font's family.
    /// </summary>
    Family = 1 << 0,

    /// <summary>
    /// The font's weight.
    /// </summary>
    Weight = 1 << 1,

    /// <summary>
    /// The font's slant.
    /// </summary>
    Slant = 1 << 2,

    /// <summary>
    /// The font's stretch.
    /// </summary>
    Stretch = 1 << 3,

    /// <summary>
    /// The size.
    /// </summary>
    Size = 1 << 4,

    /// <summary>
    /// The line height.
    /// </summary>
    LineHeight = 1 << 5,

    /// <summary>
    /// The alignment of the lines (design §4.12), which is no part of the key the layout measures by (<see cref="TextStyleKey"/>).
    /// </summary>
    Alignment = 1 << 6,

    /// <summary>
    /// How the text is trimmed and the most lines it shows (design §4.13), one value, which is no part of the key the layout measures
    /// by either.
    /// </summary>
    Trimming = 1 << 7,

    /// <summary>
    /// The spacing of punctuation (design §4.14), which the text is shaped with: a new value shapes it again.
    /// </summary>
    Spacing = 1 << 8,

    /// <summary>
    /// What decides the direction of the paragraphs (design §4.2), which the text is shaped with: a new value shapes it again.
    /// </summary>
    ReadingOrder = 1 << 9,

    /// <summary>
    /// Every field.
    /// </summary>
    All = Family | Weight | Slant | Stretch | Size | LineHeight | Alignment | Trimming | Spacing | ReadingOrder,
}
