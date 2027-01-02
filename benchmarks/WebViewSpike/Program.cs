// The window of the spike of row WV1 (WebViewSpike.csproj): a line of XylemUI's text over a lower part that is a WebView2 page, or a
// gray box in the variant box; in the variant part, the page is XylemUI.WebView's element; in the variant zoom, a small page is zoomed and drawn again (ZoomPage.cs). `--report PATH` writes what the page variant saw and closes the window (run.ps1); `--mode M` picks what
// the page variant puts in the layer (WebPage.cs).
using XylemUI;
using XylemUI.Theme.Fluent;
using static XylemUI.Elements;

[assembly: WindowTheme(typeof(FluentRoot))]

namespace WebViewSpike;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        int at = Array.IndexOf(args, "--report");
        string? report = at >= 0 && at + 1 < args.Length ? args[at + 1] : null;
#if ZOOM
        int methodAt = Array.IndexOf(args, "--method");
        var zoom = new ZoomPage(
            report,
            methodAt >= 0 && methodAt + 1 < args.Length ? args[methodAt + 1] : "raster",
            args.Contains("--heavy"),
            Number(args, "--repeat", 0)
        )
        {
            MenuScale = Number(args, "--menu", 0),
            MenuRedrawn = args.Contains("--redrawn"),
            MenuForm = Word(args, "--form", "web"),
            MenuTarget = Word(args, "--target", "page"),
            Short = args.Contains("--short"),
            Moving = args.Contains("--moving"),
            MostPixels = Number(args, "--cap", 0) * 1_000_000,
        };
        if (args.Contains("--large"))
        {
            ZoomPage.Width = Number(args, "--width", 800);
            ZoomPage.Height = Number(args, "--height", 480);
        }

        return XylemApp.Run(
            () => Column(Box().Width(ZoomPage.Width).Height(ZoomPage.Height).FlexShrink(0).Draw(zoom.Draw)),
            new WindowOptions(ZoomPage.Title, 800, 600)
        );
#elif PART
        return XylemApp.Run(() => View(PartPage.Lower(report), 480), new WindowOptions(PartPage.Title, 800, 600));
#elif PAGE
        int modeAt = Array.IndexOf(args, "--mode");
        var page = new WebPage(report, modeAt >= 0 && modeAt + 1 < args.Length ? args[modeAt + 1] : "page");
        return XylemApp.Run(() => View(Box().FlexGrow(1).Draw(page.Draw), 480), new WindowOptions(WebPage.Title, 800, 600));
#else
        _ = report;
        return XylemApp.Run(() => View(Box().FlexGrow(1).Background(Color.FromRgb(0x404040)), 480), new WindowOptions("WebViewSpike", 800, 600));
#endif
    }

#if ZOOM
    private static string Word(string[] args, string name, string otherwise)
    {
        int at = Array.IndexOf(args, name);
        return at >= 0 && at + 1 < args.Length ? args[at + 1] : otherwise;
    }

    private static int Number(string[] args, string name, int otherwise)
    {
        int at = Array.IndexOf(args, name);
        return at >= 0 && at + 1 < args.Length ? int.Parse(args[at + 1], System.Globalization.CultureInfo.InvariantCulture) : otherwise;
    }
#endif

    // The lower part has a height of its own: the window's root does not stretch the column, so a part that only grew had a height of 0
    // (the first run on a PC with a screen reported "resized 1000x0").
    private static Element View(Element lower, float height) =>
        Column(Text("XylemUI draws this line; the page is below.").Padding(16), lower.Height(height));
}
