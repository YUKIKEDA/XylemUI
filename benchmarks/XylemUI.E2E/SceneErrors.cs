namespace XylemUI.E2E;

// The exceptions the framework caught and went on from while a scene ran (ErrorReporting): a part that throws while it is made
// becomes an error node in its place, so a scene with one measures less than it names, with no failure of its own. Since the list
// box put scroll bars over its box (PR #1377), the column view's scene measured error nodes this way, with no row and no byte on any
// step, until the scroll bar on its own box (PR #1407) made it throw. Each report is still passed to the default handler; a scene
// that ran with any ends with exit code 3 and the first report on the standard error, so that scene-runs.ps1 records it.
internal static class SceneErrors
{
    private static int _count;
    private static ErrorReport? _first;

    // The exceptions reported so far, for a scene that stops on the first it finds.
    public static int Count => Volatile.Read(ref _count);

    public static void Watch() =>
        ErrorReporting.Handler = static report =>
        {
            if (Interlocked.Increment(ref _count) == 1)
            {
                _first = report;
            }

            ErrorReporting.DefaultHandler(report);
        };

    // The scene's exit code, or 3 when an exception was reported while it ran.
    public static int Finish(int exit)
    {
        if (_count == 0 || _first is not { } first)
        {
            return exit;
        }

        Console.Error.WriteLine($"{_count} exceptions were reported while the scene ran; the first, from {first.Source}: {first.Exception}");
        return 3;
    }
}
