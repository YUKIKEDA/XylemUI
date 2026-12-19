namespace XylemUI.Theme.Fluent;

/// <summary>
/// The shape of a Fluent avatar (design §13.1, "Avatar"): the <c>shape</c> of Fluent v9's avatar.
/// </summary>
public enum AvatarShape
{
    /// <summary>
    /// The default: a circle.
    /// </summary>
    Circular,

    /// <summary>
    /// A square with rounded corners: <c>borderRadiusSmall</c> up to the size 24, <c>borderRadiusMedium</c> up to 48,
    /// <c>borderRadiusLarge</c> up to 72, and <c>borderRadiusXLarge</c> above.
    /// </summary>
    Square,
}
