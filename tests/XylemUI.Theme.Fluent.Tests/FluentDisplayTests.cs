using XylemUI.Primitives;
using XylemUI.Testing.D3D11;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Theme.Fluent.Tests.FluentHeadless;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.Theme.Fluent.Tests;

// The display parts of row B11's fifth implementation PR in the Fluent theme (design §13.1, "そのほかの組"): the divider, the card,
// the chip, and the key boxes, with their goldens. The expected values are those of Fluent v9 at microsoft/fluentui 1f59fc2
// (react-divider's useDividerStyles.styles.ts, react-card's useCardStyles.styles.ts and the styles of its header, preview, and
// footer, and react-tags' useTagStyles.styles.ts), read through the theme's tokens, and GTK 4.18.6's keycap.
public sealed class FluentDisplayTests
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
    /// A divider with no content is a line of strokeWidthThin across its parent in its appearance's color, inset by 12 at both
    /// ends when asked, and a horizontal separator to assistive technology.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, of a column 300 wide of five dividers with no content: default, brand, strong, subtle, and default
    ///   inset.
    ///
    /// Steps:
    /// - Pump; read each line's rectangle and background, and each divider's accessibility node.
    ///
    /// Expected:
    /// - Each line 1 high; the first four 300 wide at x 0, the inset one 276 wide at x 12; the colors colorNeutralStroke2,
    ///   colorBrandStroke1, colorNeutralStroke1, colorNeutralStroke3, and colorNeutralStroke2; each a Separator, Horizontal.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Divider_NoContent_IsALineOfItsAppearance()
    {
        FluentColors c = FluentTheme.Create(ThemeVariant.Light, Density.Standard, null).Colors;
        var dividers = new Element[5];
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                Column(
                        dividers[0] = Fluent.Divider(),
                        dividers[1] = Fluent.Divider(DividerAppearance.Brand),
                        dividers[2] = Fluent.Divider(DividerAppearance.Strong),
                        dividers[3] = Fluent.Divider(DividerAppearance.Subtle),
                        dividers[4] = Fluent.Divider(inset: true)
                    )
                    .Width(300),
            Options(Light)
        );
        _ = app.PumpAndSettle();

        NodeHandle[] lines = Array.ConvertAll(dividers, d => First(app, d.Node));
        Assert.All(lines, l => Assert.Equal(1f, app.Tree.GetRect(l).Height));
        Assert.Equal([300f, 300f, 300f, 300f, 276f], Array.ConvertAll(lines, l => app.Tree.GetRect(l).Width));
        Assert.Equal([0f, 0f, 0f, 0f, 12f], Array.ConvertAll(lines, l => app.Tree.GetRect(l).X));
        Assert.Equal(
            [(Paint?)c.ColorNeutralStroke2, c.ColorBrandStroke1, c.ColorNeutralStroke1, c.ColorNeutralStroke3, c.ColorNeutralStroke2],
            Array.ConvertAll(lines, l => VisualOf(app, l).Background)
        );
        Assert.All(dividers, d =>
            Assert.Equal(
                (SemanticsRole.Separator, SemanticsOrientation.Horizontal),
                (app.AccessibilityOf(d).Role, app.AccessibilityOf(d).Orientation)
            )
        );
    }

    /// <summary>
    /// A divider with content draws a line on each side of it, 12 from it, to the divider's ends: in the middle the two lines are
    /// as long, at the start the line before it is 8, at the end the line after it is 8, and inset the lines stop 12 from the ends;
    /// the content is in Caption1 and the appearance's color, and names the separator.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, of a column 400 wide of four dividers of the text "Label": centered and brand, at the start, at the
    ///   end, and centered and inset.
    ///
    /// Steps:
    /// - Pump; read each divider's content's rectangle; draw each divider's draw function on a display list; read the first
    ///   divider's height and color; each divider's accessibility node.
    ///
    /// Expected:
    /// - Each divider draws two lines 1 high at the whole pixel at or above its middle: the first from the divider's start (12 when
    ///   inset) to 12 before the content, the second from 12 after the content to the divider's end (388 when inset); the centered
    ///   lines as long and at least 8; the line before the content at the start 8, and the one after it at the end 8; the first in
    ///   colorBrandStroke1; the first divider 16 high (Caption1's line) in colorBrandForeground1; each a horizontal Separator named
    ///   "Label".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Divider_ContentAtEachAlignment_LinesFillTheRest()
    {
        FluentColors c = FluentTheme.Create(ThemeVariant.Light, Density.Standard, null).Colors;
        var dividers = new Element[4];
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                Column(
                        dividers[0] = Fluent.Divider(Elements.Text("Label"), DividerAppearance.Brand),
                        dividers[1] = Fluent.Divider(Elements.Text("Label"), alignment: DividerAlignment.Start),
                        dividers[2] = Fluent.Divider(Elements.Text("Label"), alignment: DividerAlignment.End),
                        dividers[3] = Fluent.Divider(Elements.Text("Label"), inset: true)
                    )
                    .Width(400),
            Options(Light)
        );
        _ = app.PumpAndSettle();

        float[] ends = [0, 0, 0, 12];
        var lines = new List<(float X, float Y, float Width, float Height, Color Color)>[4];
        for (int i = 0; i < dividers.Length; i++)
        {
            Rect box = app.Tree.GetRect(dividers[i].Node);
            Rect content = app.Tree.GetRect(First(app, dividers[i].Node));
            lines[i] = DrawLines(app, dividers[i].Node);
            Assert.Equal(2, lines[i].Count);
            (float X, float Y, float Width, float Height, Color Color) before = lines[i][0];
            (float X, float Y, float Width, float Height, Color Color) after = lines[i][1];
            float middle = MathF.Floor((box.Height - 1) / 2);
            Assert.Equal((middle, 1f, middle, 1f), (before.Y, before.Height, after.Y, after.Height));
            Assert.Equal(ends[i], before.X);
            Assert.Equal(content.X - 12, before.X + before.Width, 0.5f);
            Assert.Equal(content.X + content.Width + 12, after.X, 0.5f);
            Assert.Equal(400 - ends[i], after.X + after.Width, 0.5f);
        }

        Assert.Equal(lines[0][0].Width, lines[0][1].Width, 1f);
        Assert.True(lines[0][0].Width >= 8);
        Assert.Equal(8f, lines[1][0].Width, 0.5f);
        Assert.Equal(8f, lines[2][1].Width, 0.5f);
        Assert.Equal(lines[3][0].Width, lines[3][1].Width, 1f);
        Assert.Equal(lines[0][0].Width - 12, lines[3][0].Width, 1f);
        Assert.Equal(c.ColorBrandStroke1, lines[0][0].Color);
        Assert.Equal(16f, app.Tree.GetRect(dividers[0].Node).Height);
        Assert.Equal((Color?)c.ColorBrandForeground1, Visual(app, dividers[0]).Foreground);
        Assert.All(dividers, d =>
            Assert.Equal(
                (SemanticsRole.Separator, "Label", SemanticsOrientation.Horizontal),
                (app.AccessibilityOf(d).Role, app.AccessibilityOf(d).Name, app.AccessibilityOf(d).Orientation)
            )
        );
    }

    /// <summary>
    /// A vertical divider is a line of strokeWidthThin at least 20 high with no content and 84 with content, the content's lines
    /// drawn down its middle, inset by a margin of 12 above and below, and a vertical separator.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, of a row that keeps its children's heights, of a vertical divider with no content, an inset one,
    ///   one of the text "Or", and an inset one of the text "Or".
    ///
    /// Steps:
    /// - Pump; read the dividers' rectangles and the content's of the third; draw the third's draw function on a display list;
    ///   read the accessibility nodes.
    ///
    /// Expected:
    /// - The first 1 wide and 20 high; the second 20 high, 12 below the row's top; the third 84 high at the row's top, drawing two
    ///   lines 1 wide at the whole pixel at or before its middle, from its top to 12 above the content and from 12 below the
    ///   content to its bottom, as long and at least 8; the fourth 84 high, 12 below the row's top; each a Separator, Vertical.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Divider_Vertical_IsAColumnOfTheMinimumHeight()
    {
        var dividers = new Element[4];
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                Row(
                        dividers[0] = Fluent.Divider(vertical: true),
                        dividers[1] = Fluent.Divider(vertical: true, inset: true),
                        dividers[2] = Fluent.Divider(Elements.Text("Or"), vertical: true),
                        dividers[3] = Fluent.Divider(Elements.Text("Or"), vertical: true, inset: true)
                    )
                    .AlignItems(AlignItems.FlexStart),
            Options(Light)
        );
        _ = app.PumpAndSettle();

        Assert.Equal((1f, 20f), (app.Tree.GetRect(dividers[0].Node).Width, app.Tree.GetRect(dividers[0].Node).Height));
        Assert.Equal((20f, 12f), (app.Tree.GetRect(dividers[1].Node).Height, app.Tree.GetRect(dividers[1].Node).Y));
        Rect third = app.Tree.GetRect(dividers[2].Node);
        Assert.Equal((84f, 0f), (third.Height, third.Y));
        Rect content = app.Tree.GetRect(First(app, dividers[2].Node));
        List<(float X, float Y, float Width, float Height, Color Color)> lines = DrawLines(app, dividers[2].Node);
        Assert.Equal(2, lines.Count);
        float middle = MathF.Floor((third.Width - 1) / 2);
        Assert.All(lines, l => Assert.Equal((middle, 1f), (l.X, l.Width)));
        Assert.Equal(0f, lines[0].Y);
        Assert.Equal(content.Y - 12, lines[0].Y + lines[0].Height, 0.5f);
        Assert.Equal(content.Y + content.Height + 12, lines[1].Y, 0.5f);
        Assert.Equal(84f, lines[1].Y + lines[1].Height, 0.5f);
        Assert.Equal(lines[0].Height, lines[1].Height, 1f);
        Assert.True(lines[0].Height >= 8);
        Assert.Equal((84f, 12f), (app.Tree.GetRect(dividers[3].Node).Height, app.Tree.GetRect(dividers[3].Node).Y));
        Assert.All(dividers, d =>
            Assert.Equal((SemanticsRole.Separator, SemanticsOrientation.Vertical), (app.AccessibilityOf(d).Role, app.AccessibilityOf(d).Orientation))
        );
    }

    /// <summary>
    /// A card takes its appearance's background, border, and shadow, and its size's padding and corners.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, of six cards, each holding a box of 20: filled, filled-alternative, outline, and subtle at medium,
    ///   then filled at small and at large.
    ///
    /// Steps:
    /// - Pump; read each card's surface (the root's child): background, border, corners, and shadow, and its child's place.
    ///
    /// Expected:
    /// - Backgrounds colorNeutralBackground1, colorNeutralBackground2, transparent, and colorSubtleBackground; borders transparent
    ///   but the outline's colorNeutralStroke1; the filled ones a shadow and the root shadow4's ambient one, the others none;
    ///   corners 4, 4, 4, 4, 2, and 6 (borderRadiusMedium, Small, Large); the content at 12, 12, 12, 12, 8, and 16 from the
    ///   surface's edge.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Card_EachAppearanceAndSize_TakesFluentsLook()
    {
        FluentTheme theme = FluentTheme.Create(ThemeVariant.Light, Density.Standard, null);
        FluentColors c = theme.Colors;
        var cards = new Element[6];
        CardOptions[] options =
        [
            new(),
            new() { Appearance = CardAppearance.FilledAlternative },
            new() { Appearance = CardAppearance.Outline },
            new() { Appearance = CardAppearance.Subtle },
            new() { Size = CardSize.Small },
            new() { Size = CardSize.Large },
        ];
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
            {
                for (int i = 0; i < cards.Length; i++)
                {
                    cards[i] = Fluent.Card(options[i], Box().Width(20).Height(20));
                }

                return Column(cards).Gap(8);
            },
            Options(Light)
        );
        _ = app.PumpAndSettle();

        NodeHandle[] surfaces = Array.ConvertAll(cards, k => First(app, k.Node));
        Assert.Equal(
            [
                (Paint?)c.ColorNeutralBackground1,
                c.ColorNeutralBackground2,
                c.ColorTransparentBackground,
                c.ColorSubtleBackground,
                c.ColorNeutralBackground1,
                c.ColorNeutralBackground1,
            ],
            Array.ConvertAll(surfaces, s => VisualOf(app, s).Background)
        );
        Assert.Equal(
            [
                (Paint?)c.ColorTransparentStroke,
                c.ColorTransparentStroke,
                c.ColorNeutralStroke1,
                c.ColorTransparentStroke,
                c.ColorTransparentStroke,
                c.ColorTransparentStroke,
            ],
            Array.ConvertAll(surfaces, s => VisualOf(app, s).BorderPaint)
        );
        Assert.Equal([true, true, false, false, true, true], Array.ConvertAll(surfaces, s => VisualOf(app, s).Shadow is not null));
        Assert.Equal((BoxShadow?)theme.Shadows.Shadow4.Ambient, Visual(app, cards[0]).Shadow);
        Assert.Equal((BoxShadow?)theme.Shadows.Shadow4.Key, VisualOf(app, surfaces[0]).Shadow);
        Assert.Equal(
            [new CornerRadii(4), new CornerRadii(4), new CornerRadii(4), new CornerRadii(4), new CornerRadii(2), new CornerRadii(6)],
            Array.ConvertAll(surfaces, s => VisualOf(app, s).Radii)
        );
        Assert.Equal([12f, 12f, 12f, 12f, 8f, 16f], Array.ConvertAll(surfaces, s => app.Tree.GetRect(First(app, s)).X));
    }

    /// <summary>
    /// A preview reaches the card's border across the card and at the end it stands at, the children are a padding apart, and the
    /// last header of a horizontal card takes the room left.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, of a vertical card 200 wide of a preview of a box 50 high, then a header of the text "Title"; and
    ///   a horizontal card 300 wide of a preview of a box 40 by 40, then a header of the text "Title".
    ///
    /// Steps:
    /// - Pump; read the previews' and headers' rectangles in the cards' surfaces; read the horizontal card's container's layout and
    ///   its header's grow.
    ///
    /// Expected:
    /// - The vertical card's preview at (1, 1) in the surface, 198 wide, its header 12 below it; the horizontal card's preview at
    ///   x 1 and its header 12 after it, reaching 12 from the surface's right edge. The horizontal card's container is a row, not a
    ///   grid (row L18), and its header grows by 1.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Card_Previews_ReachTheBorderAndHeadersGrow()
    {
        Element tall = default;
        Element wide = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
            {
                tall = Fluent.Card(Fluent.CardPreview(Box().Height(50)), Fluent.CardHeader(Elements.Text("Title"))).Width(200);
                var across = new CardOptions { Orientation = CardOrientation.Horizontal };
                wide = Fluent.Card(across, Fluent.CardPreview(Box().Width(40).Height(40)), Fluent.CardHeader(Elements.Text("Title")));
                return Column(tall, wide.Width(300)).AlignItems(AlignItems.FlexStart).Gap(8);
            },
            Options(Light)
        );
        _ = app.PumpAndSettle();

        (Rect Preview, Rect Header) InSurface(Element card)
        {
            NodeHandle surface = First(app, card.Node);
            NodeHandle inner = First(app, surface);
            Rect at = app.Tree.GetRect(inner);
            NodeHandle[] children = Children(app, inner);
            Rect p = app.Tree.GetRect(children[0]);
            Rect h = app.Tree.GetRect(children[1]);
            return (new Rect(at.X + p.X, at.Y + p.Y, p.Width, p.Height), new Rect(at.X + h.X, at.Y + h.Y, h.Width, h.Height));
        }

        (Rect tallPreview, Rect tallHeader) = InSurface(tall);
        Assert.Equal((1f, 1f, 198f), (tallPreview.X, tallPreview.Y, tallPreview.Width));
        Assert.Equal(tallPreview.Y + tallPreview.Height + 12, tallHeader.Y);
        (Rect widePreview, Rect wideHeader) = InSurface(wide);
        Assert.Equal(1f, widePreview.X);
        Assert.Equal(widePreview.X + widePreview.Width + 12, wideHeader.X);
        Assert.Equal(300f - 12, wideHeader.X + wideHeader.Width);
        NodeHandle row = First(app, First(app, wide.Node));
        Assert.True(app.Tree.Nodes.GetRef(row).Layout.Style.Algorithm is LayoutAlgorithm.Flex { Props.Direction: FlexDirection.Row });
        Assert.Equal(1f, app.Tree.Nodes.GetRef(Children(app, row)[1]).Layout.Style.FlexGrow);
    }

    /// <summary>
    /// A horizontal card's header whose text is longer than the card wraps in the room the preview leaves: the preview keeps its
    /// width beside it, and both stay inside the card.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, of a horizontal card 300 wide of a preview of a box 40 by 40, then a header of a text of about 900
    ///   characters.
    ///
    /// Steps:
    /// - Pump; read the preview's and the header's rectangles in the card's surface.
    ///
    /// Expected:
    /// - The preview at x 1 and 40 wide; the header 12 after it, reaching 12 from the surface's right edge, and higher than one
    ///   line of 20.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Card_Horizontal_LongHeader_WrapsBesideThePreview()
    {
        string title = string.Concat(Enumerable.Repeat("A long title of a card. ", 40));
        Element card = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
            {
                var across = new CardOptions { Orientation = CardOrientation.Horizontal };
                card = Fluent.Card(across, Fluent.CardPreview(Box().Width(40).Height(40)), Fluent.CardHeader(Elements.Text(title)));
                return Column(card.Width(300)).AlignItems(AlignItems.FlexStart);
            },
            Options(Light)
        );
        _ = app.PumpAndSettle();

        NodeHandle inner = First(app, First(app, card.Node));
        Rect at = app.Tree.GetRect(inner);
        NodeHandle[] children = Children(app, inner);
        Rect preview = app.Tree.GetRect(children[0]);
        Rect header = app.Tree.GetRect(children[1]);
        Assert.Equal((1f, 40f), (at.X + preview.X, preview.Width));
        Assert.Equal(at.X + preview.X + preview.Width + 12, at.X + header.X);
        Assert.Equal(300f - 12, at.X + header.X + header.Width);
        Assert.True(header.Height > 20, $"The header is {header.Height} high.");
    }

    /// <summary>
    /// A card that can be selected is a check box that a press and Space turn, with the selected look while selected; a card that
    /// cannot is no check box and has no hovered look.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, of a card that can be selected, off, holding the text "Pick", and a card that cannot.
    ///
    /// Steps:
    /// - Pump; read the first card's accessibility node and surface; click it; pump; read them again; focus it and press Space;
    ///   pump. Read the second card's surface's looks.
    ///
    /// Expected:
    /// - The first card a CheckBox named "Pick", not checked, its background colorNeutralBackground1 with the hover's
    ///   colorNeutralBackground1Hover; after the click the value true, Checked, the background colorNeutralBackground1Selected and
    ///   the border colorNeutralStroke1Selected; after Space the value false. The second card's surface has no hovered look, and the
    ///   app has one CheckBox.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Card_Selectable_IsACheckBoxThatAPressTurns()
    {
        FluentColors c = FluentTheme.Create(ThemeVariant.Light, Density.Standard, null).Colors;
        Signal<bool> picked = null!;
        Element card = default;
        Element plain = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
            {
                picked = Signal.Create(false);
                return Column(
                        card = Fluent.Card(new CardOptions { Selected = picked }, Elements.Text("Pick")).Width(120),
                        plain = Fluent.Card(Elements.Text("Plain")).Width(120)
                    )
                    .AlignItems(AlignItems.FlexStart)
                    .Gap(8);
            },
            Options(Light)
        );
        _ = app.PumpAndSettle();

        Element box = Assert.Single(app.FindByRole(SemanticsRole.CheckBox));
        Assert.Equal("Pick", app.AccessibilityOf(box).Name);
        Assert.Equal(SemanticsStates.None, app.AccessibilityOf(box).States & SemanticsStates.Checked);
        NodeHandle surface = First(app, card.Node);
        Assert.Equal(box.Node, surface);
        Assert.Equal((Paint?)c.ColorNeutralBackground1, VisualOf(app, surface).Background);
        Assert.Equal((Paint?)c.ColorNeutralBackground1Hover, VisualOf(app, surface).States!.Hovered!.Value.Background);

        app.Pointer.Click(box);
        _ = app.PumpAndSettle();
        Assert.True(picked.Peek());
        Assert.Equal(SemanticsStates.Checked, app.AccessibilityOf(box).States & SemanticsStates.Checked);
        Assert.Equal((Paint?)c.ColorNeutralBackground1Selected, VisualOf(app, surface).Background);
        Assert.Equal((Paint?)c.ColorNeutralStroke1Selected, VisualOf(app, surface).BorderPaint);

        Assert.True(app.Focus(box));
        _ = app.Keyboard.Press(Key.Space);
        _ = app.PumpAndSettle();
        Assert.False(picked.Peek());

        Assert.Null(VisualOf(app, First(app, plain.Node)).States?.Hovered);
    }

    /// <summary>
    /// A card that can be selected also turns at Enter while it has the focus itself, as Fluent's (useCardSelectable.ts lines 82 to
    /// 90), and not at Enter on a focusable node inside it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, of a card that can be selected, off, holding a focusable box 20 by 20 with no keys of its own.
    ///
    /// Steps:
    /// - Focus the card; press Enter; pump; read the value. Focus the box; press Enter; pump; read the value.
    ///
    /// Expected:
    /// - After the first Enter the value true; after the second still true.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Card_SelectableAtEnter_TurnsWhileFocusedItself()
    {
        Signal<bool> picked = null!;
        Element inside = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
            {
                picked = Signal.Create(false);
                inside = Box().Width(20).Height(20).Focusable();
                return Fluent.Card(new CardOptions { Selected = picked }, inside);
            },
            Options(Light)
        );
        _ = app.PumpAndSettle();
        Element card = Assert.Single(app.FindByRole(SemanticsRole.CheckBox));

        Assert.True(app.Focus(card));
        _ = app.Keyboard.Press(Key.Enter);
        _ = app.PumpAndSettle();
        Assert.True(picked.Peek());

        Assert.True(app.Focus(inside));
        _ = app.Keyboard.Press(Key.Enter);
        _ = app.PumpAndSettle();
        Assert.True(picked.Peek());
    }

    /// <summary>
    /// A press on a button inside a card that can be selected runs the button and does not turn the card, as Fluent's
    /// shouldRestrictTriggerAction (useCard.ts lines 62 to 77); a press on the card's text turns it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, of a card that can be selected, off, holding the text "Pick" and a footer of a Fluent button "Go"
    ///   that counts its clicks.
    ///
    /// Steps:
    /// - Click the button; pump; read the value and the count. Click the text; pump; read the value.
    ///
    /// Expected:
    /// - After the button's click the value false and the count 1; after the text's click the value true.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Card_SelectableWithAButton_APressOnTheButtonDoesNotTurnIt()
    {
        Signal<bool> picked = null!;
        Element go = default;
        Element text = default;
        int clicks = 0;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
            {
                picked = Signal.Create(false);
                text = Elements.Text("Pick");
                go = Fluent.Button(Elements.Text("Go"), () => clicks++);
                return Fluent.Card(new CardOptions { Selected = picked }, text, Fluent.CardFooter(go));
            },
            Options(Light)
        );
        _ = app.PumpAndSettle();

        app.Pointer.Click(go);
        _ = app.PumpAndSettle();
        Assert.Equal((false, 1), (picked.Peek(), clicks));

        app.Pointer.Click(text);
        _ = app.PumpAndSettle();
        Assert.True(picked.Peek());
    }

    /// <summary>
    /// A filled card that can be selected lifts to shadow8 while the pointer is over it and goes back to shadow4 when it leaves,
    /// horizontal too; a card that cannot be selected keeps shadow4.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, of a horizontal filled card that can be selected and a filled card that cannot, each holding a box
    ///   of 20, in a column at the window's top left.
    ///
    /// Steps:
    /// - Move the pointer over the first card; pump; read both surfaces' shadows and the first root's. Move it over the second;
    ///   pump; read them. Move it off both; pump; read the first's.
    ///
    /// Expected:
    /// - Over the first: its surface shadow8's key shadow and its root shadow8's ambient one. Over the second: the first back to
    ///   shadow4's, the second shadow4's key shadow. Off both: the first shadow4's.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Card_SelectableHorizontal_LiftsToShadow8WhileHovered()
    {
        FluentShadows shadows = FluentTheme.Create(ThemeVariant.Light, Density.Standard, null).Shadows;
        Element across = default;
        Element plain = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
            {
                var options = new CardOptions { Orientation = CardOrientation.Horizontal, Selected = Signal.Create(false) };
                across = Fluent.Card(options, Box().Width(20).Height(20));
                plain = Fluent.Card(Box().Width(20).Height(20));
                return Column(across, plain).AlignItems(AlignItems.FlexStart).Gap(16);
            },
            Options(Light)
        );
        _ = app.PumpAndSettle();

        BoxShadow? Key(Element card) => VisualOf(app, First(app, card.Node)).Shadow;
        BoxShadow? Ambient(Element card) => VisualOf(app, card.Node).Shadow;

        MoveOver(app, across);
        _ = app.PumpAndSettle();
        Assert.Equal((shadows.Shadow8.Key, shadows.Shadow8.Ambient), (Key(across), Ambient(across)));

        MoveOver(app, plain);
        _ = app.PumpAndSettle();
        Assert.Equal((shadows.Shadow4.Key, shadows.Shadow4.Ambient), (Key(across), Ambient(across)));
        Assert.Equal(shadows.Shadow4.Key, Key(plain));

        app.Pointer.Move(600, 400);
        _ = app.PumpAndSettle();
        Assert.Equal(shadows.Shadow4.Key, Key(across));
    }

    /// <summary>
    /// A card is a container: Tab stops at the focusable nodes in it in turn, and not at the card (question 14).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, of a card holding a footer of two Fluent buttons, "One" and "Two".
    ///
    /// Steps:
    /// - Press Tab; read the focus; press Tab; read the focus.
    ///
    /// Expected:
    /// - The first Tab focuses "One", the second "Two".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Card_WithButtons_TabStopsAtEachButtonInTurn()
    {
        Element one = default;
        Element two = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                Fluent.Card(
                    Fluent.CardFooter(Row(one = Fluent.Button(Elements.Text("One"), () => { }), two = Fluent.Button(Elements.Text("Two"), () => { })))
                ),
            Options(Light)
        );
        _ = app.PumpAndSettle();

        _ = app.Keyboard.Press(Key.Tab);
        Assert.True(one.IsFocused().Get());
        _ = app.Keyboard.Press(Key.Tab);
        Assert.True(two.IsFocused().Get());
        _ = app.PumpAndSettle();
    }

    /// <summary>
    /// A chip takes its size's height and its appearance's colors and border, the inner room of 7 (5 when smaller) at the ends with
    /// nothing before the content, and adds no role.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, of four chips of the text "Tag": filled medium, outline small, brand extra small and circular, and
    ///   filled medium with an icon.
    ///
    /// Steps:
    /// - Pump; read each chip's height, background, text color, border, corners, and padding; find the nodes of role Text.
    ///
    /// Expected:
    /// - Heights 32, 24, 20, and 32; backgrounds colorNeutralBackground3, colorSubtleBackground, colorBrandBackground2, and
    ///   colorNeutralBackground3; text colorNeutralForeground2, colorNeutralForeground2, colorBrandForeground2; borders
    ///   transparent but the outline's colorNeutralStroke1; corners 4 but the circular one's borderRadiusCircular; the padding
    ///   7, 5, and 5 at the start, and 0 with the icon, whose box is 7 from the chip's edge; each chip's root out of the
    ///   accessibility tree (no role), and four texts "Tag".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Chip_EachSizeAndAppearance_TakesFluentsLook()
    {
        FluentColors c = FluentTheme.Create(ThemeVariant.Light, Density.Standard, null).Colors;
        var chips = new Element[4];
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                Column(
                        chips[0] = Fluent.Chip(Elements.Text("Tag")),
                        chips[1] = Fluent.Chip(Elements.Text("Tag"), ChipAppearance.Outline, ChipSize.Small),
                        chips[2] = Fluent.Chip(Elements.Text("Tag"), ChipAppearance.Brand, ChipSize.ExtraSmall, ChipShape.Circular),
                        chips[3] = Fluent.Chip(Elements.Text("Tag"), icon: FluentIcons.Add20Regular)
                    )
                    .AlignItems(AlignItems.FlexStart),
            Options(Light)
        );
        _ = app.PumpAndSettle();

        Assert.Equal([32f, 24f, 20f, 32f], Array.ConvertAll(chips, k => app.Tree.GetRect(k.Node).Height));
        Assert.Equal(
            [(Paint?)c.ColorNeutralBackground3, c.ColorSubtleBackground, c.ColorBrandBackground2, c.ColorNeutralBackground3],
            Array.ConvertAll(chips, k => Visual(app, k).Background)
        );
        Assert.Equal(
            [(Color?)c.ColorNeutralForeground2, c.ColorNeutralForeground2, c.ColorBrandForeground2, c.ColorNeutralForeground2],
            Array.ConvertAll(chips, k => Visual(app, k).Foreground)
        );
        Assert.Equal(
            [(Paint?)c.ColorTransparentStroke, c.ColorNeutralStroke1, c.ColorTransparentStroke, c.ColorTransparentStroke],
            Array.ConvertAll(chips, k => Visual(app, k).BorderPaint)
        );
        Assert.Equal(new CornerRadii(4), Visual(app, chips[0]).Radii);
        Assert.Equal(new CornerRadii(10_000), Visual(app, chips[2]).Radii);
        Assert.Equal([8f, 6f, 6f, 1f], Array.ConvertAll(chips, k => app.Tree.GetRect(First(app, k.Node)).X));
        Assert.Equal(8f, app.Tree.GetRect(First(app, First(app, chips[3].Node))).X + 1);
        Assert.All(chips, k => Assert.Throws<InvalidOperationException>(() => app.AccessibilityOf(k)));
        Assert.Equal(4, app.FindByRole(SemanticsRole.Text, "Tag").Count);
    }

    /// <summary>
    /// A chip's media node leads it with Fluent's room, and a secondary text goes under the primary one in Caption2, the primary
    /// in Caption1 moved up by 2; a chip marked disabled takes the disabled look.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, of a medium filled chip of the text "Tag" with a media box of 20 and the secondary text "Sub", and
    ///   a filled chip of the text "Off" marked disabled.
    ///
    /// Steps:
    /// - Pump; read the first chip's padding, its lead's and texts' rectangles, and their text styles; read the second chip's
    ///   pseudo-state and the look it draws.
    ///
    /// Expected:
    /// - No padding before the lead: its box right inside the border of 1, with the media 1 in and spacingHorizontalS (8) after it;
    ///   the texts after it; "Tag" as high as Caption1's line and moved up by 2, "Sub" under it as high as Caption2's line; the
    ///   second chip Disabled with the background colorNeutralBackgroundDisabled and the text colorNeutralForegroundDisabled.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Chip_WithMediaAndSecondary_LaysThemOutAndTakesTheDisabledLook()
    {
        FluentTheme light = FluentTheme.Create(ThemeVariant.Light, Density.Standard, null);
        FluentColors c = light.Colors;
        FluentTypography type = light.Typography;
        Element chip = default;
        Element off = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                Column(
                        chip = Fluent.Chip(Elements.Text("Tag"), media: Box().Width(20).Height(20), secondary: "Sub"),
                        off = Fluent.Chip(Elements.Text("Off")).Disabled()
                    )
                    .AlignItems(AlignItems.FlexStart),
            Options(Light)
        );
        _ = app.PumpAndSettle();

        NodeHandle[] parts = Children(app, chip.Node);
        Rect lead = app.Tree.GetRect(parts[0]);
        Rect media = app.Tree.GetRect(First(app, parts[0]));
        Rect texts = app.Tree.GetRect(parts[1]);
        Assert.Equal((1f, 1f, 20f), (lead.X, media.X, media.Width));
        Assert.Equal(1 + 20 + 8, lead.Width);
        Assert.Equal(lead.X + lead.Width, texts.X);
        NodeHandle[] lines = Children(app, parts[1]);
        Rect primary = app.Tree.GetRect(lines[0]);
        Rect secondary = app.Tree.GetRect(lines[1]);
        Assert.Equal((-2f, type.Caption1.LineHeight), (primary.Y, primary.Height));
        Assert.Equal((primary.Y + primary.Height, type.Caption2.LineHeight), (secondary.Y, secondary.Height));
        Assert.Equal("Sub", app.Tree.Nodes.GetRef(lines[1]).Text!.Text.ToString());

        Assert.NotEqual(PseudoState.None, app.Tree.Nodes.GetRef(off.Node).Pseudo & PseudoState.Disabled);
        PaintStyle disabled = VisualOf(app, off.Node).States!.Disabled!.Value;
        Assert.Equal((Paint?)c.ColorNeutralBackgroundDisabled, disabled.Background);
        Assert.Equal((Color?)c.ColorNeutralForegroundDisabled, disabled.Foreground);
    }

    /// <summary>
    /// The keys of a row are a box for each modifier and key, in the order Ctrl, Alt, Win, Shift, then the key, with the boxes of a
    /// later step further apart; to assistive technology they are one text named by the menu's text of the keys.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, of the keys of <c>shift-ctrl-p</c> and of <c>ctrl-k ctrl-s</c>, and of the step Alt+F4.
    ///
    /// Steps:
    /// - Pump; read the texts of each one's boxes, the boxes' left margins and look, and the accessibility nodes.
    ///
    /// Expected:
    /// - Boxes "Ctrl", "Shift", "P"; "Ctrl", "K", "Ctrl", "S" whose third box is 8 after the second and the others 4 apart; "Alt",
    ///   "F4". Each box at least 20 wide in colorNeutralBackground1 with a border of colorNeutralStroke1 and corners 4. The nodes
    ///   of role Text named "Ctrl+Shift+P", "Ctrl+K Ctrl+S", and "Alt+F4", with no child in the tree.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Keys_OfARowAndAStep_ShowABoxForEachKey()
    {
        FluentColors c = FluentTheme.Create(ThemeVariant.Light, Density.Standard, null).Colors;
        var keymap = new Keymap();
        KeyBinding palette = keymap.Bind("shift-ctrl-p", null);
        KeyBinding save = keymap.Bind("ctrl-k ctrl-s", null);
        var keys = new Element[3];
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                Column(keys[0] = Fluent.Keys(palette), keys[1] = Fluent.Keys(save), keys[2] = Fluent.Keys(new Keystroke(Key.F4, KeyModifiers.Alt)))
                    .AlignItems(AlignItems.FlexStart),
            Options(Light)
        );
        _ = app.PumpAndSettle();

        Assert.Equal(["Ctrl", "Shift", "P"], BoxTexts(app, keys[0]));
        Assert.Equal(["Ctrl", "K", "Ctrl", "S"], BoxTexts(app, keys[1]));
        Assert.Equal(["Alt", "F4"], BoxTexts(app, keys[2]));
        NodeHandle[] boxes = Children(app, keys[1].Node);
        Rect[] rects = Array.ConvertAll(boxes, app.Tree.GetRect);
        Assert.Equal([4f, 8f, 4f], [Gap(rects[0], rects[1]), Gap(rects[1], rects[2]), Gap(rects[2], rects[3])]);
        Assert.All(boxes, b => Assert.True(app.Tree.GetRect(b).Width >= 20));
        Assert.All(boxes, b => Assert.Equal((Paint?)c.ColorNeutralBackground1, VisualOf(app, b).Background));
        Assert.All(boxes, b => Assert.Equal((Paint?)c.ColorNeutralStroke1, VisualOf(app, b).BorderPaint));
        Assert.All(boxes, b => Assert.Equal(new CornerRadii(4), VisualOf(app, b).Radii));
        Assert.Equal(
            ["Ctrl+Shift+P", "Ctrl+K Ctrl+S", "Alt+F4"],
            keys.Select(k => app.AccessibilityOf(k)).Select(i => i.Role == SemanticsRole.Text && i.ChildCount == 0 ? i.Name : null)
        );
    }

    /// <summary>
    /// The keys of an action follow the keymap: no box while no row asks for it, the row's boxes once one is added, and none again
    /// when it is taken out.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, of the keys of the action <c>Save</c>, with an empty keymap.
    ///
    /// Steps:
    /// - Pump; read the boxes and the name. Bind <c>ctrl-s</c> to <c>Save</c>; pump; read them. Take the row out; pump; read them.
    ///
    /// Expected:
    /// - No box and an empty name; then "Ctrl" and "S" named "Ctrl+S"; then no box and an empty name.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Keys_OfAnAction_FollowTheKeymap()
    {
        Element keys = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() => keys = Fluent.Keys(new Save()), Options(Light));
        _ = app.PumpAndSettle();
        Assert.Empty(BoxTexts(app, keys));
        Assert.Equal(string.Empty, app.AccessibilityOf(keys).Name ?? string.Empty);

        KeyBinding row = app.Keymap.Bind("ctrl-s", new Save());
        _ = app.PumpAndSettle();
        Assert.Equal(["Ctrl", "S"], BoxTexts(app, keys));
        Assert.Equal("Ctrl+S", app.AccessibilityOf(keys).Name);

        _ = app.Keymap.Remove(row);
        _ = app.PumpAndSettle();
        Assert.Empty(BoxTexts(app, keys));
        Assert.Equal(string.Empty, app.AccessibilityOf(keys).Name ?? string.Empty);
    }

    /// <summary>
    /// The keys of an action follow the focus: a row whose condition holds only inside an editor shows while the focus is in it,
    /// and not while it is elsewhere; with no row the keys are a text with an empty name and no box.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, of a focusable box in a node of the context <c>Editor</c>, a focusable box outside it, and the keys
    ///   of the action <c>Save</c>; the keymap binds <c>ctrl-s</c> to <c>Save</c> in <c>Editor</c>.
    ///
    /// Steps:
    /// - Focus the outside box; pump; read the keys' boxes, name, role, and children. Focus the box in the editor; pump; read the
    ///   boxes and the name. Focus the outside box again; pump; read them.
    ///
    /// Expected:
    /// - Outside: a Text node named "" with no child node; in the editor: "Ctrl" and "S", named "Ctrl+S"; outside again: no box and
    ///   the name "".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Keys_OfAnActionInAContext_FollowTheFocus()
    {
        Element keys = default;
        Element inside = default;
        Element outside = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
            {
                inside = Box().Width(20).Height(20).Focusable();
                outside = Box().Width(20).Height(20).Focusable();
                return Column(Box(inside).KeyContext("Editor"), outside, keys = Fluent.Keys(new Save()));
            },
            Options(Light)
        );
        _ = app.Keymap.Bind("ctrl-s", new Save(), "Editor");

        Assert.True(app.Focus(outside));
        _ = app.PumpAndSettle();
        Assert.Equal(
            (SemanticsRole.Text, string.Empty, 0),
            (app.AccessibilityOf(keys).Role, app.AccessibilityOf(keys).Name ?? string.Empty, Children(app, keys.Node).Length)
        );

        Assert.True(app.Focus(inside));
        _ = app.PumpAndSettle();
        Assert.Equal(["Ctrl", "S"], BoxTexts(app, keys));
        Assert.Equal("Ctrl+S", app.AccessibilityOf(keys).Name);

        Assert.True(app.Focus(outside));
        _ = app.PumpAndSettle();
        Assert.Empty(BoxTexts(app, keys));
        Assert.Equal(string.Empty, app.AccessibilityOf(keys).Name ?? string.Empty);
    }

    /// <summary>
    /// The keys of an action read from a node read the conditions there, wherever the focus is.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, of a box in a node of the context <c>Editor</c>, a box outside it, a focusable box, and two keys of
    ///   the action <c>Save</c>, one from the box in the editor and one from the box outside; the keymap binds <c>ctrl-s</c> to
    ///   <c>Save</c> in <c>Editor</c>.
    ///
    /// Steps:
    /// - Focus the focusable box; pump; read both keys' boxes and names.
    ///
    /// Expected:
    /// - The keys from the editor "Ctrl" and "S", named "Ctrl+S"; the keys from outside no box and the name "".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Keys_OfAnActionFromANode_ReadTheConditionsThere()
    {
        Element fromEditor = default;
        Element fromOutside = default;
        Element focusable = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
            {
                Element inside = Box().Width(20).Height(20);
                Element outside = Box().Width(20).Height(20);
                focusable = Box().Width(20).Height(20).Focusable();
                return Column(
                    Box(inside).KeyContext("Editor"),
                    outside,
                    focusable,
                    fromEditor = Fluent.Keys(new Save(), inside),
                    fromOutside = Fluent.Keys(new Save(), outside)
                );
            },
            Options(Light)
        );
        _ = app.Keymap.Bind("ctrl-s", new Save(), "Editor");

        Assert.True(app.Focus(focusable));
        _ = app.PumpAndSettle();
        Assert.Equal(["Ctrl", "S"], BoxTexts(app, fromEditor));
        Assert.Equal("Ctrl+S", app.AccessibilityOf(fromEditor).Name);
        Assert.Empty(BoxTexts(app, fromOutside));
        Assert.Equal(string.Empty, app.AccessibilityOf(fromOutside).Name ?? string.Empty);
    }

    /// <summary>
    /// The parts' colors follow the theme when it changes.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app whose window theme is a signal, light, of a divider, a card, a chip, and the keys of Ctrl+A.
    ///
    /// Steps:
    /// - Pump; set the signal to the dark theme; pump; read the line's, the card's surface's, the chip's, and the key box's
    ///   backgrounds.
    ///
    /// Expected:
    /// - The dark theme's colorNeutralStroke2, colorNeutralBackground1, colorNeutralBackground3, and colorNeutralBackground1.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task DisplayParts_ThemeChanges_ColorsFollow()
    {
        FluentColors dark = FluentTheme.Create(ThemeVariant.Dark, Density.Standard, null).Colors;
        Signal<FluentTheme> theme = null!;
        var parts = new Element[4];
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
            {
                theme = Signal.Create(FluentTheme.Create(ThemeVariant.Light, Density.Standard, null));
                FluentTheme.RequestForWindow(theme);
                return Column(
                    parts[0] = Fluent.Divider(),
                    parts[1] = Fluent.Card(Elements.Text("Card")),
                    parts[2] = Fluent.Chip(Elements.Text("Chip")),
                    parts[3] = Fluent.Keys(new Keystroke(Key.A, KeyModifiers.Control))
                );
            },
            Options(Light)
        );
        _ = app.PumpAndSettle();

        theme.Set(FluentTheme.Create(ThemeVariant.Dark, Density.Standard, null));
        _ = app.PumpAndSettle();

        Assert.Equal((Paint?)dark.ColorNeutralStroke2, VisualOf(app, First(app, parts[0].Node)).Background);
        Assert.Equal((Paint?)dark.ColorNeutralBackground1, VisualOf(app, First(app, parts[1].Node)).Background);
        Assert.Equal((Paint?)dark.ColorNeutralBackground3, Visual(app, parts[2]).Background);
        Assert.Equal((Paint?)dark.ColorNeutralBackground1, VisualOf(app, First(app, parts[3].Node)).Background);
    }

    /// <summary>
    /// The methods refuse a value that is not one of their enums, and a chip with both an icon and a media node.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light.
    ///
    /// Steps:
    /// - In the root function, call each method with a value out of its enum, and the chip with an icon and a media node.
    ///
    /// Expected:
    /// - ArgumentOutOfRangeException for each enum, ArgumentException for the chip.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task DisplayParts_ValuesOutOfTheirEnums_Throw()
    {
        var thrown = new List<Type>();
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
            {
                void Expect(Action make)
                {
                    try
                    {
                        make();
                    }
                    catch (ArgumentException e)
                    {
                        thrown.Add(e.GetType());
                    }
                }

                Expect(() => Fluent.Divider((DividerAppearance)9));
                Expect(() => Fluent.Divider(Elements.Text("A"), alignment: (DividerAlignment)9));
                Expect(() => Fluent.Card(new CardOptions { Appearance = (CardAppearance)9 }));
                Expect(() => Fluent.Card(new CardOptions { Orientation = (CardOrientation)9 }));
                Expect(() => Fluent.Card(new CardOptions { Size = (CardSize)9 }));
                Expect(() => Fluent.Chip(Elements.Text("A"), (ChipAppearance)9));
                Expect(() => Fluent.Chip(Elements.Text("A"), size: (ChipSize)9));
                Expect(() => Fluent.Chip(Elements.Text("A"), shape: (ChipShape)9));
                Expect(() => Fluent.Chip(Elements.Text("A"), icon: FluentIcons.Add20Regular, media: Box()));
                return Box();
            },
            Options(Light)
        );

        Assert.Equal([.. Enumerable.Repeat(typeof(ArgumentOutOfRangeException), 8), typeof(ArgumentException)], thrown);
    }

    /// <summary>
    /// The four parts match their goldens in light, dark, and high contrast (WARP).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app of 640 x 360 with WARP: the four appearances of a divider, a divider with centered content, and a vertical
    ///   one; the four appearances of a card of a header with a description, and a selected card; the three appearances of a chip,
    ///   one circular with an icon and one with a secondary text; the keys of Ctrl+Shift+P and of Ctrl+K Ctrl+S. The OS's
    ///   appearance is light, dark, or Windows' black high-contrast theme, with no accent color.
    ///
    /// Steps:
    /// - Pump; compare the frame with the variant's golden.
    ///
    /// Expected:
    /// - The frame matches fluent-display-light.png, fluent-display-dark.png, or fluent-display-high-contrast.png.
    /// </remarks>
    /// <param name="variant">The variant of the OS's appearance.</param>
    /// <param name="golden">The golden's file name.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(ThemeVariant.Light, "fluent-display-light.png")]
    [InlineData(ThemeVariant.Dark, "fluent-display-dark.png")]
    [InlineData(ThemeVariant.HighContrast, "fluent-display-high-contrast.png")]
    public async Task Display_EachVariant_MatchesItsGolden(ThemeVariant variant, string golden)
    {
        SystemAppearance os = variant switch
        {
            ThemeVariant.Light => Light,
            ThemeVariant.Dark => Dark,
            _ => new SystemAppearance(ColorScheme.Dark, true, null, Black),
        };
        var keymap = new Keymap();
        KeyBinding palette = keymap.Bind("ctrl-shift-p", null);
        KeyBinding save = keymap.Bind("ctrl-k ctrl-s", null);
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
            {
                Element CardOf(CardAppearance appearance, string title, Signal<bool>? selected = null) =>
                    Fluent
                        .Card(
                            new CardOptions { Appearance = appearance, Selected = selected },
                            Fluent.CardHeader(Elements.Text(title), Elements.Text("Card"))
                        )
                        .Width(110);

                return Column(
                        Row(
                                Column(
                                        Fluent.Divider(),
                                        Fluent.Divider(DividerAppearance.Brand),
                                        Fluent.Divider(DividerAppearance.Strong),
                                        Fluent.Divider(DividerAppearance.Subtle),
                                        Fluent.Divider(Elements.Text("Section"))
                                    )
                                    .Gap(12)
                                    .Width(300),
                                Fluent.Divider(Elements.Text("Or"), vertical: true)
                            )
                            .Gap(16),
                        Row(
                                CardOf(CardAppearance.Filled, "Filled"),
                                CardOf(CardAppearance.FilledAlternative, "Alt"),
                                CardOf(CardAppearance.Outline, "Outline"),
                                CardOf(CardAppearance.Subtle, "Subtle"),
                                CardOf(CardAppearance.Filled, "Selected", Signal.Create(true))
                            )
                            .Gap(12)
                            .AlignItems(AlignItems.FlexStart),
                        Row(
                                Fluent.Chip(Elements.Text("Filled")),
                                Fluent.Chip(Elements.Text("Outline"), ChipAppearance.Outline),
                                Fluent.Chip(Elements.Text("Brand"), ChipAppearance.Brand),
                                Fluent.Chip(Elements.Text("Icon"), shape: ChipShape.Circular, icon: FluentIcons.Add20Regular),
                                Fluent.Chip(Elements.Text("Name"), size: ChipSize.Medium, secondary: "Secondary")
                            )
                            .Gap(8)
                            .AlignItems(AlignItems.Center),
                        Row(Fluent.Keys(palette), Fluent.Keys(save)).Gap(16).AlignItems(AlignItems.FlexStart)
                    )
                    .Padding(16)
                    .Gap(16)
                    .AlignItems(AlignItems.FlexStart);
            },
            Options(os) with
            {
                Width = 640,
                Height = 360,
                Renderer = () => new WarpRenderer(),
            }
        );
        _ = app.PumpAndSettle();

        await app.MatchesGoldenAsync(golden);
    }

    // The rectangles a node's draw function fills, in its own box.
    private static List<(float X, float Y, float Width, float Height, Color Color)> DrawLines(HeadlessApp app, NodeHandle node)
    {
        Rect box = app.Tree.GetRect(node);
        var list = new DisplayList();
        list.Reset(1);
        VisualOf(app, node).Draw!(new DrawingContext(list, node), new Rect(0, 0, box.Width, box.Height));
        var drawn = new List<(float, float, float, float, Color)>();
        DisplayListReader reader = list.GetReader();
        while (reader.TryNext(out CommandTag tag))
        {
            if (tag != CommandTag.FillRect)
            {
                throw new InvalidOperationException($"The test reads no {tag}.");
            }

            FillRectCommand rect = reader.ReadFillRect();
            drawn.Add((rect.X, rect.Y, rect.Width, rect.Height, rect.Color));
        }

        return drawn;
    }

    // Moves the pointer to the middle of a node, in the window's pixels at scale 1.
    private static void MoveOver(HeadlessApp app, Element element)
    {
        Rect rect = app.Tree.GetRect(element.Node);
        float x = rect.X + (rect.Width / 2);
        float y = rect.Y + (rect.Height / 2);
        for (NodeHandle parent = app.Tree.Nodes.GetRef(element.Node).Parent; !parent.IsNone; parent = app.Tree.Nodes.GetRef(parent).Parent)
        {
            Rect box = app.Tree.GetRect(parent);
            x += box.X;
            y += box.Y;
        }

        app.Pointer.Move((int)x, (int)y);
    }

    // The room between two boxes side by side.
    private static float Gap(Rect left, Rect right) => right.X - (left.X + left.Width);

    // The texts of the key boxes under a node, one for each box.
    private static List<string> BoxTexts(HeadlessApp app, Element keys) =>
        Children(app, keys.Node).Select(b => app.Tree.Nodes.GetRef(First(app, b)).Text!.Text.ToString()).ToList();

    private static NodeHandle First(HeadlessApp app, NodeHandle node) => app.Tree.Nodes.GetRef(node).FirstChild;

    private static NodeHandle[] Children(HeadlessApp app, NodeHandle node)
    {
        var children = new List<NodeHandle>();
        for (NodeHandle child = First(app, node); !child.IsNone; child = app.Tree.Nodes.GetRef(child).NextSibling)
        {
            children.Add(child);
        }

        return [.. children];
    }

    private static NodeVisual VisualOf(HeadlessApp app, NodeHandle node) => app.Tree.Nodes.GetRef(node).Visual!;

    private sealed class Save : IAction;
}
