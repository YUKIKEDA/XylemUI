using System.Buffers;
using System.IO.Pipes;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace XylemUI;

/// <summary>
/// The pipe that other programs of the same user connect to (design §12.6, "外からの口"). It reads and writes off the UI thread, and
/// runs each command on it, as one item of the app's queue: between two frames, in one batch.
/// </summary>
/// <remarks>
/// One line is one JSON object in UTF-8. The app speaks first: its version of the protocol, its name, its windows, and its commands.
/// After it, each request gets one reply with its number, <c>result</c> or <c>error</c>, in the order of the requests.
/// </remarks>
internal sealed class DevToolsServer : IDisposable
{
    /// <summary>
    /// The version of the protocol, which goes up when a program written for the one before would read a reply wrongly.
    /// </summary>
    public const int ProtocolVersion = 1;

    /// <summary>
    /// The most bytes of a request's line, 1 MiB.
    /// </summary>
    public const int MaxLineBytes = 1 << 20;

    // How long the end of the app waits for the connections to close, which takes no longer than the OS needs to cancel a read.
    private static readonly TimeSpan CloseLimit = TimeSpan.FromSeconds(1);

    private static readonly JsonWriterOptions JsonOptions = new()
    {
        // A text in Japanese stays readable; the reader is a program, not a web page.
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    private readonly string _name;
    private readonly UiDispatcher _dispatcher;
    private readonly Func<IReadOnlyList<InspectedWindow>> _windows;
    private readonly Func<NamedPipeServerStream, bool> _isLocal;
    private readonly DevToolsCommands _commands;
    private readonly CancellationTokenSource _stop = new();
    private Task _accepting = Task.CompletedTask;

    /// <summary>
    /// Initializes a new instance of the <see cref="DevToolsServer"/> class.
    /// </summary>
    /// <param name="name">The pipe's name.</param>
    /// <param name="dispatcher">The queue of the app's UI thread.</param>
    /// <param name="windows">Returns the app's open windows; called on any thread.</param>
    /// <param name="isLocal">Tells whether a client runs on this machine; <see langword="null"/> for <see cref="PipePeer.IsLocal"/>.</param>
    public DevToolsServer(
        string name,
        UiDispatcher dispatcher,
        Func<IReadOnlyList<InspectedWindow>> windows,
        Func<NamedPipeServerStream, bool>? isLocal = null
    )
    {
        _name = name;
        _dispatcher = dispatcher;
        _windows = windows;
        _isLocal = isLocal ?? PipePeer.IsLocal;
        _commands = new DevToolsCommands(windows);
    }

    /// <summary>
    /// Opens the pipe and waits for programs, off the calling thread.
    /// </summary>
    /// <exception cref="IOException">The pipe cannot be opened.</exception>
    /// <exception cref="UnauthorizedAccessException">Another program has a pipe of this name.</exception>
    public void Start()
    {
        // The first instance's rights are those of the pipe: joined to a pipe that another program opened, this one would be open to
        // whom that program let in.
        NamedPipeServerStream first = Open(first: true);

        // Task.Run: the loop's continuations must not come back to the UI thread.
        _accepting = Task.Run(() => AcceptAsync(first));
    }

    /// <summary>
    /// Closes the pipe and every connection, and waits until they are closed, so that a later run of the process can open the pipe
    /// again. A command that waits for the UI thread gets no reply, so nothing here waits for that thread.
    /// </summary>
    public void Dispose()
    {
        _stop.Cancel();
        _ = _accepting.Wait(CloseLimit);
    }

    private NamedPipeServerStream Open(bool first = false) =>
        OperatingSystem.IsWindows()
            ? WindowsPipe.Open(_name, first)
            : new(
                _name,
                PipeDirection.InOut,
                NamedPipeServerStream.MaxAllowedServerInstances,
                PipeTransmissionMode.Byte,
                PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly | (first ? PipeOptions.FirstPipeInstance : PipeOptions.None)
            );

    private async Task AcceptAsync(NamedPipeServerStream first)
    {
        NamedPipeServerStream pipe = first;
        var serving = new List<Task>();
        try
        {
            while (true)
            {
                bool connected = true;
                try
                {
                    await pipe.WaitForConnectionAsync(_stop.Token);
                }
                catch (IOException)
                {
                    // The program left before the app took its connection.
                    connected = false;
                }

                if (connected)
                {
                    _ = serving.RemoveAll(static connection => connection.IsCompleted);
                    serving.Add(ServeAsync(pipe));
                }
                else
                {
                    await pipe.DisposeAsync();
                }

                pipe = Open();
            }
        }
        catch (OperationCanceledException)
        {
            await pipe.DisposeAsync();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // No further instance of the pipe can be opened: those connected stay, and the app is told.
            Report(exception);
        }

        await Task.WhenAll(serving);
    }

    private async Task ServeAsync(NamedPipeServerStream pipe)
    {
        await using (pipe)
        {
            try
            {
                if (!_isLocal(pipe))
                {
                    return;
                }

                CancellationToken stop = _stop.Token;
                await pipe.WriteAsync(Greeting(), stop);
                var lines = new LineReader(pipe, MaxLineBytes);
                while (true)
                {
                    (LineStatus status, ReadOnlyMemory<byte> line) = await lines.ReadAsync(stop);
                    if (status == LineStatus.End)
                    {
                        return;
                    }

                    if (status == LineStatus.TooLong)
                    {
                        var error = new DevToolsException(
                            DevToolsError.LineTooLong,
                            "A request's line has at most 1 MiB; the app closes the connection."
                        );
                        await pipe.WriteAsync(Error(null, error), stop);
                        return;
                    }

                    await pipe.WriteAsync(await AnswerAsync(line, stop), stop);
                }
            }
            catch (Exception exception) when (exception is IOException or OperationCanceledException)
            {
                // The program left, or the app ends.
            }
            catch (Exception exception)
            {
                Report(exception);
            }
        }
    }

    private void Report(Exception exception) =>
        _dispatcher.PostCallback(static error => ErrorReporting.Report((Exception)error!, ExceptionSource.Dispatch, "DevTools"), exception);

    private async Task<ReadOnlyMemory<byte>> AnswerAsync(ReadOnlyMemory<byte> line, CancellationToken stop)
    {
        var request = new DevToolsRequest();
        try
        {
            request.Read(line.Span);
        }
        catch (DevToolsException error)
        {
            return Error(request.Id, error);
        }

        var reply = new TaskCompletionSource<ReadOnlyMemory<byte>>(TaskCreationOptions.RunContinuationsAsynchronously);
        _dispatcher.PostCallback(_ => reply.SetResult(Run(request)), null);
        return await reply.Task.WaitAsync(stop);
    }

    // On the UI thread. Whatever a command throws is the program's answer, not an error of the app.
    private ReadOnlyMemory<byte> Run(DevToolsRequest request)
    {
        try
        {
            return Line(json =>
            {
                json.WriteNumber("id", request.Id!.Value);
                json.WritePropertyName("result");
                _commands.Run(request, json);
            });
        }
        catch (DevToolsException error)
        {
            return Error(request.Id, error);
        }
        catch (Exception exception)
        {
            return Error(request.Id, new DevToolsException(DevToolsError.Failed, exception.GetType().Name + ": " + exception.Message));
        }
    }

    private ReadOnlyMemory<byte> Greeting() =>
        Line(json =>
        {
            json.WriteNumber("protocol", ProtocolVersion);
            json.WriteString("version", typeof(DevToolsServer).Assembly.GetName().Version?.ToString(3));
            json.WriteString("app", AppDomain.CurrentDomain.FriendlyName);
            json.WriteNumber("process", Environment.ProcessId);
            json.WriteStartArray("windows");
            foreach (InspectedWindow window in _windows())
            {
                json.WriteStartObject();
                json.WriteNumber("id", window.Id);
                json.WriteString("title", window.Title);
                json.WriteEndObject();
            }

            json.WriteEndArray();
            json.WriteStartArray("commands");
            foreach (string name in DevToolsCommands.Names)
            {
                json.WriteStringValue(name);
            }

            json.WriteEndArray();
        });

    private static ReadOnlyMemory<byte> Error(long? id, DevToolsException error) =>
        Line(json =>
        {
            if (id is { } number)
            {
                json.WriteNumber("id", number);
            }
            else
            {
                json.WriteNull("id");
            }

            json.WriteStartObject("error");
            json.WriteString("code", error.Code);
            json.WriteString("message", error.Message);
            json.WriteEndObject();
        });

    // One JSON object and the end of its line.
    private static ReadOnlyMemory<byte> Line(Action<Utf8JsonWriter> fields)
    {
        var bytes = new ArrayBufferWriter<byte>();
        using (var json = new Utf8JsonWriter(bytes, JsonOptions))
        {
            json.WriteStartObject();
            fields(json);
            json.WriteEndObject();
        }

        bytes.Write("\n"u8);
        return bytes.WrittenMemory;
    }
}
