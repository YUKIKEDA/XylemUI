// The window of row DV5's Markdown (design §13.1, "Markdown"): a document read from Markdown, with the blocks, the marks, the
// extensions, and the HTML tags that the reader knows, shown by the document view.
using XylemUI;
using XylemUI.Theme.Fluent;

[assembly: WindowTheme(typeof(FluentRoot))]

namespace Markdown;

internal static class Program
{
    // XylemApp.Run needs the UI thread in COM's single-threaded apartment (design §7, "Touch and pen", I1c).
    [STAThread]
    private static int Main() => XylemApp.Run(MarkdownApp.Root, new WindowOptions("Markdown", 640, 720));
}
