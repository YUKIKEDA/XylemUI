using XylemUI;
using XylemUI.Testing;
using static XylemUI.Elements;

namespace XylemUI.WatchedApp;

// The app that XylemUI.HotReload.Tests runs under dotnet watch, in a headless window: its root prints a line each time it runs, and
// the test rewrites this file between the markers and reads the next line. It is an app: it uses
// XylemUI's public API only, but for the line that made its box, which an app has no way to ask for.
internal static class Program
{
    private static Signal<int>? _count;
    private static Signal<int>? _child;
    private static object? _typed;

    // The file the test names, to which each line also goes: it shows what the app did when dotnet watch's output does not.
    private static readonly string? Log = Environment.GetEnvironmentVariable("XYLEMUI_WATCHED_LOG");

    public static Task Main()
    {
        AppDomain.CurrentDomain.UnhandledException += (_, e) => Write($"watched: unhandled {e.ExceptionObject}");
        Write("watched: main");
        CreationPlaces.SetActive(true);
        return HeadlessSession.Run(async () =>
        {
            HeadlessApp app = await HeadlessApp.StartAsync(Root);
            string made = Made(app);
            Write(made);
            _count!.Set(5);
            _child!.Set(6);
            ((Signal<int>)_typed!).Set(8);
            Write("watched: ready");
            while (true)
            {
                await Task.Delay(50);
                _ = app.PumpAndSettle();
                if (Made(app) != made)
                {
                    made = Made(app);
                    Write(made);
                }

                foreach (ErrorReport report in HeadlessSession.TakeExceptions())
                {
                    Write($"watched: reported {report.Exception}");
                }
            }
        });
    }

    // The line that made the root's box, as the developer tools' "tree" answers it (design §12.6).
    private static string Made(HeadlessApp app) =>
        app.Core.Tree.PlaceOf(app.Core.Tree.Nodes.GetRef(app.Core.RootNode).FirstChild) is { } place
            ? $"watched: made {Path.GetFileName(place.File)}:{place.Line} {place.Method}"
            : "watched: made nowhere";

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
        Write($"watched: root label={label()} count={count.Get()} child={_child.Get()} added={added} typed={typed.Get()} mark={Mark()}");
        return Part();
    }

    private static Signal<int> Child()
    {
        var child = Signal.Create(0);
        // child: begin
        // child: end
        return child;
    }

    private static void Write(string line)
    {
        Console.WriteLine(line);
        if (Log is not null)
        {
            File.AppendAllText(Log, line + Environment.NewLine);
        }
    }

    // No edit touches it; the edit "child" moves it by a line.
    private static Element Part() => Box();

    // mark: begin
    private static int Mark() => 1;
    // mark: end
}
