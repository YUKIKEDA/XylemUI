using XylemUI.Primitives;
using XylemUI.Testing.D3D11;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Theme.Fluent.Tests.FluentHeadless;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.Theme.Fluent.Tests;

// The Fluent menu (row B8, design §13.1, "The menu and toolbar group", "Theme"): the panel and the item kinds, drawn with the
// values of Fluent v9's react-menu styles.
public sealed class FluentMenuTests
{
    /// <summary>
    /// The panel and each kind of item take Fluent v9's values: the surface, its two shadows, and its width; the items' height,
    /// colors, and states; the checkmark that shows the value and keeps its place; the divider and the group's heading.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, with a 100 × 30 anchor whose menu is open: a heading, a check item at true, a check item at false, a
    ///   separator, and two radio items of a group at 1, for 1 and 2.
    ///
    /// Steps:
    /// - Pump; read the panel, the items, their checkmarks, the separator, and the heading. Set the group to 2 and the first check
    ///   item's value to false; pump; read the checkmarks again.
    ///
    /// Expected:
    /// - The surface: colorNeutralBackground1, a border of colorTransparentStroke, corners borderRadiusMedium, shadow16's key shadow
    ///   with its ambient one on the box around it, at least 138 wide. The check item: at least 32 high, colorNeutralForeground2
    ///   on colorNeutralBackground1, hovered colorNeutralBackground1Hover, pressed colorNeutralBackground1Pressed, disabled
    ///   colorNeutralForegroundDisabled on colorNeutralBackground1, focus-visible the buttons' ring of strokeWidthThick; its
    ///   checkmark 16 × 16. The checkmarks' opacities: 1, 0, 1, 0, then 0, 0, 0, 1; the items keep their widths. The separator:
    ///   1 high, colorNeutralStroke2, 10 wider than the items. The heading: 32 high, colorNeutralForeground3; its text is read
    ///   as "View".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task MenuParts_TakeFluentsValues()
    {
        FluentTheme light = FluentTheme.Create(ThemeVariant.Light, Density.Standard, null);
        var open = Signal.Create(false);
        var first = Signal.Create(true);
        var group = Signal.Create(1);
        Element panel = default;
        Element header = default;
        Element heading = default;
        Element separator = default;
        var items = new Element[4];
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                Box()
                    .Width(100)
                    .Height(30)
                    .Menu(open, () =>
                        panel = Fluent.MenuList(
                            header = Fluent.MenuGroupHeader(heading = Elements.Text("View")),
                            items[0] = Fluent.MenuCheckboxItem(first, Elements.Text("Ruler")),
                            items[1] = Fluent.MenuCheckboxItem(Signal.Create(false), Elements.Text("Grid")),
                            separator = Fluent.MenuSeparator(),
                            items[2] = Fluent.MenuRadioItem(group, 1, Elements.Text("Small")),
                            items[3] = Fluent.MenuRadioItem(group, 2, Elements.Text("Large"))
                        )
                    ),
            Options(Light)
        );
        open.Set(true);
        _ = app.PumpAndSettle();
        NodeHandle surface = First(app, panel.Node);
        NodeVisual s = VisualOf(app, surface);
        NodeVisual item = VisualOf(app, items[0].Node);
        NodeHandle[] marks = Array.ConvertAll(items, i => First(app, First(app, i.Node)));
        float[] before = Array.ConvertAll(marks, m => VisualOf(app, m).Opacity);
        float width = app.Tree.GetRect(items[0].Node).Width;
        group.Set(2);
        first.Set(false);
        _ = app.PumpAndSettle();
        float[] after = Array.ConvertAll(marks, m => VisualOf(app, m).Opacity);

        FluentColors c = light.Colors;
        Assert.Equal((Paint?)c.ColorNeutralBackground1, s.Background);
        Assert.Equal((Paint?)c.ColorTransparentStroke, s.BorderPaint);
        Assert.Equal(new CornerRadii(light.Radii.BorderRadiusMedium), s.Radii);
        Assert.Equal((light.Shadows.Shadow16.Ambient, light.Shadows.Shadow16.Key), (VisualOf(app, panel.Node).Shadow, s.Shadow));
        Assert.True(app.Tree.GetRect(surface).Width >= 138);

        Assert.True(app.Tree.GetRect(items[0].Node).Height >= 32);
        Assert.Equal((Paint?)c.ColorNeutralBackground1, item.Background);
        Assert.Equal(c.ColorNeutralForeground2, item.Foreground);
        Assert.Equal((Paint?)c.ColorNeutralBackground1Hover, item.States!.Hovered!.Value.Background);
        Assert.Equal((Paint?)c.ColorNeutralBackground1Pressed, item.States.Pressed!.Value.Background);
        Assert.Equal(c.ColorNeutralForegroundDisabled, item.States.Disabled!.Value.Foreground);
        Assert.Equal((Paint?)c.ColorNeutralBackground1, item.States.Disabled.Value.Background);
        Assert.Equal(ButtonLooks.FocusRing(light, light.Sizes.StrokeWidths.StrokeWidthThick), item.States.Focus!.FocusVisible!.Value.InnerRing);
        Assert.Equal((16f, 16f), (app.Tree.GetRect(marks[0]).Width, app.Tree.GetRect(marks[0]).Height));
        Assert.Equal([1f, 0f, 1f, 0f], before);
        Assert.Equal([0f, 0f, 0f, 1f], after);
        Assert.Equal(width, app.Tree.GetRect(items[0].Node).Width);

        Assert.Equal(1f, app.Tree.GetRect(separator.Node).Height);
        Assert.Equal((Paint?)c.ColorNeutralStroke2, VisualOf(app, separator.Node).Background);
        Assert.Equal(width + 10, app.Tree.GetRect(separator.Node).Width);
        Assert.Equal(32f, app.Tree.GetRect(header.Node).Height);
        Assert.Equal(c.ColorNeutralForeground3, VisualOf(app, header.Node).Foreground);
        Assert.Equal("View", app.AccessibilityOf(heading).Name);
    }

    /// <summary>
    /// In high contrast, a hovered or pressed item is Highlight with HighlightText, and a disabled one is GrayText, as Fluent v9's
    /// forced colors.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app in high contrast with an open menu of a check item and a disabled one.
    ///
    /// Steps:
    /// - Pump; read the first item's states and the disabled item's look.
    ///
    /// Expected:
    /// - Hovered and pressed: Highlight with HighlightText. Disabled: GrayText.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task MenuItem_InHighContrast_TakesTheForcedColors()
    {
        var open = Signal.Create(false);
        var items = new Element[2];
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                Box()
                    .Width(100)
                    .Height(30)
                    .Menu(open, () =>
                        Fluent.MenuList(
                            items[0] = Fluent.MenuCheckboxItem(Signal.Create(true), Elements.Text("On")),
                            items[1] = Fluent.MenuCheckboxItem(Signal.Create(false), Elements.Text("Off"), enabled: false)
                        )
                    ),
            Options(HighContrast)
        );
        open.Set(true);
        _ = app.PumpAndSettle();
        PseudoStyles states = VisualOf(app, items[0].Node).States!;

        Paint highlight = DarkContrast.Highlight;
        Assert.Equal((highlight, DarkContrast.HighlightText), (states.Hovered!.Value.Background, states.Hovered.Value.Foreground));
        Assert.Equal((highlight, DarkContrast.HighlightText), (states.Pressed!.Value.Background, states.Pressed.Value.Foreground));
        Assert.Equal(DarkContrast.GrayText, VisualOf(app, items[1].Node).States!.Disabled!.Value.Foreground);
    }

    /// <summary>
    /// An open Fluent menu matches its golden in light, dark, and high contrast (WARP).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app of 320 x 300 with WARP and a menu open below a 100 × 30 anchor: a heading, a check item at true, a
    ///   disabled check item, a separator, two radio items with the second chosen, and a plain item. The OS's appearance is light,
    ///   dark, or a high-contrast theme.
    ///
    /// Steps:
    /// - Pump; compare the frame with the variant's golden.
    ///
    /// Expected:
    /// - The frame matches fluent-menu-light.png, fluent-menu-dark.png, or fluent-menu-high-contrast.png.
    /// </remarks>
    /// <param name="variant">The variant of the OS's appearance.</param>
    /// <param name="golden">The golden's file name.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(ThemeVariant.Light, "fluent-menu-light.png")]
    [InlineData(ThemeVariant.Dark, "fluent-menu-dark.png")]
    [InlineData(ThemeVariant.HighContrast, "fluent-menu-high-contrast.png")]
    public async Task Menu_EachVariant_MatchesItsGolden(ThemeVariant variant, string golden)
    {
        SystemAppearance os = variant switch
        {
            ThemeVariant.Light => Light,
            ThemeVariant.Dark => Dark,
            _ => HighContrast,
        };
        var open = Signal.Create(false);
        var group = Signal.Create(2);
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                Box()
                    .Width(100)
                    .Height(30)
                    .Menu(open, () =>
                        Fluent.MenuList(
                            Fluent.MenuGroupHeader(Elements.Text("View")),
                            Fluent.MenuCheckboxItem(Signal.Create(true), Elements.Text("Ruler")),
                            Fluent.MenuCheckboxItem(Signal.Create(false), Elements.Text("Grid"), enabled: false),
                            Fluent.MenuSeparator(),
                            Fluent.MenuRadioItem(group, 1, Elements.Text("Small")),
                            Fluent.MenuRadioItem(group, 2, Elements.Text("Large")),
                            Fluent.MenuItem(Elements.Text("Reset"), () => { })
                        )
                    ),
            Options(os) with
            {
                Width = 320,
                Height = 300,
                Renderer = () => new WarpRenderer(),
            }
        );
        open.Set(true);
        _ = app.PumpAndSettle();

        await app.MatchesGoldenAsync(golden);
    }

    private static NodeHandle First(HeadlessApp app, NodeHandle node) => app.Tree.Nodes.GetRef(node).FirstChild;

    private static NodeVisual VisualOf(HeadlessApp app, NodeHandle node) => app.Tree.Nodes.GetRef(node).Visual!;
}
