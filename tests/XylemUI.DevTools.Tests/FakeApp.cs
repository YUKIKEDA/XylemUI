using System.IO.Pipes;
using System.Text;
using System.Text.Json;
using XylemUI.DevToolsCli;

namespace XylemUI.DevToolsTests;

// An app at the other end of the pipe that answers what a test tells it, without a window or a tree. It takes connections until it is
// disposed.
internal sealed class FakeApp : IAsyncDisposable
{
    private readonly CancellationTokenSource _stop = new();
    private readonly Func<JsonElement, string> _answer;
    private readonly string _pipeName;
    private readonly string _greeting;
    private readonly Task _serving;

    // The answer is a reply without its number: "result":… or "error":….
    public FakeApp(string prefix, int process, string name, Func<JsonElement, string>? answer = null, int protocol = 1)
    {
        _pipeName = prefix + process.ToString(System.Globalization.CultureInfo.InvariantCulture);
        _answer = answer ?? (_ => "\"result\":{}");
        _greeting =
            $$"""{"protocol":{{protocol}},"version":"1.2.3","app":"{{name}}","process":{{process}},"windows":[{"id":1,"title":"Main"}],"commands":["tree"]}""";
        NamedPipeServerStream first = OpenPipe(_pipeName);
        _serving = Task.Run(() => ServeAsync(first));
    }

    // The requests, in the order they came.
    public List<JsonElement> Requests { get; } = [];

    // What it does now, for a test that waited in vain.
    public string Doing { get; private set; } = "starts";

    public static string NewPrefix() => "xylemui-test-" + Guid.NewGuid().ToString("N")[..12] + "-";

    // On a clock that never passes, a slow machine loses no app. A test where nobody answers gives its own, and ends the wait.
    public static AppFinder Finder(string prefix, HeldClock? clock = null) => new(clock ?? new HeldClock(), prefix);

    // As DevToolsServer opens it: the tool answers to a pipe of the user only.
    public static NamedPipeServerStream OpenPipe(string name) =>
        OperatingSystem.IsWindows()
            ? new NamedPipeServerStream(PipeDirection.InOut, isAsync: true, isConnected: false, WindowsPipe.Open(name, first: false))
            : new(
                name,
                PipeDirection.InOut,
                NamedPipeServerStream.MaxAllowedServerInstances,
                PipeTransmissionMode.Byte,
                PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly
            );

    public async ValueTask DisposeAsync()
    {
        await _stop.CancelAsync();
        await _serving;
        _stop.Dispose();
    }

    private async Task ServeAsync(NamedPipeServerStream pipe)
    {
        NamedPipeServerStream next = pipe;
        var answering = new List<Task>();
        try
        {
            while (true)
            {
                bool connected = true;
                try
                {
                    Doing = "waits for a connection";
                    await next.WaitForConnectionAsync(_stop.Token);
                }
                catch (IOException)
                {
                    // The tool left before it was let in.
                    connected = false;
                }

                NamedPipeServerStream current = next;

                // Before this one closes, as the app does: the pipe is there at any time.
                next = OpenPipe(_pipeName);
                if (connected)
                {
                    answering.Add(ServeOneAsync(current));
                }
                else
                {
                    await current.DisposeAsync();
                }
            }
        }
        catch (OperationCanceledException)
        {
            await next.DisposeAsync();
        }

        await Task.WhenAll(answering);
    }

    private async Task ServeOneAsync(NamedPipeServerStream pipe)
    {
        await using (pipe)
        {
            try
            {
                await AnswerAsync(pipe);
            }
            catch (Exception exception) when (exception is IOException or OperationCanceledException)
            {
                // The tool left, or the app ends.
            }
        }
    }

    private async Task AnswerAsync(NamedPipeServerStream pipe)
    {
        Doing = "greets";
        await pipe.WriteAsync(Encoding.UTF8.GetBytes(_greeting + "\n"), _stop.Token);
        Doing = "waits for a request, or for the tool to leave";
        using var reader = new StreamReader(pipe, Encoding.UTF8, leaveOpen: true);
        while (await reader.ReadLineAsync(_stop.Token) is { } line)
        {
            using var json = JsonDocument.Parse(line);
            JsonElement request = json.RootElement.Clone();
            Requests.Add(request);
            string reply = "{\"id\":" + request.GetProperty("id").GetRawText() + "," + _answer(request) + "}\n";
            await pipe.WriteAsync(Encoding.UTF8.GetBytes(reply), _stop.Token);
        }
    }
}
