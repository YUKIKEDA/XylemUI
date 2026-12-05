using XylemUI.Testing.XUnit;
using static XylemUI.Elements;

namespace XylemUI.Testing.Tests;

// The key repeat a headless app gives its window's tree (row B1, design §6.0, "OS settings", and §13.1, "RepeatButton"): the value
// of its options from the start, and a change from SetKeyboardRepeat, without reading the machine's settings.
public sealed class HeadlessAppKeyboardRepeatTests
{
    /// <summary>
    /// The tree holds the key repeat of the options from the start, 300 ms and 100 ms by default, and the value SetKeyboardRepeat
    /// gives after it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - One app with default options, and one whose options give 1000 ms and 400 ms.
    ///
    /// Steps:
    /// - Read each tree's key repeat. In the second app, set 250 ms and 33 ms and read it again.
    ///
    /// Expected:
    /// - 300 ms and 100 ms; 1000 ms and 400 ms; then 250 ms and 33 ms.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task KeyboardRepeat_IsTheOptions_ThenTheValueSet()
    {
        var slowest = new KeyboardRepeat(TimeSpan.FromMilliseconds(1000), TimeSpan.FromMilliseconds(400));
        var fastest = new KeyboardRepeat(TimeSpan.FromMilliseconds(250), TimeSpan.FromMilliseconds(33));
        KeyboardRepeat plain;
        KeyboardRepeat given;
        KeyboardRepeat changed;
        await using (HeadlessApp app = await HeadlessApp.StartAsync(static () => Box()))
        {
            plain = app.Tree.KeyboardRepeat;
        }

        await using (HeadlessApp app = await HeadlessApp.StartAsync(static () => Box(), new HeadlessOptions { KeyboardRepeat = slowest }))
        {
            given = app.Tree.KeyboardRepeat;
            app.SetKeyboardRepeat(fastest);
            changed = app.Tree.KeyboardRepeat;
        }

        Assert.Equal(new KeyboardRepeat(TimeSpan.FromMilliseconds(300), TimeSpan.FromMilliseconds(100)), plain);
        Assert.Equal(slowest, given);
        Assert.Equal(fastest, changed);
    }
}
