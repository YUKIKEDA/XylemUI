// The tool xylemui-devtools (design §12.6): the commands of a terminal, and the server of an AI agent (xylemui-devtools mcp).
using System.Text;
using XylemUI.DevToolsCli;

var finder = new AppFinder(TimeProvider.System);
string? app = Environment.GetEnvironmentVariable(AppFinder.AppVariable);
CommandLine? mcp = null;
if (args is [CommandLine.Mcp, ..] && !args.Contains("--help"))
{
    try
    {
        mcp = CommandLine.Read(args);
    }
    catch (ToolException)
    {
        // The run below writes the error.
    }
}

if (mcp is not null)
{
    await McpTools.ServeAsync(finder, mcp.App ?? app, CancellationToken.None);
    return ExitCode.Success;
}

// A pipe or a file gets UTF-8. On a Windows console .NET writes UTF-16 through WriteConsoleW with this encoding, and leaves the
// console's code page, which the terminal's next program uses, as it is.
if (OperatingSystem.IsWindows() && !(Console.IsOutputRedirected && Console.IsErrorRedirected))
{
    Console.OutputEncoding = Encoding.Unicode;
}

await using TextWriter output = Console.IsOutputRedirected ? Utf8(Console.OpenStandardOutput()) : Console.Out;
await using TextWriter errors = Console.IsErrorRedirected ? Utf8(Console.OpenStandardError()) : Console.Error;
return await new Cli(finder, output, errors, TimeProvider.System, Environment.CurrentDirectory, app).RunAsync(args, CancellationToken.None);

static StreamWriter Utf8(Stream stream) => new(stream, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
