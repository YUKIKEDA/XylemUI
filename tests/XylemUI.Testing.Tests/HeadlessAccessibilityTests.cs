using XylemUI.Testing.XUnit;
using static XylemUI.Elements;

namespace XylemUI.Testing.Tests;

// What the headless app gives of a node of the accessibility tree (design §12.5, AccessibilityOf): the current item of a set (row B5).
// The trees here hold no text, so these tests run where HarfBuzz is not built.
public sealed class HeadlessAccessibilityTests
{
    /// <summary>
    /// <see cref="HeadlessApp.AccessibilityOf"/> gives the node's current item, and follows a change of it; None for a node that
    /// gives none.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An app of a list holding a list item whose information is a signal giving Page, and a list item that gives none.
    ///
    /// Steps:
    /// - Read both items' current item. Set the signal to Step; settle; read the first again.
    ///
    /// Expected:
    /// - Page and None; then Step.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task AccessibilityOf_GivesTheCurrentItem()
    {
        var given = new AccessibilityInfo { Role = SemanticsRole.ListItem, Name = "home" };
        var info = Signal.Create(given with { Current = SemanticsCurrent.Page });
        Element home = default;
        Element other = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Column(
                    home = Box().Width(20).Height(5).Accessible(info),
                    other = Box().Width(20).Height(5).Accessible(new AccessibilityInfo { Role = SemanticsRole.ListItem, Name = "other" })
                )
                .Accessible(new AccessibilityInfo { Role = SemanticsRole.List })
        );
        (SemanticsCurrent, SemanticsCurrent) before = (app.AccessibilityOf(home).Current, app.AccessibilityOf(other).Current);

        info.Set(given with { Current = SemanticsCurrent.Step });
        _ = app.PumpAndSettle();

        Assert.Equal((SemanticsCurrent.Page, SemanticsCurrent.None), before);
        Assert.Equal(SemanticsCurrent.Step, app.AccessibilityOf(home).Current);
    }
}
