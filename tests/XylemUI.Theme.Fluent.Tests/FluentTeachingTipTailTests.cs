using System.Numerics;
using XylemUI.Primitives;
using XylemUI.Testing.D3D11;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Theme.Fluent.Tests.FluentHeadless;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.Theme.Fluent.Tests;

// The Fluent teaching tip's tail (row B6, design §13.1, "状態と知らせの組", "テーマ"): Fluent v9's popover arrow at microsoft/fluentui
// 1f59fc2 (react-popover's usePopoverSurfaceStyles.styles.ts and usePopover.ts, react-positioning's createArrowStyles.ts), drawn
// from the side the tip was placed on (design §7.3, "置かれた辺").
public sealed class FluentTeachingTipTailTests
{
    // The tail's square: 8 × √2 on an edge, for an arrow 8 high.
    private const float Edge = 1.414f * 8;

    // The least distance of the tail's center from the ends of its side: the arrow's padding of 8 and half the square.
    private const float Least = 8 + (Edge / 2);

    private static readonly FluentTheme LightTheme = FluentTheme.Create(ThemeVariant.Light, Density.Standard, null);

    /// <summary>
    /// A teaching tip placed on one side of its target draws its tail on the side that faces the target, at the target's center: the
    /// outer half of a square of 8 × √2 turned by 45° with its center on the inner edge of the border of the side, in
    /// colorNeutralBackground1 with a border of 1 of colorTransparentStroke and the corner borderRadiusSmall at its tip, over the
    /// surface; under the surface, the shadows of shadow16 under it, falling as the surface's do. The tip is 8 further from the target
    /// than its placement says.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, of 1,000 × 400 with a box of 100 × 30 at its center that has an open Fluent teaching tip of the text
    ///   "Tip", placed at the middle of one side of the box, growing away from it.
    ///
    /// Steps:
    /// - Settle; find the node around the tip's surface with a draw function and the box over the surface; read the tip's box and the
    ///   box's in the window; draw each on a display list.
    ///
    /// Expected:
    /// - The tip is 8 from the box on the placement's axis.
    /// - The box over the surface draws a clip to the side of the point away from the surface, where the point is on the inner edge
    ///   of the border of the side that faces the box, at the box's center; in it a transform of a turn of 45° (above it, 225°; to its
    ///   left, 135°; to its right, 315°) about the point; then the square about that point in colorNeutralBackground1 with the first
    ///   corner 2 and a border of 1 in colorTransparentStroke; then the ends of the two.
    /// - The node around the surface draws a clip with the same edge at the point, reaching past the key shadow's offset and three
    ///   standard deviations of its blur from the square on the other sides; the same transform; then the square's two shadows:
    ///   shadow16's ambient and key, their offsets turned back by the turn.
    /// </remarks>
    /// <param name="anchor">The middle of the side of the box the tip is placed at, which it grows toward.</param>
    /// <param name="side">The side of the tip that faces the box.</param>
    /// <param name="degrees">The turn of the tail.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(PopupAnchor.Bottom, PopupSide.Top, 45f)]
    [InlineData(PopupAnchor.Top, PopupSide.Bottom, 225f)]
    [InlineData(PopupAnchor.Right, PopupSide.Left, 315f)]
    [InlineData(PopupAnchor.Left, PopupSide.Right, 135f)]
    public async Task Tail_PointsAtTheTarget_FromTheSideItWasPlacedOn(PopupAnchor anchor, PopupSide side, float degrees)
    {
        Signal<bool> open = Signal.Create(true);
        Element target = default;
        Element content = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                Centered(
                    target = Fluent.TeachingTip(
                        Box().Width(100).Height(30),
                        open,
                        () => content = Elements.Text("Tip"),
                        new() { Placement = new PopupPlacement(anchor, anchor) }
                    )
                ),
            Options(Light) with
            {
                Width = 1_000,
                Height = 400,
            }
        );
        _ = app.PumpAndSettle();

        Rect box = WindowRect(app, target.Node);
        NodeHandle tip = Tip(app, content.Node);
        Rect at = WindowRect(app, tip);
        float gap = side switch
        {
            PopupSide.Top => at.Y - (box.Y + box.Height),
            PopupSide.Bottom => box.Y - (at.Y + at.Height),
            PopupSide.Left => at.X - (box.X + box.Width),
            _ => box.X - (at.X + at.Width),
        };
        Vector2 point = side switch
        {
            PopupSide.Top => new(box.X + 50 - at.X, 1),
            PopupSide.Bottom => new(box.X + 50 - at.X, at.Height - 1),
            PopupSide.Left => new(1, box.Y + 15 - at.Y),
            _ => new(at.Width - 1, box.Y + 15 - at.Y),
        };
        Assert.Equal(8, gap, 0.01f);
        (Matrix3x2 transform, ShapeCommand shape) = Tail(app, tip);
        Matrix3x2 expected = Matrix3x2.CreateRotation(degrees * MathF.PI / 180) * Matrix3x2.CreateTranslation(point);
        Assert.Equal(expected.M11, transform.M11, 0.001f);
        Assert.Equal(expected.M12, transform.M12, 0.001f);
        Assert.Equal(expected.M21, transform.M21, 0.001f);
        Assert.Equal(expected.M22, transform.M22, 0.001f);
        Assert.Equal(expected.M31, transform.M31, 0.01f);
        Assert.Equal(expected.M32, transform.M32, 0.01f);
        AssertSquare(shape);
        Vector4 clip = Clip(app, tip);
        Assert.Equal(
            side switch
            {
                PopupSide.Top => point.Y,
                PopupSide.Bottom => point.Y,
                PopupSide.Left => point.X,
                _ => point.X,
            },
            side switch
            {
                PopupSide.Top => clip.W,
                PopupSide.Bottom => clip.Y,
                PopupSide.Left => clip.Z,
                _ => clip.X,
            },
            0.01f
        );
        Matrix3x2 back = Matrix3x2.CreateRotation(-degrees * MathF.PI / 180);
        FluentShadow shadow16 = LightTheme.Shadows.Shadow16;
        (Vector4 cut, ShadowCommand ambient, ShadowCommand key) = Shadows(app, tip);
        Assert.Equal(
            side switch
            {
                PopupSide.Top => clip.W,
                PopupSide.Bottom => clip.Y,
                PopupSide.Left => clip.Z,
                _ => clip.X,
            },
            side switch
            {
                PopupSide.Top => cut.W,
                PopupSide.Bottom => cut.Y,
                PopupSide.Left => cut.Z,
                _ => cut.X,
            },
            0.01f
        );
        float reach = Edge + 8 + (1.5f * 16);
        bool across = side is PopupSide.Top or PopupSide.Bottom;
        (float from, float to, float middle) = across ? (cut.X, cut.Z, point.X) : (cut.Y, cut.W, point.Y);
        float outward = side switch
        {
            PopupSide.Top => point.Y - cut.Y,
            PopupSide.Bottom => cut.W - point.Y,
            PopupSide.Left => point.X - cut.X,
            _ => cut.Z - point.X,
        };
        Assert.True(from <= middle - reach && to >= middle + reach && outward >= reach, $"The shadow's clip {cut} stops within {reach}.");
        Assert.Equal((shadow16.Ambient.Color, shadow16.Key.Color), (ambient.Color, key.Color));
        Assert.Equal(Vector2.Transform(shadow16.Key.Offset, back).X, key.Offset.X, 0.01f);
        Assert.Equal(Vector2.Transform(shadow16.Key.Offset, back).Y, key.Offset.Y, 0.01f);
        Assert.Equal((shadow16.Ambient.BlurRadius / 2, shadow16.Key.BlurRadius / 2), (ambient.Sigma, key.Sigma));
        Assert.Equal(
            (
                LightTheme.Colors.ColorNeutralBackground1,
                new CornerRadii(2, 0, 0, 0),
                new BorderWidths(1, 1, 1, 1),
                LightTheme.Colors.ColorTransparentStroke
            ),
            (shape.Fill, shape.Radii, shape.BorderWidths, shape.BorderColor)
        );
        open.Set(false);
        _ = app.PumpAndSettle();
    }

    /// <summary>
    /// The tail's center stays 8 plus half its square from the ends of its side: a target narrower than that, at the start of the
    /// tip, has the tail as near its center as that allows.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, of 1,000 × 400 with a box of 10 × 10 at its center that has an open Fluent teaching tip of the text
    ///   "Tip", placed below it from its left edge (the default).
    ///
    /// Steps:
    /// - Settle; draw the tip's node with a draw function on a display list.
    ///
    /// Expected:
    /// - The tail's transform is about the point 8 + 4√2 from the tip's left edge on the inner edge of its top border, not 5.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Tail_NearTheEndOfItsSide_KeepsItsPadding()
    {
        Signal<bool> open = Signal.Create(true);
        Element content = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () => Centered(Fluent.TeachingTip(Box().Width(10).Height(10), open, () => content = Elements.Text("Tip"))),
            Options(Light) with
            {
                Width = 1_000,
                Height = 400,
            }
        );
        _ = app.PumpAndSettle();

        (Matrix3x2 transform, _) = Tail(app, Tip(app, content.Node));
        Assert.Equal((Least, 1f), (transform.M31, transform.M32));
        open.Set(false);
        _ = app.PumpAndSettle();
    }

    /// <summary>
    /// The tail's center stays 8 plus half its square from the far end of its side as well: a narrow target at the end of the tip has
    /// the tail as near its center as that allows.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, of 1,000 × 400 with a box of 10 × 10 at its center that has an open Fluent teaching tip of the text
    ///   "Tip", placed below it from its right edge, growing to the left.
    ///
    /// Steps:
    /// - Settle; read the tip's width; draw the box over its surface on a display list.
    ///
    /// Expected:
    /// - The tail's transform is about the point 8 + 4√2 from the tip's right edge, not 5.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Tail_NearTheFarEndOfItsSide_KeepsItsPadding()
    {
        Signal<bool> open = Signal.Create(true);
        Element content = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                Centered(
                    Fluent.TeachingTip(
                        Box().Width(10).Height(10),
                        open,
                        () => content = Elements.Text("Tip"),
                        new() { Placement = new PopupPlacement(PopupAnchor.BottomRight, PopupAnchor.BottomLeft) }
                    )
                ),
            Options(Light) with
            {
                Width = 1_000,
                Height = 400,
            }
        );
        _ = app.PumpAndSettle();

        NodeHandle tip = Tip(app, content.Node);
        (Matrix3x2 transform, _) = Tail(app, tip);
        Assert.Equal(app.Tree.GetRect(tip).Width - Least, transform.M31, 0.01f);
        open.Set(false);
        _ = app.PumpAndSettle();
    }

    /// <summary>
    /// A teaching tip that does not fit below its target flips above it, and its tail follows: from its bottom side, turned by 225°,
    /// 8 above the target.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, of 1,000 × 400 with a box of 100 × 30 at the bottom of the window that has an open Fluent teaching tip
    ///   of the text "Tip", placed below the middle of the box.
    ///
    /// Steps:
    /// - Settle; read the tip's box and the box's in the window; draw the box over the tip's surface on a display list.
    ///
    /// Expected:
    /// - The tip's bottom is 8 above the box; the tail's transform is a turn of 225° about the box's center on the inner edge of the
    ///   tip's bottom border.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Tail_OfAFlippedTip_PointsFromItsOtherSide()
    {
        Signal<bool> open = Signal.Create(true);
        Element target = default;
        Element content = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                Column(
                        target = Fluent.TeachingTip(
                            Box().Width(100).Height(30),
                            open,
                            () => content = Elements.Text("Tip"),
                            new() { Placement = new PopupPlacement(PopupAnchor.Bottom, PopupAnchor.Bottom) }
                        )
                    )
                    .Width(1_000)
                    .Height(400)
                    .JustifyContent(JustifyContent.FlexEnd)
                    .AlignItems(AlignItems.Center),
            Options(Light) with
            {
                Width = 1_000,
                Height = 400,
            }
        );
        _ = app.PumpAndSettle();

        Rect box = WindowRect(app, target.Node);
        NodeHandle tip = Tip(app, content.Node);
        Rect at = WindowRect(app, tip);
        (Matrix3x2 transform, _) = Tail(app, tip);
        Matrix3x2 expected = Matrix3x2.CreateRotation(225 * MathF.PI / 180) * Matrix3x2.CreateTranslation(box.X + 50 - at.X, at.Height - 1);
        Assert.Equal(8, box.Y - (at.Y + at.Height), 0.01f);
        Assert.Equal(expected.M11, transform.M11, 0.001f);
        Assert.Equal(expected.M12, transform.M12, 0.001f);
        Assert.Equal(expected.M31, transform.M31, 0.01f);
        Assert.Equal(expected.M32, transform.M32, 0.01f);
        open.Set(false);
        _ = app.PumpAndSettle();
    }

    /// <summary>
    /// The tail takes the colors of the theme the window switches to while the tip is open.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, of 1,000 × 400 that asks for a theme from a signal, with a box of 100 × 30 at its center that has an
    ///   open Fluent teaching tip of the text "Tip", placed below it.
    ///
    /// Steps:
    /// - Settle; set the dark theme and settle; draw the box over the tip's surface on a display list.
    ///
    /// Expected:
    /// - The square is in the dark theme's colorNeutralBackground1 with a border in its colorTransparentStroke.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Tail_AfterAThemeSwitch_TakesTheNewColors()
    {
        FluentTheme dark = FluentTheme.Create(ThemeVariant.Dark, Density.Standard, null);
        Signal<FluentTheme> window = Signal.Create(LightTheme);
        Signal<bool> open = Signal.Create(true);
        Element content = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
            {
                FluentTheme.RequestForWindow(window);
                return Centered(Fluent.TeachingTip(Box().Width(100).Height(30), open, () => content = Elements.Text("Tip")));
            },
            Options(Light) with
            {
                Width = 1_000,
                Height = 400,
            }
        );
        _ = app.PumpAndSettle();
        window.Set(dark);
        _ = app.PumpAndSettle();

        (_, ShapeCommand shape) = Tail(app, Tip(app, content.Node));
        Assert.Equal((dark.Colors.ColorNeutralBackground1, dark.Colors.ColorTransparentStroke), (shape.Fill, shape.BorderColor));
        open.Set(false);
        _ = app.PumpAndSettle();
    }

    /// <summary>
    /// A teaching tip with no one side toward its target has no tail and no added distance: a tip placed from a corner of the
    /// target out past that corner, and a tip with no target.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, of 1,000 × 400 with a box of 100 × 30 at its center that has an open Fluent teaching tip placed at its
    ///   bottom-right corner, growing down and to the right, and an open Fluent teaching tip with no target.
    ///
    /// Steps:
    /// - Settle; find each tip's node around its surface with a draw function; read the first's box in the window; draw it and the
    ///   box over its surface on a display list.
    ///
    /// Expected:
    /// - The first tip's top-left corner is the box's bottom-right corner.
    /// - Neither tip draws anything there.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Tail_WithNoSideTowardTheTarget_IsNotDrawn()
    {
        Signal<bool> open = Signal.Create(true);
        Element target = default;
        Element corner = default;
        Element alone = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                Centered(
                    target = Fluent.TeachingTip(
                        Box().Width(100).Height(30),
                        open,
                        () => corner = Elements.Text("Corner"),
                        new() { Placement = new PopupPlacement(PopupAnchor.BottomRight, PopupAnchor.BottomRight) }
                    ),
                    Fluent.TeachingTip(open, () => alone = Elements.Text("Alone"))
                ),
            Options(Light) with
            {
                Width = 1_000,
                Height = 400,
            }
        );
        _ = app.PumpAndSettle();

        Rect box = WindowRect(app, target.Node);
        NodeHandle cornerTip = Tip(app, corner.Node);
        Assert.Equal((box.X + box.Width, box.Y + box.Height), (WindowRect(app, cornerTip).X, WindowRect(app, cornerTip).Y));
        Assert.False(DrawsAnything(app, cornerTip));
        Assert.False(DrawsAnything(app, Tip(app, alone.Node)));
        open.Set(false);
        _ = app.PumpAndSettle();
    }

    /// <summary>
    /// A press on the tail is a press on the tip: with light dismiss on, it does not close the tip (the owner's decision 3 of PR
    /// #1549).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, of 1,000 × 400 with a box of 100 × 30 at its center that has an open Fluent teaching tip of the text
    ///   "Tip" with light dismiss on, placed below the middle of the box.
    ///
    /// Steps:
    /// - Settle; click 4 above the tip's top edge at the box's center, in the tail, and settle; then click 4 above it at the box's
    ///   left edge, outside the tail, and settle.
    ///
    /// Expected:
    /// - After the first click the tip is open; after the second it is closed.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Tail_Pressed_WithLightDismiss_KeepsTheTipOpen()
    {
        Signal<bool> open = Signal.Create(true);
        Element target = default;
        Element content = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                Centered(
                    target = Fluent.TeachingTip(
                        Box().Width(100).Height(30),
                        open,
                        () => content = Elements.Text("Tip"),
                        new() { Placement = new PopupPlacement(PopupAnchor.Bottom, PopupAnchor.Bottom), IsLightDismissEnabled = true }
                    )
                ),
            Options(Light) with
            {
                Width = 1_000,
                Height = 400,
            }
        );
        _ = app.PumpAndSettle();

        Rect box = WindowRect(app, target.Node);
        int y = (int)WindowRect(app, Tip(app, content.Node)).Y - 4;
        app.Pointer.Click((int)(box.X + 50), y);
        _ = app.PumpAndSettle();
        Assert.True(open.Peek());
        app.Pointer.Click((int)box.X, y);
        _ = app.PumpAndSettle();
        Assert.False(open.Peek());
    }

    /// <summary>
    /// A press on the tail does not reach what is under it (the owner's decision 3 of PR #1549).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, of 1,000 × 400 with, at its center, a box of 100 × 30 above a button of 300 × 40 that counts its
    ///   clicks; the box has an open Fluent teaching tip of the text "Tip", placed below the middle of the box, over the button.
    ///
    /// Steps:
    /// - Settle; click 4 above the tip's top edge at the box's center, in the tail over the button, and settle; then click 4 above
    ///   it at the box's left edge, on the button outside the tail, and settle.
    ///
    /// Expected:
    /// - The first click does not reach the button; the second does, once.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Tail_Pressed_DoesNotReachWhatIsUnderIt()
    {
        Signal<bool> open = Signal.Create(true);
        Element target = default;
        Element content = default;
        int clicks = 0;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                Centered(
                    target = Fluent.TeachingTip(
                        Box().Width(100).Height(30),
                        open,
                        () => content = Elements.Text("Tip"),
                        new() { Placement = new PopupPlacement(PopupAnchor.Bottom, PopupAnchor.Bottom) }
                    ),
                    Fluent.Button(Elements.Text("Under"), () => clicks++).Width(300).Height(40)
                ),
            Options(Light) with
            {
                Width = 1_000,
                Height = 400,
            }
        );
        _ = app.PumpAndSettle();

        Rect box = WindowRect(app, target.Node);
        int y = (int)WindowRect(app, Tip(app, content.Node)).Y - 4;
        app.Pointer.Click((int)(box.X + 50), y);
        _ = app.PumpAndSettle();
        Assert.Equal(0, clicks);
        app.Pointer.Click((int)box.X, y);
        _ = app.PumpAndSettle();
        Assert.Equal(1, clicks);
        open.Set(false);
        _ = app.PumpAndSettle();
    }

    /// <summary>
    /// The teaching tip with its tail on each of the four sides, and the one with no target and no tail, match their goldens.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, of 800 × 400 with WARP that asks for less motion: a button "Save" at its center with an open Fluent
    ///   teaching tip of a title and a text, placed at the middle of one of its sides; or an open Fluent teaching tip of the same
    ///   content with no target.
    ///
    /// Steps:
    /// - Settle; compare the frame with the golden; close the tip and settle.
    ///
    /// Expected:
    /// - The frame matches the golden of its name.
    /// </remarks>
    /// <param name="anchor">The middle of the side of the button the tip is placed at; <see cref="PopupAnchor.Center"/> for the tip
    /// with no target.</param>
    /// <param name="golden">The golden's file name.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(PopupAnchor.Top, "fluent-teaching-tip-tail-top.png")]
    [InlineData(PopupAnchor.Bottom, "fluent-teaching-tip-tail-bottom.png")]
    [InlineData(PopupAnchor.Left, "fluent-teaching-tip-tail-left.png")]
    [InlineData(PopupAnchor.Right, "fluent-teaching-tip-tail-right.png")]
    [InlineData(PopupAnchor.Center, "fluent-teaching-tip-tail-none.png")]
    public async Task Tail_MatchesItsGolden(PopupAnchor anchor, string golden)
    {
        Signal<bool> open = Signal.Create(true);
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
            {
                Element save = Fluent.Button(Elements.Text("Save"), static () => { });
                return anchor == PopupAnchor.Center
                    ? Centered(800, save, Fluent.TeachingTip(open, Content))
                    : Centered(800, Fluent.TeachingTip(save, open, Content, new() { Placement = new PopupPlacement(anchor, anchor) }));
            },
            Options(Light) with
            {
                Width = 800,
                Height = 400,
                ReduceMotion = true,
                Renderer = () => new WarpRenderer(),
            }
        );
        _ = app.PumpAndSettle();

        await app.MatchesGoldenAsync(golden);
        open.Set(false);
        _ = app.PumpAndSettle();

        static Element Content() => Column(Primitive.DialogTitle(Elements.Text("Try saving")), Elements.Text("Your work stays on the disk."));
    }

    /// <summary>
    /// Drawing the tail allocates nothing: the two draw functions read the side and the position and write the shadows under the
    /// surface and the fill over it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, of 1,000 × 400 with a box of 100 × 30 at its center that has an open Fluent teaching tip of the text
    ///   "Tip", placed below it; a display list.
    ///
    /// Steps:
    /// - Settle; find the node around the tip's surface with a draw function and the box over the surface. Under
    ///   <c>PerformanceAssert.DoesNotAllocate</c>, 1,000 runs: reset the list and call the two draw functions on it.
    ///
    /// Expected:
    /// - The runs allocate nothing, and the list holds a clip, a transform, the two shadows, their ends, then a clip, a transform, the
    ///   shape, and their ends.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Tail_Drawing_AllocatesNothing()
    {
        Signal<bool> open = Signal.Create(true);
        Element content = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () => Centered(Fluent.TeachingTip(Box().Width(100).Height(30), open, () => content = Elements.Text("Tip"))),
            Options(Light) with
            {
                Width = 1_000,
                Height = 400,
            }
        );
        _ = app.PumpAndSettle();

        NodeHandle tip = Tip(app, content.Node);
        NodeHandle front = app.Tree.Nodes.GetRef(tip).LastChild;
        DrawFunc shadow = app.Tree.Nodes.GetRef(tip).Visual!.Draw!;
        DrawFunc fill = app.Tree.Nodes.GetRef(front).Visual!.Draw!;
        Rect box = app.Tree.GetRect(tip);
        var bounds = new Rect(0, 0, box.Width, box.Height);
        var list = new DisplayList();
        _ = PerformanceAssert.DoesNotAllocate(1_000, _ =>
        {
            list.Reset(1);
            shadow(new DrawingContext(list, tip), bounds);
            fill(new DrawingContext(list, front), bounds);
        });
        DisplayListReader reader = list.GetReader();
        var tags = new List<CommandTag>();
        while (Next(ref reader) is { } tag)
        {
            tags.Add(tag);
        }

        Assert.Equal(
            [
                CommandTag.PushState,
                CommandTag.PushState,
                CommandTag.Shadow,
                CommandTag.Shadow,
                CommandTag.Pop,
                CommandTag.Pop,
                CommandTag.PushState,
                CommandTag.PushState,
                CommandTag.Shape,
                CommandTag.Pop,
                CommandTag.Pop,
            ],
            tags
        );
        open.Set(false);
        _ = app.PumpAndSettle();

        static CommandTag? Next(ref DisplayListReader reader)
        {
            if (!reader.TryNext(out CommandTag tag))
            {
                return null;
            }

            switch (tag)
            {
                case CommandTag.PushState:
                    _ = reader.ReadState(out _);
                    break;
                case CommandTag.Shape:
                    _ = reader.ReadShape();
                    break;
                case CommandTag.Shadow:
                    _ = reader.ReadShadow();
                    break;
                default:
                    reader.ReadPop();
                    break;
            }

            return tag;
        }
    }

    // The children in a column as large as the window of the tests but the goldens (1,000 × 400), at its center.
    private static Element Centered(params Element[] children) => Centered(1_000, children);

    private static Element Centered(float width, params Element[] children) =>
        Column(children).Width(width).Height(400).JustifyContent(JustifyContent.Center).AlignItems(AlignItems.Center);

    // The checks that the shape is the tail's square about its center, within the pixel its edges are put on.
    private static void AssertSquare(ShapeCommand shape)
    {
        Assert.Equal(-Edge / 2, shape.X, 1f);
        Assert.Equal(-Edge / 2, shape.Y, 1f);
        Assert.Equal(Edge, shape.Width, 1f);
        Assert.Equal(Edge, shape.Height, 1f);
    }

    // The node around the tip's surface, with the draw function of the tail's shadows, up from a node of its content.
    private static NodeHandle Tip(HeadlessApp app, NodeHandle node)
    {
        while (app.Tree.Nodes.GetRef(node).Visual?.Draw is null)
        {
            node = app.Tree.Nodes.GetRef(node).Parent;
        }

        return node;
    }

    // The transform and the shape the box over a tip's surface draws in its own box: a clip, a transform, a shape, and their ends.
    private static (Matrix3x2 Transform, ShapeCommand Shape) Tail(HeadlessApp app, NodeHandle tip)
    {
        DisplayListReader reader = Drawn(app, app.Tree.Nodes.GetRef(tip).LastChild).GetReader();
        Assert.True(reader.TryNext(out CommandTag tag));
        Assert.Equal(CommandTag.PushState, tag);
        _ = reader.ReadState(out _);
        Assert.True(reader.TryNext(out tag));
        Assert.Equal(CommandTag.PushState, tag);
        Matrix3x2 transform = reader.ReadState(out _).Transform;
        Assert.True(reader.TryNext(out tag));
        Assert.Equal(CommandTag.Shape, tag);
        ShapeCommand shape = reader.ReadShape();
        for (int i = 0; i < 2; i++)
        {
            Assert.True(reader.TryNext(out tag));
            Assert.Equal(CommandTag.Pop, tag);
            reader.ReadPop();
        }

        Assert.False(reader.TryNext(out _));
        return (transform, shape);
    }

    // The clip the box over a tip's surface draws its tail in: its left, top, right, and bottom edges.
    private static Vector4 Clip(HeadlessApp app, NodeHandle tip)
    {
        DisplayListReader reader = Drawn(app, app.Tree.Nodes.GetRef(tip).LastChild).GetReader();
        Assert.True(reader.TryNext(out CommandTag tag));
        Assert.Equal(CommandTag.PushState, tag);
        return reader.ReadState(out _).ClipRect;
    }

    // The clip and the two shadows the node around a tip's surface draws: a clip, a transform, the ambient and the key shadow, and
    // their ends.
    private static (Vector4 Clip, ShadowCommand Ambient, ShadowCommand Key) Shadows(HeadlessApp app, NodeHandle tip)
    {
        DisplayListReader reader = Drawn(app, tip).GetReader();
        Assert.True(reader.TryNext(out CommandTag push));
        Assert.Equal(CommandTag.PushState, push);
        Vector4 clip = reader.ReadState(out _).ClipRect;
        Assert.True(reader.TryNext(out push));
        Assert.Equal(CommandTag.PushState, push);
        _ = reader.ReadState(out _);

        Assert.True(reader.TryNext(out CommandTag first));
        Assert.Equal(CommandTag.Shadow, first);
        ShadowCommand ambient = reader.ReadShadow();
        Assert.True(reader.TryNext(out CommandTag second));
        Assert.Equal(CommandTag.Shadow, second);
        return (clip, ambient, reader.ReadShadow());
    }

    // Whether a tip draws anything around or over its surface.
    private static bool DrawsAnything(HeadlessApp app, NodeHandle tip) =>
        Drawn(app, tip).GetReader().TryNext(out _) || Drawn(app, app.Tree.Nodes.GetRef(tip).LastChild).GetReader().TryNext(out _);

    private static DisplayList Drawn(HeadlessApp app, NodeHandle node)
    {
        Rect box = app.Tree.GetRect(node);
        var list = new DisplayList();
        list.Reset(1);
        app.Tree.Nodes.GetRef(node).Visual!.Draw!(new DrawingContext(list, node), new Rect(0, 0, box.Width, box.Height));
        return list;
    }

    private static Rect WindowRect(HeadlessApp app, NodeHandle node)
    {
        Rect rect = app.Tree.GetRect(node);
        float x = rect.X;
        float y = rect.Y;
        for (NodeHandle at = app.Tree.Nodes.GetRef(node).Parent; !at.IsNone; at = app.Tree.Nodes.GetRef(at).Parent)
        {
            x += app.Tree.GetRect(at).X;
            y += app.Tree.GetRect(at).Y;
        }

        return new Rect(x, y, rect.Width, rect.Height);
    }
}
