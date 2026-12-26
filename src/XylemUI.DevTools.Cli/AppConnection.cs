using System.Globalization;
using System.IO.Pipes;
using System.Security.Principal;
using System.Text;
using System.Text.Json;

namespace XylemUI.DevToolsCli;

/// <summary>
/// A connection to a running app, which answers one request at a time.
/// </summary>
internal sealed class AppConnection : IAsyncDisposable
{
    /// <summary>
    /// The version of the protocol that this tool speaks; the app's is <c>DevToolsServer.ProtocolVersion</c>.
    /// </summary>
    public const int ProtocolVersion = 1;

    // How long a probe waits for an app that is there, to let it in and then to greet: it does both off its UI thread, so a busy app
    // answers too.
    private static readonly TimeSpan ConnectLimit = TimeSpan.FromSeconds(1);

    // Longer than any command takes, and short enough to end when the app hangs.
    private static readonly TimeSpan ReplyLimit = TimeSpan.FromSeconds(30);

    private readonly NamedPipeClientStream _pipe;
    private readonly StreamReader _reader;
    private readonly TimeProvider _time;
    private long _lastId;

    private AppConnection(NamedPipeClientStream pipe, StreamReader reader, AppInfo info, TimeProvider time)
    {
        _pipe = pipe;
        _reader = reader;
        Info = info;
        _time = time;
    }

    /// <summary>
    /// Gets what the app said of itself.
    /// </summary>
    public AppInfo Info { get; }

    /// <summary>
    /// Connects to the app of a pipe.
    /// </summary>
    /// <param name="pipeName">The pipe's name.</param>
    /// <param name="time">The clock of the waits.</param>
    /// <param name="cancellation">Stops the wait.</param>
    /// <param name="user">The security identifier, on Windows, of the user whose apps it connects to; the user of this tool when not
    /// given.</param>
    /// <returns>The connection; <see langword="null"/> when no app of this user answers there, as with what a crashed app left.</returns>
    /// <exception cref="UnauthorizedAccessException">The system refuses: the app is another user's, or it runs as administrator and this
    /// tool does not.</exception>
    public static async Task<AppConnection?> TryOpenAsync(string pipeName, TimeProvider time, CancellationToken cancellation, string? user = null)
    {
        // A pipe that another user opened under the same name gets no request. On Windows .NET's mark for that asks for the owner that
        // Windows gives to what this tool makes, which is not the user when the tool runs as administrator; the pipe is the user's.
        PipeOptions check = OperatingSystem.IsWindows() ? PipeOptions.None : PipeOptions.CurrentUserOnly;
        var pipe = new NamedPipeClientStream(".", pipeName, PipeDirection.InOut, PipeOptions.Asynchronous | check);
        var reader = new StreamReader(pipe, Encoding.UTF8);
        try
        {
            try
            {
                // One attempt before the clock runs: a tool that a crowded machine lets run late would give up without having tried, and
                // an app that waits for a connection lets it in at once.
                await pipe.ConnectAsync(TimeSpan.Zero, cancellation);
            }
            catch (TimeoutException)
            {
                using var wait = new CancellationTokenSource(ConnectLimit, time);
                using var stopWait = CancellationTokenSource.CreateLinkedTokenSource(wait.Token, cancellation);
                await pipe.ConnectAsync(stopWait.Token);
            }

            using var limit = new CancellationTokenSource(ConnectLimit, time);
            using var stop = CancellationTokenSource.CreateLinkedTokenSource(limit.Token, cancellation);
            string? line = IsOfUser(pipe, user) ? await reader.ReadLineAsync(stop.Token) : null;
            if (line is not null && AppInfo.Read(line) is { } info)
            {
                return new AppConnection(pipe, reader, info, time);
            }
        }
        catch (Exception exception) when (exception is IOException or OperationCanceledException && !cancellation.IsCancellationRequested)
        {
            // Nobody is there.
        }
        catch
        {
            reader.Dispose();
            throw;
        }

        reader.Dispose();
        return null;
    }

    /// <summary>
    /// Sends a request and waits for its reply.
    /// </summary>
    /// <param name="command">The command's name.</param>
    /// <param name="fields">Writes the command's fields.</param>
    /// <param name="cancellation">Stops the wait; no further request can be sent then.</param>
    /// <param name="seconds">How long the app measures before it answers, which the wait is longer by.</param>
    /// <returns>The result.</returns>
    /// <exception cref="ToolException">The app answered with an error, speaks another protocol, or is gone.</exception>
    public async Task<JsonElement> AskAsync(string command, Action<Utf8JsonWriter> fields, CancellationToken cancellation, int seconds = 0)
    {
        if (Info.Protocol != ProtocolVersion)
        {
            throw new ToolException(
                ExitCode.NoApp,
                "other_protocol",
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"The app speaks version {Info.Protocol} of the protocol and this tool version {ProtocolVersion}; use the xylemui-devtools of the app's XylemUI, {Info.Version}."
                )
            );
        }

        long id = ++_lastId;
        ReadOnlyMemory<byte> request = Json.Bytes(json =>
        {
            json.WriteStartObject();
            json.WriteNumber("id", id);
            json.WriteString("command", command);
            fields(json);
            json.WriteEndObject();
        });
        TimeSpan limit = ReplyLimit + TimeSpan.FromSeconds(seconds);
        string? line;
        try
        {
            await _pipe.WriteAsync(request, cancellation);
            await _pipe.WriteAsync("\n"u8.ToArray(), cancellation);
            line = await _reader.ReadLineAsync(cancellation).AsTask().WaitAsync(limit, _time, cancellation);
        }
        catch (TimeoutException)
        {
            throw ToolException.Disconnected(string.Create(CultureInfo.InvariantCulture, $"The app did not answer in {limit.TotalSeconds} seconds."));
        }
        catch (IOException)
        {
            line = null;
        }

        return line is null ? throw ToolException.Disconnected("The app closed the connection.") : Read(line, id);
    }

    /// <inheritdoc/>
    public ValueTask DisposeAsync()
    {
        _reader.Dispose();
        return _pipe.DisposeAsync();
    }

    private static bool IsOfUser(NamedPipeClientStream pipe, string? user)
    {
        if (!OperatingSystem.IsWindows())
        {
            return true;
        }

        using WindowsIdentity current = WindowsIdentity.GetCurrent();
        return pipe.GetAccessControl().GetOwner(typeof(SecurityIdentifier))?.Value is { } owner && owner == (user ?? current.User?.Value);
    }

    // An error without a number is one the app could not read the request of; it is this request's, the only one sent.
    private static JsonElement Read(string line, long id)
    {
        JsonElement error;
        try
        {
            using var document = JsonDocument.Parse(line);
            JsonElement reply = document.RootElement;
            if (!reply.TryGetProperty("error", out error))
            {
                return reply.GetProperty("id").GetInt64() == id
                    ? reply.GetProperty("result").Clone()
                    : throw ToolException.Disconnected("The app answered another request.");
            }

            error = error.Clone();
            _ = error.GetProperty("code").GetString();
            _ = error.GetProperty("message").GetString();
        }
        catch (Exception exception) when (exception is JsonException or InvalidOperationException or KeyNotFoundException or FormatException)
        {
            throw ToolException.Disconnected("The app answered what is no reply: " + exception.Message);
        }

        throw ToolException.Of(error);
    }
}
