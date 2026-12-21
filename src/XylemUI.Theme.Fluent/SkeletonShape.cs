namespace XylemUI.Theme.Fluent;

/// <summary>
/// The shape of a Fluent skeleton item (design §13.1, "Theme"): Fluent v9's SkeletonItem <c>shape</c> (react-skeleton's
/// useSkeletonItemStyles.styles.ts lines 99 to 153 at 1f59fc2).
/// </summary>
public enum SkeletonShape : byte
{
    /// <summary>As wide as its parent and the size high, with corners of 4: the default.</summary>
    Rectangle,

    /// <summary>A square of the size, with square corners.</summary>
    Square,

    /// <summary>A circle of the size.</summary>
    Circle,
}
