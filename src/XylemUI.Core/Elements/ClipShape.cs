namespace XylemUI;

/// <summary>
/// Writes the shape a node is cut to (<see cref="ElementExtensions.ClipToSize"/>).
/// </summary>
/// <param name="path">The builder to write the shape with, empty, in logical pixels from the top left of the node's border box. Do not keep
/// it after the call.</param>
/// <param name="size">The size of the node's border box.</param>
public delegate void ClipShape(PathBuilder path, Size size);
