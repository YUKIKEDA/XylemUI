using XylemUI.Testing.XUnit;
using static XylemUI.Elements;

namespace XylemUI.Testing.Tests;

// A change of the OS's fonts in the headless app (design §4.5, "OS のフォントの変化"): its window is one the change waits for from
// its connection until it closes. The test provider raises the change itself; no font is installed. The tree holds no text, so
// the test runs where HarfBuzz is not built.
public sealed class HeadlessFontChangeTests
{
    /// <summary>
    /// The app's window is waited for after a change until its next frame, which the change asked for.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An app of a red box; the first frame has run.
    ///
    /// Steps:
    /// - Raise the change on the app's provider; pump until settled.
    ///
    /// Expected:
    /// - After the change one window is waited for and a frame is asked for. The pump runs one frame, which presents, and then
    ///   nothing is waited for.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Change_WaitsForTheWindowsNextFrame()
    {
        await using HeadlessApp app = await HeadlessApp.StartAsync(() => Box().Width(10).Height(10).Background(Color.FromRgb(0xFF0000)));
        int presents = app.PresentCount;

        app.Fonts.RaiseFontsChanged();
        Assert.Equal(1, app.Tree.Text!.FontChanges.Waiting);
        Assert.True(app.FramePending);

        Assert.Equal(1, app.PumpAndSettle());
        Assert.Equal(presents + 1, app.PresentCount);
        Assert.Equal(0, app.Tree.Text.FontChanges.Waiting);
    }
}
