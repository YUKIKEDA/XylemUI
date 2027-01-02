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
    /// locale becomes English describes them as "Show menu". The four stay buttons.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - This test app, which declares ja; a headless app that supports ja and en, with the OS's locales ja, holding a split button,
    ///   a toggle split button, a drop-down button, and a drop-down button the app describes as "Pick a color", each closed.
    ///
    /// Steps:
    /// - Read the four buttons' descriptions and the two primary parts'; set the OS's locales to en, pump, and read the four
    ///   buttons' descriptions and roles.
    ///
    /// Expected:
    /// - メニューを表示 three times and "Pick a color"; no description on either primary part; "Show menu" three times and
    ///   "Pick a color"; the role Button four times.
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
            .. buttons[..2].Select(button => app.Tree.MainWindow.Accessibility.Find(app.Tree.Nodes.GetRef(button.Node).FirstChild)!.Description),
        ];
        app.SetSystemLocales(["en"]);
        _ = app.PumpAndSettle();
        string?[] english = [.. buttons.Select(button => app.AccessibilityOf(button).Description)];
        SemanticsRole[] roles = [.. buttons.Select(button => app.AccessibilityOf(button).Role)];

        Assert.Equal(["メニューを表示", "メニューを表示", "メニューを表示", "Pick a color"], japanese);
        Assert.Equal([null, null], primaries);
        Assert.Equal(["Show menu", "Show menu", "Show menu", "Pick a color"], english);
        Assert.Equal([SemanticsRole.Button, SemanticsRole.Button, SemanticsRole.Button, SemanticsRole.Button], roles);
    }

    /// <summary>
    /// The effects that write a node's description and kind in the window's language (an opener's "Show menu", a switch's and a
    /// split button's kind) go with the scope that made the node: after a <see cref="Elements.Show"/> turns false and a popup closes,
    /// a change of the locale writes nothing for the nodes they freed.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - This test app, which declares ja; a headless app that supports ja and en, with the OS's locales ja, holding a switch and a
    ///   toggle split button under a Show that is true, and a drop-down button whose open popup holds a switch, a split button, and a
    ///   drop-down button.
    ///
    /// Steps:
    /// - Read the five buttons' kinds and the three openers' descriptions from the tree; turn the Show false and close the popup,
    ///   pump; set the OS's locales to en, pump; read the same again.
    ///
    /// Expected:
    /// - Before: トグル スイッチ, 分割ボタン, トグル スイッチ, 分割ボタン, and none for the drop-down button; メニューを表示 three
    ///   times. After: every node is freed, and the tree holds no kind and no part's information for any of them.
    ///
    /// No input of the current code makes this test fail: each of these effects goes with the scope that made its node, and a run
    /// without the effects' check of <c>IsAlive</c> (494c4f29) passed too. The test guards that shape. Freeing a node removes its kind
    /// and its part's information from the tree; an effect that outlived its node would set them again under the freed handle
    /// (<c>SetPartAccessibility</c>, <c>SetAccessibilityRoleDescription</c>) when the locale changes, and the last two checks read them.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task FreedButtons_AreNotDescribedAgain_WhenTheLocaleChanges()
    {
        Signal<bool> shown = Signal.Create(true);
        Signal<bool> outerOpen = Signal.Create(true);
        Signal<bool> isOpen = Signal.Create(false);
        Element[] hidden = [];
        Element[] inPopup = [];
        Element Hidden()
        {
            hidden = [Primitive.Switch("Wi-Fi", Signal.Create(true)), Primitive.ToggleSplitButton("Bold", Signal.Create(false), isOpen, Box)];
            return Column(hidden);
        }

        Element Popup()
        {
            inPopup =
            [
                Primitive.Switch("Sound", Signal.Create(true)),
                Primitive.SplitButton("Save", static () => { }, isOpen, Box),
                Primitive.DropDownButton("Sort", isOpen, Box),
            ];
            return Column(inPopup);
        }

        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () => Column(Show(shown, Hidden), Primitive.DropDownButton("More", outerOpen, Popup)),
            new HeadlessOptions { SupportedLocales = [CldrLocales.Ja, CldrLocales.En], SystemLocales = ["ja"] }
        );
        _ = app.PumpAndSettle();
        Element[] all = [.. hidden, .. inPopup];
        Element[] openers = [hidden[1], inPopup[1], inPopup[2]];

        string?[] kinds = [.. all.Select(button => app.Tree.AccessibilityRoleDescriptionOf(button.Node))];
        string?[] descriptions = [.. openers.Select(button => app.Tree.PartAccessibilityOf(button.Node)?.Description)];
        shown.Set(false);
        outerOpen.Set(false);
        _ = app.PumpAndSettle();
        app.SetSystemLocales(["en"]);
        _ = app.PumpAndSettle();

        Assert.Equal(["トグル スイッチ", "分割ボタン", "トグル スイッチ", "分割ボタン", null], kinds);
        Assert.Equal(["メニューを表示", "メニューを表示", "メニューを表示"], descriptions);
        Assert.All(all, button => Assert.False(app.Tree.Nodes.IsAlive(button.Node)));
        Assert.All(all, button => Assert.Null(app.Tree.AccessibilityRoleDescriptionOf(button.Node)));
        Assert.All(all, button => Assert.Null(app.Tree.PartAccessibilityOf(button.Node)));
    }
}
