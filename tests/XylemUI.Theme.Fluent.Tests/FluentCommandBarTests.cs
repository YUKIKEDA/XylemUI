using XylemUI.Primitives;
using XylemUI.Testing.D3D11;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Theme.Fluent.Tests.FluentHeadless;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.Theme.Fluent.Tests;

// The Fluent command bar (row B8, design §13.1, "The menu and toolbar group", "Theme"): Fluent v9's toolbar, its buttons, toggles,
// and dividers, the "More" button of its overflow story, and the menu of Fluent.MenuList.
public sealed class FluentCommandBarTests
{
    /// <summary>
    /// The bar and its parts take Fluent v9's values: the toolbar's padding, the medium subtle buttons and the toggle's checked look,
    /// the divider, the "More" button's square, and the menu's panel and items; the label positions lay the button out as Fluent's
    /// toolbar button, its vertical form, and an icon alone.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, 800 wide: a bar of a button "Cut" with an icon, a divider, a toggle "Bold" at true with an icon, and a
    ///   button "Plain" with none; a secondary button "Settings". Then the same bar with the labels at the bottom, and collapsed.
    ///
    /// Steps:
    /// - Pump; read the bar, the items, and the "More" button; click "More", pump, and read the menu's panel and item.
    ///
    /// Expected:
    /// - The bar: padding 8 at the sides and 4 above and below. "Cut": the subtle button's background and hovered look, at least 96
    ///   wide, its icon and label in a row. "Bold": the subtle button's checked look. The divider: 25 wide, its line strokeWidthThin
    ///   of colorNeutralStroke2. "More": 32 × 32 with the subtle look. The menu's surface at least 138 wide, its item at least 32
    ///   high on colorNeutralBackground1. Bottom: "Cut" holds a column. Collapsed: "Cut" is 32 wide; "Plain", with no icon, keeps its
    ///   label and at least 96.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task CommandBar_TakesFluentsValues()
    {
        FluentTheme light = FluentTheme.Create(ThemeVariant.Light, Density.Standard, null);
        var bars = new Element[3];
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                Column(
                    bars[0] = Fluent.CommandBar(Items(), [new CommandBarButton(() => "Settings", () => { })]),
                    bars[1] = Fluent.CommandBar(Items(), labelPosition: CommandBarLabelPosition.Bottom),
                    bars[2] = Fluent.CommandBar(Items(), labelPosition: CommandBarLabelPosition.Collapsed)
                ),
            Options(Light) with
            {
                Width = 800,
            }
        );
        _ = app.PumpAndSettle();
        NodeHandle[] children = Children(app, bars[0].Node);
        NodeVisual cut = VisualOf(app, children[0]);
        ButtonLooks subtle = ButtonLooks.Of(light, ButtonAppearance.Subtle);
        NodeHandle cutLook = First(app, children[0]);
        bool bottomIsColumn = IsColumn(app, First(app, Children(app, bars[1].Node)[0]));
        bool rightIsRow = !IsColumn(app, cutLook);
        float collapsedCut = app.Tree.GetRect(Children(app, bars[2].Node)[0]).Width;
        float collapsedPlain = app.Tree.GetRect(Children(app, bars[2].Node)[3]).Width;
        Element more = new(app.Tree, children[^1]);
        Rect moreRect = app.Tree.GetRect(more.Node);
        Rect bar = app.Tree.GetRect(bars[0].Node);
        Rect first = app.Tree.GetRect(children[0]);
        Rect divider = app.Tree.GetRect(children[1]);
        NodeVisual line = VisualOf(app, First(app, children[1]));
        float lineWidth = app.Tree.GetRect(First(app, children[1])).Width;

        app.Pointer.Click(more);
        _ = app.PumpAndSettle();
        NodeHandle menuItem = app.FindByRole(SemanticsRole.MenuItem)[0].Node;
        NodeHandle surface = app.Tree.Nodes.GetRef(app.Tree.Nodes.GetRef(menuItem).Parent).Parent;

        Assert.Equal((8f, 4f), (first.X - bar.X, first.Y - bar.Y));
        Assert.Equal(subtle.Background, cut.Background);
        Assert.Equal(subtle.Hovered, cut.States!.Hovered!.Value);
        Assert.InRange(first.Width, 96f, 800f);
        Assert.True(rightIsRow);
        Assert.Equal(subtle.Checked, VisualOf(app, children[2]).States!.Rare!.Checked!.Value);
        Assert.Equal(25f, divider.Width);
        Assert.Equal((Paint?)light.Colors.ColorNeutralStroke2, line.Background);
        Assert.Equal(light.Sizes.StrokeWidths.StrokeWidthThin, lineWidth);
        Assert.Equal((32f, 32f), (moreRect.Width, moreRect.Height));
        Assert.Equal(subtle.Background, VisualOf(app, more.Node).Background);
        Assert.InRange(app.Tree.GetRect(surface).Width, 138f, 300f);
        Assert.InRange(app.Tree.GetRect(menuItem).Height, 32f, 100f);
        Assert.Equal((Paint?)light.Colors.ColorNeutralBackground1, VisualOf(app, menuItem).Background);
        Assert.True(bottomIsColumn);
        Assert.Equal(32f, collapsedCut);
        Assert.InRange(collapsedPlain, 96f, 800f);
    }

    /// <summary>
    /// An icon smaller than Fluent's slot of 20 lies in the middle of one, so that the button keeps its size and the labels their
    /// place (Issue #1640).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, 800 wide, of three bars with the labels at the right, at the bottom, and collapsed, each of a button
    ///   "Cut" with an icon of 12, 16, or 20; the first has a secondary button "Paste" with the same icon.
    ///
    /// Steps:
    /// - Pump; read each "Cut". Click "More" in the first bar; pump; read the menu's item.
    ///
    /// Expected:
    /// - At the right: 32 high. Collapsed: 32 × 32. At the bottom: the label starts 20 under the icon's slot. In the menu: the label
    ///   starts 24 from the slot's left, 20 and the gap of 4. The icon is in the middle of its slot in the collapsed button.
    /// </remarks>
    /// <param name="size">The icon's size.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(12)]
    [InlineData(16)]
    [InlineData(20)]
    public async Task SmallIcon_KeepsTheButtonsSize_AndTheLabelsPlace(int size)
    {
        var bars = new Element[3];
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                Column(
                    bars[0] = Fluent.CommandBar([Item("Cut")], [Item("Paste")]),
                    bars[1] = Fluent.CommandBar([Item("Cut")], labelPosition: CommandBarLabelPosition.Bottom),
                    bars[2] = Fluent.CommandBar([Item("Cut")], labelPosition: CommandBarLabelPosition.Collapsed)
                ),
            Options(Light) with
            {
                Width = 800,
            }
        );
        _ = app.PumpAndSettle();
        NodeHandle[] cuts = [.. bars.Select(bar => First(app, bar.Node))];
        Rect[] boxes = [.. cuts.Select(cut => app.Tree.GetRect(cut))];
        NodeHandle[] bottom = Parts(app, cuts[1]);
        NodeHandle slot = cuts[2];
        while (!First(app, slot).IsNone)
        {
            slot = First(app, slot);
        }

        Rect icon = app.Frames.WindowBox(slot);
        Rect button = app.Frames.WindowBox(cuts[2]);

        app.Pointer.Click(new Element(app.Tree, Children(app, bars[0].Node)[^1]));
        _ = app.PumpAndSettle();
        NodeHandle[] menu = Parts(app, app.FindByRole(SemanticsRole.MenuItem)[0].Node);

        Assert.Equal(32f, boxes[0].Height);
        Assert.Equal((32f, 32f), (boxes[2].Width, boxes[2].Height));
        Assert.Equal(20f, app.Frames.WindowBox(bottom[1]).Y - app.Frames.WindowBox(bottom[0]).Y);
        Assert.Equal(24f, app.Frames.WindowBox(menu[1]).X - app.Frames.WindowBox(menu[0]).X);
        Assert.Equal((button.X + 16, button.Y + 16), (icon.X + (icon.Width / 2), icon.Y + (icon.Height / 2)));

        CommandBarButton Item(string label) => new(() => label, () => { }, () => Primitive.Icon(FluentIcons.Cut20Regular, size));
    }

    /// <summary>
    /// A Fluent command bar whose items do not all fit, with its "More" menu open, matches its golden in light, dark, and high
    /// contrast (WARP).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app of 420 x 300 with WARP: a bar 400 wide of "Cut", "Copy", a divider, "Bold" at true, "Italic", and
    ///   "Underline", each with an icon, and a secondary "Settings"; the items that do not fit are in the menu. The OS's appearance
    ///   is light, dark, or a high-contrast theme.
    ///
    /// Steps:
    /// - Pump; click "More"; pump; compare the frame with the variant's golden.
    ///
    /// Expected:
    /// - The frame matches fluent-commandbar-light.png, fluent-commandbar-dark.png, or fluent-commandbar-high-contrast.png.
    /// </remarks>
    /// <param name="variant">The variant of the OS's appearance.</param>
    /// <param name="golden">The golden's file name.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(ThemeVariant.Light, "fluent-commandbar-light.png")]
    [InlineData(ThemeVariant.Dark, "fluent-commandbar-dark.png")]
    [InlineData(ThemeVariant.HighContrast, "fluent-commandbar-high-contrast.png")]
    public async Task CommandBar_EachVariant_MatchesItsGolden(ThemeVariant variant, string golden)
    {
        SystemAppearance os = variant switch
        {
            ThemeVariant.Light => Light,
            ThemeVariant.Dark => Dark,
            _ => HighContrast,
        };
        Element bar = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
            {
                bar = Fluent.CommandBar(
                    [
                        Button("Cut", FluentIcons.Cut20Regular),
                        Button("Copy", FluentIcons.Copy20Regular),
                        new CommandBarSeparator(),
                        new CommandBarToggle(Signal.Create(true), () => "Bold", () => Primitive.Icon(FluentIcons.TextBold20Regular, 20)),
                        Button("Italic", FluentIcons.TextItalic20Regular),
                        Button("Underline", FluentIcons.TextUnderline20Regular),
                    ],
                    [Button("Settings", FluentIcons.Settings20Regular)]
                );
                return Box(bar).Width(400);
            },
            Options(os) with
            {
                Width = 420,
                Height = 300,
                Renderer = () => new WarpRenderer(),
            }
        );
        _ = app.PumpAndSettle();
        app.Pointer.Click(new Element(app.Tree, Children(app, bar.Node)[^1]));
        _ = app.PumpAndSettle();

        await app.MatchesGoldenAsync(golden);
    }

    private static CommandBarItem[] Items() =>
        [
            Button("Cut", FluentIcons.Cut20Regular),
            new CommandBarSeparator(),
            new CommandBarToggle(Signal.Create(true), () => "Bold", () => Primitive.Icon(FluentIcons.TextBold20Regular, 20)),
            new CommandBarButton(() => "Plain", () => { }),
        ];

    private static CommandBarButton Button(string label, IconGlyph icon) => new(() => label, () => { }, () => Primitive.Icon(icon, 20));

    private static bool IsColumn(HeadlessApp app, NodeHandle node) =>
        app.Tree.Nodes.GetRef(node).Layout.Style.Algorithm is LayoutAlgorithm.Flex { Props.Direction: FlexDirection.Column };

    private static NodeHandle[] Children(HeadlessApp app, NodeHandle node)
    {
        var children = new List<NodeHandle>();
        for (NodeHandle c = First(app, node); !c.IsNone; c = app.Tree.Nodes.GetRef(c).NextSibling)
        {
            children.Add(c);
        }

        return [.. children];
    }

    // The icon's node and the label's: the children of the first node down from the item that has two.
    private static NodeHandle[] Parts(HeadlessApp app, NodeHandle item)
    {
        NodeHandle[] children = Children(app, item);
        while (children.Length == 1)
        {
            children = Children(app, children[0]);
        }

        return children;
    }

    private static NodeHandle First(HeadlessApp app, NodeHandle node) => app.Tree.Nodes.GetRef(node).FirstChild;

    private static NodeVisual VisualOf(HeadlessApp app, NodeHandle node) => app.Tree.Nodes.GetRef(node).Visual!;
}
