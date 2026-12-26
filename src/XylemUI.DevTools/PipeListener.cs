using System.IO.Pipes;
using Microsoft.Win32.SafeHandles;

namespace XylemUI;

/// <summary>
/// Waits for the programs that connect to the tools' pipe (design §12.6, "外からの口"), one after another, on the thread that calls it: an
/// app whose work holds every thread of the thread pool must still take a connection, because a program waits a second for that. .NET ends
/// its own wait for a connection on the pool, so on Windows the wait is the OS's.
/// </summary>
/// <remarks>
/// The instance for the next program is open before <see cref="Accept"/> gives a connection to its caller, who may close it at once: with
/// no instance open the pipe is gone, and elsewhere than on Windows that cuts off the programs that wait in its queue (Issue #2005).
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
            SafePipeHandle handle = _handle!;
            bool here = WindowsPipe.WaitForConnection(handle, stop);
            OpenNext();
            if (here)
            {
                return new NamedPipeServerStream(PipeDirection.InOut, isAsync: true, isConnected: true, handle);
            }

            handle.Dispose();
            return null;
        }

        NamedPipeServerStream stream = _stream!;
        bool connected = true;
        try
        {
            stream.WaitForConnectionAsync(stop).GetAwaiter().GetResult();
        }
        catch (IOException)
        {
            connected = false;
        }

        OpenNext();
        if (connected)
        {
            return stream;
        }

        stream.Dispose();
        return null;
    }

    /// <summary>
    /// Closes the instance that waits.
    /// </summary>
    public void Dispose()
    {
        _handle?.Dispose();
        _stream?.Dispose();
    }

    // One that cannot be opened is tried again, and the failure told, at the next call: the connection just taken is still served.
    private void OpenNext()
    {
        _handle = null;
        _stream = null;
        try
        {
            Open(first: false);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // Both stay null.
        }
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
