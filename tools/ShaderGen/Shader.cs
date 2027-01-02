namespace XylemUI.Tools.ShaderGen;

/// <summary>
/// One compiled shader: a member of the generated class, and what it is compiled from.
/// </summary>
/// <param name="Name">The member's name: a pixel shader's is its <c>PixelKind</c>, after "Stated" for the commands in a state and "Uneven" for those of an uneven one.</param>
/// <param name="Entry">The entry point in the source.</param>
/// <param name="Target">The shader model.</param>
/// <param name="Macros">The macros defined as 1.</param>
internal sealed record Shader(string Name, string Entry, string Target, string[] Macros);
