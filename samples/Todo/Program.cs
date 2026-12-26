// The todo list of row V3c (design §2.7): items added by a button, marked done, removed, filtered, and reversed, in a scroll view.
using XylemUI;

// The parts' words in Japanese as well as English, so that the names of the keys in the field's menu follow a Japanese system
// (PrimitiveStrings, design §4.11; issue #1448).
[assembly: MessageLocales("ja")]

namespace Todo;

internal static class Program
{
    // XylemApp.Run needs the UI thread in COM's single-threaded apartment (design §7, "Touch and pen", I1c). "--locale <tag>" fixes
    // the window's locale whatever the user's languages are: the NVDA tests pass "--locale ja" and "--locale en" (Issues #1444 and
    // #1470), since a CI runner has English alone.
    [STAThread]
    private static int Main(string[] args)
    {
        var options = new WindowOptions("Todo", 420, 360)
        {
            SupportedLocales = [CldrLocales.En, CldrLocales.Ja],
            ResolveLocale = args is ["--locale", string tag] ? (_, _) => Locale.Parse(tag) : null,
        };
        return XylemApp.Run(() => TodoApp.Start(options));
    }
}
