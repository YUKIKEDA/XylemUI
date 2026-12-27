using XylemUI.Primitives;
using XylemUI.Testing;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;

namespace XylemUI.Desktop.Tests;

// The name of a navigation view's pane that opens over the content (Issue #2118, design §13.1, "NavigationView", the accessibility
// table), here for the translations, which the tests of the primitives do not have.
public sealed class NavigationPaneNameTests
{
    /// <summary>
    /// The pane that opens over the content is a modal dialog named as the pane is, not by the primitives' "Dialog"; the pane beside
    /// the content is no dialog and keeps its name.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A navigation view of one item in a window 800 wide (the compact form) and one in a window 1,100 wide (the left form), in the
    ///   locale.
    ///
    /// Steps:
    /// - Press the first view's button, the one named as the pane is; read the dialogs and the pane. Read them in the second.
    ///
    /// Expected:
    /// - One modal dialog with the name, and the pane in it with the same name. In the second no dialog, and the pane with the name.
    /// </remarks>
    /// <param name="locale">The locale.</param>
    /// <param name="name">The name, <c>drawerLabel</c> in that locale.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData("en", "Navigation menu")]
    [InlineData("ja", "ナビゲーション メニュー")]
    public async Task OverlayPane_IsADialogWithThePanesName(string locale, string name)
    {
        await using HeadlessApp compact = await StartAsync(locale, 800);
        compact.Pointer.Click(compact.FindByRole(SemanticsRole.Button, name)[^1]);
        _ = compact.PumpAndSettle();
        await using HeadlessApp left = await StartAsync(locale, 1100);

        AccessibilityNodeInfo dialog = compact.AccessibilityOf(Assert.Single(compact.FindByRole(SemanticsRole.Dialog)));
        Assert.Equal((name, true), (dialog.Name, dialog.States.HasFlag(SemanticsStates.Modal)));
        Assert.Equal(name, compact.AccessibilityOf(Assert.Single(compact.FindByRole(SemanticsRole.Navigation))).Name);
        Assert.Empty(left.FindByRole(SemanticsRole.Dialog));
        Assert.Equal(name, left.AccessibilityOf(Assert.Single(left.FindByRole(SemanticsRole.Navigation))).Name);
    }

    private static async Task<HeadlessApp> StartAsync(string locale, int width)
    {
        HeadlessApp app = await HeadlessApp.StartAsync(
            static () =>
                NavigationView(
                        Signal.Create<IReadOnlyList<string>>(["home"]),
                        static s => s,
                        static _ => Signal.Create<IReadOnlyList<string>>([]),
                        static _ => false,
                        Signal.Create<string?>("home"),
                        static _ => Box().Height(40),
                        static _ => Box(),
                        new NavigationViewOptions<string, string> { PaneToggleIcon = static () => Box().Width(48).Height(40) }
                    )
                    .Height(500),
            new HeadlessOptions
            {
                Width = width,
                Height = 600,
                SupportedLocales = [CldrLocales.En, CldrLocales.Ja],
                SystemLocales = [locale],
            }
        );
        _ = app.PumpAndSettle();
        return app;
    }
}
