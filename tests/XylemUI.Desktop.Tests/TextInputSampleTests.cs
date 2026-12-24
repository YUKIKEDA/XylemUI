using XylemUI.Testing;
using XylemUI.Testing.XUnit;

namespace XylemUI.Desktop.Tests;

/// <summary>
/// The window of samples/TextInput, run headless with the sample's root function, with the keys of the NVDA tests
/// (SampleSpeechTests), so that a change to the sample that moves its stops fails here and not only in CI's run with NVDA.
/// </summary>
public sealed class TextInputSampleTests
{
    /// <summary>
    /// The seventh and the eighth stop of Tab are the two selects that search a tree, and each shows its polite text for a search that
    /// matches nothing (Issue #1742; SampleSpeechTests.TextInput_ASearchThatMatchesNothing_IsReadOnce).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The sample's root function in a window of 560 by 640, in English.
    ///
    /// Steps:
    /// - Tab seven times; read the focused combo box; type "z"; read the text "No results found".
    /// - Tab; read the focused combo box; press Enter and type "z"; read the text "No results".
    ///
    /// Expected:
    /// - Home with its chosen Tokyo (Issue #1660), then one polite text; Trip, then one polite text.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Sample_ASearchThatMatchesNothing_ShowsThePoliteText()
    {
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            global::TextInput.TextInputApp.Root,
            new HeadlessOptions
            {
                SupportedLocales = [CldrLocales.En],
                Width = 560,
                Height = 640,
            }
        );
        _ = app.PumpAndSettle();

        string? Focused() => app.FindByRole(SemanticsRole.ComboBox).Select(app.AccessibilityOf).SingleOrDefault(i => i.IsFocused)?.Name;
        SemanticsLive[] Live(string text) => [.. app.FindByRole(SemanticsRole.Text, text).Select(e => app.AccessibilityOf(e).Live)];
        void Press(Key key, int count = 1)
        {
            for (int i = 0; i < count; i++)
            {
                _ = app.Keyboard.Press(key);
                _ = app.PumpAndSettle();
            }
        }

        Press(Key.Tab, 7);
        string? home = Focused();
        _ = app.Keyboard.Type("z");
        _ = app.PumpAndSettle();
        SemanticsLive[] nothing = Live("No results found");
        Press(Key.Tab);
        string? trip = Focused();
        Press(Key.Enter);
        _ = app.Keyboard.Type("z");
        _ = app.PumpAndSettle();

        Assert.Equal(("Home Tokyo", "Trip"), (home, trip));
        Assert.Equal([SemanticsLive.Polite], nothing);
        Assert.Equal([SemanticsLive.Polite], Live("No results"));
    }
}
