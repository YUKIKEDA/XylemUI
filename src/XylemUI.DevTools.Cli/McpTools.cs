using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace XylemUI.DevToolsCli;

/// <summary>
/// The server of the command <c>mcp</c>: the commands of the terminal as the tools of an AI agent (design §12.6).
/// </summary>
internal static class McpTools
{
    /// <summary>
    /// Returns what the server says of itself, and its tools.
    /// </summary>
    /// <param name="finder">Finds the apps.</param>
    /// <param name="app">The app that a call without <c>app</c> is for; <see langword="null"/> or empty when none was given.</param>
    /// <param name="recording">The connection of a recording, which the caller closes with the server.</param>
    /// <returns>The options.</returns>
    public static McpServerOptions Options(AppFinder finder, string? app, KeptConnection recording) =>
        new()
        {
            ServerInfo = new Implementation { Name = "xylemui-devtools", Version = Cli.Version },
            ServerInstructions =
                "Looks into running XylemUI apps and gives them input. A node's number, as 42.7, stays the same while the node lives. After click, press, and type, settled tells whether the window came to rest.",
            ToolCollection =
            [
                new AppTool(finder, null, app, recording),
                .. AppCommand.All.Select(command => new AppTool(finder, command, app, recording)),
            ],
        };

    /// <summary>
    /// Serves an agent over the standard input and output until the input ends.
    /// </summary>
    /// <param name="finder">Finds the apps.</param>
    /// <param name="app">As <see cref="Options"/> takes it.</param>
    /// <param name="cancellation">Stops it.</param>
    /// <returns>The end of the service.</returns>
    public static async Task ServeAsync(AppFinder finder, string? app, CancellationToken cancellation)
    {
        await using var recording = new KeptConnection();
        McpServerOptions options = Options(finder, app, recording);
        await using var transport = new StdioServerTransport(options);
        await using McpServer server = McpServer.Create(transport, options);
        await server.RunAsync(cancellation);
    }
}
