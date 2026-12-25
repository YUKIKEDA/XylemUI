using System.IO.Pipes;
using System.Text;
using System.Text.Json;

namespace XylemUI.DevToolsTests;

// A program at the other end of the tools' pipe. Its waits come back to the UI thread through the queue the tools' commands run in, so a
// test can wait for a reply. A reply that does not come fails the test after half a minute instead of hanging it.
internal sealed class PipeClient : IAsyncDisposable
{
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(30);

    private readonly NamedPipeClientStream _pipe;
    private readonly StreamReader _reader;

    private PipeClient(NamedPipeClientStream pipe)
    {
        _pipe = pipe;
        _reader = new StreamReader(pipe, Encoding.UTF8);
    }

    public static async Task<PipeClient> ConnectAsync(string name)
    {
        // Without .NET's mark, which on Windows asks for the wrong owner in a program run as administrator, as on CI: the pipe belongs to
        // the user (WindowsPipe).
        var pipe = new NamedPipeClientStream(".", name, PipeDirection.InOut, PipeOptions.Asynchronous);
        await pipe.ConnectAsync(Limit, TestContext.Current.CancellationToken);
        return new PipeClient(pipe);
    }

    // The next line; null when the app closed the connection.
    public Task<string?> ReadLineAsync() =>
        _reader.ReadLineAsync(TestContext.Current.CancellationToken).AsTask().WaitAsync(Limit, TestContext.Current.CancellationToken);

    public async Task<JsonElement> ReadAsync()
    {
        string line = await ReadLineAsync() ?? throw new EndOfStreamException("The app closed the connection.");
        using var json = JsonDocument.Parse(line);
        return json.RootElement.Clone();
    }

    public Task WriteAsync(string text) => WriteAsync(Encoding.UTF8.GetBytes(text));

    public Task WriteAsync(byte[] bytes) =>
        _pipe.WriteAsync(bytes, TestContext.Current.CancellationToken).AsTask().WaitAsync(Limit, TestContext.Current.CancellationToken);

    public async Task<JsonElement> AskAsync(string request)
    {
        await WriteAsync(request + "\n");
        return await ReadAsync();
    }

    // The reply's error code; fails when it is no error.
    public async Task<string?> ErrorOfAsync(string request) => (await AskAsync(request)).GetProperty("error").GetProperty("code").GetString();

    public ValueTask DisposeAsync()
    {
        _reader.Dispose();
        return _pipe.DisposeAsync();
    }
}
