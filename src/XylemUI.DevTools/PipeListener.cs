using System.IO.Pipes;
using Microsoft.Win32.SafeHandles;

namespace XylemUI;

/// <summary>
/// Waits for the programs that connect to the tools' pipe (design §12.6, "外からの口"), one after another, on the thread that calls it: an
/// app whose work holds every thread of the thread pool must still take a connection, because a program waits a second for that. .NET ends
/// its own wait for a connection on the pool, so on Windows the wait is the OS's.
/// </summary>
/// <remarks>
/// There is an instance of the pipe for the next program at any time but between a connection and the next call of <see cref="Accept"/>.
/// Elsewhere than on Windows .NET's wait is used.
/// </remarks>
internal sealed class PipeListener : IDisposable
{
    private readonly string _name;

    // One of the two is the instance that waits: the handle on Windows, the stream elsewhere.
    private SafePipeHandle? _handle;
    private NamedPipeServerStream? _stream;

    /// <summary>
    /// Initializes a new instance of the <see cref="PipeListener"/> class, and opens the pipe.
    /// </summary>
    /// <param name="name">The pipe's name.</param>
    /// <exception cref="IOException">The pipe cannot be opened.</exception>
    /// <exception cref="UnauthorizedAccessException">Another program has a pipe of this name.</exception>
    public PipeListener(string name)
    {
        // The first instance's rights are those of the pipe: joined to a pipe that another program opened, this one would be open to
        // whom that program let in.
        _name = name;
        Open(first: true);
    }

    /// <summary>
    /// Waits for a program.
    /// </summary>
    /// <param name="stop">Ends the wait.</param>
    /// <returns>The connection, which is the caller's to close; <see langword="null"/> when the program left before the app took it.</returns>
    /// <exception cref="OperationCanceledException"><paramref name="stop"/> ended the wait.</exception>
    /// <exception cref="IOException">No further instance of the pipe can be opened.</exception>
    /// <exception cref="UnauthorizedAccessException">The system refuses a further instance.</exception>
    public NamedPipeServerStream? Accept(CancellationToken stop)
    {
        if (_handle is null && _stream is null)
        {
            Open(first: false);
        }

        if (OperatingSystem.IsWindows())
        {
            if (!WindowsPipe.WaitForConnection(_handle!, stop))
            {
                _handle!.Dispose();
                _handle = null;
                return null;
            }

            var connected = new NamedPipeServerStream(PipeDirection.InOut, isAsync: true, isConnected: true, _handle!);
            _handle = null;
            return connected;
        }

        NamedPipeServerStream stream = _stream!;
        try
        {
            stream.WaitForConnectionAsync(stop).GetAwaiter().GetResult();
        }
        catch (IOException)
        {
            stream.Dispose();
            _stream = null;
            return null;
        }

        _stream = null;
        return stream;
    }

    /// <summary>
    /// Closes the instance that waits.
    /// </summary>
    public void Dispose()
    {
        _handle?.Dispose();
        _stream?.Dispose();
    }

    private void Open(bool first)
    {
        if (OperatingSystem.IsWindows())
        {
            _handle = WindowsPipe.Open(_name, first);
        }
        else
        {
            _stream = new NamedPipeServerStream(
                _name,
                PipeDirection.InOut,
                NamedPipeServerStream.MaxAllowedServerInstances,
                PipeTransmissionMode.Byte,
                PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly | (first ? PipeOptions.FirstPipeInstance : PipeOptions.None)
            );
        }
    }
}
