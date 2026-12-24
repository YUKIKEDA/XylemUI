// The window of row B9's password field and number box (design §13.1, "文字の入力の組"), for the check with a screen reader
// (Narrator) on a real machine: the third implementation PR of row B9.
using XylemUI;

// No theme: the parts of row B9 have no look of their own yet, and with no WindowTheme the tests can run the sample's root in a
// window of theirs (a theme sets the windows' root wrapper once in a process).
// The parts' words in Japanese as well as English, so that a screen reader on a Japanese system reads the buttons' names and the
// problems in Japanese (PrimitiveStrings, design §4.11).
[assembly: MessageLocales("ja")]

namespace TextInput;

internal static class Program
{
    // XylemApp.Run needs the UI thread in COM's single-threaded apartment (design §7, "Touch and pen", I1c). "--locale <tag>" fixes
    // the window's locale whatever the user's languages are: the NVDA tests pass "--locale ja" and "--locale en" (Issues #1444 and
    // #1470), since a CI runner has English alone.
    [STAThread]
    private static int Main(string[] args) =>
        XylemApp.Run(
            TextInputApp.Root,
            new WindowOptions("TextInput", 560, 640)
            {
                SupportedLocales = [CldrLocales.En, CldrLocales.Ja],
                ResolveLocale = args is ["--locale", string tag] ? (_, _) => Locale.Parse(tag) : null,
            }
        );
}
