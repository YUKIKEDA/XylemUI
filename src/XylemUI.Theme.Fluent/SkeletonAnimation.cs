namespace XylemUI.Theme.Fluent;

/// <summary>
/// How a Fluent skeleton item moves (design §13.1, "Theme"): Fluent v9's SkeletonItem <c>animation</c> (react-skeleton's
/// useSkeletonItemStyles.styles.ts lines 12 to 75 at 1f59fc2). While the OS asks for less motion, neither moves and the item shows its
/// fill alone, where Fluent v9's single run of 0.01 ms ends (lines 46 to 49).
/// </summary>
public enum SkeletonAnimation : byte
{
    /// <summary>
    /// A shimmer of colorNeutralStencil2 between colorNeutralStencil1 crosses the item from left to right in 3 seconds along CSS's
    /// ease-in-out: the default.
    /// </summary>
    Wave,

    /// <summary>The fill's opacity goes from 1 to 0.4 and back in 1 second, each half along CSS's ease-in-out.</summary>
    Pulse,
}
