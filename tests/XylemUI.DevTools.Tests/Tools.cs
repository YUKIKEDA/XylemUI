using System.IO.Pipes;
using System.Text.Json;

namespace XylemUI.DevToolsTests;

// The tools' pipe on a headless app, under a name of its own, so that tests of two processes do not meet.
internal sealed class Tools : IDisposable
{
    private readonly HeadlessApp _app;
    private readonly DevToolsServer _server;

    // The windows open now, numbered from 1 in the order they opened, until they close. With a clock of the frames, their frames and the
    // app's work are timed on it, as in an app that enabled the tools.
    public Tools(HeadlessApp app, Func<NamedPipeServerStream, bool>? isLocal = null, TimeProvider? time = null, TimeProvider? frames = null)
    {
        _app = app;
        if (frames is not null)
        {
            var work = new UiWork(frames);
            UiWork.Current = work;
            foreach (HeadlessWindow window in app.Windows)
            {
                window.Core.Frames.Log = new FrameLog(window.Core.Frames, work);
                work.Add(window.Core.Frames.Log);
            }
        }

        InspectedWindow[] windows = [.. app.Windows.Select((window, index) => new InspectedWindow(index + 1, "Headless", window.Core))];
        _server = new DevToolsServer(
            Name,
            HeadlessSession.Dispatcher,
            () => Array.FindAll(windows, window => !window.Core.IsClosed),
            isLocal,
            time ?? new PatientClock()
        );
        _server.Start();
    }

    public string Name { get; } = "xylemui-test-" + Guid.NewGuid().ToString("N")[..12];

    // The reply to a request that waits for the window's frames, which the headless app runs only when it is pumped.
    public static async Task<JsonElement> AskAsync(HeadlessApp app, PipeClient client, string request)
    {
        Task<JsonElement> reply = client.AskAsync(request);
        while (!reply.IsCompleted)
        {
            await Task.Delay(1, TestContext.Current.CancellationToken);
            _ = app.PumpAndSettle();
        }

        return await reply;
    }

    // A program that is connected, with the app's first line read.
    public async Task<PipeClient> ConnectAsync()
    {
        PipeClient client = await PipeClient.ConnectAsync(Name);
        _ = await client.ReadAsync();
        return client;
    }

    // A request that tries a value on the node with a test ID.
    public string SetRequest(string testId, string name, string value, bool isForAll = false) =>
        "{\"id\":1,\"command\":\"set_style\",\"node\":\""
        + NodeWriter.IdOf(_app.Find(testId).Node)
        + "\",\"name\":\""
        + name
        + "\",\"value\":\""
        + value
        + "\""
        + (isForAll ? ",\"all\":true}" : "}");

    public async Task<JsonElement> SetAsync(PipeClient client, string testId, string name, string value, bool isForAll = false) =>
        (await AskAsync(_app, client, SetRequest(testId, name, value, isForAll))).GetProperty("result");

    // Takes away what is tried on the node with a test ID.
    public async Task<JsonElement> UnsetAsync(PipeClient client, string testId) =>
        (
            await AskAsync(_app, client, "{\"id\":1,\"command\":\"unset_style\",\"node\":\"" + NodeWriter.IdOf(_app.Find(testId).Node) + "\"}")
        ).GetProperty("result");

    public void Dispose()
    {
        _server.Dispose();
        UiWork.Current = null;
        ChangeLog.Current = null;
        TriedStyles.SetActive(false);
    }

    // The system's clock with its limits 20 times as long, so that a reply does not become "in time or not" on a machine under load. The
    // waits between two looks, a few milliseconds, stay.
    private sealed class PatientClock : TimeProvider
    {
        private const int Times = 20;

        public override long GetTimestamp() => base.GetTimestamp() / Times;

        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period) =>
            base.CreateTimer(callback, state, dueTime >= TimeSpan.FromSeconds(1) ? dueTime * Times : dueTime, period);
    }
}
