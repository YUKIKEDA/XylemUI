using XylemUI.Primitives;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;

namespace XylemUI.Desktop.Tests;

// The access keys of the buttons that press (row B1, design §13.1, "The button group", "Access keys") in a headless app.
public sealed class ButtonAccessKeyTests
{
    /// <summary>
    /// The access text in a toggle button and in a switch turns its value; the one in a hyperlink button clicks it, the one in a
    /// repeat button runs it once, and the one in a hold button runs it at once.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A column: a focusable box, focused; a toggle button of "_Bold" at false; a switch of "_Wi-Fi" at false; a hyperlink button
    ///   of "_Help"; a repeat button of "_Next"; a hold button of "_Erase" with a progress signal. The handlers count.
    ///
    /// Steps:
    /// - Alt+B twice, reading the toggle button's value after each; Alt+W; Alt+H; Alt+N; pump 1 s; Alt+E; settle.
    ///
    /// Expected:
    /// - true, false; the switch on; one click of the hyperlink; one run of the repeat button; one run of the hold button with the
    ///   progress at 0.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task AccessKey_TurnsTheToggles_AndRunsTheButtonsOnce()
    {
        var bold = Signal.Create(false);
        var wifi = Signal.Create(false);
        var progress = Signal.Create(0.0);
        int help = 0;
        int next = 0;
        int erase = 0;
        Element start = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Column(
                start = Box().Width(50).Height(20).Focusable(),
                ToggleButton(AccessText("_Bold"), bold),
                Switch(AccessText("_Wi-Fi"), wifi),
                HyperlinkButton(AccessText("_Help"), () => help++),
                RepeatButton(AccessText("_Next"), () => next++),
                HoldButton(AccessText("_Erase"), () => erase++, progress)
            )
        );
        _ = app.PumpAndSettle();
        _ = app.Focus(start);

        _ = app.Keyboard.Press(Key.B, KeyModifiers.Alt);
        bool first = bold.Get();
        _ = app.Keyboard.Press(Key.B, KeyModifiers.Alt);
        bool second = bold.Get();
        _ = app.Keyboard.Press(Key.W, KeyModifiers.Alt);
        _ = app.Keyboard.Press(Key.H, KeyModifiers.Alt);
        _ = app.Keyboard.Press(Key.N, KeyModifiers.Alt);
        app.Pump(TimeSpan.FromSeconds(1));
        _ = app.Keyboard.Press(Key.E, KeyModifiers.Alt);
        _ = app.PumpAndSettle();

        Assert.Equal((true, false), (first, second));
        Assert.True(wifi.Get());
        Assert.Equal((1, 1, 1), (help, next, erase));
        Assert.Equal(0, progress.Get());
    }
}
