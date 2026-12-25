using Gallery;
using XylemUI.Testing.D3D11;
using XylemUI.Testing.XUnit;
using static XylemUI.Gallery.Tests.GalleryHeadless;

namespace XylemUI.Gallery.Tests;

// The pictures of the Gallery's pages whose look the owner checks (Issue #1795, questions 2, 3, 7, 8, 9, and 12): the home page with
// and without recent controls and favorites, a control's page, a results page, and the settings page, in the OS's light, dark, and
// high-contrast appearances.
public sealed class GalleryGoldenTests
{
    /// <summary>
    /// Each page matches its golden in each of the OS's appearances.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The Gallery headless at 1,200 by 800 with WARP, in English, the theme following the OS's appearance: light, dark, or
    ///   Windows' black high-contrast theme. For "home", Button and SplitButton were visited and HoldButton is a favorite; for
    ///   "home-empty" there are none.
    ///
    /// Steps:
    /// - Open the page: the home page, Button's page, the results of "split", or the settings page; compare the frame with the
    ///   golden.
    ///
    /// Expected:
    /// - The frame matches gallery-{page}-{appearance}.png.
    /// </remarks>
    /// <param name="page">The page.</param>
    /// <param name="appearance">The OS's appearance: light, dark, or high-contrast.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData("home", "light")]
    [InlineData("home", "dark")]
    [InlineData("home", "high-contrast")]
    [InlineData("home-empty", "light")]
    [InlineData("home-empty", "dark")]
    [InlineData("home-empty", "high-contrast")]
    [InlineData("button", "light")]
    [InlineData("button", "dark")]
    [InlineData("button", "high-contrast")]
    [InlineData("results", "light")]
    [InlineData("results", "dark")]
    [InlineData("results", "high-contrast")]
    [InlineData("settings", "light")]
    [InlineData("settings", "dark")]
    [InlineData("settings", "high-contrast")]
    public async Task Page_EachAppearance_MatchesItsGolden(string page, string appearance)
    {
        GallerySettings settings = GallerySettings.Load(null);
        if (page == "home")
        {
            settings.Visit("SplitButton");
            settings.Visit("Button");
            settings.SetFavorite("HoldButton", true);
        }

        SystemAppearance os = appearance switch
        {
            "light" => Light,
            "dark" => Dark,
            _ => HighContrast,
        };
        (HeadlessApp app, GalleryNavigation nav, _, _) = await StartAsync(
            settings,
            Options(appearance: os) with
            {
                Renderer = () => new WarpRenderer(),
            }
        );
        await using HeadlessApp owned = app;
        switch (page)
        {
            case "button":
                nav.Open("part:Button");
                break;
            case "results":
                nav.Query.Set("split");
                break;
            case "settings":
                nav.Open(GalleryApp.SettingsKey);
                break;
        }

        _ = app.PumpAndSettle();

        await app.MatchesGoldenAsync($"gallery-{page}-{appearance}.png");
    }
}
