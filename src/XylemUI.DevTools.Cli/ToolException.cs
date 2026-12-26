using System.Text.Json;

namespace XylemUI.DevToolsCli;

/// <summary>
/// A command that failed: the kind of error, which a program tells apart, and the number the tool ends with.
/// </summary>
internal sealed class ToolException : Exception
{
    /// <summary>
    /// Initializes a new instance of the <see cref="ToolException"/> class for an error of the tool itself.
    /// </summary>
    /// <param name="exitCode">One of <see cref="ExitCode"/>'s constants.</param>
    /// <param name="code">The kind of error.</param>
    /// <param name="message">What a person reads.</param>
    /// <param name="apps">The apps to choose from.</param>
    public ToolException(int exitCode, string code, string message, IReadOnlyList<AppInfo>? apps = null)
        : base(message)
    {
        Exit = exitCode;
        Apps = apps ?? [];
        Error = Json.Element(json =>
        {
            json.WriteStartObject();
            json.WriteString("code", code);
            json.WriteString("message", message);
            if (apps is not null)
            {
                json.WritePropertyName("apps");
                AppInfo.Write(apps, json);
            }

            json.WriteEndObject();
        });
    }

    private ToolException(int exitCode, JsonElement error, string message)
        : base(message)
    {
        Exit = exitCode;
        Apps = [];
        Error = error;
    }

    /// <summary>
    /// Gets the number the tool ends with.
    /// </summary>
    public int Exit { get; }

    /// <summary>
    /// Gets the apps to choose from, when the error is that none or several fit.
    /// </summary>
    public IReadOnlyList<AppInfo> Apps { get; }

    /// <summary>
    /// Gets the error as <c>--json</c> and MCP write it: <c>code</c>, <c>message</c>, and what else belongs to the kind.
    /// </summary>
    public JsonElement Error { get; }

    /// <summary>
    /// Makes the exception of an error that the app answered with, whose fields it keeps.
    /// </summary>
    /// <param name="error">The reply's error.</param>
    /// <returns>The exception.</returns>
    public static ToolException Of(JsonElement error) =>
        new(
            error.GetProperty("code").GetString() == "bad_request" ? ExitCode.Usage : ExitCode.Failed,
            error,
            error.GetProperty("message").GetString() ?? string.Empty
        );

    /// <summary>
    /// Makes the exception of a command that is written wrongly.
    /// </summary>
    /// <param name="message">What is wrong.</param>
    /// <returns>The exception.</returns>
    public static ToolException Usage(string message) => new(ExitCode.Usage, "usage", message);

    /// <summary>
    /// Makes the exception of an app that does not answer.
    /// </summary>
    /// <param name="message">What happened.</param>
    /// <returns>The exception.</returns>
    public static ToolException Disconnected(string message) => new(ExitCode.NoApp, "no_connection", message);
}
