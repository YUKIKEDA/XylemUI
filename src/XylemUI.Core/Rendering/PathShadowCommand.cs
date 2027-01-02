namespace XylemUI;

/// <summary>
/// The shadow of a path, read from a <see cref="DisplayList"/> (design §5.0, "How the shadow of a path is drawn"). It is valid until the
/// list is written again.
/// </summary>
internal readonly ref struct PathShadowCommand
{
    private readonly ref readonly PathRecord _shape;
    private readonly ref readonly PathRecord _cast;
    private readonly ref readonly PathShadowRecord _shadow;

    /// <summary>
    /// Initializes a new instance of the <see cref="PathShadowCommand"/> struct.
    /// </summary>
    /// <param name="index">The index of the shape in the list's paths.</param>
    /// <param name="shape">The shape, in which the shadow is not drawn.</param>
    /// <param name="cast">The shape moved by the offset, at the scale of the picture that is blurred.</param>
    /// <param name="shadow">The blur, and what the shadow reaches.</param>
    /// <param name="color">The color.</param>
    internal PathShadowCommand(
        int index,
        ref readonly PathRecord shape,
        ref readonly PathRecord cast,
        ref readonly PathShadowRecord shadow,
        Color color
    )
    {
        Index = index;
        _shape = ref shape;
        _cast = ref cast;
        _shadow = ref shadow;
        Color = color;
    }

    /// <summary>Gets the index of the shape in the list's paths.</summary>
    internal int Index { get; }

    /// <summary>Gets the shape, in which the shadow is not drawn.</summary>
    internal ref readonly PathRecord Shape => ref _shape;

    /// <summary>Gets the shape moved by the offset, at the scale of the picture that is blurred.</summary>
    internal ref readonly PathRecord Cast => ref _cast;

    /// <summary>Gets the blur, and what the shadow reaches.</summary>
    internal ref readonly PathShadowRecord Shadow => ref _shadow;

    /// <summary>Gets the color.</summary>
    internal Color Color { get; }
}
