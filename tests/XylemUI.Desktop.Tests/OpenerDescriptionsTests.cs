using XylemUI.Primitives;
using XylemUI.Testing;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;

namespace XylemUI.Desktop.Tests;

// The description of the part of a button that opens a popup, in the window's locale (row B1, design §13.1, "組み込みの文言"): this
// test app declares ja (PrimitiveTranslationsTests), so Flutter's Japanese for showMenuTooltip reaches the buttons, and a change of
// the window's locale describes them again.
public sealed class OpenerDescriptionsTests
{
    /// <summary>
    /// In a window in Japanese a split button's parent, a toggle split button's parent, and a drop-down button are described as
    /// メニューを表示, and the primary parts have no description; a description the app gives a drop-down button wins. A window whose
    /// locale becomes English describes them as "Show menu".
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - This test app, which declares ja; a headless app that supports ja and en, with the OS's locales ja, holding a split button,
    ///   a toggle split button, a drop-down button, and a drop-down button the app describes as "Pick a color", each closed.
    ///
    /// Steps:
    /// - Read the four buttons' descriptions and the two primary parts'; set the OS's locales to en, pump, and read the four
    ///   buttons' descriptions.
    ///
    /// Expected:
    /// - メニューを表示 three times and "Pick a color"; no description on either primary part; "Show menu" three times and
    ///   "Pick a color".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Descriptions_FollowTheWindowsLocale_AndTheAppsDescriptionWins()
    {
        Element[] buttons = [];
        Signal<bool> isOpen = Signal.Create(false);
        Signal<bool> isChecked = Signal.Create(false);
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
            {
                buttons =
                [
                    Primitive.SplitButton("Save", static () => { }, isOpen, Box),
                    Primitive.ToggleSplitButton("Bold", isChecked, isOpen, Box),
                    Primitive.DropDownButton("Sort", isOpen, Box),
                    Primitive.DropDownButton("Color", isOpen, Box).Accessible(new AccessibilityInfo { Description = "Pick a color" }),
                ];
                return Column(buttons);
            },
            new HeadlessOptions { SupportedLocales = [CldrLocales.Ja, CldrLocales.En], SystemLocales = ["ja"] }
        );
        _ = app.PumpAndSettle();

        string?[] japanese = [.. buttons.Select(button => app.AccessibilityOf(button).Description)];
        string?[] primaries =
        [
            .. buttons[..2].Select(button => app.Tree.Accessibility.Find(app.Tree.Nodes.GetRef(button.Node).FirstChild)!.Description),
        ];
        app.SetSystemLocales(["en"]);
        _ = app.PumpAndSettle();
        string?[] english = [.. buttons.Select(button => app.AccessibilityOf(button).Description)];

        Assert.Equal(["メニューを表示", "メニューを表示", "メニューを表示", "Pick a color"], japanese);
        Assert.Equal([null, null], primaries);
        Assert.Equal(["Show menu", "Show menu", "Show menu", "Pick a color"], english);
    }
}
