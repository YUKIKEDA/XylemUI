using Gallery;
using XylemUI;
using XylemUI.Theme.Fluent;

[assembly: WindowTheme(typeof(FluentRoot))]
[assembly: MessageLocales("ja")]
[assembly: Messages("Gallery.GalleryStrings", Template = "en", Directory = "l10n")]

/// <summary>
/// The entry of the XylemUI Gallery (design §13.3).
/// </summary>
internal static class Program
{
    // XylemApp.Run needs the UI thread in COM's single-threaded apartment (design §7, "Touch and pen", I1c). "--settings <folder>"
    // keeps the settings in another folder than the user's, as the end-to-end tests do (design §13.3, "設定の保存").
    [STAThread]
    private static int Main(string[] args)
    {
        GallerySettings settings = GallerySettings.Load(args is ["--settings", string folder] ? folder : GallerySettings.UserFolder);
        return XylemApp.Run(() => GalleryApp.Root(settings), GalleryApp.Window);
    }
}
