namespace XylemUI.Theme.Fluent;

/// <summary>
/// The fill of a Fluent skeleton item (design §13.1, "Theme"): Fluent v9's SkeletonItem <c>appearance</c> (react-skeleton's
/// useSkeletonItemStyles.styles.ts lines 52 to 93 at 1f59fc2).
/// </summary>
public enum SkeletonAppearance : byte
{
    /// <summary>colorNeutralStencil1, with the shimmer of colorNeutralStencil2: the default.</summary>
    Opaque,

    /// <summary>colorNeutralStencil1Alpha, with a shimmer of colorNeutralStencil1Alpha that fades into the item at its ends.</summary>
    Translucent,
}
