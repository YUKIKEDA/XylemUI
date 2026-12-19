namespace XylemUI.Theme.Fluent;

/// <summary>
/// How a Fluent avatar group lays its people out (design §13.1, "重ねたアバター"): the <c>layout</c> of Fluent v9's avatar group
/// (AvatarGroup.types.ts line 16).
/// </summary>
public enum AvatarGroupLayout
{
    /// <summary>
    /// The default: the avatars in a row with room between them.
    /// </summary>
    Spread,

    /// <summary>
    /// The avatars in a row, each one over the one before it, with a ring of <c>colorNeutralBackground2</c> around each.
    /// </summary>
    Stack,

    /// <summary>
    /// Up to three avatars cut into the slices of one circle, every person in the list the circle opens.
    /// </summary>
    Pie,
}
