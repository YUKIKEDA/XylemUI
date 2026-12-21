using XylemUI.Primitives;
using XylemUI.Testing;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;

namespace XylemUI.Desktop.Tests;

// The status bar (row B5's seventh PR, design §13.1, "The navigation group", "ステータスバー") in a headless window: its role, its
// live setting, and the name folded from the text in it. The text needs HarfBuzz (Windows only until rows P04 and P06), so these
// tests are here, not in XylemUI.Primitives.Tests, which CI runs on Linux and macOS.
public sealed class StatusBarTests
{
    /// <summary>
    /// Assistive technology reads the status bar as a status, a polite live region, named by the text in it, which a change of the
    /// text changes; a button in it stays a node of its own (design §13.1, "ステータスバー", the 11th round; §4.4.1, the table of roles).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A status bar holding a row of the text "Ready", whose text is a signal, and a button "Details".
    ///
    /// Steps:
    /// - Read the status's role, live setting, name, and count of children. Set the text to "Saved"; read the name.
    ///
    /// Expected:
    /// - Status, Polite, "Ready", 1 (the button); "Saved".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task TheBar_IsAPoliteStatus_NamedByItsText()
    {
        Signal<string> status = Signal.Create("Ready");
        Element bar = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Column(bar = StatusBar(Row(Elements.Text(() => status.Get()), Button("Details", static () => { }))))
        );
        _ = app.PumpAndSettle();
        AccessibilityNodeInfo read = app.AccessibilityOf(bar);
        status.Set("Saved");
        _ = app.PumpAndSettle();

        Assert.Equal((SemanticsRole.Status, SemanticsLive.Polite, "Ready", 1), (read.Role, read.Live, read.Name, read.ChildCount));
        Assert.Equal("Saved", app.AccessibilityOf(bar).Name);
        _ = Assert.Single(app.FindByRole(SemanticsRole.Button, "Details"));
    }

    /// <summary>
    /// The status bar is made only where a scope is current.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - No window.
    ///
    /// Steps:
    /// - Call StatusBar outside a window's root function.
    ///
    /// Expected:
    /// - InvalidOperationException.
    /// </remarks>
    [Fact]
    public void TheBar_NeedsAScope() => Assert.Throws<InvalidOperationException>(() => StatusBar(default));
}
