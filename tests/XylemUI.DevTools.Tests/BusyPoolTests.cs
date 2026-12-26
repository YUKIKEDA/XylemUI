using System.IO.Pipes;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;

namespace XylemUI.DevToolsTests;

// The tools' pipe in an app whose thread pool is busy (design §12.6, "外からの口"). Alone: the pool is that of every test in the process.
[CollectionDefinition(nameof(BusyPoolTests), DisableParallelization = true)]
[Collection(nameof(BusyPoolTests))]
public sealed class BusyPoolTests
{
    /// <summary>
    /// An app whose work holds every thread of the pool still takes a program's connection and tells what it is, one after another: the
    /// tool waits a second for that, and would say that no app runs.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Windows; the tools on an app, and more items on the thread pool than it has threads for, each of which waits for the test's end.
    ///
    /// Steps:
    /// - On threads of its own, connect three times and read the app's first line each time.
    ///
    /// Expected:
    /// - Three first lines.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Connect_WhileThePoolIsBusy()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Elsewhere .NET completes the wait for a connection on the pool.");
        await using HeadlessApp app = await HeadlessApp.StartAsync(() => Box());
        using var end = new ManualResetEventSlim();
        ThreadPool.GetMinThreads(out int threads, out _);
        using var busy = new CountdownEvent(threads * 8);
        for (int i = 0; i < busy.InitialCount; i++)
        {
            _ = ThreadPool.UnsafeQueueUserWorkItem(
                static wait =>
                {
                    wait.end.Wait();
                    _ = wait.busy.Signal();
                },
                (end, busy),
                preferLocal: false
            );
        }

        try
        {
            using var tools = new Tools(app);
            var lines = new List<string?>();
            for (int i = 0; i < 3; i++)
            {
                var program = new Thread(() =>
                {
                    using var pipe = new NamedPipeClientStream(".", tools.Name, PipeDirection.InOut);
                    try
                    {
                        pipe.Connect(5_000);
                    }
                    catch (TimeoutException)
                    {
                        lines.Add(null);
                        return;
                    }

                    using var reader = new StreamReader(pipe);
                    lines.Add(reader.ReadLine());
                })
                {
                    IsBackground = true,
                };
                program.Start();
                Assert.True(program.Join(TimeSpan.FromSeconds(10)), "Connected, but the app says nothing.");
            }

            Assert.All(lines, line => Assert.StartsWith("{\"protocol\":", line, StringComparison.Ordinal));
        }
        finally
        {
            end.Set();
            busy.Wait(TestContext.Current.CancellationToken);
        }
    }
}
