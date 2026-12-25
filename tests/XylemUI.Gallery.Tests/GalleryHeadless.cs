using Gallery;
using XylemUI.Theme.Fluent;

namespace XylemUI.Gallery.Tests;

// What the Gallery's tests share: the window's options headless, the OS's appearances, and a folder of settings of its own, which
// the Gallery's "--settings" points at (design §13.3, "設定の保存").
internal static class GalleryHeadless
{
    public static readonly SystemAppearance Light = new(ColorScheme.Light, false, null, null);

    public static readonly SystemAppearance Dark = new(ColorScheme.Dark, false, null, null);

    // Windows' black high-contrast theme.
    public static readonly SystemAppearance HighContrast = new(
        ColorScheme.Dark,
        true,
        null,
        new HighContrastColors(
            Window: Color.FromRgb(0x000000),
            WindowText: Color.FromRgb(0xFFFFFF),
            Hotlight: Color.FromRgb(0x75E9FC),
            GrayText: Color.FromRgb(0xA6A6A6),
            Highlight: Color.FromRgb(0x8EE3F0),
            HighlightText: Color.FromRgb(0x263B50),
            ButtonFace: Color.FromRgb(0x000000),
            ButtonText: Color.FromRgb(0xFFFFFF)
        )
    );

    // The window of GalleryApp.Window: its size, its title bar, and its languages, with the OS's language and appearance.
    public static HeadlessOptions Options(string language = "en-US", SystemAppearance? appearance = null) =>
        new()
        {
            RootWrapper = FluentRoot.Wrap,
            SystemAppearance = appearance ?? Light,
            Width = GalleryApp.Window.Width,
            Height = GalleryApp.Window.Height,
            TitleBar = GalleryApp.Window.TitleBar,
            SupportedLocales = GalleryApp.Window.SupportedLocales,
            SystemLocales = [language],
        };

    // Starts the Gallery with the settings, and gives where it is, which the root function made, the window's theme, which
    // FluentRoot provides around the root function, and the window's words.
    public static async Task<Started> StartAsync(GallerySettings settings, HeadlessOptions options)
    {
        GalleryNavigation? nav = null;
        IReadOnlySignal<FluentTheme>? theme = null;
        IReadOnlySignal<GalleryStrings>? strings = null;
        HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
            {
                theme = FluentTheme.Current.Use();
                strings = GalleryStrings.Use();
                return GalleryApp.Root(nav = new GalleryNavigation(settings));
            },
            options
        );
        _ = app.PumpAndSettle();
        return new Started(app, nav!, theme!, strings!);
    }

    // The roles and the names of the accessibility tree, for the message of a test that fails.
    public static string Describe(HeadlessApp app) =>
        string.Join(
            "; ",
            Enum.GetValues<SemanticsRole>()
                .SelectMany(role => app.FindByRole(role).Select(e => $"{role} '{app.AccessibilityOf(e).Name}'"))
        );
}

// A started Gallery: the app, where it is, the window's theme, and the Gallery's words in the window's language.
internal sealed record Started(HeadlessApp App, GalleryNavigation Nav, IReadOnlySignal<FluentTheme> Theme, IReadOnlySignal<GalleryStrings> Strings);

// A folder of the temporary files, removed with what is in it at the end of the test.
internal sealed class TemporaryFolder : IDisposable
{
    public TemporaryFolder()
    {
        Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "xylemui-gallery-" + Guid.NewGuid().ToString("N"));
        _ = Directory.CreateDirectory(Path);
    }

    public string Path { get; }

    public string Settings => System.IO.Path.Combine(Path, "settings.json");

    public void Dispose() => Directory.Delete(Path, recursive: true);
}
