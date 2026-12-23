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
    /// A card has Fluent's corners and shadow, and a larger shadow while the pointer is over it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, of an open overview of the tabs "A" and "B".
    ///
    /// Steps:
    /// - Pump; read the corners and the shadows of the card "B" and of its surface. Move the pointer over the title; pump; read them.
    ///   Move it away; pump; read them.
    ///
    /// Expected:
    /// - borderRadiusMedium on both; shadow4, then shadow8 while the pointer is over the card, then shadow4: the ambient part on the
    ///   card and the key part on the surface.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Card_HasTheCornersAndTheShadow_AndALargerOneUnderThePointer()
    {
        var scene = new Scene();
        await using HeadlessApp app = await scene.StartAsync(Light);
        FluentTheme theme = LightTheme;
        NodeVisual card = VisualOf(app, scene.CardOf(app, "B"));
        NodeVisual surface = VisualOf(app, scene.PartsOf(app, "B").Surface);
        var corners = new CornerRadii(theme.Radii.BorderRadiusMedium);

        Assert.Equal((corners, corners), (card.Radii, surface.Radii));
        Assert.Equal((theme.Shadows.Shadow4.Ambient, theme.Shadows.Shadow4.Key), (card.Shadow!.Value, surface.Shadow!.Value));
        Rect title = app.Frames.WindowBox(scene.Titles["B"].Node);
        app.Pointer.Move((int)title.X + 2, (int)title.Y + 2);
        _ = app.PumpAndSettle();
        Assert.Equal((theme.Shadows.Shadow8.Ambient, theme.Shadows.Shadow8.Key), (card.Shadow!.Value, surface.Shadow!.Value));
        app.Pointer.Move(1, 1);
        _ = app.PumpAndSettle();
        Assert.Equal((theme.Shadows.Shadow4.Ambient, theme.Shadows.Shadow4.Key), (card.Shadow!.Value, surface.Shadow!.Value));
    }

    /// <summary>
    /// The frame of the selected card changes no layout: every part of both cards stays where it was as the selection moves.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, of an open overview of the tabs "A" and "B", "A" selected.
    ///
    /// Steps:
    /// - Pump; read the rectangles of the card, the label, the close button, and the picture of each tab. Select "B"; pump; read them.
    ///
    /// Expected:
    /// - The same rectangles.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Selection_MovesNoPartOfACard()
    {
        var scene = new Scene();
        await using HeadlessApp app = await scene.StartAsync(Light);
        Rect[] before = Boxes();

        scene.Selected.Set("B");
        _ = app.PumpAndSettle();

        Assert.Equal(before, Boxes());

        Rect[] Boxes() =>
            [
                .. scene
                    .Looks.Keys.Order(StringComparer.Ordinal)
                    .SelectMany(name =>
                        new[]
                        {
                            scene.CardOf(app, name),
                            scene.Labels[name].Node,
                            scene.Looks[name].CloseButton!.Value.Node,
                            scene.Looks[name].Thumbnail.Node,
                        }
                    )
                    .Select(node => app.Frames.WindowBox(node)),
            ];
    }

    /// <summary>
    /// A tab whose picture does not exist yet leaves the picture's place empty: it is as large as another card's, and nothing is
    /// drawn in it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app with WARP, light, of an open overview of the tabs "A" and "B"; "B", the last, was never selected.
    ///
    /// Steps:
    /// - Pump; read the size of both pictures' boxes, whether each look has a picture, and the pixels in the middle of both.
    ///
    /// Expected:
    /// - Equal sizes; a picture of "A" alone; the middle of "B"'s place is the card's own background, and that of "A" is not.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Card_OfATabWithNoPicture_LeavesItsPlaceEmpty()
    {
        var scene = new Scene();
        await using HeadlessApp app = await scene.StartAsync(Light, warp: true);
        Rect a = app.Frames.WindowBox(scene.Looks["A"].Thumbnail.Node);
        Rect b = app.Frames.WindowBox(scene.Looks["B"].Thumbnail.Node);
        Color[] pixels = app.Capture(out int width, out _);

        Assert.Equal((a.Width, a.Height), (b.Width, b.Height));
        Assert.Equal((true, false), (scene.Looks["A"].HasThumbnail.Get(), scene.Looks["B"].HasThumbnail.Get()));
        Assert.Equal(LightTheme.Colors.ColorNeutralBackground1, At(b));
        Assert.NotEqual(LightTheme.Colors.ColorNeutralBackground1Selected, At(a));

        // A quarter in from the left: a page's box is narrower than the window.
        Color At(Rect box) => pixels[((int)(box.Y + (box.Height / 2)) * width) + (int)(box.X + (box.Width / 4))];
    }

    /// <summary>
    /// The new-tab button and the close buttons show the theme's icons; the options' icons take the place of those alone.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, of an open overview of the tabs "A" and "B"; the app gives no icon, or a box for
    ///   <c>CreateTabIcon</c> and one for <c>CloseButton</c>.
    ///
    /// Steps:
    /// - Pump; read the texts under the new-tab button and under the close button of "B", and whether the app's boxes are there.
    ///
    /// Expected:
    /// - With no icon given, the glyph of Add20Regular and "New tab", and the glyph of Dismiss16Regular.
    /// - With the boxes, "New tab" alone beside the box, and no text beside the box of the close button, which is still 24 square.
    /// </remarks>
    /// <param name="given">Whether the app gives the icons.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Icons_AreTheThemes_UnlessTheAppGivesThem(bool given)
    {
        var scene = new Scene { GivesIcons = given };
        await using HeadlessApp app = await scene.StartAsync(Light);
        NodeHandle create = Assert.Single(app.FindByRole(SemanticsRole.Button, "New tab")).Node;
        NodeHandle close = scene.Looks["B"].CloseButton!.Value.Node;

        string[] none = [];
        Assert.Equal(given ? ["New tab"] : [Glyph(FluentIcons.Add20Regular), "New tab"], TextsUnder(app, create));
        Assert.Equal(given ? none : [Glyph(FluentIcons.Dismiss16Regular)], TextsUnder(app, close));
        Assert.Equal((given, given), (IsUnder(app, create, scene.CreateIcon), IsUnder(app, close, scene.CloseIcon)));
        Rect box = app.Frames.WindowBox(close);
        Assert.Equal((24f, 24f), (box.Width, box.Height));

        static string Glyph(IconGlyph icon) => char.ConvertFromUtf32(icon.CodePoint);
    }

    /// <summary>
    /// The overview keeps 16 around its parts and 12 between them.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app of 640 x 480, light, of an open overview over the whole window, with a new-tab button.
    ///
    /// Steps:
    /// - Pump; read the rectangles of the search field's line, the scrolled box of the cards, and the button.
    ///
    /// Expected:
    /// - The field starts 16 from the top, the cards' box 12 under it; the box is 16 from the left and the right; the button starts
    ///   12 under the box and ends 16 from the bottom.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Overview_KeepsItsPaddingAndItsGaps()
    {
        var scene = new Scene();
        await using HeadlessApp app = await scene.StartAsync(Light);
        NodeHandle create = Assert.Single(app.FindByRole(SemanticsRole.Button, "New tab")).Node;
        NodeHandle overview = app.Tree.Nodes.GetRef(create).Parent;
        NodeHandle search = app.Tree.Nodes.GetRef(overview).FirstChild;
        Rect all = app.Frames.WindowBox(overview);
        Rect field = app.Frames.WindowBox(search);
        Rect cards = app.Frames.WindowBox(app.Tree.Nodes.GetRef(search).NextSibling);
        Rect button = app.Frames.WindowBox(create);

        Assert.Equal((640f, 480f), (all.Width, all.Height));
        Assert.Equal(all.Y + 16, field.Y, 0.01f);
        Assert.Equal(field.Y + field.Height + 12, cards.Y, 0.01f);
        Assert.Equal((all.X + 16, all.X + all.Width - 16), (cards.X, cards.X + cards.Width));
        Assert.Equal(cards.Y + cards.Height + 12, button.Y, 0.01f);
        Assert.Equal(all.Y + all.Height - 16, button.Y + button.Height, 0.01f);
    }

    /// <summary>
    /// The focus ring of the selected card covers its frame, and the selected background stays.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app with WARP, light, of an open overview of the tabs "A" and "B", "A" selected.
    ///
    /// Steps:
    /// - Read the pixel 1 inside the left edge of the card "A", in the middle of its height, and one of its padding. Press Right and
    ///   Left, which give "A" the focus by the keyboard; pump; read them.
    ///
    /// Expected:
    /// - The edge is colorBrandStroke1, then colorStrokeFocus2; the padding is colorNeutralBackground1Selected both times.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task FocusRing_CoversTheSelectedCardsFrame()
    {
        var scene = new Scene();
        await using HeadlessApp app = await scene.StartAsync(Light, warp: true);
        FluentColors colors = LightTheme.Colors;

        Assert.Equal((colors.ColorBrandStroke1, colors.ColorNeutralBackground1Selected), Read());
        _ = app.Keyboard.Press(Key.Right);
        _ = app.Keyboard.Press(Key.Left);
        _ = app.PumpAndSettle();
        Assert.Equal((colors.ColorStrokeFocus2, colors.ColorNeutralBackground1Selected), Read());

        (Color Edge, Color Ground) Read()
        {
            Rect card = app.Frames.WindowBox(scene.CardOf(app, "A"));
            Color[] pixels = app.Capture(out int width, out _);

            // The whole pixel after the one that the card's left edge may share, and one between the edge and the label.
            int left = (int)MathF.Ceiling(card.X);
            return (pixels[((int)(card.Y + (card.Height / 2)) * width) + left], pixels[((int)(card.Y + 24) * width) + left + 6]);
        }
    }

    /// <summary>
    /// The text in the place of the cards, when no tab matches or none is open, is a title and a hint of the theme's text styles.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, of an open overview of the tabs "A" and "B".
    ///
    /// Steps:
    /// - Press Ctrl+F and type "z"; pump; read the text styles of the title and the hint.
    ///
    /// Expected:
    /// - "No Tabs Found" in subtitle1 and colorNeutralForeground1; "Try a different search" in body1 and colorNeutralForeground2.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task NoMatch_ShowsATitleAndAHint()
    {
        var scene = new Scene();
        await using HeadlessApp app = await scene.StartAsync(Light);
        _ = app.Keyboard.Press(Key.F, KeyModifiers.Control);
        app.Keyboard.Type("z");
        _ = app.PumpAndSettle();
        FluentTheme theme = LightTheme;

        Element none = Assert.Single(app.FindByRole(SemanticsRole.Status, "No Tabs Found Try a different search"));
        NodeHandle title = app.Tree.Nodes.GetRef(none.Node).FirstChild;
        AssertText(title, theme.Typography.Subtitle1, theme.Colors.ColorNeutralForeground1);
        AssertText(app.Tree.Nodes.GetRef(title).NextSibling, theme.Typography.Body1, theme.Colors.ColorNeutralForeground2);

        void AssertText(NodeHandle leaf, FluentTextStyle expected, Color color)
        {
            TextStyle style = app.Tree.TextStyleOf(leaf);
            Assert.Equal((expected.FontSize, expected.Weight), (style.Size, style.Font.Weight));
            Assert.Equal((Color?)color, style.Color);
        }
    }

    /// <summary>
    /// The frames that move the pointer between the cards and those that move the selection allocate nothing.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, of an open overview of the tabs "A" and "B".
    ///
    /// Steps:
    /// - Under <c>PerformanceAssert.DoesNotAllocate</c>, 200 runs: move the pointer over the title of "A" or "B" in turn; pump 16 ms.
    /// - The same with the selection set to "A" or "B" in turn as the pointer moves, and then a pump of 2.5 s, in which the scroll
    ///   bar that the move showed hides (after 2 s): its first hide allocates once, in the warm-up, and none after it may.
    ///
    /// Expected:
    /// - No allocation.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task HoverAndSelection_AllocateNothing()
    {
        var scene = new Scene();
        await using HeadlessApp app = await scene.StartAsync(Light);
        Rect a = app.Frames.WindowBox(scene.Titles["A"].Node);
        Rect b = app.Frames.WindowBox(scene.Titles["B"].Node);

        _ = PerformanceAssert.DoesNotAllocate(200, i =>
        {
            Rect title = i % 2 == 0 ? a : b;
            app.Pointer.Move((int)title.X + 2, (int)title.Y + 2);
            app.Pump(TimeSpan.FromMilliseconds(16));
        });
        _ = PerformanceAssert.DoesNotAllocate(200, i =>
        {
            Rect title = i % 2 == 0 ? a : b;
            app.Pointer.Move((int)title.X + 2, (int)title.Y + 2);
            scene.Selected.Set(i % 2 == 0 ? "A" : "B");
            app.Pump(TimeSpan.FromMilliseconds(16));
            app.Pump(TimeSpan.FromMilliseconds(2500));
        });
        _ = app.PumpAndSettle();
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

    private static FluentTheme LightTheme => FluentTheme.Create(ThemeVariant.Light, Density.Standard, null);

    private static NodeVisual VisualOf(HeadlessApp app, NodeHandle node) => app.Tree.Nodes.GetRef(node).Visual!;

    // The texts of the leaves under a node, in the tree's order; an icon is a leaf of its one glyph.
    private static List<string> TextsUnder(HeadlessApp app, NodeHandle node)
    {
        var texts = new List<string>();
        Walk(node);
        return texts;

        void Walk(NodeHandle at)
        {
            if (app.Tree.Nodes.GetRef(at).Text is { } leaf)
            {
                texts.Add(leaf.Text.ToString());
            }

            for (
                NodeHandle child = app.Tree.Nodes.GetRef(at).FirstChild;
                app.Tree.Nodes.IsAlive(child);
                child = app.Tree.Nodes.GetRef(child).NextSibling
            )
            {
                Walk(child);
            }
        }
    }

    private static bool IsUnder(HeadlessApp app, NodeHandle ancestor, NodeHandle node)
    {
        while (app.Tree.Nodes.IsAlive(node) && node != ancestor)
        {
            node = app.Tree.Nodes.GetRef(node).Parent;
        }

        return node == ancestor;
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

        // Whether the app gives the icons of the new-tab button and the close buttons: boxes, kept here (the last card's).
        public bool GivesIcons { get; init; }

        public NodeHandle CreateIcon { get; private set; }

        public NodeHandle CloseIcon { get; private set; }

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
                                CreateTabIcon = GivesIcons ? () => Given(node => CreateIcon = node) : null,
                                CloseButton = GivesIcons ? () => Given(node => CloseIcon = node) : null,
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

        private static Element Given(Action<NodeHandle> keep)
        {
            Element icon = Box().Width(16).Height(16);
            keep(icon.Node);
            return icon;
        }

        private Element Page(IReadOnlySignal<string> item) =>
            Row(Box().Width(240).Height(480).Background(Computed.Create(() => new Paint(Fills[Array.IndexOf(_names, item.Get())])))).Height(480);
    }
}
