using System.Text;
using XylemUI.Primitives;
using XylemUI.Testing.D3D11;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Theme.Fluent.Tests.FluentHeadless;

namespace XylemUI.Theme.Fluent.Tests;

// The masked text box and the one-time code field's slots of row B9 in the Fluent theme (design §13.1, "文字の入力の組", "テーマ",
// question 67): the masked box's Input box and its error's border, the slots' squares, borders, characters, and caret, the separator,
// and the goldens. The expected values are Fluent v9's at microsoft/fluentui 1f59fc2, read through the theme's tokens.
public sealed class FluentMaskedOtpTests
{
    // Windows' black high-contrast theme, for the golden images, as the text inputs' goldens take it.
    private static readonly HighContrastColors Black = new(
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
    /// A masked text box is the Input box of a text field, and shows the error's border while it holds a mask not filled, also
    /// outside a field; a filled mask clears it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, of a masked text box "00:00", outside a field.
    ///
    /// Steps:
    /// - Read the box's height and border; type "1" and press Enter; read the border; type "234"; read the border.
    ///
    /// Expected:
    /// - 32 and colorNeutralStroke1; colorPaletteRedBorder2; colorNeutralStroke1.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task MaskedTextBox_NotFilled_HasARedBorder()
    {
        FluentColors c = FluentTheme.Create(ThemeVariant.Light, Density.Standard, null).Colors;
        Element masked = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () => Column(masked = Fluent.MaskedTextBox("00:00", Signal.Create(string.Empty)).Width(200)),
            Options(Light)
        );
        _ = app.PumpAndSettle();
        (float, Paint?) rest = (app.Tree.GetRect(masked.Node).Height, Visual(app, masked).BorderPaint);

        _ = app.Focus(new Element(app.Tree, app.Tree.Nodes.GetRef(masked.Node).FirstChild));
        _ = app.Keyboard.Type("1");
        _ = app.Keyboard.Press(Key.Enter);
        _ = app.PumpAndSettle();
        Paint? wrong = Visual(app, masked).BorderPaint;
        _ = app.Keyboard.Type("234");
        _ = app.PumpAndSettle();

        Assert.Equal((32f, (Paint?)c.ColorNeutralStroke1), rest);
        Assert.Equal(((Paint?)c.ColorPaletteRedBorder2, (Paint?)c.ColorNeutralStroke1), (wrong, Visual(app, masked).BorderPaint));
    }

    /// <summary>
    /// A slot is a square of the text field's height with its outline's background, border, and corners and room of 2 on each side;
    /// the active one takes the brand's stroke, the character colorNeutralForeground1 and the placeholder colorNeutralForeground4,
    /// and an empty active slot a caret of 1 by the font's size. The separator is the minus in colorNeutralForeground3.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, of slots: small with "1", medium active and empty, large with the placeholder "0"; and a medium
    ///   separator.
    ///
    /// Steps:
    /// - Pump; read each slot's size, margin, background, border, corners, and color, the caret's size and color, and the
    ///   separator's color.
    ///
    /// Expected:
    /// - 24, 32, and 40 square; margins 2; colorNeutralBackground1; borders of 1 in colorNeutralStroke1,
    ///   colorCompoundBrandStroke, and colorNeutralStroke1; corners 4; colorNeutralForeground1, 4, and 4; the caret 1 by 14 in
    ///   colorNeutralForeground1; the separator colorNeutralForeground3.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task OtpSlot_TakesTheInputsBox_InEachState()
    {
        FluentColors c = FluentTheme.Create(ThemeVariant.Light, Density.Standard, null).Colors;
        var slots = new Element[3];
        Element separator = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                Row(
                    slots[0] = Fluent.OtpSlot(new OtpSlot(0, new Rune('1'), false, false, null), InputSize.Small),
                    slots[1] = Fluent.OtpSlot(new OtpSlot(1, null, true, true, null)),
                    slots[2] = Fluent.OtpSlot(new OtpSlot(2, null, false, false, "0"), InputSize.Large),
                    separator = Fluent.OtpSeparator()
                ),
            Options(Light)
        );
        _ = app.PumpAndSettle();

        Assert.Equal([(24f, 24f), (32f, 32f), (40f, 40f)], slots.Select(s => (app.Tree.GetRect(s.Node).Width, app.Tree.GetRect(s.Node).Height)));
        Assert.All(slots, s => Assert.Equal((2f, 2f), (Margin(app, s).Left, Margin(app, s).Right)));
        Assert.All(slots, s =>
            Assert.Equal(((Paint?)c.ColorNeutralBackground1, new CornerRadii(4)), (Visual(app, s).Background, Visual(app, s).Radii))
        );
        Assert.Equal(
            [(Paint?)c.ColorNeutralStroke1, c.ColorCompoundBrandStroke, c.ColorNeutralStroke1],
            slots.Select(s => Visual(app, s).BorderPaint)
        );
        Assert.Equal(
            [(Color?)c.ColorNeutralForeground1, c.ColorNeutralForeground4, c.ColorNeutralForeground4],
            slots.Select(s => Visual(app, s).Foreground)
        );
        var caret = new Element(app.Tree, app.Tree.Nodes.GetRef(slots[1].Node).FirstChild);
        Rect caretRect = app.Tree.GetRect(caret.Node);
        Assert.Equal((1f, 14f, (Paint?)c.ColorNeutralForeground1), (caretRect.Width, caretRect.Height, Visual(app, caret).Background));
        Assert.Equal((Color?)c.ColorNeutralForeground3, Visual(app, separator).Foreground);
    }

    /// <summary>
    /// The caret of an empty active slot blinks at the OS's interval, as a text field's caret does, and stops with the slot.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, whose caret blinks (530 ms), of a box and a code field of 4 Fluent slots holding "12".
    ///
    /// Steps:
    /// - Focus the field; read the caret's opacity of slot 2; pump 530 ms and read it; pump 530 ms and read it. Focus the box and
    ///   settle.
    ///
    /// Expected:
    /// - 1, 0, 1; the app settles (no timer of the caret is left).
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task OtpSlot_Caret_BlinksAtTheOsInterval()
    {
        var made = new Element[4];
        Element other = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                Column(
                    other = Box().Width(20).Height(20).Focusable(),
                    Primitive.OtpField(Signal.Create("12"), 4, new OtpFieldOptions { Slot = s => made[s.Index] = Fluent.OtpSlot(s) })
                ),
            Options(Light) with
            {
                CaretBlink = true,
            }
        );
        _ = app.PumpAndSettle();
        _ = app.Focus(app.FindByRole(SemanticsRole.Edit)[0]);
        app.Pump(TimeSpan.Zero);
        var caret = new Element(app.Tree, app.Tree.Nodes.GetRef(made[2].Node).FirstChild);
        var opacities = new List<float> { Visual(app, caret).Opacity };

        for (int i = 0; i < 2; i++)
        {
            app.Pump(TimeSpan.FromMilliseconds(530));
            opacities.Add(Visual(app, caret).Opacity);
        }

        _ = app.Focus(other);
        _ = app.PumpAndSettle();

        Assert.Equal([1f, 0f, 1f], opacities);
    }

    /// <summary>
    /// The masked text boxes and the one-time code fields in the light, dark, and high-contrast themes match their goldens: masked
    /// boxes' prompts without the focus, one with HidePromptOnLeave, and the letters' case; a code field empty, active, and full,
    /// with a separator between its groups.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app of 560 by 260 in the locale "en" drawn by WARP, in the variant's appearance, of those parts; the second code
    ///   field focused.
    ///
    /// Steps:
    /// - Settle; compare the frame with the golden.
    ///
    /// Expected:
    /// - The frame matches fluent-masked-otp-light.png, fluent-masked-otp-dark.png, or fluent-masked-otp-high-contrast.png.
    /// </remarks>
    /// <param name="variant">The variant of the OS's appearance.</param>
    /// <param name="golden">The golden's file name.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(ThemeVariant.Light, "fluent-masked-otp-light.png")]
    [InlineData(ThemeVariant.Dark, "fluent-masked-otp-dark.png")]
    [InlineData(ThemeVariant.HighContrast, "fluent-masked-otp-high-contrast.png")]
    public async Task MaskedAndOtp_EachVariant_MatchesItsGolden(ThemeVariant variant, string golden)
    {
        SystemAppearance os = variant switch
        {
            ThemeVariant.Light => Light,
            ThemeVariant.Dark => Dark,
            _ => new SystemAppearance(ColorScheme.Dark, true, null, Black),
        };
        Element focused = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
            {
                var slot = new OtpFieldOptions { Slot = s => Fluent.OtpSlot(s), GroupSeparator = () => Fluent.OtpSeparator() };
                return Row(
                        Column(
                                Fluent.MaskedTextBox("(999) 000-0000", Signal.Create("555")),
                                Fluent.MaskedTextBox("00/00/0000", Signal.Create("1231"), new MaskedTextBoxOptions { HidePromptOnLeave = true }),
                                Fluent.MaskedTextBox("00:00", Signal.Create("1"), new MaskedTextBoxOptions { Required = true }),
                                Fluent.MaskedTextBox(">LL-0000", Signal.Create("ab12"))
                            )
                            .Gap(8)
                            .Width(220),
                        Column(
                                Primitive.OtpField(Signal.Create(string.Empty), 6, slot with { Placeholder = "000000" }),
                                focused = Primitive.OtpField(Signal.Create("12"), 6, slot with { Groups = [3, 3] }),
                                Primitive.OtpField(Signal.Create("123456"), 6, slot with { Groups = [3, 3] })
                            )
                            .Gap(12)
                    )
                    .Padding(16)
                    .Gap(24);
            },
            Options(os) with
            {
                SupportedLocales = [CldrLocales.En],
                Width = 560,
                Height = 260,
                Renderer = () => new WarpRenderer(),
            }
        );
        _ = app.PumpAndSettle();
        _ = app.Focus(new Element(app.Tree, app.Tree.Nodes.GetRef(focused.Node).FirstChild));
        _ = app.PumpAndSettle();

        await app.MatchesGoldenAsync(golden);
    }

    /// <summary>
    /// A focused masked text box shows its prompt and the focus's line, also with HidePromptOnLeave, beside one without the focus,
    /// in the light, dark, and high-contrast themes.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app of 280 by 110 in the locale "en" drawn by WARP, in the variant's appearance, of a date box with
    ///   HidePromptOnLeave holding "1231", focused, and one without it holding the same.
    ///
    /// Steps:
    /// - Settle; compare the frame with the golden.
    ///
    /// Expected:
    /// - The frame matches fluent-masked-focus-light.png, fluent-masked-focus-dark.png, or fluent-masked-focus-high-contrast.png.
    /// </remarks>
    /// <param name="variant">The variant of the OS's appearance.</param>
    /// <param name="golden">The golden's file name.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(ThemeVariant.Light, "fluent-masked-focus-light.png")]
    [InlineData(ThemeVariant.Dark, "fluent-masked-focus-dark.png")]
    [InlineData(ThemeVariant.HighContrast, "fluent-masked-focus-high-contrast.png")]
    public async Task MaskedFocused_EachVariant_MatchesItsGolden(ThemeVariant variant, string golden)
    {
        SystemAppearance os = variant switch
        {
            ThemeVariant.Light => Light,
            ThemeVariant.Dark => Dark,
            _ => new SystemAppearance(ColorScheme.Dark, true, null, Black),
        };
        Element focused = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                Column(
                        focused = Fluent.MaskedTextBox("00/00/0000", Signal.Create("1231"), new MaskedTextBoxOptions { HidePromptOnLeave = true }),
                        Fluent.MaskedTextBox("00/00/0000", Signal.Create("1231"))
                    )
                    .Padding(16)
                    .Gap(8)
                    .Width(248),
            Options(os) with
            {
                SupportedLocales = [CldrLocales.En],
                Width = 280,
                Height = 110,
                Renderer = () => new WarpRenderer(),
            }
        );
        _ = app.PumpAndSettle();
        _ = app.Focus(new Element(app.Tree, app.Tree.Nodes.GetRef(focused.Node).FirstChild));
        _ = app.PumpAndSettle();

        await app.MatchesGoldenAsync(golden);
    }

    private static (float Left, float Right) Margin(HeadlessApp app, Element element)
    {
        Edges margin = EdgeInsets.ResolveOrZero(app.Tree.Nodes.GetRef(element.Node).Layout.Style.Margin, 0);
        return (margin.Left, margin.Right);
    }
}
