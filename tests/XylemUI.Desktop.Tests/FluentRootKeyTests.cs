using XylemUI.Testing;
using XylemUI.Testing.XUnit;
using XylemUI.Text;
using XylemUI.Theme.Fluent;

namespace XylemUI.Desktop.Tests;

// The route of a key with no focus under Fluent's root wrapper (design §7.2, "配る経路", Issue #1953), in the shape of row M1b's
// texts window (benchmarks/XylemUI.E2E/WidgetApps.cs): the app's root is a column of a box and a row of a Japanese text leaf, and
// it switches a marker in a capture handler of the space key. Nothing in it takes focus. The window is 600 × 300 at a scale of 1.
public sealed class FluentRootKeyTests
{
    /// <summary>
    /// With no focus, a key reaches a capture handler on the app's root under Fluent's wrapper, also after a click on a text that gives
    /// no node the focus: each space key runs the handler once.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - <see cref="FluentRoot.Wrap"/> as the root wrapper; the app's root a column of a 40 × 40 box and a row of a text leaf in
    ///   Japanese, with a capture handler of the key-down event that counts its calls and switches a marker on the space key.
    ///
    /// Steps:
    /// - Settle; with <paramref name="click"/>, click (10, 50), over the text, and settle. Press the space key 3 times, settling
    ///   after each.
    ///
    /// Expected:
    /// - The handler ran 3 times and the marker is set (switched an odd number of times), with the click and without it.
    /// </remarks>
    /// <param name="click">Whether the pointer clicks the text before the keys, as the input-latency tool does.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Space_WithNoFocus_ReachesTheCaptureHandlerOfTheAppsRoot(bool click)
    {
        Signal<bool> marked = Signal.Create(false);
        int seen = 0;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                Elements
                    .Column(Elements.Box().Width(40).Height(40), Elements.Row(Elements.Text("日本語の文字").Language(TextLanguage.FromTag("ja"))))
                    .FontSize(14)
                    .On(KeyEventKind.Down, EventPhase.Capture, (in KeyEvent e) =>
                    {
                        seen++;
                        if (e.Key == Key.Space)
                        {
                            marked.Set(!marked.Get());
                        }
                    }),
            new HeadlessOptions
            {
                RootWrapper = FluentRoot.Wrap,
                Width = 600,
                Height = 300,
            }
        );
        _ = app.PumpAndSettle();
        if (click)
        {
            app.Pointer.Click(10, 50);
            _ = app.PumpAndSettle();
        }

        for (int i = 0; i < 3; i++)
        {
            _ = app.Keyboard.Press(Key.Space);
            _ = app.PumpAndSettle();
        }

        Assert.Equal((3, true), (seen, marked.Peek()));
    }
}
