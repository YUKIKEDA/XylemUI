using System.Numerics;
using XylemUI.Primitives;
using XylemUI.Testing.D3D11;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Theme.Fluent.Tests.FluentHeadless;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.Theme.Fluent.Tests;

// The Fluent flyout, popconfirm, and hover card (row B7, design §13.1, "The dialog and flyout group", "Theme"): Fluent v9's
// react-popover values.
public sealed class FluentFlyoutTests
{
    private static readonly TimeSpan Ms = TimeSpan.FromMilliseconds(1);

    /// <summary>
    /// A Fluent flyout takes Fluent v9's popover values in light and in high contrast: the surface's colors, border, corners, and
    /// two shadows, and its padding of 16.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light or high contrast, with a 100 × 30 anchor whose closed Fluent flyout holds a box of 80 × 40.
    ///
    /// Steps:
    /// - Open it; settle; read the box's ancestors: the surface and the box around it.
    ///
    /// Expected:
    /// - The surface: colorNeutralBackground1, colorNeutralForeground1, a border of colorTransparentStroke, corners
    ///   borderRadiusMedium, shadow16's key shadow, and the box 17 in from its left and top (16 and the border's 1), 114 × 74. The
    ///   box around it: corners borderRadiusMedium and shadow16's ambient shadow.
    /// </remarks>
    /// <param name="variant">The OS's appearance.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(ThemeVariant.Light)]
    [InlineData(ThemeVariant.HighContrast)]
    public async Task Flyout_TakesFluentsValues(ThemeVariant variant)
    {
        var open = Signal.Create(false);
        Element content = default;
        IReadOnlySignal<FluentTheme>? theme = null;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
            {
                theme = FluentTheme.UseForControl();
                return Box().Width(100).Height(30).Flyout(open, () => content = Box().Width(80).Height(40));
            },
            Options(variant == ThemeVariant.Light ? Light : HighContrast)
        );
        open.Set(true);
        _ = app.PumpAndSettle();
        NodeHandle surface = Parent(app, content.Node);
        NodeHandle wrap = Parent(app, surface);
        NodeVisual s = VisualOf(app, surface);
        Rect r = app.Tree.GetRect(surface);
        Rect held = app.Tree.GetRect(content.Node);
        FluentTheme t = theme!.Get();
        FluentColors c = t.Colors;

        Assert.Equal((Paint?)c.ColorNeutralBackground1, s.Background);
        Assert.Equal(c.ColorNeutralForeground1, s.Foreground);
        Assert.Equal((Paint?)c.ColorTransparentStroke, s.BorderPaint);
        Assert.Equal(new CornerRadii(t.Radii.BorderRadiusMedium), s.Radii);
        Assert.Equal(t.Shadows.Shadow16.Key, s.Shadow);
        Assert.Equal((17f, 17f, 114f, 74f), (held.X, held.Y, r.Width, r.Height));
        Assert.Equal(new CornerRadii(t.Radii.BorderRadiusMedium), VisualOf(app, wrap).Radii);
        Assert.Equal(t.Shadows.Shadow16.Ambient, VisualOf(app, wrap).Shadow);
    }

    /// <summary>
    /// The popover's motion fades in and slides 10 toward its place from the anchor's side, in 400 ms along curveDecelerateMid, with
    /// no exit: below the anchor it comes from above, above it from below, at its right from the left, at its left from the right.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Four placements: below (the default), above (the anchor's top left, growing up and right), at the right (the default
    ///   right), and at the left (the anchor's top left, growing down and left).
    ///
    /// Steps:
    /// - Read the popover's motion of each.
    ///
    /// Expected:
    /// - 400 ms, curveDecelerateMid, no exit; offsets (0, -10), (0, 10), (-10, 0), and (10, 0), not by the size.
    /// </remarks>
    /// <param name="anchor">The placement's anchor point.</param>
    /// <param name="gravity">The placement's gravity.</param>
    /// <param name="dx">The expected offset across.</param>
    /// <param name="dy">The expected offset down.</param>
    [Theory]
    [InlineData(PopupAnchor.BottomLeft, PopupAnchor.BottomRight, 0f, -10f)]
    [InlineData(PopupAnchor.TopLeft, PopupAnchor.TopRight, 0f, 10f)]
    [InlineData(PopupAnchor.TopRight, PopupAnchor.BottomRight, -10f, 0f)]
    [InlineData(PopupAnchor.TopLeft, PopupAnchor.BottomLeft, 10f, 0f)]
    public void PopoverMotion_SlidesFromTheAnchorsSide(PopupAnchor anchor, PopupAnchor gravity, float dx, float dy)
    {
        ShowMotion motion = Fluent.PopoverMotion(new PopupPlacement(anchor, gravity));

        Assert.Equal((FluentMotion.DurationSlower, FluentMotion.CurveDecelerateMid, false), (motion.Duration, motion.Curve, motion.HasExit));
        Assert.Equal((new Vector2(dx, dy), false, 1f), (motion.Offset, motion.OffsetBySize, motion.OutScale));
    }

    /// <summary>
    /// A Fluent flyout slides from the anchor's side, which its placement's flip turns over, and leaves at once when it closes.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, of 400 × 200, with a 100 × 30 anchor at the top or at the bottom, whose closed Fluent flyout below
    ///   it holds a box of 80 × 40.
    ///
    /// Steps:
    /// - Open it; pump 3 frames of 1/60 s; read the popup's presence and its offset. Settle; close it; pump one frame; count the
    ///   popups.
    ///
    /// Expected:
    /// - The presence is between 0 and 1. The offset is (0, -10) at the top, where the flyout is below the anchor, and (0, 10) at
    ///   the bottom, where it flips above it. No popup is left after the frame.
    /// </remarks>
    /// <param name="atBottom">Whether the anchor is at the window's bottom.</param>
    /// <param name="dy">The expected offset down.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(false, -10f)]
    [InlineData(true, 10f)]
    public async Task Flyout_SlidesFromTheAnchorsSide_AndLeavesAtOnce(bool atBottom, float dy)
    {
        var open = Signal.Create(false);
        Element content = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
            {
                Element anchor = Box().Width(100).Height(30).Flyout(open, () => content = Box().Width(80).Height(40));
                return atBottom ? Column(Box().Height(170), anchor) : anchor;
            },
            Options(Light) with
            {
                Width = 400,
                Height = 200,
            }
        );
        _ = app.PumpAndSettle();

        open.Set(true);
        for (int i = 0; i < 3; i++)
        {
            app.Pump(TimeSpan.FromSeconds(1.0 / 60));
        }

        NodeVisual moving = Moving(app, content.Node);
        (float Presence, Vector2 Offset) opening = (moving.Presence, moving.PresenceOffset);
        _ = app.PumpAndSettle();
        open.Set(false);
        app.Pump(TimeSpan.FromSeconds(1.0 / 60));

        Assert.InRange(opening.Presence, 0.01f, 0.99f);
        Assert.Equal(new Vector2(0, dy), opening.Offset);
        Assert.Empty(app.Popups);
    }

    /// <summary>
    /// A Fluent popconfirm is a Fluent flyout of its content above the presenter's Fluent buttons: the content and the row 8 apart,
    /// the buttons 8 apart at the end of the row, the default one Primary and the other Standard, all on the popover's surface.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, with a 100 × 30 anchor whose closed Fluent popconfirm holds a box of 160 × 20 above "Delete" (the
    ///   default) and "Cancel".
    ///
    /// Steps:
    /// - Open it; settle; read the box, the row, its buttons, and the surface.
    ///
    /// Expected:
    /// - The row's top is 8 below the box's bottom; the second button starts 8 after the first ends; the last ends at the row's
    ///   end. "Delete" is colorBrandBackground, "Cancel" colorNeutralBackground1. The surface is colorNeutralBackground1 with corners
    ///   borderRadiusMedium.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Popconfirm_PutsTheContentAboveFluentButtons_OnThePopoversSurface()
    {
        var open = Signal.Create(false);
        Element content = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                Box()
                    .Width(100)
                    .Height(30)
                    .Popconfirm(
                        open,
                        () => content = Box().Width(160).Height(20),
                        [new DialogButton<bool>("Delete", true) { IsDefault = true }, new("Cancel", false, DialogButtonKind.Cancel)],
                        _ => { }
                    ),
            Options(Light)
        );
        open.Set(true);
        _ = app.PumpAndSettle();
        NodeHandle column = Parent(app, content.Node);
        NodeHandle surface = Parent(app, column);
        NodeHandle row = app.Tree.Nodes.GetRef(content.Node).NextSibling;
        Rect box = app.Tree.GetRect(content.Node);
        Rect r = app.Tree.GetRect(row);
        Element delete = app.FindByRole(SemanticsRole.Button, "Delete").Single();
        Element cancel = app.FindByRole(SemanticsRole.Button, "Cancel").Single();
        Rect first = app.Tree.GetRect(app.Tree.Nodes.GetRef(row).FirstChild);
        Rect second = app.Tree.GetRect(app.Tree.Nodes.GetRef(app.Tree.Nodes.GetRef(row).FirstChild).NextSibling);
        FluentTheme light = FluentTheme.Create(ThemeVariant.Light, Density.Standard, null);
        FluentColors c = light.Colors;

        Assert.Equal(box.Y + box.Height + 8, r.Y);
        Assert.Equal(first.X + first.Width + 8, second.X);
        Assert.Equal(r.Width, second.X + second.Width);
        Assert.Equal((Paint?)c.ColorBrandBackground, VisualOf(app, delete.Node).Background);
        Assert.Equal((Paint?)c.ColorNeutralBackground1, VisualOf(app, cancel.Node).Background);
        Assert.Equal((Paint?)c.ColorNeutralBackground1, VisualOf(app, surface).Background);
        Assert.Equal(new CornerRadii(light.Radii.BorderRadiusMedium), VisualOf(app, surface).Radii);
    }

    /// <summary>
    /// A Fluent hover card is on the popover's surface and slides in from the anchor's side.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, with a 100 × 30 anchor whose Fluent hover card holds a box of 80 × 40.
    ///
    /// Steps:
    /// - Move the pointer onto the anchor; pump 400 ms and then 3 frames of 1/60 s; read the card's surface, its presence, and its
    ///   offset; settle.
    ///
    /// Expected:
    /// - The surface is colorNeutralBackground1 with a border of colorTransparentStroke, corners borderRadiusMedium, and shadow16's
    ///   key shadow; the presence is between 0 and 1; the offset is (0, -10).
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task HoverCard_IsOnThePopoversSurface_AndSlidesIn()
    {
        Element content = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () => Box().Width(100).Height(30).HoverCard(() => content = Box().Width(80).Height(40)),
            Options(Light)
        );
        _ = app.PumpAndSettle();

        app.Pointer.Move(50, 15);
        app.Pump(400 * Ms);
        for (int i = 0; i < 3; i++)
        {
            app.Pump(TimeSpan.FromSeconds(1.0 / 60));
        }

        NodeVisual s = VisualOf(app, Parent(app, content.Node));
        NodeVisual moving = Moving(app, content.Node);
        (float Presence, Vector2 Offset) opening = (moving.Presence, moving.PresenceOffset);
        _ = app.PumpAndSettle();
        FluentTheme light = FluentTheme.Create(ThemeVariant.Light, Density.Standard, null);

        Assert.Equal((Paint?)light.Colors.ColorNeutralBackground1, s.Background);
        Assert.Equal((Paint?)light.Colors.ColorTransparentStroke, s.BorderPaint);
        Assert.Equal(new CornerRadii(light.Radii.BorderRadiusMedium), s.Radii);
        Assert.Equal(light.Shadows.Shadow16.Key, s.Shadow);
        Assert.InRange(opening.Presence, 0.01f, 0.99f);
        Assert.Equal(new Vector2(0, -10), opening.Offset);
    }

    /// <summary>
    /// An open Fluent flyout and an open Fluent hover card match their goldens in light, dark, and high contrast (WARP).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app of 360 × 200 with WARP: a 120 × 32 anchor whose flyout holds the text "Saved to OneDrive", and a second
    ///   anchor of the same size, under the first, whose hover card holds the text "Ada Lovelace". The OS's appearance is light,
    ///   dark, or a high-contrast theme.
    ///
    /// Steps:
    /// - Open the flyout; settle; compare with the flyout's golden. Close it; settle; move the pointer onto the second anchor;
    ///   pump 400 ms; settle; compare with the hover card's golden.
    ///
    /// Expected:
    /// - The frames match fluent-flyout-{variant}.png and fluent-hover-card-{variant}.png.
    /// </remarks>
    /// <param name="variant">The variant of the OS's appearance.</param>
    /// <param name="name">The variant's name in the goldens' file names.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(ThemeVariant.Light, "light")]
    [InlineData(ThemeVariant.Dark, "dark")]
    [InlineData(ThemeVariant.HighContrast, "high-contrast")]
    public async Task FlyoutAndHoverCard_EachVariant_MatchTheirGoldens(ThemeVariant variant, string name)
    {
        SystemAppearance os = variant switch
        {
            ThemeVariant.Light => Light,
            ThemeVariant.Dark => Dark,
            _ => HighContrast,
        };
        var open = Signal.Create(false);
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                Column(
                    Box().Width(120).Height(32).Flyout(open, () => Elements.Text("Saved to OneDrive")),
                    Box().Height(60),
                    Box().Width(120).Height(32).HoverCard(() => Elements.Text("Ada Lovelace"))
                ),
            Options(os) with
            {
                Width = 360,
                Height = 200,
                Renderer = () => new WarpRenderer(),
            }
        );
        _ = app.PumpAndSettle();

        open.Set(true);
        _ = app.PumpAndSettle();
        await app.MatchesGoldenAsync($"fluent-flyout-{name}.png");
        open.Set(false);
        _ = app.PumpAndSettle();
        app.Pointer.Move(60, 108);
        app.Pump(400 * Ms);
        _ = app.PumpAndSettle();
        await app.MatchesGoldenAsync($"fluent-hover-card-{name}.png");
    }

    // The visual of the nearest node at or above the content that a ShowMotion moves: the one whose offset is not zero.
    private static NodeVisual Moving(HeadlessApp app, NodeHandle node)
    {
        for (NodeHandle at = node; !at.IsNone; at = Parent(app, at))
        {
            if (app.Tree.Nodes.GetRef(at).Visual is { } visual && visual.PresenceOffset != Vector2.Zero)
            {
                return visual;
            }
        }

        throw new InvalidOperationException("No node above the content moves.");
    }

    private static NodeHandle Parent(HeadlessApp app, NodeHandle node) => app.Tree.Nodes.GetRef(node).Parent;

    private static NodeVisual VisualOf(HeadlessApp app, NodeHandle node) => app.Tree.Nodes.GetRef(node).Visual!;
}
