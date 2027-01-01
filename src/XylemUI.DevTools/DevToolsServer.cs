using System.Buffers;
using System.IO.Pipes;
using System.Numerics;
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

    /// <summary>
    /// How long a command that presses or types waits for the frames it asked for, and a screenshot for its frame (design §12.6).
    /// </summary>
    internal static readonly TimeSpan FrameLimit = TimeSpan.FromSeconds(1);

    /// <summary>
    /// How long a recording of the reasons goes on that nobody stops, although the program stays connected.
    /// </summary>
    internal static readonly TimeSpan RecordingLimit = TimeSpan.FromMinutes(5);

    /// <summary>
    /// How long the accessibility trees that the commands read stay after the last of them, so that commands in a row do not make them
    /// again (design §12.6).
    /// </summary>
    internal static readonly TimeSpan AccessibilityRest = TimeSpan.FromSeconds(1);

    // How often the wait looks: shorter than a frame at 120 Hz.
    private static readonly TimeSpan FramePoll = TimeSpan.FromMilliseconds(5);

    // How long the end of the app waits for the connections to close, which takes no longer than the OS needs to cancel a read.
    private static readonly TimeSpan CloseLimit = TimeSpan.FromSeconds(1);

    // How long the end of the app waits before it for the reply to the command that ended it: a program that does not read its replies
    // holds the end up no longer.
    private static readonly TimeSpan ReplyLimit = TimeSpan.FromMilliseconds(500);

    private static readonly JsonWriterOptions JsonOptions = new()
    {
        // A text in Japanese stays readable; the reader is a program, not a web page.
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    private readonly string _name;
    private readonly UiDispatcher _dispatcher;
    private readonly Func<IReadOnlyList<InspectedWindow>> _windows;
    private readonly Func<NamedPipeServerStream, bool> _isLocal;
    private readonly TimeProvider _time;
    private readonly TimeSpan _frameLimit;
    private readonly DevToolsCommands _commands;
    private readonly CancellationTokenSource _stop = new();

    // Ends the writes, which go on after _stop so that the command that ended the app gets its reply.
    private readonly CancellationTokenSource _cut = new();
    private Thread? _accepting;
    private int _connected;

    // Counts AccessibilityRest from the last command that read a tree; only the UI thread sets it.
    private ITimer? _rest;

    /// <summary>
    /// Initializes a new instance of the <see cref="DevToolsServer"/> class.
    /// </summary>
    /// <param name="name">The pipe's name.</param>
    /// <param name="dispatcher">The queue of the app's UI thread.</param>
    /// <param name="windows">Returns the app's open windows; called on any thread.</param>
    /// <param name="isLocal">Tells whether a client runs on this machine; <see langword="null"/> for <see cref="PipePeer.IsLocal"/>.</param>
    /// <param name="time">The clock of the waits for a frame; the system's when not given.</param>
    /// <param name="frameLimit">How long a command waits for the window's frames; <see cref="FrameLimit"/> when not given.</param>
    /// <param name="tried">The values that are tried on the app, which the tools' window changes too; its own when not given.</param>
    public DevToolsServer(
        string name,
        UiDispatcher dispatcher,
        Func<IReadOnlyList<InspectedWindow>> windows,
        Func<NamedPipeServerStream, bool>? isLocal = null,
        TimeProvider? time = null,
        TimeSpan? frameLimit = null,
        TriedParts? tried = null
    )
    {
        _name = name;
        _dispatcher = dispatcher;
        _windows = windows;
        _isLocal = isLocal ?? PipePeer.IsLocal;
        _time = time ?? TimeProvider.System;
        _frameLimit = frameLimit ?? FrameLimit;
        _commands = new DevToolsCommands(windows, tried);
    }

    /// <summary>
    /// Opens the pipe and waits for programs, off the calling thread.
    /// </summary>
    /// <exception cref="IOException">The pipe cannot be opened.</exception>
    /// <exception cref="UnauthorizedAccessException">Another program has a pipe of this name.</exception>
    public void Start()
    {
        var listener = new PipeListener(_name);

        // A thread of its own, not one of the pool: an app that keeps the pool busy is still found.
        _accepting = new Thread(() => Accept(listener)) { IsBackground = true, Name = "XylemUI.DevTools" };
        _accepting.Start();
    }

    /// <summary>
    /// Closes the pipe and every connection, and waits until they are closed, so that a later run of the process can open the pipe
    /// again. A command that waits for the UI thread gets no reply, so nothing here waits for that thread; a press or a key that ran, and
    /// ended the app, gets its reply first.
    /// </summary>
    public void Dispose()
    {
        _rest?.Dispose();
        _stop.Cancel();
        if (_accepting?.Join(ReplyLimit) == false)
        {
            _cut.Cancel();
            _ = _accepting.Join(CloseLimit);
        }
    }

    // The connections themselves go on in the thread pool, as their readers' continuations do.
    private void Accept(PipeListener listener)
    {
        var serving = new List<Task>();
        using (listener)
        {
            try
            {
                while (true)
                {
                    if (listener.Accept(_stop.Token) is { } pipe)
                    {
                        _ = serving.RemoveAll(static connection => connection.IsCompleted);
                        serving.Add(ServeAsync(pipe));
                    }
                }
            }
            catch (OperationCanceledException)
            {
                // The app ends.
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                // No further instance of the pipe can be opened: those connected stay, and the app is told.
                Report(exception);
            }
        }

        Task.WaitAll(serving);
    }

    private async Task ServeAsync(NamedPipeServerStream pipe)
    {
        // What a program records ends with its connection, however that ends.
        var connection = new Connection();
        _ = Interlocked.Increment(ref _connected);
        await using (pipe)
        {
            try
            {
                if (!_isLocal(pipe))
                {
                    return;
                }

                CancellationToken stop = _stop.Token;
                await pipe.WriteAsync(Greeting(), _cut.Token);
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
                        await pipe.WriteAsync(Error(null, error), _cut.Token);
                        return;
                    }

                    await pipe.WriteAsync(await AnswerAsync(line, connection, stop), _cut.Token);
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
            finally
            {
                if (connection.Recording is { } recording)
                {
                    StopLater(recording, atLimit: false);
                }

                if (Interlocked.Decrement(ref _connected) == 0)
                {
                    DropAccessibilityLater();
                }
            }
        }
    }

    // Without waiting for the UI thread, which may run no more items when the app ends.
    private void StopLater(ChangeRecording recording, bool atLimit) => _dispatcher.PostCallback(_ => recording.Stop(atLimit), null, fromTools: true);

    private void DropAccessibilityLater() => _dispatcher.PostCallback(_ => _commands.Accessibility.Stop(), null, fromTools: true);

    // On the UI thread.
    private void Run(DevToolsRequest request, Utf8JsonWriter json)
    {
        try
        {
            _commands.Run(request, json);
        }
        finally
        {
            if (_commands.Accessibility.IsReading)
            {
                _rest ??= _time.CreateTimer(
                    static server => ((DevToolsServer)server!).DropAccessibilityLater(),
                    this,
                    Timeout.InfiniteTimeSpan,
                    Timeout.InfiniteTimeSpan
                );
                _ = _rest.Change(AccessibilityRest, Timeout.InfiniteTimeSpan);
            }
        }
    }

    private void Report(Exception exception) =>
        _dispatcher.PostCallback(static error => ErrorReporting.Report((Exception)error!, ExceptionSource.Dispatch, "DevTools"), exception);

    // Whatever a command throws is the program's answer, not an error of the app.
    private async Task<ReadOnlyMemory<byte>> AnswerAsync(ReadOnlyMemory<byte> line, Connection connection, CancellationToken stop)
    {
        var request = new DevToolsRequest();
        try
        {
            request.Read(line.Span);
            DevToolsCommands.Check(request);
            return DevToolsInput.Has(request.Command) ? await InputAsync(request, stop)
                : TriedValues.Changes(request.Command) ? await ChangeStyleAsync(request, stop)
                : request.Command == "screenshot" ? await ScreenshotAsync(request, stop)
                : request.Command == "frames" ? await FramesAsync(request, stop)
                : request.Command == "invalidations_start" ? await StartRecordingAsync(request, connection, stop)
                : request.Command == "invalidations_stop" ? await StopRecordingAsync(request, connection, stop)
                : await OnUiAsync(() => Result(request, json => Run(request, json)), stop);
        }
        catch (DevToolsException error)
        {
            return Error(request.Id, error);
        }
        catch (Exception exception) when (!stop.IsCancellationRequested)
        {
            return Error(request.Id, new DevToolsException(DevToolsError.Failed, exception.GetType().Name + ": " + exception.Message));
        }
    }

    // Presses or types, then waits until no frame is asked for, so that the program's next command sees what the input changed. Out of a
    // batch: each input is a batch of its own.
    private async Task<ReadOnlyMemory<byte>> InputAsync(DevToolsRequest request, CancellationToken stop)
    {
        (InspectedWindow window, Action<Utf8JsonWriter>? fields, (NodeHandle, Vector2) target) = await OnUiAsync<(
            InspectedWindow,
            Action<Utf8JsonWriter>?,
            (NodeHandle, Vector2)
        )>(
            () =>
            {
                InspectedWindow found = _commands.WindowOf(request);
                return DevToolsInput.ScrollsFirst(found, request, out (NodeHandle, Vector2) away)
                    ? (found, null, away)
                    : (found, DevToolsInput.Run(found, request), away);
            },
            stop,
            batched: false
        );
        if (fields is null)
        {
            // The frame that scrolls, and those of what the scroll changed.
            _ = await SettleAsync(window, stop);
            fields = await OnUiAsync(() => DevToolsInput.PressScrolled(window, target), stop, batched: false);
        }

        bool settled;
        try
        {
            settled = await SettleAsync(window, stop);
        }
        catch (OperationCanceledException)
        {
            // The input ended the app, as a click on its Close button does: it ran, and no frame comes after it.
            settled = true;
        }

        return Result(request, json =>
        {
            json.WriteStartObject();
            json.WriteNumber("window", window.Id);
            fields(json);
            json.WriteBoolean("settled", settled);
            json.WriteEndObject();
        });
    }

    // Changes a value, then waits as an input does, so that a picture taken next shows it.
    private async Task<ReadOnlyMemory<byte>> ChangeStyleAsync(DevToolsRequest request, CancellationToken stop)
    {
        (InspectedWindow window, Action<Utf8JsonWriter> fields) = await OnUiAsync(
            () =>
            {
                InspectedWindow found = _commands.WindowOf(request);
                return (found, _commands.Tried.Change(found, request));
            },
            stop
        );
        bool settled = await SettleAsync(window, stop);
        return Result(request, json =>
        {
            json.WriteStartObject();
            json.WriteNumber("window", window.Id);
            fields(json);
            json.WriteBoolean("settled", settled);
            json.WriteEndObject();
        });
    }

    // Whether the window came to rest: false when it still asks for frames at the limit, as with an animation that does not end, and for
    // a hidden window, whose frames wait until it shows. A window that the input closed has no frame to wait for.
    private async Task<bool> SettleAsync(InspectedWindow window, CancellationToken stop)
    {
        long start = _time.GetTimestamp();
        while (true)
        {
            (bool open, bool requested, bool visible) = await OnUiAsync(
                () => (_windows().Contains(window), window.Core.Frames.IsFrameRequested, window.Core.Frames.IsVisible),
                stop
            );
            if (!open || !requested)
            {
                return true;
            }

            if (!visible || _time.GetElapsedTime(start) >= _frameLimit)
            {
                return false;
            }

            await Task.Delay(FramePoll, _time, stop);
        }
    }

    // Out of a batch: a window that does not show runs its frame inside the call, whose effects run between its layout passes.
    private async Task<ReadOnlyMemory<byte>> ScreenshotAsync(DevToolsRequest request, CancellationToken stop)
    {
        var taken = new TaskCompletionSource<Screenshot>(TaskCreationOptions.RunContinuationsAsynchronously);
        _ = await OnUiAsync(
            () =>
            {
                InspectedWindow window = _commands.WindowOf(request);
                window.Core.Frames.CaptureNextFrame(
                    (pixels, width, height) =>
                    {
                        if (pixels is null)
                        {
                            taken.SetException(new DevToolsException(DevToolsError.NotShown, "The window drew no picture."));
                        }
                        else
                        {
                            taken.SetResult(new Screenshot(window.Id, pixels, width, height, _commands.Tried.CountIn(window)));
                        }
                    }
                );
                return true;
            },
            stop,
            batched: false
        );
        Screenshot screenshot;
        try
        {
            screenshot = await taken.Task.WaitAsync(_frameLimit, _time, stop);
        }
        catch (TimeoutException)
        {
            throw new DevToolsException(DevToolsError.Failed, "The window drew no frame in 1 second.");
        }

        byte[] png = screenshot.ToPng();
        return Result(request, json =>
        {
            json.WriteStartObject();
            json.WriteNumber("window", screenshot.Window);
            json.WriteNumber("width", screenshot.Width);
            json.WriteNumber("height", screenshot.Height);
            DevToolsCommands.WriteTried(screenshot.Tried, json);
            json.WriteBase64String("png", png);
            json.WriteEndObject();
        });
    }

    // The times of the window's frames; with details, after the seconds asked for, in which each node is measured.
    private async Task<ReadOnlyMemory<byte>> FramesAsync(DevToolsRequest request, CancellationToken stop)
    {
        DevToolsFrames.Check(request);
        if (!request.Details)
        {
            return await OnUiAsync(() => Result(request, json => DevToolsFrames.Write(_commands.WindowOf(request), request, null, 0, json)), stop);
        }

        (InspectedWindow window, FrameLog log, int before) = await OnUiAsync(
            () =>
            {
                InspectedWindow found = _commands.WindowOf(request);
                FrameLog frames = DevToolsFrames.LogOf(found);
                if (frames.IsDetailed)
                {
                    throw new DevToolsException(DevToolsError.Failed, "The nodes of the window are being measured for another request.");
                }

                // Not in the times of the frames measured now.
                _commands.Accessibility.Stop();
                frames.StartDetails();
                return (found, frames, frames.Written);
            },
            stop
        );
        try
        {
            await Task.Delay(TimeSpan.FromSeconds(request.Seconds!.Value), _time, stop);
        }
        catch (OperationCanceledException)
        {
            // The app ends: the loop may run no more, and what was measured goes with it.
            _dispatcher.PostCallback(static state => ((FrameLog)state!).StopDetails(), log, fromTools: true);
            throw;
        }

        return await OnUiAsync(() => Result(request, json => DevToolsFrames.Write(window, request, log.StopDetails(), before, json)), stop);
    }

    private async Task<ReadOnlyMemory<byte>> StartRecordingAsync(DevToolsRequest request, Connection connection, CancellationToken stop)
    {
        ChangeRecording recording = await OnUiAsync(
            () =>
            {
                var made = new ChangeRecording(_commands.WindowOf(request), _time);
                made.Start();

                // Here and not after the wait: when the app ends during it, the connection still ends the recording.
                connection.Recording = made;
                return made;
            },
            stop
        );
        _ = StopAtLimitAsync(recording, stop);
        return Result(request, json =>
        {
            json.WriteStartObject();
            json.WriteNumber("window", recording.Window.Id);
            json.WriteNumber("limit", RecordingLimit.TotalSeconds);
            json.WriteEndObject();
        });
    }

    private async Task StopAtLimitAsync(ChangeRecording recording, CancellationToken stop)
    {
        await Task.Delay(RecordingLimit, _time, stop).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        StopLater(recording, atLimit: !stop.IsCancellationRequested);
    }

    private async Task<ReadOnlyMemory<byte>> StopRecordingAsync(DevToolsRequest request, Connection connection, CancellationToken stop)
    {
        ChangeRecording recording = connection.Recording
            ?? throw new DevToolsException(DevToolsError.Failed, "This connection started no recording.");
        connection.Recording = null;
        return await OnUiAsync(
            () =>
            {
                recording.Stop();
                return Result(request, json => DevToolsInvalidations.Write(recording, json));
            },
            stop
        );
    }

    // Runs work on the UI thread, between two frames, and gives its result or its exception back, also when the work ended the app.
    private async Task<T> OnUiAsync<T>(Func<T> work, CancellationToken stop, bool batched = true)
    {
        var done = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        _dispatcher.PostCallback(
            _ =>
            {
                try
                {
                    done.SetResult(work());
                }
                catch (Exception exception)
                {
                    done.SetException(exception);
                }
            },
            null,
            batched,
            fromTools: true
        );
        try
        {
            return await done.Task.WaitAsync(stop);
        }
        catch (OperationCanceledException) when (done.Task.IsCompleted)
        {
            return await done.Task;
        }
    }

    // A reply with a result; the caller writes its value.
    private static ReadOnlyMemory<byte> Result(DevToolsRequest request, Action<Utf8JsonWriter> value) =>
        Line(json =>
        {
            json.WriteNumber("id", request.Id!.Value);
            json.WritePropertyName("result");
            value(json);
        });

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
            if (error.Node is { } node)
            {
                json.WriteString("node", node);
            }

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

    // What lives as long as a program is connected.
    private sealed class Connection
    {
        public ChangeRecording? Recording { get; set; }
    }
}
