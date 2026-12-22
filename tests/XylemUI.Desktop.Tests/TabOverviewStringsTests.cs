using XylemUI.Primitives;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;

namespace XylemUI.Desktop.Tests;

// The texts of a tab overview (row B5, design §13.1, "文言") in Japanese; the English ones are in XylemUI.Primitives.Tests.
public sealed class TabOverviewStringsTests
{
    /// <summary>
    /// In Japanese, the search field, the new-tab button, and the texts with no card are the primitives' own.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - In the "ja" locale, an open overview of one tab with a new-tab button.
    ///
    /// Steps:
    /// - Read the search field and the button by name. Type a text that no tab holds; read the texts. Empty the field and take the
    ///   tab away; read the text.
    ///
    /// Expected:
    /// - "タブを検索" and "新しいタブ"; "タブが見つかりません" and "他のキーワードを試してください"; "開いているタブはありません".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Texts_InJapanese()
    {
        Signal<IReadOnlyList<int>> items = Signal.Create<IReadOnlyList<int>>([0]);
        Signal<bool> isOpen = Signal.Create(false);
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                TabOverview(
                        items,
                        static i => i,
                        Signal.Create(0),
                        isOpen,
                        static i => $"Tab {i}",
                        static look => Column(look.Thumbnail),
                        Box(),
                        new TabOverviewOptions<int> { CreateTab = static () => { } }
                    )
                    .Height(300),
            new HeadlessOptions { SupportedLocales = [CldrLocales.Ja], CaretBlink = false }
        );
        isOpen.Set(true);
        _ = app.PumpAndSettle();
        Element field = Assert.Single(app.FindByRole(SemanticsRole.SearchBox, "タブを検索"));
        _ = Assert.Single(app.FindByRole(SemanticsRole.Button, "新しいタブ"));

        Assert.True(app.Focus(field));
        app.Keyboard.Type("x");
        _ = app.PumpAndSettle();
        _ = Assert.Single(app.FindByRole(SemanticsRole.Text, "タブが見つかりません"));
        _ = Assert.Single(app.FindByRole(SemanticsRole.Text, "他のキーワードを試してください"));

        _ = app.Keyboard.Press(Key.Escape);
        items.Set([]);
        _ = app.PumpAndSettle();
        _ = Assert.Single(app.FindByRole(SemanticsRole.Text, "開いているタブはありません"));
    }
}
