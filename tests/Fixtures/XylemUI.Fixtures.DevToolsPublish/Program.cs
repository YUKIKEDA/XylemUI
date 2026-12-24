using System.IO.Pipes;
using XylemUI;
using XylemUI.Testing;

// Prints "open" when a program can connect to the pipe of this process while an app that enabled the tools runs, else "closed".
await HeadlessSession.Run(static async () =>
{
    DevTools.Enable();
    DevToolsSupport.RunStarted((UiDispatcher)UiDispatcher.Current);

    using var client = new NamedPipeClientStream(
        ".",
        $"xylemui-devtools-{Environment.ProcessId}",
        PipeDirection.InOut,
        PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly
    );
    try
    {
        // The server opens its pipe before RunStarted returns, so a pipe that is there is found at once.
        await client.ConnectAsync(TimeSpan.FromSeconds(1), CancellationToken.None);
        Console.WriteLine("open");
    }
    catch (TimeoutException)
    {
        Console.WriteLine("closed");
    }

    DevToolsSupport.Host?.RunEnded();
});
