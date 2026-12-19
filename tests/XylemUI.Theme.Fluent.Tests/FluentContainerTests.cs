using XylemUI.Primitives;
using XylemUI.Testing.D3D11;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Theme.Fluent.Tests.FluentHeadless;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.Theme.Fluent.Tests;

// The Fluent expander, accordion, and group box (design §13.1, "Expander の色", "Accordion の値", and "GroupBox の値", and the
// owner's answers to row B3's questions 3 to 6 and 10 on Issue #1089): the header's and the content's values, the chevron's turn,
// the chevron button's fill, the high-contrast overrides, the values that stay in Compact, the frames that allocate nothing, and
// the goldens.
public sealed class FluentContainerTests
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

    private static readonly string[] Sections = ["a", "b"];

    /// <summary>
    /// An open expander's header and content take WinUI's sizes and the colors of question 10, and Compact changes none of them.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, in Standard or Compact, of an open expander 400 wide whose header is the text "Title" and whose
    ///   content is the text "Body".
    ///
    /// Steps:
    /// - Pump; read the header's button, its frame, the chevron's button and the chevron, and the content's box.
    ///
    /// Expected:
    /// - The button 48 high, colorNeutralCardBackground under colorNeutralForeground1, a border of 1 in colorNeutralStroke2, its
    ///   top corners 4 and its bottom corners square; its hovered and pressed looks keep the text and the border; its disabled look
    ///   colorNeutralForegroundDisabled; its focus-visible ring 2 of colorStrokeFocus2.
    /// - The frame 17 from the button's left (the border and the padding of 16), 46 high.
    /// - The chevron's button 32 by 32, 8 from the frame's end, centered across it; the chevron turned half a turn.
    /// - The content's box colorNeutralBackground2 with a border of 1 in colorNeutralStroke2 on the left, right, and bottom, its
    ///   bottom corners 4 and its top corners square; the text 17 from its left and 16 from its top; the box at least 48 high.
    /// </remarks>
    /// <param name="density">The density.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(Density.Standard)]
    [InlineData(Density.Compact)]
    public async Task Expander_Open_TakesTheTablesValues(Density density)
    {
        FluentColors c = FluentTheme.Create(ThemeVariant.Light, density, null).Colors;
        Element header = default;
        Element body = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
            {
                FluentTheme.RequestForWindow(Signal.Create(FluentTheme.Create(ThemeVariant.Light, density, null)));
                header = Elements.Text("Title");
                return Column(Fluent.Expander(Signal.Create(true), header, () => body = Elements.Text("Body")).Width(400));
            },
            Options(Light)
        );
        _ = app.PumpAndSettle();

        (NodeHandle button, NodeHandle frame, NodeHandle chevronBox, NodeHandle chevron) = HeaderParts(app, header);
        NodeVisual visual = VisualOf(app, button);
        Assert.Equal(48f, app.Tree.GetRect(button).Height);
        Assert.Equal(c.ColorNeutralCardBackground, visual.Background!.Value);
        Assert.Equal(c.ColorNeutralForeground1, visual.Foreground!.Value);
        Assert.Equal(c.ColorNeutralStroke2, visual.BorderPaint!.Value);
        Assert.Equal(1f, app.Tree.Nodes.GetRef(button).Layout.Border.Left);
        Assert.Equal(new CornerRadii(4, 4, 0, 0), visual.Radii);
        var still = new PaintStyle { Foreground = c.ColorNeutralForeground1, BorderPaint = c.ColorNeutralStroke2 };
        Assert.Equal(still, visual.States!.Hovered);
        Assert.Equal(still, visual.States.Pressed);
        Assert.Equal(c.ColorNeutralForegroundDisabled, visual.States.Disabled!.Value.Foreground);
        Assert.Equal(new PaintStyle { InnerRing = new InnerRing(c.ColorStrokeFocus2, 2) }, visual.States.Focus!.FocusVisible);

        Rect frameRect = app.Tree.GetRect(frame);
        Assert.Equal((17f, 46f), (frameRect.X, frameRect.Height));
        Rect chevronRect = app.Tree.GetRect(chevronBox);
        Assert.Equal((32f, 32f), (chevronRect.Width, chevronRect.Height));
        Assert.Equal(frameRect.Width - 8, chevronRect.X + chevronRect.Width);
        Assert.Equal(7f, chevronRect.Y);
        Assert.Equal(MathF.PI, Angle(app, chevron), 3);

        NodeHandle content = app.Tree.Nodes.GetRef(body.Node).Parent;
        NodeVisual box = VisualOf(app, content);
        Assert.Equal(c.ColorNeutralBackground2, box.Background!.Value);
        Assert.Equal(c.ColorNeutralStroke2, box.BorderPaint!.Value);
        Assert.Equal((1f, 0f, 1f, 1f), Widths(app, content));
        Assert.Equal(new CornerRadii(0, 0, 4, 4), box.Radii);
        Assert.Equal((17f, 16f), (app.Tree.GetRect(body.Node).X, app.Tree.GetRect(body.Node).Y));
        Assert.True(app.Tree.GetRect(content).Height >= 48);
    }

    /// <summary>
    /// A closed expander's header has four round corners and an unturned chevron; one that opens up puts the content above, squares
    /// the header's bottom corners, and borders the content away from the header.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, of a closed expander and an open expander that opens up, each 400 wide with a text header and a
    ///   text content.
    ///
    /// Steps:
    /// - Pump; read both headers and the second's content.
    ///
    /// Expected:
    /// - The closed header's corners 4 and its chevron not turned.
    /// - The up header's top corners square and its bottom corners 4, its chevron turned half a turn; its content above it, with a
    ///   border on the left, top, and right and its top corners 4.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Expander_ClosedAndUp_TakeTheirCornersAndBorders()
    {
        Element closed = default;
        Element upHeader = default;
        Element body = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
            {
                closed = Elements.Text("Closed");
                upHeader = Elements.Text("Up");
                return Column(
                    Fluent.Expander(Signal.Create(false), closed, () => Elements.Text("Hidden")).Width(400),
                    Fluent
                        .Expander(
                            Signal.Create(true),
                            upHeader,
                            () => body = Elements.Text("Body"),
                            new ExpanderOptions { Direction = ExpandDirection.Up }
                        )
                        .Width(400)
                );
            },
            Options(Light)
        );
        _ = app.PumpAndSettle();

        (NodeHandle button, _, _, NodeHandle chevron) = HeaderParts(app, closed);
        Assert.Equal(new CornerRadii(4), VisualOf(app, button).Radii);
        Assert.Equal(0, Angle(app, chevron), 3);

        (NodeHandle up, _, _, NodeHandle upChevron) = HeaderParts(app, upHeader);
        Assert.Equal(new CornerRadii(0, 0, 4, 4), VisualOf(app, up).Radii);
        Assert.Equal(MathF.PI, Angle(app, upChevron), 3);
        NodeHandle content = app.Tree.Nodes.GetRef(body.Node).Parent;
        Assert.True(Absolute(app, content).Y < Absolute(app, up).Y);
        Assert.Equal((1f, 1f, 1f, 0f), Widths(app, content));
        Assert.Equal(new CornerRadii(4, 4, 0, 0), VisualOf(app, content).Radii);
    }

    /// <summary>
    /// The chevron turns with the content's height, along WinUI's motion; an app's own motion is kept.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, of a closed expander 400 wide, with no motion in the options or with a linear motion of 1 s each
    ///   way.
    ///
    /// Steps:
    /// - Pump; open it; pump 0 ms, then half the opening's duration (0.1665 s, or 0.5 s); read the chevron's turn and the factor
    ///   of the content's height; pump until settled.
    ///
    /// Expected:
    /// - Halfway, the factor is the opening curve at a half ((0, 0, 0, 1), or linear), and the chevron is turned that factor of a
    ///   half turn; at the end it is turned half a turn and the factor is 1.
    /// </remarks>
    /// <param name="own">Whether the app gives its own motion.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Expander_Chevron_TurnsWithTheHeight(bool own)
    {
        Signal<bool> open = Signal.Create(false);
        Element header = default;
        ExpanderOptions? options = own
            ? new ExpanderOptions { Motion = new ExpandMotion(TimeSpan.FromSeconds(1), Curve.Linear, TimeSpan.FromSeconds(1), Curve.Linear) }
            : null;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () => Column(Fluent.Expander(open, header = Elements.Text("Title"), () => Elements.Text("Body").Height(100), options).Width(400)),
            Options(Light)
        );
        _ = app.PumpAndSettle();
        (NodeHandle button, _, _, NodeHandle chevron) = HeaderParts(app, header);
        NodeHandle clip = app.Tree.Nodes.GetRef(button).NextSibling;

        open.Set(true);
        app.Pump(TimeSpan.Zero);
        app.Pump(TimeSpan.FromSeconds(own ? 0.5 : 0.1665));
        float half = own ? 0.5f : Curve.CubicBezier(0, 0, 0, 1).Transform(0.5f);
        float factor = app.Tree.Nodes.GetRef(clip).Layout.Style.HeightFactor;

        Assert.Equal(half, factor, 2);
        Assert.Equal(factor * MathF.PI, Angle(app, chevron), 3);
        _ = app.PumpAndSettle();
        Assert.Equal(1f, app.Tree.Nodes.GetRef(clip).Layout.Style.HeightFactor);
        Assert.Equal(MathF.PI, Angle(app, chevron), 3);
    }

    /// <summary>
    /// The header's draw function fills the chevron's button while the header is hovered, and nothing at rest; in high contrast it
    /// draws the button's border too, ButtonText at rest and Highlight while hovered.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light or in Windows' dark high-contrast theme, of a closed expander 400 wide.
    ///
    /// Steps:
    /// - Pump; run the header's draw function; move the pointer over the header's text, pump, and run it again.
    ///
    /// Expected:
    /// - Light: nothing at rest; hovered, one rectangle where the chevron's button lies, of colorSubtleBackgroundHover with corners
    ///   of 4 and no border.
    /// - High contrast: at rest a rectangle of ButtonFace (colorBrandBackground there) with a border of 2 in ButtonText
    ///   (colorNeutralForegroundOnBrand); hovered, a transparent one with a border of 2 in Highlight (colorBrandBackgroundHover).
    /// </remarks>
    /// <param name="highContrast">Whether the OS's appearance is high contrast.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Expander_ChevronButton_FollowsTheHeadersHover(bool highContrast)
    {
        Element header = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () => Column(Fluent.Expander(Signal.Create(false), header = Elements.Text("Title"), () => Elements.Text("Body")).Width(400)),
            Options(highContrast ? HighContrast : Light)
        );
        _ = app.PumpAndSettle();
        FluentColors c = FluentTheme
            .Create(highContrast ? ThemeVariant.HighContrast : ThemeVariant.Light, Density.Standard, null, highContrast ? DarkContrast : null)
            .Colors;
        (NodeHandle button, NodeHandle frame, NodeHandle chevronBox, _) = HeaderParts(app, header);
        Rect f = app.Tree.GetRect(frame);
        Rect b = app.Tree.GetRect(chevronBox);
        var where = new Rect(f.X + b.X, f.Y + b.Y, b.Width, b.Height);

        List<ShapeCommand> rest = DrawButton(app, button);
        Rect text = Absolute(app, header.Node);
        app.Pointer.Move((int)text.X + 2, (int)text.Y + 2);
        _ = app.PumpAndSettle();
        List<ShapeCommand> hovered = DrawButton(app, button);

        if (highContrast)
        {
            ShapeCommand r = Assert.Single(rest);
            Assert.Equal(
                (where, c.ColorBrandBackground, new BorderWidths(2), c.ColorNeutralForegroundOnBrand),
                (Box(r), r.Fill, r.BorderWidths, r.BorderColor)
            );
            ShapeCommand h = Assert.Single(hovered);
            Assert.Equal((where, c.ColorTransparentBackground, c.ColorBrandBackgroundHover), (Box(h), h.Fill, h.BorderColor));
        }
        else
        {
            Assert.Empty(rest);
            ShapeCommand h = Assert.Single(hovered);
            Assert.Equal((where, c.ColorSubtleBackgroundHover, new CornerRadii(4), new BorderWidths(0)), (Box(h), h.Fill, h.Radii, h.BorderWidths));
        }
    }

    /// <summary>
    /// In high contrast the header is ButtonFace under ButtonText with a border of 2, Highlight while hovered or pressed, and the
    /// content is Window with a border of WindowText.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app in Windows' dark high-contrast theme of an open expander 400 wide.
    ///
    /// Steps:
    /// - Pump; read the header's button and the content's box.
    ///
    /// Expected:
    /// - The button colorBrandBackground (ButtonFace) under colorNeutralForegroundOnBrand (ButtonText), with a border of 2 in it,
    ///   still 48 high; its hovered and pressed looks text and border colorBrandBackgroundHover (Highlight); its disabled look
    ///   colorNeutralForegroundDisabled (GrayText).
    /// - The content colorNeutralBackground1 (Window) with a border of colorNeutralForeground1 (WindowText).
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Expander_HighContrast_TakesTheSystemColors()
    {
        Element header = default;
        Element body = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () => Column(Fluent.Expander(Signal.Create(true), header = Elements.Text("Title"), () => body = Elements.Text("Body")).Width(400)),
            Options(HighContrast)
        );
        _ = app.PumpAndSettle();
        FluentColors c = FluentTheme.Create(ThemeVariant.HighContrast, Density.Standard, null, DarkContrast).Colors;

        (NodeHandle button, _, _, _) = HeaderParts(app, header);
        NodeVisual visual = VisualOf(app, button);
        Assert.Equal(
            (c.ColorBrandBackground, c.ColorNeutralForegroundOnBrand, c.ColorNeutralForegroundOnBrand, 2f, 48f),
            (
                visual.Background!.Value,
                visual.Foreground!.Value,
                visual.BorderPaint!.Value,
                app.Tree.Nodes.GetRef(button).Layout.Border.Top,
                app.Tree.GetRect(button).Height
            )
        );
        var active = new PaintStyle { Foreground = c.ColorBrandBackgroundHover, BorderPaint = c.ColorBrandBackgroundHover };
        Assert.Equal(active, visual.States!.Hovered);
        Assert.Equal(active, visual.States.Pressed);
        Assert.Equal(c.ColorNeutralForegroundDisabled, visual.States.Disabled!.Value.Foreground);
        NodeVisual content = VisualOf(app, app.Tree.Nodes.GetRef(body.Node).Parent);
        Assert.Equal((c.ColorNeutralBackground1, c.ColorNeutralForeground1), (content.Background!.Value, content.BorderPaint!.Value));
    }

    /// <summary>
    /// The frames of an expander's opening and closing allocate nothing.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, of a closed expander 400 wide whose content is a text 100 high, opened and closed once and pumped.
    ///
    /// Steps:
    /// - Under <c>PerformanceAssert.DoesNotAllocate</c>, 100 runs: before each, unmeasured, open or close it and pump 16 ms; the run
    ///   pumps 16 ms, a frame of the motion.
    ///
    /// Expected:
    /// - 0 bytes in every window; each run presented a frame.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Expander_MotionFrames_AllocateNothing()
    {
        Signal<bool> open = Signal.Create(false);
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () => Column(Fluent.Expander(open, Elements.Text("Title"), () => Elements.Text("Body").Height(100)).Width(400)),
            Options(Light)
        );
        open.Set(true);
        _ = app.PumpAndSettle();
        open.Set(false);
        _ = app.PumpAndSettle();
        int presented = 0;

        int runs = PerformanceAssert.DoesNotAllocate(
            100,
            _ =>
            {
                open.Set(!open.Get());
                app.Pump(TimeSpan.FromMilliseconds(16));
                presented = app.PresentCount;
            },
            _ => app.Pump(TimeSpan.FromMilliseconds(16))
        );

        Assert.True(app.PresentCount > presented);
        Assert.True(runs >= 100);
        _ = app.PumpAndSettle();
    }

    /// <summary>
    /// An accordion's headers take react-accordion's least height, text, padding, and chevron for each size and position, and its
    /// contents lie 12 in from both sides; Compact changes none of them.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, in Standard or Compact, of an accordion 400 wide of the sections "a" (open) and "b", in a size and
    ///   with the chevron at the start or the end; each header a text, each content a text.
    ///
    /// Steps:
    /// - Pump; read both headers' buttons, frames, chevrons, and texts, and the open section's content.
    ///
    /// Expected:
    /// - Each button 44 high (32 when small), transparent under colorNeutralForeground1, corners 4, a focus-visible ring 2 of
    ///   colorStrokeFocus2.
    /// - The header's text 14 on 20 (small 12 on 20, large 16 on 22, extra-large 20 on 28).
    /// - At the start: the frame 10 in from the button's left and 12 from its right; the chevron's box first, 28 wide (20 and a
    ///   padding of 8); the chevron of "a" turned a quarter turn and that of "b" not. At the end: the frame 12 in and 10 from the
    ///   right; the chevron's box last, at the frame's end, 28 wide; the chevron of "a" turned back a quarter turn and that of "b"
    ///   a quarter turn.
    /// - The content of "a" 12 from the section's left and 24 narrower.
    /// </remarks>
    /// <param name="size">The headers' size.</param>
    /// <param name="position">Where the chevron lies.</param>
    /// <param name="density">The density.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(AccordionSize.Small, ExpandIconPosition.Start, Density.Standard)]
    [InlineData(AccordionSize.Medium, ExpandIconPosition.Start, Density.Standard)]
    [InlineData(AccordionSize.Large, ExpandIconPosition.End, Density.Standard)]
    [InlineData(AccordionSize.ExtraLarge, ExpandIconPosition.End, Density.Standard)]
    [InlineData(AccordionSize.Medium, ExpandIconPosition.End, Density.Compact)]
    public async Task Accordion_Headers_TakeTheTablesValues(AccordionSize size, ExpandIconPosition position, Density density)
    {
        FluentColors c = FluentTheme.Create(ThemeVariant.Light, density, null).Colors;
        var headers = new Dictionary<string, Element>();
        Element body = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
            {
                FluentTheme.RequestForWindow(Signal.Create(FluentTheme.Create(ThemeVariant.Light, density, null)));
                return Column(
                    Fluent
                        .Accordion(
                            Signal.Create<IReadOnlyList<string>>(Sections),
                            s => s,
                            Signal.Create<string?>("a"),
                            s => headers[s] = Elements.Text("Section " + s),
                            item => body = Elements.Text(() => "Body " + item.Get()),
                            size: size,
                            expandIconPosition: position
                        )
                        .Width(400)
                );
            },
            Options(Light)
        );
        _ = app.PumpAndSettle();

        bool end = position == ExpandIconPosition.End;
        (float font, float line) = size switch
        {
            AccordionSize.Small => (12f, 20f),
            AccordionSize.Large => (16f, 22f),
            AccordionSize.ExtraLarge => (20f, 28f),
            _ => (14f, 20f),
        };
        foreach ((string key, Element header) in headers)
        {
            NodeHandle holder = app.Tree.Nodes.GetRef(header.Node).Parent;
            NodeHandle frame = app.Tree.Nodes.GetRef(holder).Parent;
            NodeHandle button = app.Tree.Nodes.GetRef(frame).Parent;
            NodeHandle chevronBox = end ? app.Tree.Nodes.GetRef(frame).LastChild : First(app, frame);
            NodeVisual visual = VisualOf(app, button);
            Rect buttonRect = app.Tree.GetRect(button);
            Rect frameRect = app.Tree.GetRect(frame);
            Rect chevronRect = app.Tree.GetRect(chevronBox);

            Assert.Equal(size == AccordionSize.Small ? 32f : 44f, buttonRect.Height);
            Assert.Equal((c.ColorTransparentBackground, c.ColorNeutralForeground1), (visual.Background!.Value, visual.Foreground!.Value));
            Assert.Equal(new CornerRadii(4), visual.Radii);
            Assert.Equal(new PaintStyle { InnerRing = new InnerRing(c.ColorStrokeFocus2, 2) }, visual.States!.Focus!.FocusVisible);
            TextStyleKey style = app.Tree.Nodes.GetRef(header.Node).Text!.Style;
            Assert.Equal((font, line), (style.Size, style.LineHeight * style.Size), new NearComparer());
            Assert.Equal(end ? 12f : 10f, frameRect.X);
            Assert.Equal(end ? 10f : 12f, buttonRect.Width - frameRect.X - frameRect.Width);
            Assert.Equal(28f, chevronRect.Width);
            Assert.Equal(end ? frameRect.Width : 28f, chevronRect.X + chevronRect.Width);
            float closed = end ? MathF.PI / 2 : 0;
            float open = end ? -MathF.PI / 2 : MathF.PI / 2;
            Assert.Equal(key == "a" ? open : closed, Angle(app, First(app, chevronBox)), 3);
        }

        NodeHandle panel = app.Tree.Nodes.GetRef(body.Node).Parent;
        Assert.Equal((12f, 376f), (app.Tree.GetRect(panel).X, app.Tree.GetRect(panel).Width));
    }

    /// <summary>
    /// A section's chevron turns over 200 ms along CSS's ease-out and its height moves over 200 ms along curveEasyEaseMax; with
    /// less motion asked for, both move at once.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, of an accordion 400 wide of the closed sections "a" and "b", each content a text 100 high; the OS
    ///   asking for less motion or not.
    ///
    /// Steps:
    /// - Pump; open "a"; pump 0 ms, then 100 ms; read the chevron's turn and the factor of the content's height.
    ///
    /// Expected:
    /// - With motion: the turn a quarter turn times (0, 0, 0.58, 1) at a half, and the factor (0.8, 0, 0.2, 1) at a half.
    /// - With less motion: a quarter turn and a factor of 1.
    /// </remarks>
    /// <param name="reduceMotion">Whether the OS asks for less motion.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Accordion_Opening_TurnsAndMovesOver200Ms(bool reduceMotion)
    {
        Signal<string?> expanded = Signal.Create<string?>(null);
        var headers = new Dictionary<string, Element>();
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                Column(
                    Fluent
                        .Accordion(
                            Signal.Create<IReadOnlyList<string>>(Sections),
                            s => s,
                            expanded,
                            s => headers[s] = Elements.Text("Section " + s),
                            _ => Elements.Text("Body").Height(100)
                        )
                        .Width(400)
                ),
            Options(Light) with
            {
                ReduceMotion = reduceMotion,
            }
        );
        _ = app.PumpAndSettle();
        NodeHandle frame = app.Tree.Nodes.GetRef(app.Tree.Nodes.GetRef(headers["a"].Node).Parent).Parent;
        NodeHandle button = app.Tree.Nodes.GetRef(frame).Parent;
        NodeHandle chevron = First(app, First(app, frame));
        NodeHandle clip = app.Tree.Nodes.GetRef(button).NextSibling;

        expanded.Set("a");
        app.Pump(TimeSpan.Zero);
        app.Pump(TimeSpan.FromMilliseconds(100));

        float turn = reduceMotion ? 1 : Curve.CubicBezier(0, 0, 0.58f, 1).Transform(0.5f);
        float factor = reduceMotion ? 1 : Curve.CubicBezier(0.8f, 0, 0.2f, 1).Transform(0.5f);
        Assert.Equal(turn * MathF.PI / 2, Angle(app, chevron), 2);
        Assert.Equal(factor, app.Tree.Nodes.GetRef(clip).Layout.Style.HeightFactor, 2);
        _ = app.PumpAndSettle();
    }

    /// <summary>
    /// The open section of an accordion that does not collapse keeps its header's color, which the primitive disables, while the
    /// others keep the disabled color; the overloads for a key of a reference type and for a set take the same look.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, of three accordions 400 wide of the sections "a" (open) and "b": one that opens one section with a
    ///   key of a value type and is not collapsible, one with a key of a reference type, and one with a set of open keys.
    ///
    /// Steps:
    /// - Pump; read the headers' disabled looks and the chevrons' turns.
    ///
    /// Expected:
    /// - In the first, the open header has no disabled look and the other colorNeutralForegroundDisabled.
    /// - In each, the open section's chevron is turned a quarter turn and the other's not.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Accordion_NotCollapsibleAndOverloads_KeepTheLook()
    {
        FluentColors c = FluentTheme.Create(ThemeVariant.Light, Density.Standard, null).Colors;
        var byValue = new Dictionary<int, Element>();
        var byReference = new Dictionary<string, Element>();
        var bySet = new Dictionary<string, Element>();
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                Column(
                    Fluent.Accordion(
                        Signal.Create<IReadOnlyList<int>>([1, 2]),
                        i => i,
                        Signal.Create<int?>(1),
                        i => byValue[i] = Elements.Text("Section " + i),
                        _ => Elements.Text("Body"),
                        new AccordionOptions { Collapsible = false }
                    ),
                    Fluent.Accordion(
                        Signal.Create<IReadOnlyList<string>>(Sections),
                        s => s,
                        Signal.Create<string?>("a"),
                        s => byReference[s] = Elements.Text("Section " + s),
                        _ => Elements.Text("Body")
                    ),
                    Fluent.Accordion(
                        Signal.Create<IReadOnlyList<string>>(Sections),
                        s => s,
                        Signal.Create<IReadOnlySet<string>>(new HashSet<string> { "a" }),
                        s => bySet[s] = Elements.Text("Section " + s),
                        _ => Elements.Text("Body")
                    )
                ),
            Options(Light) with
            {
                Width = 400,
            }
        );
        _ = app.PumpAndSettle();

        NodeHandle Button(Element header) => app.Tree.Nodes.GetRef(app.Tree.Nodes.GetRef(app.Tree.Nodes.GetRef(header.Node).Parent).Parent).Parent;
        NodeHandle Chevron(Element header) => First(app, First(app, app.Tree.Nodes.GetRef(Button(header)).FirstChild));

        Assert.Null(VisualOf(app, Button(byValue[1])).States?.Disabled?.Foreground);
        Assert.Equal(c.ColorNeutralForegroundDisabled, VisualOf(app, Button(byValue[2])).States!.Disabled!.Value.Foreground);
        Assert.Equal(MathF.PI / 2, Angle(app, Chevron(byValue[1])), 3);
        Assert.Equal(0, Angle(app, Chevron(byValue[2])), 3);
        Assert.Equal(MathF.PI / 2, Angle(app, Chevron(byReference["a"])), 3);
        Assert.Equal(0, Angle(app, Chevron(byReference["b"])), 3);
        Assert.Equal(MathF.PI / 2, Angle(app, Chevron(bySet["a"])), 3);
        Assert.Equal(0, Angle(app, Chevron(bySet["b"])), 3);
    }

    /// <summary>
    /// The frames of an accordion's switch, one section closing as another opens, allocate nothing.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, of an accordion 400 wide of the sections "a" and "b", each content a text 100 high, each opened once
    ///   and pumped.
    ///
    /// Steps:
    /// - Under <c>PerformanceAssert.DoesNotAllocate</c>, 100 runs: before each, unmeasured, open the other section and pump 16 ms;
    ///   the run pumps 16 ms, a frame of both motions and both turns.
    ///
    /// Expected:
    /// - 0 bytes in every window; each run presented a frame.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Accordion_SwitchFrames_AllocateNothing()
    {
        Signal<string?> expanded = Signal.Create<string?>("b");
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                Column(
                    Fluent
                        .Accordion(
                            Signal.Create<IReadOnlyList<string>>(Sections),
                            s => s,
                            expanded,
                            s => Elements.Text(s),
                            _ => Elements.Text("Body").Height(100)
                        )
                        .Width(400)
                ),
            Options(Light)
        );
        _ = app.PumpAndSettle();
        expanded.Set("a");
        _ = app.PumpAndSettle();
        int presented = 0;

        int runs = PerformanceAssert.DoesNotAllocate(
            100,
            _ =>
            {
                expanded.Set(expanded.Get() == "a" ? "b" : "a");
                app.Pump(TimeSpan.FromMilliseconds(16));
                presented = app.PresentCount;
            },
            _ => app.Pump(TimeSpan.FromMilliseconds(16))
        );

        Assert.True(app.PresentCount > presented);
        Assert.True(runs >= 100);
        _ = app.PumpAndSettle();
    }

    /// <summary>
    /// A group box is the outline card's frame with its header in body1Strong at the top inside it, and Compact changes none of it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, in Standard or Compact, of a group box 300 wide whose header is the text "Options" and whose content
    ///   is the text "Body".
    ///
    /// Steps:
    /// - Pump; read the group box, the header's box and text, and the content.
    ///
    /// Expected:
    /// - The group box transparent under colorNeutralForeground1, a border of 1 in colorNeutralStroke1, corners 4; its disabled look
    ///   colorNeutralForegroundDisabled with a border of colorNeutralStrokeDisabled.
    /// - The header 12 from the group box's left and top (the border and a padding of 11); its text 14 on 20 of weight 600.
    /// - The content 12 below the header.
    /// </remarks>
    /// <param name="density">The density.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(Density.Standard)]
    [InlineData(Density.Compact)]
    public async Task GroupBox_TakesTheOutlineCardsValues(Density density)
    {
        FluentColors c = FluentTheme.Create(ThemeVariant.Light, density, null).Colors;
        Element header = default;
        Element body = default;
        Element group = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
            {
                FluentTheme.RequestForWindow(Signal.Create(FluentTheme.Create(ThemeVariant.Light, density, null)));
                return Column(group = Fluent.GroupBox(header = Elements.Text("Options"), body = Elements.Text("Body")).Width(300));
            },
            Options(Light)
        );
        _ = app.PumpAndSettle();

        NodeVisual visual = Visual(app, group);
        Assert.Equal(
            (c.ColorTransparentBackground, c.ColorNeutralForeground1, c.ColorNeutralStroke1, new CornerRadii(4), 1f),
            (
                visual.Background!.Value,
                visual.Foreground!.Value,
                visual.BorderPaint!.Value,
                visual.Radii,
                app.Tree.Nodes.GetRef(group.Node).Layout.Border.Left
            )
        );
        Assert.Equal(
            new PaintStyle { BorderPaint = c.ColorNeutralStrokeDisabled, Foreground = c.ColorNeutralForegroundDisabled },
            visual.States!.Disabled
        );
        NodeHandle title = app.Tree.Nodes.GetRef(header.Node).Parent;
        Rect titleRect = app.Tree.GetRect(title);
        Assert.Equal((12f, 12f), (titleRect.X, titleRect.Y));
        TextStyleKey style = app.Tree.Nodes.GetRef(header.Node).Text!.Style;
        Assert.Equal((14f, 20f, 600), (style.Size, style.LineHeight * style.Size, style.Font.Weight.Value));
        Rect content = app.Tree.GetRect(app.Tree.Nodes.GetRef(body.Node).Parent);
        Assert.Equal(titleRect.Y + titleRect.Height + 12, content.Y);
    }

    /// <summary>
    /// The expanders, the accordions, and the group box match their goldens in light, dark, and high contrast (WARP).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app of 760 x 600 with WARP: a closed expander, an open expander, and an open expander that opens up; a medium
    ///   accordion with the chevron at the start and its first section open; a large accordion with the chevron at the end and its
    ///   second section open; a group box of two checkboxes. The OS's appearance is light, dark, or Windows' black high-contrast
    ///   theme, with no accent color.
    ///
    /// Steps:
    /// - Pump; move the pointer over the closed expander's header; pump; compare the frame with the variant's golden.
    ///
    /// Expected:
    /// - The frame matches fluent-containers-light.png, fluent-containers-dark.png, or fluent-containers-high-contrast.png.
    /// </remarks>
    /// <param name="variant">The variant of the OS's appearance.</param>
    /// <param name="golden">The golden's file name.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(ThemeVariant.Light, "fluent-containers-light.png")]
    [InlineData(ThemeVariant.Dark, "fluent-containers-dark.png")]
    [InlineData(ThemeVariant.HighContrast, "fluent-containers-high-contrast.png")]
    public async Task Containers_EachVariant_MatchesItsGolden(ThemeVariant variant, string golden)
    {
        SystemAppearance os = variant switch
        {
            ThemeVariant.Light => Light,
            ThemeVariant.Dark => Dark,
            _ => new SystemAppearance(ColorScheme.Dark, true, null, Black),
        };
        Element hovered = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                Row(
                        Column(
                                Fluent.Expander(Signal.Create(false), hovered = Elements.Text("Closed expander"), () => Elements.Text("Hidden")),
                                Fluent.Expander(Signal.Create(true), Elements.Text("Open expander"), () =>
                                    Elements.Text("The content of the expander")
                                ),
                                Fluent.Expander(
                                    Signal.Create(true),
                                    Elements.Text("Opens up"),
                                    () => Elements.Text("Above the header"),
                                    new ExpanderOptions { Direction = ExpandDirection.Up }
                                )
                            )
                            .Width(340)
                            .Gap(16),
                        Column(
                                Fluent.Accordion(
                                    Signal.Create<IReadOnlyList<string>>(["First", "Second"]),
                                    s => s,
                                    Signal.Create<string?>("First"),
                                    s => Elements.Text(s + " section"),
                                    item => Elements.Text(() => "The content of " + item.Get())
                                ),
                                Fluent.Accordion(
                                    Signal.Create<IReadOnlyList<string>>(["Third", "Fourth"]),
                                    s => s,
                                    Signal.Create<string?>("Fourth"),
                                    s => Elements.Text(s + " section"),
                                    item => Elements.Text(() => "The content of " + item.Get()),
                                    size: AccordionSize.Large,
                                    expandIconPosition: ExpandIconPosition.End
                                ),
                                Fluent.GroupBox(
                                    Elements.Text("Options"),
                                    Column(
                                            Fluent.Checkbox(Elements.Text("Wrap lines"), Signal.Create(true)),
                                            Fluent.Checkbox(Elements.Text("Show spaces"), Signal.Create(false))
                                        )
                                        .Gap(4)
                                )
                            )
                            .Width(340)
                            .Gap(16)
                    )
                    .Padding(16)
                    .Gap(32)
                    .AlignItems(AlignItems.FlexStart),
            Options(os) with
            {
                Width = 760,
                Height = 600,
                Renderer = () => new WarpRenderer(),
            }
        );
        _ = app.PumpAndSettle();
        Rect text = Absolute(app, hovered.Node);
        app.Pointer.Move((int)text.X + 2, (int)text.Y + 2);
        _ = app.PumpAndSettle();

        await app.MatchesGoldenAsync(golden);
    }

    // A header's button, frame, chevron's button, and chevron, from the header's content: its box, the frame, and the button above.
    private static (NodeHandle Button, NodeHandle Frame, NodeHandle ChevronBox, NodeHandle Chevron) HeaderParts(HeadlessApp app, Element header)
    {
        NodeHandle holder = app.Tree.Nodes.GetRef(header.Node).Parent;
        NodeHandle frame = app.Tree.Nodes.GetRef(holder).Parent;
        NodeHandle button = app.Tree.Nodes.GetRef(frame).Parent;
        NodeHandle chevronBox = app.Tree.Nodes.GetRef(holder).NextSibling;
        return (button, frame, chevronBox, First(app, chevronBox));
    }

    // The angle a node's transform turns it by, in radians, above -π + 0.04 so that a half turn reads π; 0 with no transform.
    private static float Angle(HeadlessApp app, NodeHandle node)
    {
        if (VisualOf(app, node).Transform is not { } m)
        {
            return 0;
        }

        float angle = MathF.Atan2(m.M12, m.M11);
        return angle < -3.1f ? angle + (2 * MathF.PI) : angle;
    }

    // What a header's draw function draws, in the button's own box.
    private static List<ShapeCommand> DrawButton(HeadlessApp app, NodeHandle button)
    {
        Rect box = app.Tree.GetRect(button);
        var list = new DisplayList();
        list.Reset(1);
        VisualOf(app, button).Draw!(new DrawingContext(list, button), new Rect(0, 0, box.Width, box.Height));
        var drawn = new List<ShapeCommand>();
        DisplayListReader reader = list.GetReader();
        while (reader.TryNext(out CommandTag tag))
        {
            if (tag != CommandTag.Shape)
            {
                throw new InvalidOperationException($"The test reads no {tag}.");
            }

            drawn.Add(reader.ReadShape());
        }

        return drawn;
    }

    // A node's border widths: left, top, right, and bottom.
    private static (float Left, float Top, float Right, float Bottom) Widths(HeadlessApp app, NodeHandle node)
    {
        var border = app.Tree.Nodes.GetRef(node).Layout.Border;
        return (border.Left, border.Top, border.Right, border.Bottom);
    }

    private static Rect Box(ShapeCommand shape) => new(shape.X, shape.Y, shape.Width, shape.Height);

    private static NodeHandle First(HeadlessApp app, NodeHandle node) => app.Tree.Nodes.GetRef(node).FirstChild;

    private static NodeVisual VisualOf(HeadlessApp app, NodeHandle node) => app.Tree.Nodes.GetRef(node).Visual!;

    // A node's rectangle in the window: its rectangle moved by each ancestor's.
    private static Rect Absolute(HeadlessApp app, NodeHandle node)
    {
        Rect rect = app.Tree.GetRect(node);
        for (NodeHandle up = app.Tree.Nodes.GetRef(node).Parent; !up.IsNone; up = app.Tree.Nodes.GetRef(up).Parent)
        {
            Rect at = app.Tree.GetRect(up);
            rect = new Rect(rect.X + at.X, rect.Y + at.Y, rect.Width, rect.Height);
        }

        return rect;
    }

    // Compares the pairs of a text's size and line height within a hundredth.
    private sealed class NearComparer : IEqualityComparer<(float, float)>
    {
        public bool Equals((float, float) x, (float, float) y) => MathF.Abs(x.Item1 - y.Item1) < 0.01f && MathF.Abs(x.Item2 - y.Item2) < 0.01f;

        public int GetHashCode((float, float) obj) => 0;
    }
}
