using XylemUI.Testing.D3D11;
using XylemUI.Testing.XUnit;
using XylemUI.Theme.Fluent;
using static XylemUI.Elements;

namespace XylemUI.DevToolsScreenTests;

// The window of the developer tools in the OS's three appearances (design §12.6, "色"), drawn on WARP.
public sealed class ToolPicturesTests
{
    internal static readonly HighContrastColors Contrast = new(
        Window: Color.FromRgb(0x000000),
        WindowText: Color.FromRgb(0xFFFFFF),
        Hotlight: Color.FromRgb(0x75E9FC),
        GrayText: Color.FromRgb(0xA6A6A6),
        Highlight: Color.FromRgb(0x8EE3F0),
        HighlightText: Color.FromRgb(0x263B50),
        ButtonFace: Color.FromRgb(0x000000),
        ButtonText: Color.FromRgb(0xFFFFFF)
    );

    /// <summary>
    /// The window with a small app: its tree, the search's result, and the values and the line of the selected part.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A form of a text and two Fluent buttons; the OS light, dark, or in high contrast.
    ///
    /// Steps:
    /// - Open the window, search for the button "Save", and draw it.
    ///
    /// Expected:
    /// - The golden picture.
    /// </remarks>
    /// <param name="name">The picture's name.</param>
    /// <param name="scheme">The OS's color scheme.</param>
    /// <param name="highContrast">Whether the OS is in high contrast.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData("tool-window-light", ColorScheme.Light, false)]
    [InlineData("tool-window-dark", ColorScheme.Dark, false)]
    [InlineData("tool-window-high-contrast", ColorScheme.Dark, true)]
    public async Task Window_LooksAsTheOSDoes(string name, ColorScheme scheme, bool highContrast)
    {
        var options = new HeadlessOptions
        {
            RootWrapper = FluentRoot.Wrap,
            Renderer = () => new WarpRenderer(),
            SystemAppearance = new SystemAppearance(scheme, highContrast, null, highContrast ? Contrast : null),
        };
        await using ScreenApp app = await ScreenApp.StartAsync(
            () =>
                Column(
                        Elements.Text("Profile").FontSize(20),
                        Column(Elements.Text("Name"), Elements.Text("Ada")).Gap(4),
                        Row(Fluent.Button(Elements.Text("Save"), () => { }).TestId("save"), Fluent.Button(Elements.Text("Cancel"), () => { })).Gap(8)
                    )
                    .Gap(12)
                    .Padding(16),
            options: options
        );
        app.Toggle();
        app.Window.Focus(app.Window.FindByRole(SemanticsRole.SearchBox)[0]);
        _ = app.Window.Keyboard.Type("save");
        _ = app.Window.Keyboard.Press(Key.Enter);
        _ = app.App.PumpAndSettle();

        Color[] pixels = app.CaptureWithoutFrames(out int width, out int height);
        await Goldens.MatchAsync(name + ".png", pixels, width, height, GoldenTolerance.Default);
    }
}
