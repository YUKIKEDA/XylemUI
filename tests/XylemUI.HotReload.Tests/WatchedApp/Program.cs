using XylemUI;
using XylemUI.Testing;
using static XylemUI.Elements;

namespace XylemUI.WatchedApp;

// The app that XylemUI.HotReload.Tests runs under dotnet watch, in a headless window: its root prints a line each time it runs, and
// the test rewrites this file between the markers and reads the next line. It is an app: it uses XylemUI's public API only.
internal static class Program
{
    private static Signal<int>? _count;
    private static Signal<int>? _child;
    private static object? _typed;

    public static Task Main() =>
        HeadlessSession.Run(async () =>
        {
            HeadlessApp app = await HeadlessApp.StartAsync(Root);
            _count!.Set(5);
            _child!.Set(6);
            ((Signal<int>)_typed!).Set(8);
            Console.WriteLine("watched: ready");
            while (true)
            {
                await Task.Delay(50);
                _ = app.PumpAndSettle();
                foreach (ErrorReport report in HeadlessSession.TakeExceptions())
                {
                    Console.WriteLine($"watched: reported {report.Exception}");
                }
            }
        });

    private static Element Root()
    {
        // added: begin
        string added = "none";
        // added: end
        var count = Signal.Create(0);
        _count = count;
        _child = Child();
        // typed: begin
        var typed = Signal.Create(1);
        // typed: end
        _typed = typed;
        // label: begin
        Func<string> label = () => "first";
        // label: end
        Console.WriteLine($"watched: root label={label()} count={count.Get()} child={_child.Get()} added={added} typed={typed.Get()} mark={Mark()}");
        return Box();
    }

    private static Signal<int> Child()
    {
        var child = Signal.Create(0);
        // child: begin
        // child: end
        return child;
    }

    // mark: begin
    private static int Mark() => 1;
    // mark: end
}
