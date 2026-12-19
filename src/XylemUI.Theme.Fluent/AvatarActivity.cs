namespace XylemUI.Theme.Fluent;

/// <summary>
/// Whether a Fluent avatar shows that the person is active (design §13.1, "Avatar"): the <c>active</c> of Fluent v9's avatar.
/// </summary>
public enum AvatarActivity
{
    /// <summary>
    /// The default: the avatar as it is.
    /// </summary>
    Unset,

    /// <summary>
    /// Active: the avatar takes the look of <see cref="AvatarOptions.ActiveAppearance"/>, and assistive technology reads that it is
    /// active.
    /// </summary>
    Active,

    /// <summary>
    /// Inactive: the avatar shrinks to 0.875 of its size and takes the opacity 0.8, and assistive technology reads that it is
    /// inactive.
    /// </summary>
    Inactive,
}
