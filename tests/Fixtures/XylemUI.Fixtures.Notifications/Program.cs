using XylemUI;

namespace XylemUI.Fixtures;

/// <summary>
/// One app of the check with two processes (design §6.0.3, "2 つのプロセス"). Its arguments are the app's ID and the process's
/// name. It writes "ready &lt;name&gt;" to its output once the loop runs, after Run has registered the activator, and
/// "activated &lt;name&gt; &lt;arguments&gt;" for each press COM gives it. A line "quit" on its input, or the end of the input, quits
/// the app, and Run revokes the activator as it returns.
/// </summary>
internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        string name = args[1];
        var app = new AppOptions
        {
            AppId = args[0],
            AppDisplayName = "XylemUI tests",
            NotificationActivated = press => Say($"activated {name} {press.Arguments}"),
        };
        return XylemApp.Run(() => Start(name), app);
    }

    private static void Start(string name)
    {
        SynchronizationContext loop = SynchronizationContext.Current!;
        loop.Post(_ => Say($"ready {name}"), null);
        var input = new Thread(() =>
        {
            while (Console.ReadLine() is { } line && line != "quit") { }

            loop.Post(static state => _ = XylemApp.Quit(), null);
        })
        {
            IsBackground = true,
        };
        input.Start();
    }

    private static void Say(string line)
    {
        Console.WriteLine(line);
        Console.Out.Flush();
    }
}
