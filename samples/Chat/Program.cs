// The window of row CT1b's chat sample (design §13.1, "チャットの見本と吹き出し"): a conversation with canned answers that stream in, with
// no network and no key.
using XylemUI;
using XylemUI.Theme.Fluent;

[assembly: WindowTheme(typeof(FluentRoot))]

// The parts' words in Japanese as well as English, so that a screen reader on a Japanese system reads the parts' roles and states in
// Japanese (PrimitiveStrings, design §4.11).
[assembly: MessageLocales("ja")]

namespace Chat;

internal static class Program
{
    // XylemApp.Run needs the UI thread in COM's single-threaded apartment (design §7, "Touch and pen", I1c). "--locale <tag>" fixes
    // the window's locale whatever the user's languages are: the NVDA tests pass "--locale ja" and "--locale en" (Issues #1444 and
    // #1470).
    [STAThread]
    private static int Main(string[] args) =>
        XylemApp.Run(
            () => ChatApp.Root(new ChatModel(DateOnly.FromDateTime(DateTime.Now))),
            new WindowOptions("Chat", 560, 720)
            {
                SupportedLocales = [CldrLocales.En, CldrLocales.Ja],
                ResolveLocale = args is ["--locale", string tag] ? (_, _) => Locale.Parse(tag) : null,
            }
        );
}
