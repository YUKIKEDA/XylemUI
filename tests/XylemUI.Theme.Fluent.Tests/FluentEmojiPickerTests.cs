using XylemUI.Primitives;
using XylemUI.Testing.D3D11;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Theme.Fluent.Tests.FluentHeadless;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.Theme.Fluent.Tests;

// The Fluent emoji picker (row B8, design §13.1, "絵文字の選択", "Theme"): Fluent v9's search box, its large subtle button for a cell,
// its menu's group heading, and its menu's surface around the skin tones. The tests' font draws nothing for an emoji, so the
// goldens show the parts' places and colors.
public sealed class FluentEmojiPickerTests
{
    private const string MediumHand = "\U0001F44B\U0001F3FD";

    /// <summary>
    /// The picker takes Fluent v9's values: the large subtle button's square for a cell and the menu's heading.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, 360 × 400, with a picker that fills it.
    ///
    /// Steps:
    /// - Read the first two cells and the heading above them.
    ///
    /// Expected:
    /// - The cells 40 × 40 and side by side, with the subtle button's background and corners; the heading 32 high, right above the
    ///   first cell, on colorNeutralBackground1.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task EmojiPicker_TakesFluentsValues()
    {
        FluentTheme light = FluentTheme.Create(ThemeVariant.Light, Density.Standard, null);
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () => Fluent.EmojiPicker(static _ => { }).Width(360).Height(400),
            Options(Light) with
            {
                Width = 360,
                Height = 400,
            }
        );
        _ = app.PumpAndSettle();
        NodeHandle first = app.FindByRole(SemanticsRole.ListItem)[0].Node;
        NodeHandle second = app.FindByRole(SemanticsRole.ListItem)[1].Node;
        Rect a = app.Tree.GetRect(first);
        Rect b = app.Tree.GetRect(second);
        ButtonLooks subtle = ButtonLooks.Of(light, ButtonAppearance.Subtle);
        NodeVisual look = Visual(app, app.FindByRole(SemanticsRole.ListItem)[0]);
        Element heading = app.FindByRole(SemanticsRole.Group, "Smileys & People")[0];

        Assert.Equal((40f, 40f, 40f, 0f), (a.Width, a.Height, b.X - a.X, b.Y - a.Y));
        Assert.Equal(subtle.Background, look.Background);
        Assert.Equal(
            (Paint?)light.Colors.ColorNeutralBackground1,
            app.Tree.Nodes.GetRef(app.Tree.Nodes.GetRef(heading.Node).FirstChild).Visual!.Background
        );
        Rect head = app.Tree.GetRect(heading.Node);
        Assert.Equal((32f, a.Y), (head.Height, head.Y + head.Height));
    }

    /// <summary>
    /// The picker with emoji picked before, with nothing found, and with the skin tones open matches its golden in light, dark, and
    /// high contrast (WARP).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app of 380 × 420 with WARP, and a picker of 340 × 380 at 20 20 with a hand picked before.
    ///
    /// Steps:
    /// - For "tones", press the hand's cell with the right button; for "empty", type "zzzz"; compare the frame with the golden.
    ///
    /// Expected:
    /// - The frame matches fluent-emojipicker-{list,tones,empty}-{light,dark,high-contrast}.png.
    /// </remarks>
    /// <param name="form">What the picker shows.</param>
    /// <param name="variant">The variant of the OS's appearance.</param>
    /// <param name="golden">The golden's file name.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData("list", ThemeVariant.Light, "fluent-emojipicker-list-light.png")]
    [InlineData("list", ThemeVariant.Dark, "fluent-emojipicker-list-dark.png")]
    [InlineData("list", ThemeVariant.HighContrast, "fluent-emojipicker-list-high-contrast.png")]
    [InlineData("tones", ThemeVariant.Light, "fluent-emojipicker-tones-light.png")]
    [InlineData("tones", ThemeVariant.Dark, "fluent-emojipicker-tones-dark.png")]
    [InlineData("tones", ThemeVariant.HighContrast, "fluent-emojipicker-tones-high-contrast.png")]
    [InlineData("empty", ThemeVariant.Light, "fluent-emojipicker-empty-light.png")]
    [InlineData("empty", ThemeVariant.Dark, "fluent-emojipicker-empty-dark.png")]
    [InlineData("empty", ThemeVariant.HighContrast, "fluent-emojipicker-empty-high-contrast.png")]
    public async Task EmojiPicker_EachFormAndVariant_MatchesItsGolden(string form, ThemeVariant variant, string golden)
    {
        SystemAppearance os = variant switch
        {
            ThemeVariant.Light => Light,
            ThemeVariant.Dark => Dark,
            _ => HighContrast,
        };
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () => Box(Fluent.EmojiPicker(static _ => { }, new EmojiPickerOptions { Recent = [MediumHand] }).Width(340).Height(380)).Padding(20),
            Options(os) with
            {
                Width = 380,
                Height = 420,
                Renderer = () => new WarpRenderer(),
            }
        );
        _ = app.PumpAndSettle();
        if (form == "tones")
        {
            app.Pointer.Click(app.FindByRole(SemanticsRole.ListItem)[0], PointerButton.Right);
        }
        else if (form == "empty")
        {
            _ = app.Focus(app.FindByRole(SemanticsRole.SearchBox)[0]);
            _ = app.PumpAndSettle();
            _ = app.Keyboard.Type("zzzz");
        }

        _ = app.PumpAndSettle();
        await app.MatchesGoldenAsync(golden);
    }
}
