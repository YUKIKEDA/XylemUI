namespace XylemUI;

/// <summary>
/// A width and a height in logical pixels.
/// </summary>
/// <param name="Width">The width.</param>
/// <param name="Height">The height.</param>
public readonly record struct Size(float Width, float Height)
{
    /// <inheritdoc/>
    public override string ToString() => "Size";
}
