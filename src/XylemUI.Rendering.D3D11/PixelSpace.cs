namespace XylemUI.Rendering.D3D11;

/// <summary>
/// The space of the commands a pixel shader draws. Each <see cref="PixelKind"/> has a shader for each: what one space needs for its
/// antialiasing costs the others nothing.
/// </summary>
internal enum PixelSpace : byte
{
    /// <summary>Outside every state: physical pixels.</summary>
    Plain,

    /// <summary>In a state (row R4d) whose transform and clips scale alike in every direction, such as a clip, a turn, or a zoom.</summary>
    Stated,

    /// <summary>In a state whose transform, or the transform of one of whose clips, scales x and y differently (Issue #1886).</summary>
    Uneven,
}
