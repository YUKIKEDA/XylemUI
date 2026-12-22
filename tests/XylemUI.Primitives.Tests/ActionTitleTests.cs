using XylemUI.Testing;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;

namespace XylemUI.Primitives.Tests;

// The title of an action whose attribute names a message (design §13.1, "The command palette", "The title"): the generated table of
// this assembly gives it, and ActionRegistry.TitleOf reads the message in the window's locale.
public sealed class ActionTitleTests
{
    /// <summary>
    /// An action of this assembly whose attribute names a message of <see cref="PrimitiveStrings"/> has that message as its title,
    /// read in the scope of a window.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - <c>Titled</c>, an action of this test assembly with <c>[Action("test::Titled", TitleMessages = typeof(PrimitiveStrings),
    ///   Title = nameof(PrimitiveStrings.MoreButtonTooltip))]</c>, registered by the generated table.
    ///
    /// Steps:
    /// - Start a headless window in English whose root reads the title of <c>test::Titled</c>.
    ///
    /// Expected:
    /// - "More", the message's English text, not the readable name "test: titled".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task TitleOf_AnActionThatNamesAMessage_IsTheMessage()
    {
        string? title = null;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
            {
                title = ActionRegistry.TitleOf("test::Titled");
                return Box();
            },
            new HeadlessOptions { SupportedLocales = [CldrLocales.En], SystemLocales = ["en"] }
        );
        _ = app.PumpAndSettle();

        Assert.Equal("More", title);
    }

    [Action("test::Titled", TitleMessages = typeof(PrimitiveStrings), Title = nameof(PrimitiveStrings.MoreButtonTooltip))]
    internal sealed class Titled : IAction;
}
