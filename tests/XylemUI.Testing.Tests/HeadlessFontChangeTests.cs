using XylemUI.Testing.XUnit;
using static XylemUI.Elements;

namespace XylemUI.Testing.Tests;

// A change of the OS's fonts in the headless app (design §4.5, "OS のフォントの変化"): each of its windows is one the change waits
// for from its connection until it closes. The test provider raises the change itself; no font is installed. The tree holds no text, so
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

    /// <summary>
    /// A change reaches every open window of the app, each of which draws again, and a window that closed is not waited for, also
    /// when it closes before the frame the change asked for.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An app of a red box and a second window of a blue box; the first frames have run.
    ///
    /// Steps:
    /// - Raise the change; read the windows waited for and the frames asked for; pump until settled.
    /// - Raise the change again; close the second window before its frame; read the windows waited for; pump until settled.
    /// - Raise the change a third time; read the windows waited for and the open windows; pump until settled.
    ///
    /// Expected:
    /// - The first change waits for both windows and asks each for a frame; each presents once, and then nothing is waited for.
    /// - The second change waits for both; the close leaves one, the first window, which presents once; then nothing is waited for.
    /// - The third change waits for the first window alone, the only open one, which presents once.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Change_ReachesEveryOpenWindow_AndLeavesOutAClosedOne()
    {
        await using HeadlessApp app = await HeadlessApp.StartAsync(() => Box().Width(10).Height(10).Background(Color.FromRgb(0xFF0000)));
        HeadlessWindow first = app.Windows[0];
        HeadlessWindow second = app.OpenWindow(() => Box().Width(10).Height(10).Background(Color.FromRgb(0x0000FF)));
        _ = app.PumpAndSettle();
        FontChanges changes = app.Tree.Text!.FontChanges;
        (int First, int Second) presents = (first.PresentCount, second.PresentCount);

        app.Fonts.RaiseFontsChanged();
        (int Waiting, bool First, bool Second) asked = (changes.Waiting, first.FramePending, second.FramePending);
        _ = app.PumpAndSettle();
        (int First, int Second, int Waiting) drawn = (first.PresentCount - presents.First, second.PresentCount - presents.Second, changes.Waiting);

        app.Fonts.RaiseFontsChanged();
        int waitingBeforeClose = changes.Waiting;
        int firstBefore = first.PresentCount;
        second.Close();
        int waitingAfterClose = changes.Waiting;
        _ = app.PumpAndSettle();
        (int First, int Waiting) afterClose = (first.PresentCount - firstBefore, changes.Waiting);

        firstBefore = first.PresentCount;
        app.Fonts.RaiseFontsChanged();
        (int Waiting, int Open) third = (changes.Waiting, app.Windows.Count);
        _ = app.PumpAndSettle();

        Assert.Equal((2, true, true), asked);
        Assert.Equal((1, 1, 0), drawn);
        Assert.Equal((2, 1), (waitingBeforeClose, waitingAfterClose));
        Assert.Equal((1, 0), afterClose);
        Assert.Equal((1, 1), third);
        Assert.Equal((1, 0), (first.PresentCount - firstBefore, changes.Waiting));
    }
}
