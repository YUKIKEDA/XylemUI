using XylemUI.Testing.XUnit;
using static XylemUI.Elements;

namespace XylemUI.Testing.Tests;

// How long a headless app sees the OS as showing a notification (row B6, design §6.0, "OS settings", and §13.1, "Toast"): the value
// of its options from the start, and a change from SetMessageDuration, without reading the machine's settings.
public sealed class HeadlessAppMessageDurationTests
{
    /// <summary>
    /// The tree holds the time of the options from the start, 5 seconds by default, and the value SetMessageDuration gives after it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - One app with default options, and one whose options give 30 seconds.
    ///
    /// Steps:
    /// - Read each tree's time. In the second app, set 7 seconds and read it again.
    ///
    /// Expected:
    /// - 5 seconds; 30 seconds; then 7 seconds.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task MessageDuration_IsTheOptions_ThenTheValueSet()
    {
        TimeSpan plain;
        TimeSpan given;
        TimeSpan changed;
        await using (HeadlessApp app = await HeadlessApp.StartAsync(static () => Box()))
        {
            plain = app.Tree.MessageDuration;
        }

        await using (
            HeadlessApp app = await HeadlessApp.StartAsync(static () => Box(), new HeadlessOptions { MessageDuration = TimeSpan.FromSeconds(30) })
        )
        {
            given = app.Tree.MessageDuration;
            app.SetMessageDuration(TimeSpan.FromSeconds(7));
            changed = app.Tree.MessageDuration;
        }

        Assert.Equal(TimeSpan.FromSeconds(5), plain);
        Assert.Equal(TimeSpan.FromSeconds(30), given);
        Assert.Equal(TimeSpan.FromSeconds(7), changed);
    }
}
