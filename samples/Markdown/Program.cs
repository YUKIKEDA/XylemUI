// The window of row DV5's Markdown (design §13.1, "Markdown"): a document read from Markdown, with the blocks, the marks, the
// extensions, and the HTML tags that the reader knows, shown by the document view; with `--append-cost`, the measurement of an
// append (AppendCost.cs).
using XylemUI;
using XylemUI.Theme.Fluent;

[assembly: WindowTheme(typeof(FluentRoot))]

namespace Markdown;

internal static class Program
{
    // XylemApp.Run needs the UI thread in COM's single-threaded apartment (design §7, "Touch and pen", I1c). `--append-cost`
    // opens no window and writes the cost of an append (AppendCost.cs).
    [STAThread]
    private static int Main(string[] args) =>
        args.Contains("--append-cost") ? AppendCost.Run() : XylemApp.Run(MarkdownApp.Root, new WindowOptions("Markdown", 640, 720));
}
