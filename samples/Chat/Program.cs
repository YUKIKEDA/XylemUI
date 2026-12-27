// The window of row CT1b's chat sample (design §13.1, "チャットの見本と吹き出し"): a conversation with canned answers that stream in, with
// no network and no key.
using XylemUI;
using XylemUI.Theme.Fluent;

[assembly: WindowTheme(typeof(FluentRoot))]

namespace Chat;

internal static class Program
{
    // XylemApp.Run needs the UI thread in COM's single-threaded apartment (design §7, "Touch and pen", I1c).
    [STAThread]
    private static int Main() =>
        XylemApp.Run(() => ChatApp.Root(new ChatModel(DateOnly.FromDateTime(DateTime.Now))), new WindowOptions("Chat", 560, 720));
}
