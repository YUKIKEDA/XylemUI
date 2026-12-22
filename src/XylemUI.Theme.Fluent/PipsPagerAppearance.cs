namespace XylemUI.Theme.Fluent;

/// <summary>
/// The color of the selected page's pip in a Fluent pips pager (design §13.1, "The navigation group", "Theme"): Fluent v9's
/// <c>CarouselNav</c> has the same two, its default and its <c>appearance="brand"</c>.
/// </summary>
public enum PipsPagerAppearance : byte
{
    /// <summary>
    /// The text's color, as the other pips'.
    /// </summary>
    Neutral,

    /// <summary>
    /// The brand's color, which is the OS's accent color when the theme takes it.
    /// </summary>
    Brand,
}
