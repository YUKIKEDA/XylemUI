using XylemUI.Testing.XUnit;
using static XylemUI.Elements;

namespace XylemUI.Testing.Tests;

// Whether the OS hides the scroll bars, as a headless app gives it to its window's tree (row B10, design §13.1, "The scroll
// group"): the value of its options from the start, and a change from SetAutoHideScrollBars, without reading the machine's settings.
public sealed class HeadlessAppAutoHideScrollBarsTests
{
    /// <summary>
    /// The tree holds the value of the options from the start, true by default, and the value SetAutoHideScrollBars gives after it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - One app with default options, and one whose options give false.
    ///
    /// Steps:
    /// - Read each tree's value. In the second app, set true and read it again.
    ///
    /// Expected:
    /// - True; false; then true.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task AutoHideScrollBars_IsTheOptions_ThenTheValueSet()
    {
        bool plain;
        bool given;
        bool changed;
        await using (HeadlessApp app = await HeadlessApp.StartAsync(static () => Box()))
        {
            plain = app.Tree.AutoHideScrollBars.Get();
        }

        await using (HeadlessApp app = await HeadlessApp.StartAsync(static () => Box(), new HeadlessOptions { AutoHideScrollBars = false }))
        {
            given = app.Tree.AutoHideScrollBars.Get();
            app.SetAutoHideScrollBars(true);
            changed = app.Tree.AutoHideScrollBars.Get();
        }

        Assert.True(plain);
        Assert.False(given);
        Assert.True(changed);
    }
}
