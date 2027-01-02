// The window of the spike of row WV1 (WebViewSpike.csproj): a line of XylemUI's text over a lower part that is a WebView2 page, or a
// gray box in the variant box. In the variant part the page is XylemUI.WebView's element: `--pointer` gives it the OS's input, at a
// zoom with `--zoom N` (PointerCheck.cs); `--follow` scrolls it and measures its drift (FollowCheck.cs); `--drop` takes a person's
// drops (DropCheck.cs). `--report PATH` writes what the window saw and closes it (run.ps1); `--mode M` picks what the page variant
// puts in the layer (WebPage.cs).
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
#if PART
        if (args.Contains("--drop"))
        {
            return XylemApp.Run(DropCheck.Root, new WindowOptions(DropCheck.Title, 800, 600));
        }

        if (args.Contains("--pointer"))
        {
            return XylemApp.Run(
                () => PointerCheck.Lower(report, Number(args, "--zoom", 1)),
                new WindowOptions(PointerCheck.Title, PointerCheck.Width, PointerCheck.Height)
            );
        }

        if (args.Contains("--follow"))
        {
            return XylemApp.Run(
                () => FollowCheck.Root(report, Number(args, "--seconds", 10), args.Contains("--heavy"), args.Contains("--busy")),
                new WindowOptions(FollowCheck.Title, 800, 600)
            );
        }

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

#if PART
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
