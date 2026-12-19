namespace XylemUI.Theme.Fluent;

/// <summary>
/// The look of a Fluent avatar that is <see cref="AvatarActivity.Active"/> (design §13.1, "Avatar"): the <c>activeAppearance</c> of
/// Fluent v9's avatar.
/// </summary>
public enum AvatarActiveAppearance
{
    /// <summary>
    /// The default: a ring of the color's ring color around the avatar, with a gap as wide as the ring between them. The ring is
    /// <c>strokeWidthThick</c> up to the size 48, <c>strokeWidthThicker</c> up to 64, and <c>strokeWidthThickest</c> above.
    /// </summary>
    Ring,

    /// <summary>
    /// A shadow: <c>shadow4</c> up to the size 28, <c>shadow8</c> up to 48, <c>shadow16</c> up to 64, and <c>shadow28</c> above.
    /// </summary>
    Shadow,

    /// <summary>
    /// Both the ring and the shadow, the shadow cast by the ring.
    /// </summary>
    RingShadow,
}
