using System.Globalization;
using System.Text;
using System.Text.Json;

namespace XylemUI.DevToolsCli;

/// <summary>
/// Runs one command of the terminal: reads its arguments, asks the app, and writes the result (design §12.6).
/// </summary>
/// <param name="finder">Finds the apps.</param>
/// <param name="output">Where results go.</param>
/// <param name="errors">Where a person reads what went wrong.</param>
/// <param name="time">Names a picture's file, and is the clock of a recording.</param>
/// <param name="folder">Where a picture goes that has no name given, and what the paths of the code start from.</param>
/// <param name="app">The app that the environment names; <see langword="null"/> or empty for none.</param>
internal sealed class Cli(AppFinder finder, TextWriter output, TextWriter errors, TimeProvider time, string folder, string? app)
{
    /// <summary>
    /// Runs a command.
    /// </summary>
    /// <param name="arguments">The arguments, the command first.</param>
    /// <param name="cancellation">Stops it.</param>
    /// <returns>One of <see cref="ExitCode"/>'s constants.</returns>
    public async Task<int> RunAsync(IReadOnlyList<string> arguments, CancellationToken cancellation)
    {
        if (arguments.Count == 0)
        {
            await errors.WriteLineAsync(Help());
            return ExitCode.Usage;
        }

        if (arguments.TakeWhile(argument => argument != "--").Contains("--help"))
        {
            await output.WriteLineAsync(Help());
            return ExitCode.Success;
        }

        if (arguments is ["--version"])
        {
            await output.WriteLineAsync(Version);
            return ExitCode.Success;
        }

        bool json = CommandLine.AsksForJson(arguments);
        try
        {
            var line = CommandLine.Read(arguments);
            string result = line.Command is { } command ? await AskAsync(line, command, cancellation) : await ListAsync(line, cancellation);
            await output.WriteLineAsync(result);
            return ExitCode.Success;
        }
        catch (ToolException error)
        {
            await WriteAsync(error, json);
            return error.Exit;
        }
    }

    /// <summary>
    /// Gets the tool's version.
    /// </summary>
    public static string Version { get; } = typeof(Cli).Assembly.GetName().Version!.ToString(3);

    private static string Help()
    {
        var text = new StringBuilder("Looks into a running XylemUI app that called DevTools.Enable().").AppendLine().AppendLine();
        text.AppendLine("  apps").AppendLine("      Lists the running apps.");
        foreach (AppCommand command in AppCommand.Terminal)
        {
            text.Append("  ").Append(command.Name).Append(' ').AppendLine(command.Usage).Append("      ").AppendLine(command.Description);
        }

        text.AppendLine("  mcp").AppendLine("      Serves an AI agent over the standard input and output (Model Context Protocol).").AppendLine();
        text.AppendLine(
            "  --app <process number | name>  the app, when more than one is running; else the environment variable " + AppFinder.AppVariable
        );
        text.AppendLine("  --window <number>              the window; the first open one when not given");
        text.AppendLine("  --json                         writes the result, or the error, as one JSON value");
        text.AppendLine("  --                             what follows is a text, not an option").AppendLine();
        return text.Append("Ends with 0; 1 when the command failed, 2 when it is written wrongly, 3 when there is no one app to ask.").ToString();
    }

    private async Task<string> ListAsync(CommandLine line, CancellationToken cancellation)
    {
        IReadOnlyList<AppInfo> apps = await finder.ListAsync(cancellation);
        return line.IsJson ? Json.Text(json => AppInfo.Write(apps, json)) : TextFormat.Of(apps);
    }

    private async Task<string> AskAsync(CommandLine line, AppCommand command, CancellationToken cancellation)
    {
        await using AppConnection connection = await finder.ConnectAsync(line.App ?? app, cancellation);
        var result = AppResult.Of(
            command == AppCommand.Invalidations
                ? await RecordAsync(connection, line, cancellation)
                : await connection.AskAsync(command.Name, line.WriteFields, cancellation, line.Seconds)
        );
        JsonElement json = result.Png is { } png ? result.WithFile(Save(png, line.Out)) : result.Json;
        return line.IsJson ? Json.Text(json.WriteTo) : TextFormat.Of(command.Name, json, folder);
    }

    // The app ends the recording when this tool is stopped during the wait: the connection closes with it.
    private async Task<JsonElement> RecordAsync(AppConnection connection, CommandLine line, CancellationToken cancellation)
    {
        _ = await connection.AskAsync(AppCommand.StartInvalidations, line.WriteFields, cancellation);
        await Task.Delay(TimeSpan.FromSeconds(line.Seconds), time, cancellation);
        return await connection.AskAsync(AppCommand.StopInvalidations, static _ => { }, cancellation);
    }

    // A named file is written over. One without a name gets the time as its name, and a number when that is taken.
    private string Save(byte[] png, string? name)
    {
        try
        {
            if (name is not null)
            {
                string file = Path.GetFullPath(name, folder);
                File.WriteAllBytes(file, png);
                return file;
            }

            string stem = Path.Combine(folder, "xylemui-" + time.GetLocalNow().ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture));
            for (int number = 1; ; number++)
            {
                string file = stem + (number == 1 ? string.Empty : "-" + number.ToString(CultureInfo.InvariantCulture)) + ".png";
                if (!File.Exists(file))
                {
                    using var stream = new FileStream(file, FileMode.CreateNew, FileAccess.Write);
                    stream.Write(png);
                    return file;
                }
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            throw new ToolException(ExitCode.Failed, "cannot_write", "The picture cannot be written: " + exception.Message);
        }
    }

    private async Task WriteAsync(ToolException error, bool json)
    {
        if (json)
        {
            await output.WriteLineAsync(
                Json.Text(writer =>
                {
                    writer.WriteStartObject();
                    writer.WritePropertyName("error");
                    error.Error.WriteTo(writer);
                    writer.WriteEndObject();
                })
            );
            return;
        }

        await errors.WriteLineAsync(error.Message);
        if (error.Apps.Count > 0)
        {
            await errors.WriteLineAsync(TextFormat.Of(error.Apps));
        }
    }
}
