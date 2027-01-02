using System.Globalization;

namespace XylemUI.DevToolsCli;

/// <summary>
/// Finds the running apps that take a connection, and the one a command is for (design §12.6).
/// </summary>
/// <param name="time">The clock of the waits.</param>
/// <param name="prefix">What the names of the apps' pipes start with; the tests have one of their own.</param>
internal sealed class AppFinder(TimeProvider time, string prefix = AppFinder.PipePrefix)
{
    /// <summary>
    /// What an app's pipe is named, before its process number; the app's is <c>DevToolsHost.PipeName</c>.
    /// </summary>
    public const string PipePrefix = "xylemui-devtools-";

    /// <summary>
    /// The environment variable that names the app when the command line does not.
    /// </summary>
    public const string AppVariable = "XYLEMUI_DEVTOOLS_APP";

    /// <summary>
    /// Returns the one app a command is for.
    /// </summary>
    /// <param name="apps">The running apps.</param>
    /// <param name="wanted">A process number, when it has digits only, or an app's name, whatever its case; <see langword="null"/> or
    /// empty when none was given.</param>
    /// <param name="refused">The process numbers of the apps that refused this tool.</param>
    /// <returns>The app.</returns>
    /// <exception cref="ToolException">None fits, or more than one.</exception>
    public static AppInfo Choose(IReadOnlyList<AppInfo> apps, string? wanted, IReadOnlyList<string>? refused = null)
    {
        bool any = string.IsNullOrEmpty(wanted);
        bool byProcess = !any && wanted!.All(char.IsAsciiDigit);
        AppInfo[] fitting = [.. apps.Where(Fits)];

        // One that refused may be the app that is meant: its name is not known.
        if (fitting.Length == 0 && refused?.Count > 0 && (!byProcess || refused.Contains(wanted!)))
        {
            string which = byProcess ? wanted! : string.Join(", ", refused);
            string reason =
                $"The app of process {which} refused the connection. If it runs as administrator, open this terminal as administrator too. An app of another user takes no connection.";
            throw new ToolException(ExitCode.NoApp, "refused", reason, apps.Count > 0 ? apps : null);
        }

        if (apps.Count == 0)
        {
            throw new ToolException(
                ExitCode.NoApp,
                "no_app",
                "No XylemUI app of this user takes a connection. The app calls DevTools.Enable() before XylemApp.Run, and a published app keeps the tools with XylemUIDevToolsSupport=true."
            );
        }

        if (fitting.Length == 1)
        {
            return fitting[0];
        }

        if (fitting.Length == 0)
        {
            throw new ToolException(ExitCode.NoApp, "no_app", "No running app is \"" + wanted + "\".", apps);
        }

        string message = any
            ? "More than one app is running; choose one with --app and its process number or name, or with the variable " + AppVariable + "."
            : "More than one running app is \"" + wanted + "\"; choose one by its process number.";
        throw new ToolException(ExitCode.NoApp, "many_apps", message, fitting);

        bool Fits(AppInfo app) =>
            any
            || (
                byProcess ? app.Process.ToString(CultureInfo.InvariantCulture) == wanted : app.Name.Equals(wanted, StringComparison.OrdinalIgnoreCase)
            );
    }

    /// <summary>
    /// Returns the running apps.
    /// </summary>
    /// <param name="cancellation">Stops the search.</param>
    /// <returns>The apps, in the order of their process numbers.</returns>
    public async Task<IReadOnlyList<AppInfo>> ListAsync(CancellationToken cancellation)
    {
        (List<AppConnection> open, _) = await ConnectAllAsync(cancellation);
        await CloseAsync(open);
        return [.. open.Select(app => app.Info)];
    }

    /// <summary>
    /// Connects to the one app a command is for. An app given by its process number is connected to alone, so that no other app holds the
    /// command up; the others are asked only when it does not answer, for the error that lists what there is to choose from.
    /// </summary>
    /// <param name="wanted">As <see cref="Choose"/> takes it.</param>
    /// <param name="cancellation">Stops the search.</param>
    /// <returns>The connection, which the caller closes.</returns>
    /// <exception cref="ToolException">None fits, or more than one.</exception>
    public async Task<AppConnection> ConnectAsync(string? wanted, CancellationToken cancellation)
    {
        if (!string.IsNullOrEmpty(wanted) && wanted.All(char.IsAsciiDigit) && await ConnectToAsync(wanted, cancellation) is { } only)
        {
            return only;
        }

        (List<AppConnection> open, List<string> refused) = await ConnectAllAsync(cancellation);
        AppConnection? chosen = null;
        try
        {
            AppInfo app = Choose([.. open.Select(connection => connection.Info)], wanted, refused);
            chosen = open.First(connection => ReferenceEquals(connection.Info, app));
            return chosen;
        }
        finally
        {
            await CloseAsync(open.Where(connection => connection != chosen));
        }
    }

    private static async Task CloseAsync(IEnumerable<AppConnection> connections)
    {
        foreach (AppConnection connection in connections)
        {
            await connection.DisposeAsync();
        }
    }

    // The app of a process number; null when it has no pipe, refuses, or does not answer.
    private async Task<AppConnection?> ConnectToAsync(string process, CancellationToken cancellation)
    {
        if (!PipeNames().Contains(prefix + process, StringComparer.Ordinal))
        {
            return null;
        }

        AppConnection? app;
        try
        {
            app = await AppConnection.TryOpenAsync(prefix + process, time, cancellation);
        }
        catch (UnauthorizedAccessException)
        {
            return null;
        }

        if (app is not null && app.Info.Process.ToString(CultureInfo.InvariantCulture) != process)
        {
            await app.DisposeAsync();
            return null;
        }

        return app;
    }

    // At the same time: a pipe where nobody answers takes its whole limit.
    private async Task<(List<AppConnection> Open, List<string> Refused)> ConnectAllAsync(CancellationToken cancellation)
    {
        var refused = new List<string>();
        AppConnection?[] opened = await Task.WhenAll(PipeNames().ToArray().Select(OpenAsync));
        refused.Sort(StringComparer.Ordinal);
        return ([.. opened.OfType<AppConnection>().OrderBy(app => app.Info.Process)], refused);

        async Task<AppConnection?> OpenAsync(string name)
        {
            try
            {
                return await AppConnection.TryOpenAsync(name, time, cancellation);
            }
            catch (UnauthorizedAccessException)
            {
                lock (refused)
                {
                    refused.Add(name[prefix.Length..]);
                }

                return null;
            }
        }
    }

    // Windows lists the pipes as the files of one folder. Elsewhere .NET makes a socket in the temporary folder, under the pipe's name
    // after a prefix of its own (.NET 10.0.0, src/libraries/System.IO.Pipes/src/System/IO/Pipes/PipeStream.Unix.cs).
    private IEnumerable<string> PipeNames()
    {
        (string folder, string before) = OperatingSystem.IsWindows() ? (@"\\.\pipe\", string.Empty) : (Path.GetTempPath(), "CoreFxPipe_");
        return Directory.EnumerateFiles(folder, before + prefix + "*").Select(path => Path.GetFileName(path)[before.Length..]);
    }
}
