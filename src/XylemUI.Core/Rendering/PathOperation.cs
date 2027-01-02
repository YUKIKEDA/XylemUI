namespace XylemUI;

/// <summary>
/// What <see cref="PathGeometry.Combine"/> keeps of two shapes.
/// </summary>
public enum PathOperation : byte
{
    /// <summary>
    /// What is inside one of the shapes, or both.
    /// </summary>
    Union,

    /// <summary>
    /// What is inside both shapes.
    /// </summary>
    Intersect,

    /// <summary>
    /// What is inside the first shape and outside the second.
    /// </summary>
    Difference,

    /// <summary>
    /// What is inside one of the shapes and outside the other: both without what they share.
    /// </summary>
    Xor,
}
