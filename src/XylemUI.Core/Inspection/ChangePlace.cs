namespace XylemUI;

/// <summary>
/// A line of the app's code.
/// </summary>
/// <param name="Method">The type and the method, as <c>App.Counter</c>.</param>
/// <param name="File">The full path of the file as the build wrote it, or <see langword="null"/> without the app's symbols.</param>
/// <param name="Line">The line, from 1; 0 without a file.</param>
internal sealed record ChangePlace(string Method, string? File, int Line);
