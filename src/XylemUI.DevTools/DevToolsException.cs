namespace XylemUI;

/// <summary>
/// A request that the developer tools cannot answer; its reply is an error.
/// </summary>
/// <param name="code">What kind of error it is, one of the values of <see cref="DevToolsError"/>.</param>
/// <param name="message">What is wrong, for a person.</param>
internal sealed class DevToolsException(string code, string message) : Exception(message)
{
    /// <summary>
    /// Gets what kind of error it is.
    /// </summary>
    public string Code { get; } = code;
}
