using System.IO.Pipes;
using System.Text.Json;

namespace XylemUI.DevToolsTests;

// The tools' pipe on a headless app, under a name of its own, so that tests of two processes do not meet.
internal sealed class Tools : IDisposable
{
    private readonly DevToolsServer _server;

    // With a clock of the frames, the app's frames and its work are timed on it, as in an app that enabled the tools.
    public Tools(HeadlessApp app, Func<NamedPipeServerStream, bool>? isLocal = null, TimeProvider? time = null, TimeProvider? frames = null)
    {
        if (frames is not null)
        {
            var work = new UiWork(frames);
            UiWork.Current = work;
            app.Core.Frames.Log = new FrameLog(app.Core.Frames, work);
            work.Add(app.Core.Frames.Log);
        }

        InspectedWindow[] windows = [new InspectedWindow(1, "Headless", app.Core)];
        _server = new DevToolsServer(Name, HeadlessSession.Dispatcher, () => windows, isLocal, time);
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

    public void Dispose()
    {
        _server.Dispose();
        UiWork.Current = null;
        ReactiveRuntime.Changes = null;
    }
}
