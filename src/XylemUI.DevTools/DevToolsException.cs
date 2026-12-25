namespace XylemUI;

/// <summary>
/// A request that the developer tools cannot answer; its reply is an error.
/// </summary>
/// <param name="code">What kind of error it is, one of the values of <see cref="DevToolsError"/>.</param>
/// <param name="message">What is wrong, for a person.</param>
/// <param name="node">The number of the node the error is about; <see langword="null"/> for none.</param>
internal sealed class DevToolsException(string code, string message, string? node = null) : Exception(message)
{
    /// <summary>
    /// Gets what kind of error it is.
    /// </summary>
    public string Code { get; } = code;

    /// <summary>
    /// Gets the number of the node the error is about.
    /// </summary>
    public string? Node { get; } = node;
}
