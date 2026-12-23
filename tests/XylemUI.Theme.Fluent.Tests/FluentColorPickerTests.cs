using XylemUI.Primitives;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Theme.Fluent.Tests.FluentHeadless;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.Theme.Fluent.Tests;

// The Fluent color picker of row B2b (design §13.1, "色の選択のテーマ"): the default layout of WinUI's ColorPicker (microsoft-ui-xaml
// 63a885f3d6, ColorPicker.xaml) with the parts of Fluent v9's react-color-picker (microsoft/fluentui f9720c35ba), the preview box
// and the opacity of Issue #1595's decision 17, the checkerboard's bands, and the frames of a drag.
public sealed class FluentColorPickerTests
{
    /// <summary>
    /// The default picker lays out the area of 300 with the preview box 44 wide 12 at its right, the hue slider 32 high under it, no
    /// opacity slider, and the select of RGB with the hex field of 6 digits, then the fields of red, green, and blue with their names;
    /// the parts are 4 apart.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, of a default color picker of red at the alpha 0.5.
    ///
    /// Steps:
    /// - Pump; read the parts' boxes, the sliders, the hex field's text, the number fields' names, and the color.
    ///
    /// Expected:
    /// - The area 300 by 300; the preview 44 by 300, 12 right of it; the hue slider at 300 + 6 + 4 down and at least 32 high; one
    ///   slider besides the area; "#FF0000"; the fields Red, Green, and Blue; the alpha 0.5 kept.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Default_LaysOutWinUIsParts_WithThePreviewAndNoOpacity()
    {
        var color = Signal.Create(new HsvColor(0, 1, 1, 0.5f));
        Element picker = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() => Column(picker = Fluent.ColorPicker(color)), Options(Light));
        _ = app.PumpAndSettle();

        NodeHandle top = First(app, picker.Node);
        NodeHandle area = First(app, top);
        NodeHandle preview = app.Tree.Nodes.GetRef(area).NextSibling;
        NodeHandle hue = app.Tree.Nodes.GetRef(top).NextSibling;
        Rect areaBox = app.Tree.GetRect(area);
        Rect previewBox = app.Tree.GetRect(preview);
        Rect hueBox = app.Tree.GetRect(hue);

        Assert.Equal((300f, 300f), (areaBox.Width, areaBox.Height));
        Assert.Equal((44f, 300f, 12f), (previewBox.Width, previewBox.Height, previewBox.X - areaBox.X - areaBox.Width));
        Assert.Equal(310f, hueBox.Y);
        Assert.True(hueBox.Height >= 32, $"The hue slider is {hueBox.Height} high.");
        Assert.Equal(2, app.FindByRole(SemanticsRole.Slider).Count);
        Assert.Equal("#FF0000", app.AccessibilityOf(app.FindByRole(SemanticsRole.Edit)[0]).Value);
        Assert.Equal(["Red", "Green", "Blue"], NumberNames(app));
        Assert.Equal(0.5f, color.Peek().Alpha);
    }

    /// <summary>
    /// A picker that includes the alpha shows the opacity slider and field and writes 8 digits; the select of HSV shows the fields of
    /// the hue, the saturation, and the value; a picker without the preview has the area alone in its first row.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, of a color picker of red at the alpha 0.5 that includes the alpha and shows no preview.
    ///
    /// Steps:
    /// - Pump; read the sliders, the hex text, and the number fields' names; choose HSV in the select; read the names.
    ///
    /// Expected:
    /// - Three sliders besides none (the area, the hue, and the opacity); "#FF000080"; Red, Green, Blue, Opacity; then Hue,
    ///   Saturation, Value, Opacity; one node in the first row.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task IncludeAlpha_ShowsTheOpacity_AndHsvShowsItsFields()
    {
        var color = Signal.Create(new HsvColor(0, 1, 1, 0.5f));
        Element picker = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () => Column(picker = Fluent.ColorPicker(color, new ColorPickerOptions { IncludeAlpha = true, ShowsPreview = false })),
            Options(Light)
        );
        _ = app.PumpAndSettle();

        int sliders = app.FindByRole(SemanticsRole.Slider).Count;
        string? hex = app.AccessibilityOf(app.FindByRole(SemanticsRole.Edit)[0]).Value;
        string[] rgb = NumberNames(app);
        _ = app.Focus(app.FindByRole(SemanticsRole.ComboBox)[0]);
        _ = app.Keyboard.Press(Key.Down);
        _ = app.PumpAndSettle();
        string[] hsv = NumberNames(app);

        Assert.Equal((3, "#FF000080"), (sliders, hex));
        Assert.Equal(["Red", "Green", "Blue", "Opacity"], rgb);
        Assert.Equal(["Hue", "Saturation", "Value", "Opacity"], hsv);
        Assert.True(app.Tree.Nodes.GetRef(First(app, First(app, picker.Node))).NextSibling.IsNone);
    }

    /// <summary>
    /// The parts take Fluent v9's values through the theme's tokens: the area's border and corners, the thumb's disc, edge, and ring,
    /// the rails' thickness, corners, and lines, and the preview's border; in high contrast the same, with the tokens' high-contrast
    /// colors, and the rails' colors unchanged.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app of the variant, of a color picker of a green at the alpha 0.5 that includes the alpha.
    ///
    /// Steps:
    /// - Pump; read the area's look, its thumb's three boxes, the hue's and the opacity's rails, the hue's thumb, and the preview.
    ///
    /// Expected:
    /// - The look's border 1 in colorNeutralStroke1 and corners of 4; the thumb a box of 20 casting shadow4's ambient shadow, a disc
    ///   of 20 with an edge of 1 in colorNeutralForeground4 on colorNeutralBackground1 casting its key shadow, and a ring of 18 with
    ///   a border of 2 in colorNeutralBackground1 filled with the color, all circular; the hue's rail 20 high and at least 200 long
    ///   with corners of 4 and a line of 1 in colorTransparentStroke, filled with the hues; the opacity's rail with a border of 1 in
    ///   colorNeutralStroke1; the preview 44 wide with a border of 1 in colorNeutralStroke1 and corners of 4; the focus draws the
    ///   discs' edges (the area's through its group, the slider's its own) in colorStrokeFocus2, and the disabled ring takes
    ///   colorNeutralForegroundDisabled.
    /// </remarks>
    /// <param name="variant">The theme's variant.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(ThemeVariant.Light)]
    [InlineData(ThemeVariant.HighContrast)]
    public async Task Parts_TakeFluentsValues(ThemeVariant variant)
    {
        FluentTheme theme =
            variant == ThemeVariant.Light
                ? FluentTheme.Create(ThemeVariant.Light, Density.Standard, null)
                : FluentTheme.Create(ThemeVariant.HighContrast, Density.Standard, null, DarkContrast);
        FluentColors c = theme.Colors;
        var green = new HsvColor(120, 1, 1, 0.5f);
        Element picker = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () => Column(picker = Fluent.ColorPicker(Signal.Create(green), new ColorPickerOptions { IncludeAlpha = true })),
            Options(variant == ThemeVariant.Light ? Light : HighContrast)
        );
        _ = app.PumpAndSettle();

        NodeHandle top = First(app, picker.Node);
        NodeHandle area = First(app, top);
        NodeHandle look = First(app, area);
        NodeHandle thumb = app.Tree.Nodes.GetRef(look).NextSibling;
        NodeHandle disc = First(app, thumb);
        NodeHandle ring = First(app, disc);
        NodeHandle hue = app.Tree.Nodes.GetRef(top).NextSibling;
        NodeHandle alpha = app.Tree.Nodes.GetRef(hue).NextSibling;
        NodeHandle preview = app.Tree.Nodes.GetRef(area).NextSibling;
        NodeHandle hueRail = Rail(app, hue);
        NodeHandle alphaRail = Rail(app, alpha);
        var four = new CornerRadii(theme.Radii.BorderRadiusMedium);
        var circle = new CornerRadii(theme.Radii.BorderRadiusCircular);

        Assert.Equal((1f, (Paint?)c.ColorNeutralStroke1, four), (Border(app, look), VisualOf(app, look).BorderPaint, VisualOf(app, look).Radii));
        Assert.Equal((20f, 20f), (app.Tree.GetRect(thumb).Width, app.Tree.GetRect(thumb).Height));
        Assert.Equal((circle, theme.Shadows.Shadow4.Ambient), (VisualOf(app, thumb).Radii, VisualOf(app, thumb).Shadow));
        Assert.Equal(
            (20f, 1f, (Paint?)c.ColorNeutralForeground4, (Paint?)c.ColorNeutralBackground1, circle, theme.Shadows.Shadow4.Key),
            (
                app.Tree.GetRect(disc).Width,
                Border(app, disc),
                VisualOf(app, disc).BorderPaint,
                VisualOf(app, disc).Background,
                VisualOf(app, disc).Radii,
                VisualOf(app, disc).Shadow
            )
        );
        Assert.Equal(
            (18f, 2f, (Paint?)c.ColorNeutralBackground1, (Paint?)green.ToColor(), circle),
            (
                app.Tree.GetRect(ring).Width,
                Border(app, ring),
                VisualOf(app, ring).BorderPaint,
                VisualOf(app, ring).Background,
                VisualOf(app, ring).Radii
            )
        );
        Assert.Equal(
            (20f, four, 1f, (Paint?)c.ColorTransparentStroke),
            (app.Tree.GetRect(hueRail).Height, VisualOf(app, hueRail).Radii, Border(app, hueRail), VisualOf(app, hueRail).BorderPaint)
        );
        Assert.True(app.Tree.GetRect(hueRail).Width >= 200, $"The hue's rail is {app.Tree.GetRect(hueRail).Width} long.");
        Assert.NotNull(VisualOf(app, hueRail).Background!.Value.Gradient);
        Assert.Equal((1f, (Paint?)c.ColorNeutralStroke1), (Border(app, alphaRail), VisualOf(app, alphaRail).BorderPaint));
        NodeHandle hueDisc = Find(app, hue, n => app.Tree.Nodes.GetRef(n).Visual?.Shadow == theme.Shadows.Shadow4.Key);
        Assert.Equal((Paint?)c.ColorStrokeFocus2, VisualOf(app, disc).States!.Group!.Focus!.FocusVisible!.Value.BorderPaint);
        Assert.Equal((Paint?)c.ColorStrokeFocus2, VisualOf(app, hueDisc).States!.Focus!.FocusVisible!.Value.BorderPaint);
        Assert.Equal((Paint?)c.ColorNeutralForegroundDisabled, VisualOf(app, ring).States!.Disabled!.Value.Background);
        Assert.Equal(
            (44f, 1f, (Paint?)c.ColorNeutralStroke1, four),
            (app.Tree.GetRect(preview).Width, Border(app, preview), VisualOf(app, preview).BorderPaint, VisualOf(app, preview).Radii)
        );
    }

    /// <summary>
    /// The checkerboard is drawn in bands of 4 along the longer side: 11 for the preview of 44 by 300 and 5 for the opacity's rail
    /// of 20, inside their borders of 1.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, of a color picker that includes the alpha.
    ///
    /// Steps:
    /// - Pump; call the preview's and the opacity rail's draw functions on a display list; count the commands.
    ///
    /// Expected:
    /// - 11 and 5.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Checkerboard_IsDrawnInBands()
    {
        Element picker = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () => Column(picker = Fluent.ColorPicker(Signal.Create(new HsvColor(0, 1, 1)), new ColorPickerOptions { IncludeAlpha = true })),
            Options(Light)
        );
        _ = app.PumpAndSettle();

        NodeHandle top = First(app, picker.Node);
        NodeHandle preview = app.Tree.Nodes.GetRef(First(app, top)).NextSibling;
        NodeHandle alpha = app.Tree.Nodes.GetRef(app.Tree.Nodes.GetRef(top).NextSibling).NextSibling;

        Assert.Equal(11, Commands(app, Drawn(app, preview)));
        Assert.Equal(5, Commands(app, Drawn(app, alpha)));
    }

    /// <summary>
    /// The area's keys and the opacity slider's keys allocate nothing in the steady state, every layer, rail, and thumb following the
    /// color, while no assistive technology reads the window. The fields of the text entry are left out: each change of the color
    /// writes their text, a new string, and text updates are not yet in the zero-allocation scenarios (rule perf, "Text that changes
    /// every frame").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, of the theme's area, its hue slider, and its opacity slider of one color.
    ///
    /// Steps:
    /// - Focus the area; warm up Right and Left in turn; measure them. Do the same on the opacity slider.
    ///
    /// Expected:
    /// - Each key changes the color, and none allocates.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task SteadyState_KeysInTheAreaAndOnASlider_AllocateNothing()
    {
        var color = Signal.Create(new HsvColor(120, 0.5f, 0.5f, 0.5f));
        Element picker = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                picker = Column(
                    Row(Fluent.ColorArea(color)),
                    Fluent.ColorSlider(color, ColorChannel.Hue),
                    Fluent.ColorSlider(color, ColorChannel.Alpha)
                ),
            Options(Light)
        );
        _ = app.PumpAndSettle();
        NodeHandle top = First(app, picker.Node);
        NodeHandle alpha = app.Tree.Nodes.GetRef(app.Tree.Nodes.GetRef(top).NextSibling).NextSibling;
        int changed = 0;

        void Key(int i)
        {
            HsvColor before = color.Peek();
            _ = app.Keyboard.Press((i & 1) == 0 ? XylemUI.Key.Right : XylemUI.Key.Left);
            _ = app.PumpAndSettle();
            changed += color.Peek() != before ? 1 : 0;
        }

        foreach (NodeHandle part in new[] { First(app, top), alpha })
        {
            _ = app.Focus(new Element(app.Tree, part));
            for (int i = 0; i < 200; i++)
            {
                Key(i);
            }

            changed = 0;
            int keys = PerformanceAssert.DoesNotAllocate(1_000, Key);
            Assert.Equal(keys, changed);
        }
    }

    /// <summary>
    /// A number field whose number does not change makes no text: the area's keys on a gray, which move the value alone, allocate
    /// nothing beside the fields of the hue and the opacity.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, of the theme's area and the number fields of the hue and the opacity, of a gray of the hue 200.
    ///
    /// Steps:
    /// - Focus the area; warm up Up and Down in turn; measure them.
    ///
    /// Expected:
    /// - Each key changes the color's value, and none allocates.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task SteadyState_FieldsWhoseNumberStays_AllocateNothing()
    {
        var color = Signal.Create(new HsvColor(200, 0, 0.5f, 0.5f));
        Element area = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                Column(
                    area = Fluent.ColorArea(color),
                    Fluent.ColorNumberField(color, ColorComponent.Hue),
                    Fluent.ColorNumberField(color, ColorComponent.Alpha)
                ),
            Options(Light)
        );
        _ = app.PumpAndSettle();
        _ = app.Focus(area);
        int changed = 0;

        void Key(int i)
        {
            HsvColor before = color.Peek();
            _ = app.Keyboard.Press((i & 1) == 0 ? XylemUI.Key.Up : XylemUI.Key.Down);
            _ = app.PumpAndSettle();
            changed += color.Peek() != before ? 1 : 0;
        }

        for (int i = 0; i < 200; i++)
        {
            Key(i);
        }

        changed = 0;
        int keys = PerformanceAssert.DoesNotAllocate(1_000, Key);
        Assert.Equal(keys, changed);
    }

    private static NodeHandle First(HeadlessApp app, NodeHandle node) => app.Tree.Nodes.GetRef(node).FirstChild;

    private static NodeVisual VisualOf(HeadlessApp app, NodeHandle node) => app.Tree.Nodes.GetRef(node).Visual!;

    private static float Border(HeadlessApp app, NodeHandle node) => app.Tree.Nodes.GetRef(node).Layout.Border.Left;

    // A slider's rail: the first node under it, depth first, that is 20 high with corners.
    private static NodeHandle Rail(HeadlessApp app, NodeHandle node) =>
        Find(app, node, n => app.Tree.GetRect(n).Height == 20 && app.Tree.Nodes.GetRef(n).Visual is { Radii.TopLeft: > 0 });

    // The first node under a node, depth first, that a test takes.
    private static NodeHandle Find(HeadlessApp app, NodeHandle node, Func<NodeHandle, bool> takes)
    {
        for (NodeHandle child = First(app, node); !child.IsNone; child = app.Tree.Nodes.GetRef(child).NextSibling)
        {
            if (takes(child))
            {
                return child;
            }

            if (Find(app, child, takes) is { IsNone: false } found)
            {
                return found;
            }
        }

        return default;
    }

    // The names of the number fields, in order.
    private static string[] NumberNames(HeadlessApp app) =>
        [.. app.FindByRole(SemanticsRole.SpinButton).Select(e => app.AccessibilityOf(e).Name ?? string.Empty)];

    // The first node under a node, depth first, that has a draw function.
    private static NodeHandle Drawn(HeadlessApp app, NodeHandle node)
    {
        if (app.Tree.Nodes.GetRef(node).Visual?.Draw is not null)
        {
            return node;
        }

        for (NodeHandle child = First(app, node); !child.IsNone; child = app.Tree.Nodes.GetRef(child).NextSibling)
        {
            if (Drawn(app, child) is { IsNone: false } found)
            {
                return found;
            }
        }

        return default;
    }

    // The number of commands a node's draw function records in its own box.
    private static int Commands(HeadlessApp app, NodeHandle node)
    {
        Assert.False(node.IsNone);
        Rect box = app.Tree.GetRect(node);
        var list = new DisplayList();
        list.Reset(1);
        app.Tree.Nodes.GetRef(node).Visual!.Draw!(new DrawingContext(list, node), new Rect(0, 0, box.Width, box.Height));
        int count = 0;
        DisplayListReader reader = list.GetReader();
        while (reader.TryNext(out CommandTag tag))
        {
            count++;
            switch (tag)
            {
                case CommandTag.FillRect:
                    _ = reader.ReadFillRect();
                    break;
                case CommandTag.Shape:
                    _ = reader.ReadShape();
                    break;
                default:
                    throw new InvalidOperationException($"The test reads no {tag}.");
            }
        }

        return count;
    }
}
