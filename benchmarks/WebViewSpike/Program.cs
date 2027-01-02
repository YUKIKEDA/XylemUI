// The window of the spike of row WV1 (WebViewSpike.csproj): a line of XylemUI's text over a lower part that is a WebView2 page, or a
// gray box in the variant box. `--report PATH` writes what the page variant saw and closes the window (run.ps1).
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
#if PAGE
        var page = new WebPage(report);
        return XylemApp.Run(() => View(Box().FlexGrow(1).Draw(page.Draw)), new WindowOptions(WebPage.Title, 800, 600));
#else
        _ = report;
        return XylemApp.Run(() => View(Box().FlexGrow(1).Background(Color.FromRgb(0x404040))), new WindowOptions("WebViewSpike", 800, 600));
#endif
    }

    // The lower part has a height of its own: the window's root does not stretch the column, so a part that only grew had a height of 0
    // (the first run on a PC with a screen reported "resized 1000x0").
    private static Element View(Element lower) => Column(Text("XylemUI draws this line; the page is below.").Padding(16), lower.Height(480));
}
