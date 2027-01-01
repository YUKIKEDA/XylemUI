namespace XylemUI;

/// <summary>
/// How a path of a list is drawn in a frame (design §5.0, "Small paths painted once"), which <see cref="PathImages"/> decides.
/// </summary>
internal enum PathForm : byte
{
    /// <summary>By the paths' shaders, from its cells.</summary>
    Cells,

    /// <summary>From its image in the glyph atlas.</summary>
    Image,

    /// <summary>Painted on the CPU as the frame is drawn, for that draw alone: until the paths' shaders are ready.</summary>
    Painted,

    /// <summary>Not at all: a transform flattens it.</summary>
    None,
}
