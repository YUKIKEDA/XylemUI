using System.Globalization;

namespace NativeViews;

// Spike NV0 (row NV0, design §5.0.6 "確かめていないこと", Issue #172). One part per question; each part opens its own
// window, runs for --until seconds and closes by itself:
//   flip     1. an opaque window moves from CreateSwapChainForHwnd to DirectComposition while it shows frames
//   overlay  2. a second transparent swap chain above a visual, opened and closed
//   webview  3. opacity, a rounded clip and a transform on the WebView2's visual
//   keys     4. where keys and Japanese input go
//   uia      5. the UIA tree as it is
//   follow   (row NV1) how far a moving visual is from the window's picture, for the two orders of Present and Commit
// Parts webview, keys and uia need --loader <WebView2Loader.dll>; uia also needs --dump <uia-dump.ps1>.
internal static class Program
{
    // WebView2 and the capture need a single-threaded apartment on the UI thread.
    [STAThread]
    private static int Main(string[] args)
    {
        string? part = args.Length > 0 ? args[0] : null;
        double seconds = 10;
        string? loader = null;
        string? dump = null;
        for (int i = 1; i < args.Length - 1; i++)
        {
            switch (args[i])
            {
                case "--until":
                    seconds = double.Parse(args[++i], CultureInfo.InvariantCulture);
                    break;
                case "--loader":
                    loader = args[++i];
                    break;
                case "--dump":
                    dump = args[++i];
                    break;
            }
        }

        TimeSpan until = TimeSpan.FromSeconds(seconds);
        Report.Line("part_start", ("part", part), ("until_s", seconds));

        // The part closes by itself even when a wait in it never ends: 45 s past --until (WebView2's start included).
        var watchdog = new Thread(() =>
        {
            Thread.Sleep(until + TimeSpan.FromSeconds(45));
            Report.Line("part_watchdog", ("part", part));
            Environment.Exit(3);
        })
        {
            IsBackground = true,
        };
        watchdog.Start();
        try
        {
            switch (part)
            {
                case "flip":
                    FlipPart.Run(until);
                    break;
                case "overlay":
                    OverlayPart.Run(until);
                    break;
                case "follow":
                    FollowPart.Run(until);
                    break;
                case "webview":
                    WebViewPart.Run(until, loader ?? throw new ArgumentException("--loader is needed."));
                    break;
                case "keys":
                    KeysPart.Run(until, loader ?? throw new ArgumentException("--loader is needed."));
                    break;
                case "uia":
                    UiaPart.Run(
                        until,
                        loader ?? throw new ArgumentException("--loader is needed."),
                        dump ?? throw new ArgumentException("--dump is needed.")
                    );
                    break;
                default:
                    Console.Error.WriteLine("usage: NativeViews flip|overlay|webview|keys|uia --until <s> [--loader <path>] [--dump <path>]");
                    return 2;
            }
        }
        catch (Exception exception)
        {
            Report.Line("part_failed", ("part", part), ("error", exception.GetType().Name), ("message", exception.Message));
            return 1;
        }

        Report.Line("part_end", ("part", part));
        return 0;
    }
}
