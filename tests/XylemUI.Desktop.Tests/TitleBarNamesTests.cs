using XylemUI.Primitives;
using XylemUI.Testing;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;

namespace XylemUI.Desktop.Tests;

// The names of a title bar's buttons in the window's locale (row TB1, design §6.0.2, "a11y", and §13.1, "タイトルバー"): this test
// app declares ja (PrimitiveTranslationsTests), so the primitives' Japanese reaches the buttons with no reference of the app's own,
// and a change of the window's locale names them again.
public sealed class TitleBarNamesTests
{
    /// <summary>
    /// In a window in Japanese the buttons are named 最小化, 最大化, and 閉じる, the maximize button 元に戻す while the window is
    /// maximized; the close button's name is Flutter's Japanese for its close label, the other three the hand-written Japanese. A
    /// window whose locale becomes English names them again in English.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - This test app, which declares ja; a headless app that supports ja and en, with the OS's locales ja, whose tree draws its
    ///   title bar: a bar holding the three buttons, each holding a box of 10 × 10.
    ///
    /// Steps:
    /// - Read the buttons' names; SetMaximized(true), pump, and read the maximize button's name; set the OS's locales to en, pump,
    ///   and read the maximize button's and the close button's names.
    ///
    /// Expected:
    /// - 最小化, 最大化, 閉じる; 元に戻す; Restore and Close.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Names_FollowTheWindowsLocale_AndTheMaximizedState()
    {
        Element[] buttons = [];
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
            {
                buttons =
                [
                    Primitive.TitleBarButton(WindowControlArea.Minimize, Box().Width(10).Height(10)),
                    Primitive.TitleBarButton(WindowControlArea.Maximize, Box().Width(10).Height(10)),
                    Primitive.TitleBarButton(WindowControlArea.Close, Box().Width(10).Height(10)),
                ];
                return Primitive.TitleBar(Row(buttons[0], buttons[1], buttons[2]));
            },
            new HeadlessOptions
            {
                TitleBar = TitleBarKind.Custom,
                SupportedLocales = [CldrLocales.Ja, CldrLocales.En],
                SystemLocales = ["ja"],
            }
        );
        _ = app.PumpAndSettle();

        string?[] names = [.. buttons.Select(button => app.AccessibilityOf(button).Name)];
        app.SetMaximized(true);
        _ = app.PumpAndSettle();
        string? restore = app.AccessibilityOf(buttons[1]).Name;
        app.SetSystemLocales(["en"]);
        _ = app.PumpAndSettle();

        Assert.Equal(["最小化", "最大化", "閉じる"], names);
        Assert.Equal("元に戻す", restore);
        Assert.Equal(("Restore", "Close"), (app.AccessibilityOf(buttons[1]).Name, app.AccessibilityOf(buttons[2]).Name));
    }
}
