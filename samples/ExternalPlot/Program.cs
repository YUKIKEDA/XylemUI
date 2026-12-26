// A plot that the app draws with its own D3D11 code, inside a window of XylemUI's elements (design §5.0.5, row XS1).
using XylemUI;

namespace ExternalPlot;

internal static class Program
{
    // XylemApp.Run needs the UI thread in COM's single-threaded apartment (design §7, "Touch and pen", I1c).
    [STAThread]
    private static int Main() => XylemApp.Run(ExternalPlotApp.Root, new WindowOptions("ExternalPlot", 640, 400));
}
