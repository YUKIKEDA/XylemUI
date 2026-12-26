using System.IO.Pipes;
using System.Text.Json;

namespace XylemUI.DevToolsTests;

// The tools' pipe on a headless app, under a name of its own, so that tests of two processes do not meet.
internal sealed class Tools : IDisposable
{
    private readonly DevToolsServer _server;

    // The windows open now, numbered from 1 in the order they opened, until they close. With a clock of the frames, their frames and the
    // app's work are timed on it, as in an app that enabled the tools.
    public Tools(HeadlessApp app, Func<NamedPipeServerStream, bool>? isLocal = null, TimeProvider? time = null, TimeProvider? frames = null)
    {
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
