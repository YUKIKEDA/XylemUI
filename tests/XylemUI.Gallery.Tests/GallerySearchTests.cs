using Gallery;
using XylemUI.Testing.XUnit;
using static XylemUI.Gallery.Tests.GalleryHeadless;

namespace XylemUI.Gallery.Tests;

// The search field of the title bar (design §13.3, "検索"; Issue #1795, proposal 3): Ctrl+F enters it, a chosen candidate opens its
// control's page, and Enter with no candidate chosen opens the results page of the text, with no navigation item selected (WG's
// search).
public sealed class GallerySearchTests
{
    /// <summary>
    /// The candidates of a text are the controls and the samples that hold each of its words, ignoring case, those that start with
    /// the text first.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The Gallery's catalog, in English.
    ///
    /// Steps:
    /// - Find the candidates of "toggle", of "split menu", and of "  ".
    ///
    /// Expected:
    /// - "toggle": ToggleButton and ToggleSplitButton first, then the samples' titles that hold the word.
    /// - "split menu": the samples "A split button with a menu" and "A toggle split button with a menu", with their controls.
    /// - "  ": none.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Find_Words_MatchesWgsOrder()
    {
        (HeadlessApp app, _, _, IReadOnlySignal<GalleryStrings> strings) = await StartAsync(GallerySettings.Load(null), Options());
        await using HeadlessApp owned = app;
        GalleryStrings en = strings.Get();

        Assert.Equal(
            [
                "ToggleButton",
                "ToggleSplitButton",
                "A toggle button of an icon — ToggleButton",
                "A toggle button — ToggleButton",
                "A toggle split button with a menu — ToggleSplitButton",
            ],
            GallerySearch.Find("toggle", en).Select(static h => h.Label)
        );
        Assert.Equal(
            ["A split button with a menu — SplitButton", "A toggle split button with a menu — ToggleSplitButton"],
            GallerySearch.Find("split menu", en).Select(static h => h.Label)
        );
        Assert.Empty(GallerySearch.Find("  ", en));
    }

    /// <summary>
    /// Ctrl+F gives the search field the focus; Enter on the open list with no candidate chosen opens the results page of the text,
    /// with no navigation item selected, as WG's QuerySubmitted with no chosen suggestion does (MainWindow.xaml.cs lines 507 to
    /// 524); Down then Enter chooses the first candidate, which opens its control's page (design §13.3, "検索").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The Gallery headless in English, on the home page, with the focus on the tile "Buttons".
    ///
    /// Steps:
    /// - Press Ctrl+F; type "segment"; press Enter. Then press Ctrl+F, select all, type "HoldB", press Down and Enter.
    ///
    /// Expected:
    /// - The field has the focus after Ctrl+F. Enter shows the heading "Results for "segment"", no item is selected, and no item of
    ///   the navigation is read as selected or as the current page. Down and Enter select HoldButton's page, with no results page.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task SearchField_EnterAndChoice_OpenTheResultsAndThePage()
    {
        (HeadlessApp app, GalleryNavigation nav, _, _) = await StartAsync(GallerySettings.Load(null), Options());
        await using HeadlessApp owned = app;
        FocusInTheWindow(app);

        _ = app.Keyboard.Press(Key.F, KeyModifiers.Control);
        _ = app.PumpAndSettle();
        Assert.True(app.AccessibilityOf(app.FindByRole(SemanticsRole.ComboBox)[0]).IsFocused, Describe(app));
        _ = app.Keyboard.Type("segment");
        _ = app.PumpAndSettle();
        _ = app.Keyboard.Press(Key.Enter);
        _ = app.PumpAndSettle();
        Assert.Equal("segment", nav.Query.Get());
        Assert.Null(nav.Selected.Get());
        Assert.NotEmpty(app.FindAll("Results for \"segment\""));
        Assert.DoesNotContain(app.FindByRole(SemanticsRole.ListItem).Select(app.AccessibilityOf), static info =>
            info.Current == SemanticsCurrent.Page || info.States.HasFlag(SemanticsStates.Selected)
        );

        _ = app.Keyboard.Press(Key.F, KeyModifiers.Control);
        _ = app.Keyboard.Press(Key.A, KeyModifiers.Control);
        _ = app.Keyboard.Type("HoldB");
        _ = app.PumpAndSettle();
        _ = app.Keyboard.Press(Key.Down);
        _ = app.Keyboard.Press(Key.Enter);
        _ = app.PumpAndSettle();

        Assert.Equal("part:HoldButton", nav.Selected.Get());
        Assert.Null(nav.Query.Get());
        Assert.Empty(app.TakeExceptions());
    }

    /// <summary>
    /// A text that matched a control and then matches nothing keeps the list open with the row that says so (Issue #2332: the row's
    /// empty node was freed, and the process stopped).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The Gallery headless in English, on the home page, with the focus on the tile "Buttons".
    ///
    /// Steps:
    /// - Press Ctrl+F; type "Hyperl"; read the candidates; type "q".
    ///
    /// Expected:
    /// - A candidate "HyperlinkButton"; then the row "No results found", and no candidate.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task SearchField_MatchThenNone_SaysNothingMatches()
    {
        (HeadlessApp app, _, _, _) = await StartAsync(GallerySettings.Load(null), Options());
        await using HeadlessApp owned = app;
        FocusInTheWindow(app);

        _ = app.Keyboard.Press(Key.F, KeyModifiers.Control);
        _ = app.Keyboard.Type("Hyperl");
        _ = app.PumpAndSettle();
        int matches = app.FindByRole(SemanticsRole.ListBoxItem, "HyperlinkButton").Count;
        _ = app.Keyboard.Type("q");
        _ = app.PumpAndSettle();

        Assert.Equal(1, matches);
        Assert.NotEmpty(app.FindAll("No results found"));
        Assert.Empty(app.FindByRole(SemanticsRole.ListBoxItem));
    }

    /// <summary>
    /// A text that matches nothing opens a results page that says so, whose button opens the page of every control.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The Gallery headless in English, on the home page, with the focus on the tile "Buttons".
    ///
    /// Steps:
    /// - Press Ctrl+F; type "zzz"; press Enter; click "View all controls".
    ///
    /// Expected:
    /// - The line "No results found for "zzz"", with no item selected; then the page of every control is selected and the results
    ///   are gone.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task SearchField_NoMatch_SaysSoAndOffersEveryControl()
    {
        (HeadlessApp app, GalleryNavigation nav, _, _) = await StartAsync(GallerySettings.Load(null), Options());
        await using HeadlessApp owned = app;
        FocusInTheWindow(app);

        _ = app.Keyboard.Press(Key.F, KeyModifiers.Control);
        _ = app.Keyboard.Type("zzz");
        _ = app.Keyboard.Press(Key.Enter);
        _ = app.PumpAndSettle();
        Assert.NotEmpty(app.FindAll("No results found for \"zzz\""));
        Assert.Null(nav.Selected.Get());
        app.Pointer.Click(app.FindByRole(SemanticsRole.Button, "View all controls")[^1]);
        _ = app.PumpAndSettle();

        Assert.Equal(GalleryApp.AllKey, nav.Selected.Get());
        Assert.Null(nav.Query.Get());
    }

    // Ctrl+F reaches the window's handler from a node that has the focus: a route with no focus starts at the root box the theme
    // made, above the Gallery's root.
    private static void FocusInTheWindow(HeadlessApp app) =>
        Assert.True(
            app.Focus(
                app.FindByRole(SemanticsRole.Button).First(b => app.AccessibilityOf(b).Name?.StartsWith("Buttons", StringComparison.Ordinal) == true)
            )
        );
}
