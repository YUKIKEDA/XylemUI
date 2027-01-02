namespace XylemUI;

/// <summary>
/// What decides the direction each paragraph of a text is read in (design §4.2, "段落の向き"). Where the lines are placed does not
/// follow it: they start at the side the layout's direction starts at (<see cref="TextAlignment"/>).
/// </summary>
public enum TextReadingOrder : byte
{
    /// <summary>
    /// The first character of the paragraph that has a direction, as a letter has: a paragraph of Arabic is read right to left in a
    /// Japanese app. A paragraph with none, of digits or marks alone, follows the layout's direction. The default.
    /// </summary>
    Content,

    /// <summary>
    /// The layout's direction, whatever the text is: for a file's path or a product's number, whose order would otherwise change
    /// with its characters.
    /// </summary>
    Layout,
}
