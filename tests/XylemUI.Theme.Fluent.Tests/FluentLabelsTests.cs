using XylemUI.Primitives;
using XylemUI.Testing.D3D11;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Theme.Fluent.Tests.FluentHeadless;

namespace XylemUI.Theme.Fluent.Tests;

// The label with an info button and the editable label of row B9 in the Fluent theme (design §13.1, "文字の入力の組", "テーマ",
// question 67): the info button's box, colors, icons, and flyout; the editable label's button beside its field; and the goldens.
// The info label's values are Fluent v9's react-infolabel at microsoft/fluentui f9720c35, read through the theme's tokens; the
// editable label's are the owner's choice (https://github.com/YUKIKEDA/XylemUI/issues/1151#issuecomment-7909185994).
public sealed class FluentLabelsTests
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
    /// The info button of each size is its icon with a padding of 4 (2 for the large label), reaching 2 (1) past the label's line
    /// above and below, with no background and colorNeutralForeground2, the transparent hover's and press's backgrounds with the
    /// brand's hover and press text, and corners of borderRadiusMedium.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, of info labels "Small", "Medium", and "Large" of the three sizes.
    ///
    /// Steps:
    /// - Read each button's size and vertical margins; read the medium button's background, color, hover, and press.
    ///
    /// Expected:
    /// - 20 by 20 and -2; 24 by 24 and -2; 24 by 24 and -1. Transparent, colorNeutralForeground2, colorTransparentBackgroundHover with
    ///   colorNeutralForeground2BrandHover, colorTransparentBackgroundPressed with colorNeutralForeground2BrandPressed.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task InfoButton_OfEachSize_IsItsIconWithFluentsPadding()
    {
        FluentColors c = FluentTheme.Create(ThemeVariant.Light, Density.Standard, null).Colors;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                Column(
                        Fluent.InfoLabel(Elements.Text("Small"), () => Elements.Text("Info."), size: InfoLabelSize.Small),
                        Fluent.InfoLabel(Elements.Text("Medium"), () => Elements.Text("Info.")),
                        Fluent.InfoLabel(Elements.Text("Large"), () => Elements.Text("Info."), size: InfoLabelSize.Large)
                    )
                    .Gap(16),
            Options(Light) with
            {
                SupportedLocales = [CldrLocales.En],
            }
        );
        _ = app.PumpAndSettle();
        var seen = new List<(float, float, float)>();
        foreach (string name in (string[])["Small", "Medium", "Large"])
        {
            Element button = app.FindByRole(SemanticsRole.Button, name + " Information")[0];
            Rect rect = app.Tree.GetRect(button.Node);
            Edges margin = EdgeInsets.ResolveOrZero(app.Tree.Nodes.GetRef(button.Node).Layout.Style.Margin, 0);
            seen.Add((rect.Width, rect.Height, margin.Top));
            Assert.Equal(margin.Top, margin.Bottom);
        }

        NodeVisual medium = Visual(app, app.FindByRole(SemanticsRole.Button, "Medium Information")[0]);

        Assert.Equal([(20f, 20f, -2f), (24f, 24f, -2f), (24f, 24f, -1f)], seen);
        Assert.Equal(((Paint?)c.ColorTransparentBackground, (Color?)c.ColorNeutralForeground2), (medium.Background, medium.Foreground));
        Assert.Equal(
            (
                (Paint?)c.ColorTransparentBackgroundHover,
                (Color?)c.ColorNeutralForeground2BrandHover,
                (Paint?)c.ColorTransparentBackgroundPressed,
                (Color?)c.ColorNeutralForeground2BrandPressed
            ),
            (
                medium.States!.Hovered!.Value.Background,
                medium.States.Hovered!.Value.Foreground,
                medium.States.Pressed!.Value.Background,
                medium.States.Pressed!.Value.Foreground
            )
        );
    }

    /// <summary>
    /// The regular icon shows at rest; the filled one under the pointer and while the flyout is open, when the button takes the
    /// selected colors. The flyout goes above the button from its start, on a surface with a padding of 12 and Caption1, at most 264
    /// wide; the large label's takes 16 and Body1.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, of a medium info label "Email" and a large one "Name", whose information is a long text.
    ///
    /// Steps:
    /// - Read which icon shows. Move the pointer over the button; read it. Move it away; click the button; read it, the button's
    ///   colors, the popup's placement, the surface's padding, font size, and width. Press Esc; open the large label's flyout; read
    ///   its surface's padding and font size.
    ///
    /// Expected:
    /// - Regular; filled; filled, colorTransparentBackgroundSelected and colorNeutralForeground2BrandSelected, top-left against
    ///   top-right, 12, 12, 264; 16, 14.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task InfoButton_FilledWhenHoveredOrOpen_AndTheFlyoutAboveItsStart()
    {
        FluentColors c = FluentTheme.Create(ThemeVariant.Light, Density.Standard, null).Colors;
        const string Long = "Your address is never shown to the other people in this list, and we never share it with anyone at all.";
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                Column(
                        Fluent.InfoLabel(Elements.Text("Email"), () => Elements.Text(Long)),
                        Fluent.InfoLabel(Elements.Text("Name"), () => Elements.Text(Long), size: InfoLabelSize.Large)
                    )
                    .Padding(300, 200)
                    .Gap(16),
            Options(Light) with
            {
                SupportedLocales = [CldrLocales.En],
                Width = 900,
                Height = 500,
            }
        );
        _ = app.PumpAndSettle();
        Element button = app.FindByRole(SemanticsRole.Button, "Email Information")[0];
        var seen = new List<bool> { Filled(app, button) };
        (int x, int y) = app.CenterOf(button);
        app.Pointer.Move(x, y);
        _ = app.PumpAndSettle();
        seen.Add(Filled(app, button));
        app.Pointer.Move(5, 5);
        app.Pointer.Click(button);
        app.Pointer.Move(5, 5);
        _ = app.PumpAndSettle();
        seen.Add(Filled(app, button));
        (Paint?, Color?) open = (Visual(app, button).Background, Visual(app, button).Foreground);
        PopupPlacement placement = Assert.Single(app.Tree.MainWindow.Popups.Opened).Options.Placement;
        (float padding, float font, float width) = Surface(app);
        _ = app.Keyboard.Press(Key.Escape);
        _ = app.PumpAndSettle();
        app.Pointer.Click(app.FindByRole(SemanticsRole.Button, "Name Information")[0]);
        _ = app.PumpAndSettle();
        (float largePadding, float largeFont, _) = Surface(app);

        Assert.Equal([false, true, true], seen);
        Assert.Equal(((Paint?)c.ColorTransparentBackgroundSelected, (Color?)c.ColorNeutralForeground2BrandSelected), open);
        Assert.Equal((PopupAnchor.TopLeft, PopupAnchor.TopRight), (placement.Anchor, placement.Gravity));
        Assert.Equal((12f, 12f, 264f), (padding, font, width));
        Assert.Equal((16f, 14f), (largePadding, largeFont));
    }

    /// <summary>
    /// In high contrast the info button rests in CanvasText and takes Canvas on Highlight under the pointer, pressed, and open.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app in high contrast of an info label "Email".
    ///
    /// Steps:
    /// - Read the button's color, hover, and press; click it; read its background and color.
    ///
    /// Expected:
    /// - WindowText; Window on Highlight for both; Highlight and Window.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task InfoButton_InHighContrast_TakesCanvasOnHighlight()
    {
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () => Column(Fluent.InfoLabel(Elements.Text("Email"), () => Elements.Text("Info."))).Padding(200, 100),
            Options(HighContrast) with
            {
                SupportedLocales = [CldrLocales.En],
            }
        );
        _ = app.PumpAndSettle();
        Element button = app.FindByRole(SemanticsRole.Button, "Email Information")[0];
        NodeVisual rest = Visual(app, button);
        var lit = ((Paint?)DarkContrast.Highlight, (Color?)DarkContrast.Window);
        (Color?, (Paint?, Color?), (Paint?, Color?)) resting = (
            rest.Foreground,
            (rest.States!.Hovered!.Value.Background, rest.States.Hovered!.Value.Foreground),
            (rest.States.Pressed!.Value.Background, rest.States.Pressed!.Value.Foreground)
        );
        app.Pointer.Click(button);
        _ = app.PumpAndSettle();

        Assert.Equal(((Color?)DarkContrast.WindowText, lit, lit), resting);
        Assert.Equal(lit, (Visual(app, button).Background, Visual(app, button).Foreground));
    }

    /// <summary>
    /// The editable label's button is as high as its field, with the subtle button's colors, and its text starts where the field's
    /// does, for each size.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, of editable labels holding "pear" of the three sizes.
    ///
    /// Steps:
    /// - Read each button's height and its text's left; start each editing with Enter and read the field box's height and its
    ///   text's left. Read the medium button's background, color, and hover.
    ///
    /// Expected:
    /// - The same heights (24, 32, 40) and lefts; colorSubtleBackground, colorNeutralForeground2, colorSubtleBackgroundHover with
    ///   colorNeutralForeground2Hover.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task EditableLabel_TheButtonMatchesTheField()
    {
        FluentColors c = FluentTheme.Create(ThemeVariant.Light, Density.Standard, null).Colors;
        Element[] labels = new Element[3];
        InputSize[] sizes = [InputSize.Small, InputSize.Medium, InputSize.Large];
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
            {
                for (int i = 0; i < 3; i++)
                {
                    labels[i] = Fluent.EditableLabel(Signal.Create("pear"), size: sizes[i]).Width(200);
                }

                return Column(labels).Gap(16);
            },
            Options(Light) with
            {
                SupportedLocales = [CldrLocales.En],
            }
        );
        _ = app.PumpAndSettle();
        var viewing = new List<(float, float)>();
        IReadOnlyList<Element> buttons = app.FindByRole(SemanticsRole.Button, "pear");
        foreach (Element button in buttons)
        {
            viewing.Add((app.Tree.GetRect(button.Node).Height, TextLeft(app, button.Node)));
        }

        NodeVisual medium = Visual(app, buttons[1]);
        (Paint?, Color?, Paint?, Color?) look = (
            medium.Background,
            medium.Foreground,
            medium.States!.Hovered!.Value.Background,
            medium.States.Hovered!.Value.Foreground
        );
        var editing = new List<(float, float)>();
        for (int i = 0; i < 3; i++)
        {
            _ = app.Focus(buttons[i]);
            _ = app.Keyboard.Press(Key.Enter);
            _ = app.PumpAndSettle();
            Element field = app.FindByRole(SemanticsRole.Edit)[0];
            Handle<UiNode> frame = app.Tree.Nodes.GetRef(field.Node).Parent;
            editing.Add((app.Tree.GetRect(frame).Height, TextLeft(app, field.Node)));
        }

        Assert.Equal([(24f, viewing[0].Item2), (32f, viewing[1].Item2), (40f, viewing[2].Item2)], viewing);
        Assert.Equal(viewing, editing);
        Assert.Equal(
            (
                (Paint?)c.ColorSubtleBackground,
                (Color?)c.ColorNeutralForeground2,
                (Paint?)c.ColorSubtleBackgroundHover,
                (Color?)c.ColorNeutralForeground2Hover
            ),
            look
        );
    }

    /// <summary>
    /// The info labels of the three sizes, one with its flyout open, and an editable label shown and one being edited, in the light,
    /// dark, and high-contrast themes, match their goldens.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app of 520 by 300 in the locale "en" drawn by WARP, in the variant's appearance, of those parts.
    ///
    /// Steps:
    /// - Open the medium label's flyout with Enter; start the second editable label's editing from the app's signal; settle; compare
    ///   the frame with the golden.
    ///
    /// Expected:
    /// - The frame matches fluent-labels-light.png, fluent-labels-dark.png, or fluent-labels-high-contrast.png.
    /// </remarks>
    /// <param name="variant">The variant of the OS's appearance.</param>
    /// <param name="golden">The golden's file name.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(ThemeVariant.Light, "fluent-labels-light.png")]
    [InlineData(ThemeVariant.Dark, "fluent-labels-dark.png")]
    [InlineData(ThemeVariant.HighContrast, "fluent-labels-high-contrast.png")]
    public async Task Labels_EachVariant_MatchesItsGolden(ThemeVariant variant, string golden)
    {
        SystemAppearance os = variant switch
        {
            ThemeVariant.Light => Light,
            ThemeVariant.Dark => Dark,
            _ => new SystemAppearance(ColorScheme.Dark, true, null, Black),
        };
        Signal<bool> editing = Signal.Create(false);
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                Row(
                        Column(
                                Fluent.InfoLabel(Elements.Text("Email"), () => Elements.Text("We never share your address.")),
                                Fluent.InfoLabel(Elements.Text("Small"), () => Elements.Text("Info."), size: InfoLabelSize.Small),
                                Fluent.InfoLabel(Elements.Text("Large"), () => Elements.Text("Info."), size: InfoLabelSize.Large)
                            )
                            .Gap(16)
                            .Padding(0, 120, 0, 0),
                        Column(
                                Fluent.EditableLabel(Signal.Create("Quarterly report")).Width(200),
                                Fluent.EditableLabel(Signal.Create("Draft"), new EditableLabelOptions { IsEditing = editing }).Width(200)
                            )
                            .Gap(16)
                    )
                    .Padding(16)
                    .Gap(32),
            Options(os) with
            {
                SupportedLocales = [CldrLocales.En],
                Width = 520,
                Height = 300,
                CaretBlink = false,
                Renderer = () => new WarpRenderer(),
            }
        );
        _ = app.PumpAndSettle();
        _ = app.Focus(app.FindByRole(SemanticsRole.Button, "Email Information")[0]);
        _ = app.Keyboard.Press(Key.Enter);
        _ = app.PumpAndSettle();

        // The editing starts from the app's signal, which does not move the focus out of the open flyout: the field takes it.
        editing.Set(true);
        _ = app.PumpAndSettle();

        await app.MatchesGoldenAsync(golden);
    }

    // Whether the button's filled icon shows: the second of the two icons in its content's row.
    private static bool Filled(HeadlessApp app, Element button)
    {
        Handle<UiNode> row = app.Tree.Nodes.GetRef(button.Node).FirstChild;
        Handle<UiNode> filled = app.Tree.Nodes.GetRef(app.Tree.Nodes.GetRef(row).FirstChild).NextSibling;
        return !app.Tree.Nodes.GetRef(filled).Layout.Style.Hidden;
    }

    // The open flyout's surface, inside the box that casts the shadow in the dialog's node: its padding, its text's size, and its
    // width.
    private static (float Padding, float FontSize, float Width) Surface(HeadlessApp app)
    {
        Element dialog = Assert.Single(app.FindByRole(SemanticsRole.Dialog));
        Handle<UiNode> wrap = app.Tree.Nodes.GetRef(dialog.Node).FirstChild;
        Handle<UiNode> surface = app.Tree.Nodes.GetRef(wrap).FirstChild;
        Edges padding = EdgeInsets.ResolveOrZero(app.Tree.Nodes.GetRef(surface).Layout.Style.Padding, 0);
        return (padding.Left, app.Tree.TextStyleOf(FirstText(app, surface)).Size, app.Tree.GetRect(surface).Width);
    }

    // The first text leaf under a node, down its first children.
    private static Handle<UiNode> FirstText(HeadlessApp app, Handle<UiNode> node)
    {
        Handle<UiNode> at = node;
        while (app.Tree.Nodes.GetRef(at).Text is null)
        {
            at = app.Tree.Nodes.GetRef(at).FirstChild;
        }

        return at;
    }

    // The left of the first text leaf under a node, in the window: the layout boxes' lefts up to the root.
    private static float TextLeft(HeadlessApp app, Handle<UiNode> node)
    {
        float left = 0;
        for (Handle<UiNode> at = FirstText(app, node); !at.IsNone; at = app.Tree.Nodes.GetRef(at).Parent)
        {
            left += app.Tree.GetRect(at).X;
        }

        return left;
    }
}
