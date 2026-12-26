// An app that enables the developer tools (row DT4a, design §12.6), for the check with a screen reader (NVDA) of their window, which F12
// opens: its tree, and the values of the part that is selected.
using XylemUI;
using XylemUI.Theme.Fluent;

[assembly: WindowTheme(typeof(FluentRoot))]

// The app's own parts in Japanese as well as English; the tools' window is in English (design §12.6).
[assembly: MessageLocales("ja")]

namespace Inspected;

internal static class Program
{
    // XylemApp.Run needs the UI thread in COM's single-threaded apartment (design §7, "Touch and pen", I1c). "--locale <tag>" fixes
    // the window's locale whatever the user's languages are, as the NVDA tests pass it.
    [STAThread]
    private static int Main(string[] args)
    {
        DevTools.Enable();
        return XylemApp.Run(
            InspectedApp.Root,
            new WindowOptions("Inspected", 400, 200)
            {
                SupportedLocales = [CldrLocales.En, CldrLocales.Ja],
                ResolveLocale = args is ["--locale", string tag] ? (_, _) => Locale.Parse(tag) : null,
            }
        );
    }
}
