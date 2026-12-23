using XylemUI.Primitives;
using XylemUI.Testing.D3D11;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Theme.Fluent.Tests.FluentHeadless;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.Theme.Fluent.Tests;

// The Fluent tab overview of row B5 (design §13.1, "タブの一覧"): the sizes of a card, the look of the selected one, the parts the
// overview makes itself, and the goldens.
public sealed class FluentTabOverviewTests
{
    // Windows' black high-contrast theme, for the golden images.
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
    /// A card holds the label and the close button on top and the picture under them, which reaches the card's border.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app of 640 x 480, light, of an open overview of the tabs "A" and "B", "A" selected, both closable.
    ///
    /// Steps:
    /// - Pump; read the rectangles of a card, of its label, its close button, and its picture.
    ///
    /// Expected:
    /// - The label starts 12 from the card's top left; the close button is 24 square and ends 12 from the card's right; the picture is
    ///   1 from the card's left, right, and bottom, and 12 under the top row of 24.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Card_PlacesTheLabelTheCloseButtonAndThePicture()
    {
        var scene = new Scene();
        await using HeadlessApp app = await scene.StartAsync(Light);

        TabCardLook<string> look = scene.Looks["B"];
        Rect card = app.Frames.WindowBox(scene.CardOf(app, "B"));
        Rect label = app.Frames.WindowBox(scene.Labels["B"].Node);
        Rect close = app.Frames.WindowBox(look.CloseButton!.Value.Node);
        Rect picture = app.Frames.WindowBox(look.Thumbnail.Node);
        Assert.Equal(card.X + 12, label.X, 0.01f);
        Assert.Equal((24f, 24f), (close.Width, close.Height));
        Assert.Equal(card.X + card.Width - 12, close.X + close.Width, 0.01f);
        Assert.Equal(
            (card.X + 1, card.X + card.Width - 1, card.Y + card.Height - 1),
            (picture.X, picture.X + picture.Width, picture.Y + picture.Height)
        );
        Assert.Equal(card.Y + 12 + 24 + 12, picture.Y, 0.01f);
    }

    /// <summary>
    /// The selected card's frame of 2 shows, in the brand's color, and follows the selection; the other cards have none.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, of an open overview of the tabs "A" and "B", "A" selected.
    ///
    /// Steps:
    /// - Pump; read each card's frame and surface. Select "B"; pump; read them again.
    ///
    /// Expected:
    /// - The frame is 2 wide in colorBrandStroke1; it shows on the selected card and is hidden on the other, before and after; the
    ///   selected card's surface has colorNeutralBackground1Selected and the other's colorNeutralBackground1.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task SelectedCard_TakesTheSelectedLook_AndTheBrandsFrame()
    {
        var scene = new Scene();
        await using HeadlessApp app = await scene.StartAsync(Light);
        FluentColors colors = FluentTheme.Create(ThemeVariant.Light, Density.Standard, null).Colors;

        AssertSelected(app, scene, colors, "A", "B");
        scene.Selected.Set("B");
        _ = app.PumpAndSettle();
        AssertSelected(app, scene, colors, "B", "A");
    }

    /// <summary>
    /// The title is in the theme's strong text: the weight reaches the leaf. The golden cannot show it, as the tests' font has one
    /// weight.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, of an open overview of the tabs "A" and "B".
    ///
    /// Steps:
    /// - Pump; read the text style of the title's leaf.
    ///
    /// Expected:
    /// - The size and the weight of body1Strong.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Title_TakesTheStrongText()
    {
        var scene = new Scene();
        await using HeadlessApp app = await scene.StartAsync(Light);
        FluentTextStyle strong = FluentTheme.Create(ThemeVariant.Light, Density.Standard, null).Typography.Body1Strong;

        TextStyle style = app.Tree.TextStyleOf(scene.Titles["A"].Node);
        Assert.Equal((strong.FontSize, strong.Weight), (style.Size, style.Font.Weight));
    }

    /// <summary>
    /// In high contrast, the close button's cross and frame keep their contrast with what is under them, on the selected card and on
    /// the other, at rest, while the pointer is over the card's title, and while it is over the button and presses it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app with WARP in Windows' black high-contrast theme of an open overview of the tabs "A" and "B", "A" selected.
    ///
    /// Steps:
    /// - For each card: read the colors the button and the card's surface resolve to; move the pointer over the title; press there;
    ///   release; move it over the button; press; read them after each. Move away before the release, so that nothing is clicked.
    ///
    /// Expected:
    /// - The cross is at least 4.5:1 on the button's fill over the surface, and the frame at least 3:1 on the surface or, while the
    ///   button is filled, the fill is.
    /// </remarks>
    /// <param name="tab">The tab of the card.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData("A")]
    [InlineData("B")]
    public async Task CloseButton_KeepsItsContrast_InHighContrast(string tab)
    {
        var scene = new Scene();
        await using HeadlessApp app = await scene.StartAsync(new SystemAppearance(ColorScheme.Dark, true, null, Black), warp: true);
        NodeHandle close = scene.Looks[tab].CloseButton!.Value.Node;
        NodeHandle title = scene.Titles[tab].Node;
        NodeHandle surface = scene.PartsOf(app, tab).Surface;

        AssertReadable("rest");
        Move(title);
        AssertReadable("card hovered");
        app.Pointer.Down();
        _ = app.PumpAndSettle();
        AssertReadable("card pressed");
        app.Pointer.Move(1, 1);
        app.Pointer.Up();
        Move(close);
        AssertReadable("button hovered");
        app.Pointer.Down();
        _ = app.PumpAndSettle();
        AssertReadable("button pressed");
        app.Pointer.Move(1, 1);
        app.Pointer.Up();
        _ = app.PumpAndSettle();

        void Move(NodeHandle to)
        {
            Rect box = app.Frames.WindowBox(to);
            app.Pointer.Move((int)(box.X + (box.Width / 2)), (int)(box.Y + (box.Height / 2)));
            _ = app.PumpAndSettle();
        }

        void AssertReadable(string state)
        {
            Color ground = Assert.Single(FluentStateGroupTests.ShapesAt(app, surface), static shape => shape.Fill.A == byte.MaxValue).Fill;
            (Color fill, Color border) = FluentStateGroupTests.ShapesAt(app, close)[^1];
            Color under = fill.A == 0 ? ground : fill;
            double cross = FluentButtonContrastTests.Contrast(FluentStateGroupTests.GlyphIn(app, close), under);
            double edge = Math.Max(FluentButtonContrastTests.Contrast(border, ground), FluentButtonContrastTests.Contrast(under, ground));
            Assert.True(cross >= 4.5, $"{state}: the cross has {cross:0.00}:1");
            Assert.True(edge >= 3, $"{state}: the frame has {edge:0.00}:1");
        }
    }

    /// <summary>
    /// The parts the overview makes itself have the theme's looks: the background, the search field, and the button that makes a tab.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app of 800 wide, light, of an open overview whose app gives <c>CreateTab</c> and no icon.
    ///
    /// Steps:
    /// - Pump; read the background around the cards, the search field's box, and the button; click the button.
    ///
    /// Expected:
    /// - The background is colorNeutralBackground3; one search field shows, at most 468 wide and in the middle; the button named
    ///   "New tab" has the brand's background; the click calls the app and closes the overview.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Overview_DressesTheBackgroundTheFieldAndTheNewTabButton()
    {
        var scene = new Scene();
        await using HeadlessApp app = await scene.StartAsync(Light, width: 800);
        FluentColors colors = FluentTheme.Create(ThemeVariant.Light, Density.Standard, null).Colors;

        Element button = Assert.Single(app.FindByRole(SemanticsRole.Button, "New tab"));
        NodeHandle overview = app.Tree.Nodes.GetRef(button.Node).Parent;
        Assert.Equal(new Paint(colors.ColorNeutralBackground3), app.Tree.Nodes.GetRef(overview).Visual!.Background);
        Assert.Equal(new Paint(colors.ColorBrandBackground), Visual(app, button).Background);

        NodeHandle field = app.Tree.Nodes.GetRef(app.Tree.Nodes.GetRef(overview).FirstChild).FirstChild;
        Rect box = app.Frames.WindowBox(field);
        Assert.Equal(468, box.Width, 0.01f);
        Assert.Equal(400, box.X + (box.Width / 2), 0.51f);

        app.Pointer.Click(button);
        _ = app.PumpAndSettle();
        Assert.Equal((1, false), (scene.Created, scene.IsOpen.Peek()));
    }

    /// <summary>
    /// The overview matches its golden in light, dark, and high contrast.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app of 640 x 480 on WARP of an open overview of four tabs with an icon and a title each, "Report" selected and
    ///   "Notes" not closable; the pages are boxes of their own colors. The OS's appearance is light, dark, or Windows' black
    ///   high-contrast theme.
    ///
    /// Steps:
    /// - Pump; compare the frame with the variant's golden.
    ///
    /// Expected:
    /// - The frame matches fluent-tab-overview-light.png, fluent-tab-overview-dark.png, or fluent-tab-overview-high-contrast.png.
    /// </remarks>
    /// <param name="variant">The variant of the OS's appearance.</param>
    /// <param name="golden">The golden's file name.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(ThemeVariant.Light, "fluent-tab-overview-light.png")]
    [InlineData(ThemeVariant.Dark, "fluent-tab-overview-dark.png")]
    [InlineData(ThemeVariant.HighContrast, "fluent-tab-overview-high-contrast.png")]
    public async Task TabOverview_EachVariant_MatchesItsGolden(ThemeVariant variant, string golden)
    {
        SystemAppearance os = variant switch
        {
            ThemeVariant.Light => Light,
            ThemeVariant.Dark => Dark,
            _ => new SystemAppearance(ColorScheme.Dark, true, null, Black),
        };
        var scene = new Scene("Home", "Report", "Notes", "Mail");
        await using HeadlessApp app = await scene.StartAsync(os, warp: true);
        scene.Selected.Set("Report");
        _ = app.PumpAndSettle();

        await app.MatchesGoldenAsync(golden);
    }

    private static void AssertSelected(HeadlessApp app, Scene scene, FluentColors colors, string on, string off)
    {
        (NodeHandle surfaceOn, NodeHandle frameOn) = scene.PartsOf(app, on);
        (NodeHandle surfaceOff, NodeHandle frameOff) = scene.PartsOf(app, off);
        Assert.Equal(new Paint(colors.ColorBrandStroke1), app.Tree.Nodes.GetRef(frameOn).Visual!.BorderPaint);
        Assert.Equal(2, app.Tree.Nodes.GetRef(frameOn).Layout.Style.Border.Left.ResolveOrZero(0));
        Assert.Equal(
            (false, true),
            (app.Tree.Nodes.GetRef(frameOn).Input?.Invisible ?? false, app.Tree.Nodes.GetRef(frameOff).Input?.Invisible ?? false)
        );
        Assert.Equal(new Paint(colors.ColorNeutralBackground1Selected), app.Tree.Nodes.GetRef(surfaceOn).Visual!.Background);
        Assert.Equal(new Paint(colors.ColorNeutralBackground1), app.Tree.Nodes.GetRef(surfaceOff).Visual!.Background);
    }

    // An open overview over a stack of one page for each tab, and what the test reads of it.
    private sealed class Scene(params string[] names)
    {
        private static readonly Color[] Fills = [Color.FromRgb(0xCC3333), Color.FromRgb(0x33AA33), Color.FromRgb(0x3366CC), Color.FromRgb(0xAA8833)];

        private readonly string[] _names = names.Length == 0 ? ["A", "B"] : names;

        public Signal<string> Selected { get; } = Signal.Create(names.Length == 0 ? "A" : names[0]);

        public Signal<bool> IsOpen { get; } = Signal.Create(false);

        public Dictionary<string, TabCardLook<string>> Looks { get; } = [];

        public Dictionary<string, Element> Labels { get; } = [];

        public Dictionary<string, Element> Titles { get; } = [];

        public int Created { get; private set; }

        // Every tab but the last was selected once, so that each of those has a picture.
        public async Task<HeadlessApp> StartAsync(SystemAppearance os, int width = 640, bool warp = false)
        {
            IReadOnlySignal<IReadOnlyList<string>> items = Signal.Create<IReadOnlyList<string>>(_names);
            HeadlessOptions options = Options(os) with { Width = width, Height = 480 };
            HeadlessApp app = await HeadlessApp.StartAsync(
                () =>
                    Fluent
                        .TabOverview(
                            items,
                            static s => s,
                            Selected,
                            IsOpen,
                            static s => s,
                            look =>
                            {
                                string name = look.Item.Get();
                                Looks[name] = look;
                                return Labels[name] = Row(Primitive.Icon(FluentIcons.Document16Regular), Titles[name] = Elements.Text(name))
                                    .AlignItems(AlignItems.Center)
                                    .Gap(4);
                            },
                            Primitive.Stack(items, static s => s, Selected, Page),
                            new TabOverviewOptions<string>
                            {
                                CreateTab = () => Created++,
                                IsClosable = static s => s != "Notes",
                                CloseRequested = static _ => { },
                            }
                        )
                        .Height(480),
                warp ? options with { Renderer = static () => new WarpRenderer() } : options
            );
            _ = app.PumpAndSettle();
            foreach (string name in _names[..^1])
            {
                Selected.Set(name);
                _ = app.PumpAndSettle();
            }

            Selected.Set(_names[0]);
            IsOpen.Set(true);
            _ = app.PumpAndSettle();
            return app;
        }

        // The card of a tab: the picture lies in the surface, which lies in the card.
        public NodeHandle CardOf(HeadlessApp app, string name) => app.Tree.Nodes.GetRef(PartsOf(app, name).Surface).Parent;

        public (NodeHandle Surface, NodeHandle Frame) PartsOf(HeadlessApp app, string name)
        {
            NodeHandle surface = app.Tree.Nodes.GetRef(Looks[name].Thumbnail.Node).Parent;
            return (surface, app.Tree.Nodes.GetRef(surface).NextSibling);
        }

        private Element Page(IReadOnlySignal<string> item) =>
            Row(Box().Width(240).Height(480).Background(Computed.Create(() => new Paint(Fills[Array.IndexOf(_names, item.Get())])))).Height(480);
    }
}
