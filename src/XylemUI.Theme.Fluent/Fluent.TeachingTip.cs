using System.Numerics;
using XylemUI.Primitives;

namespace XylemUI.Theme.Fluent;

// The Fluent teaching tip (row B6, design §13.1, "The status and notification group", "Theme"): Fluent v9's TeachingPopover at
// 1f59fc2 (react-teaching-popover) on the popover's surface. Called as Fluent.TeachingTip(target, ...), not on the target, for the
// reason Fluent.Flyout gives (CS0121).
public static partial class Fluent
{
    // The teaching popover surface's padding (spacingVerticalL) and least width (useTeachingPopoverSurfaceStyles.styles.ts lines 15
    // to 17).
    private const float TeachingTipPadding = 16;
    private const float TeachingTipMinWidth = 320;

    // The tail: the popover's arrow of its medium size, 8 from its base to its tip (arrowHeights.medium,
    // usePopoverSurfaceStyles.styles.ts line 16), drawn as a square of 8 × √2 turned by 45° with half of it outside the surface
    // (createArrowStyles.ts' createArrowHeightStyles, lines 131 to 139); its center at least 8 from the ends of its side
    // (arrowPadding, 2 × popoverSurfaceBorderRadius, usePopover.ts line 269); the popup moved 8 more away from its target
    // (mergeArrowOffset, usePopover.ts lines 280 to 282).
    private const float TailHeight = 8;
    private const float TailEdge = 1.414f * TailHeight;
    private const float TailPadding = 8;

    /// <summary>
    /// Opens a teaching tip against the target drawn as Fluent v9's TeachingPopover (design §13.1, "Theme"):
    /// <see cref="Primitive.TeachingTip(Element, Signal{bool}, Func{Element}, TeachingTipOptions?)"/> with the content on the
    /// popover's surface (colorNeutralBackground1, colorNeutralForeground1, a border of 1 of colorTransparentStroke, shadow16, Body1
    /// text) with the corners borderRadiusXLarge, a padding of 16, and at least 320 wide, and the close button, a transparent button
    /// with Dismiss20Regular, at the top of its end. Its tail, the popover's arrow 8 high, points from the side it was placed on at the
    /// target's center (design §7.3, "The side it was placed on"), and the tip goes 8 further from the target for it; a placement
    /// with no one side toward the target has no tail. It fades in and slides 10 toward its place over 400 ms as the flyout does,
    /// and leaves at once.
    /// </summary>
    /// <param name="target">The node the teaching tip is placed against.</param>
    /// <param name="isOpen">Whether the teaching tip is open, written both ways.</param>
    /// <param name="content">The content: what the surface holds, made each time it opens.</param>
    /// <param name="options">How it closes and where it goes; its motion, where it is <see langword="null"/>, and its panel are the
    /// theme's.</param>
    /// <returns>The target.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="isOpen"/> or <paramref name="content"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">No theme is provided here; or there is no current scope, or no tables of a locale
    /// are provided.</exception>
    [UiThreadOnly]
    public static Element TeachingTip(Element target, Signal<bool> isOpen, Func<Element> content, TeachingTipOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(isOpen);
        ArgumentNullException.ThrowIfNull(content);
        IReadOnlySignal<FluentTheme> theme = FluentTheme.UseForControl();
        TeachingTipOptions given = options ?? new TeachingTipOptions();
        return Primitive.TeachingTip(target, isOpen, content, Themed(theme, given, given.Placement));
    }

    /// <summary>
    /// Opens a teaching tip with no target drawn as Fluent v9's TeachingPopover, at the bottom of the window, at the end
    /// (<see cref="Primitive.TeachingTip(Signal{bool}, Func{Element}, TeachingTipOptions?)"/>), on the surface of
    /// <see cref="TeachingTip(Element, Signal{bool}, Func{Element}, TeachingTipOptions?)"/>.
    /// </summary>
    /// <param name="isOpen">Whether the teaching tip is open, written both ways.</param>
    /// <param name="content">The content: what the surface holds, made each time it opens.</param>
    /// <param name="options">How it closes; its motion, where it is <see langword="null"/>, and its panel are the theme's.</param>
    /// <returns>A node of no size, out of its parent's flow, which the teaching tip belongs to.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="isOpen"/> or <paramref name="content"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">No theme is provided here; or no window's root function is running, there is no
    /// current scope, or no tables of a locale are provided.</exception>
    [UiThreadOnly]
    public static Element TeachingTip(Signal<bool> isOpen, Func<Element> content, TeachingTipOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(isOpen);
        ArgumentNullException.ThrowIfNull(content);
        IReadOnlySignal<FluentTheme> theme = FluentTheme.UseForControl();
        return Primitive.TeachingTip(
            isOpen,
            content,
            Themed(theme, options ?? new TeachingTipOptions(), Toast.PlacementOf(ToastPlacement.BottomEnd))
        );
    }

    // The options with the theme's panel and, where the app gave none, the popover's motion for the place the teaching tip goes.
    // The target's placement is moved 8 further from the target, for the tail, on the axis the tip is outside it (the one with no
    // target keeps its own, as it has no tail).
    private static TeachingTipOptions Themed(IReadOnlySignal<FluentTheme> theme, TeachingTipOptions given, PopupPlacement placement)
    {
        PopupPlacement tailed = WithTail(placement);
        return given with
        {
            Placement = WithTail(given.Placement),
            Motion = given.Motion ?? PopoverMotion(tailed),
            Panel = parts => TeachingTipSurface(theme, parts),
        };
    }

    // The placement moved by the tail's height away from the anchor, on the one axis where the anchor point and the gravity are on
    // the same end (design §7.3, "The side it was placed on"); a placement outside the anchor on no axis or on both has no tail and
    // stays as it is. The offset turns with the flip, as the placement's own does.
    private static PopupPlacement WithTail(PopupPlacement placement)
    {
        int x = TailEnd(placement.Anchor, placement.Gravity, horizontal: true);
        int y = TailEnd(placement.Anchor, placement.Gravity, horizontal: false);
        if ((x == 0) == (y == 0))
        {
            return placement;
        }

        return placement with
        {
            Offset = placement.Offset + new Vector2(x * TailHeight, y * TailHeight),
        };
    }

    // The end of the anchor a placement puts the popup out past on an axis: 1 for the right or the bottom, -1 for the left or the
    // top, 0 for neither.
    private static int TailEnd(PopupAnchor anchor, PopupAnchor gravity, bool horizontal)
    {
        int point = EndOf(anchor, horizontal);
        return point != 0 && point == EndOf(gravity, horizontal) ? point : 0;
    }

    private static int EndOf(PopupAnchor anchor, bool horizontal) =>
        horizontal
            ? anchor switch
            {
                PopupAnchor.Left or PopupAnchor.TopLeft or PopupAnchor.BottomLeft => -1,
                PopupAnchor.Right or PopupAnchor.TopRight or PopupAnchor.BottomRight => 1,
                _ => 0,
            }
            : anchor switch
            {
                PopupAnchor.Top or PopupAnchor.TopLeft or PopupAnchor.TopRight => -1,
                PopupAnchor.Bottom or PopupAnchor.BottomLeft or PopupAnchor.BottomRight => 1,
                _ => 0,
            };

    // Draws the tail on the side the popup was placed on, behind the surface, which covers its inner half: the surface's
    // background with its border, the corner at the tip of borderRadiusSmall (createArrowStyles.ts lines 79 to 100), turned to
    // point out of the side (lines 103 to 119), at the target's center, kept TailPadding from the side's ends. Its center is on the
    // inner edge of the surface's border, as the arrow's absolute offsets count from the surface's padding box in Fluent v9.
    private static void DrawTail(DrawingContext context, Rect bounds, PopupPlacedSide placed, FluentTheme theme)
    {
        PopupSide side = placed.Side;
        if (side == PopupSide.None)
        {
            return;
        }

        bool across = side is PopupSide.Top or PopupSide.Bottom;
        float length = across ? bounds.Width : bounds.Height;
        float least = TailPadding + (TailEdge / 2);
        float at = Math.Max(least, Math.Min(placed.AnchorAt, length - least));
        (float x, float y, float turns) = side switch
        {
            PopupSide.Top => (bounds.X + at, bounds.Y + PopoverBorder, 0.125f),
            PopupSide.Right => (bounds.X + bounds.Width - PopoverBorder, bounds.Y + at, 0.375f),
            PopupSide.Bottom => (bounds.X + at, bounds.Y + bounds.Height - PopoverBorder, 0.625f),
            _ => (bounds.X + PopoverBorder, bounds.Y + at, 0.875f),
        };

        FluentColors colors = theme.Colors;
        using DrawingScope turned = context.PushTransform(Matrix3x2.CreateRotation(turns * 2 * MathF.PI) * Matrix3x2.CreateTranslation(x, y));
        context.FillRect(
            -TailEdge / 2,
            -TailEdge / 2,
            TailEdge,
            TailEdge,
            new Paint(colors.ColorNeutralBackground1),
            new CornerRadii(theme.Radii.BorderRadiusSmall, 0, 0, 0),
            new Border(new BorderWidths(PopoverBorder, PopoverBorder, PopoverBorder, PopoverBorder), new Paint(colors.ColorTransparentStroke))
        );

        // The tail is a part of the tip: a press on it lands in the popup, so it does not light-dismiss the tip and does not reach
        // what is under it, as WinUI's TailPolygon in the tip's container (TeachingTip.xaml line 353) and Fluent's arrow in the
        // surface.
        context.HitRegion(-TailEdge / 2, -TailEdge / 2, TailEdge, TailEdge, new CornerRadii(theme.Radii.BorderRadiusSmall, 0, 0, 0));
    }

    // The content and the close button in a row on the popover's surface, with the teaching popover's corners, padding, and width.
    private static Element TeachingTipSurface(IReadOnlySignal<FluentTheme> theme, TeachingTipParts parts)
    {
        Element content = ThemeLayout.Grow(Elements.Box(parts.Content));
        Element row = parts.CloseButton is { } close
            ? Elements.Row(content, Elements.Box(DressCloseButton(theme, close)).Padding(8, 0, 0, 0))
            : Elements.Row(content);
        _ = row.AlignItems(AlignItems.FlexStart).MinWidth(TeachingTipMinWidth - (2 * (TeachingTipPadding + PopoverBorder)));
        Element surface = Elements.Box(row).Padding(TeachingTipPadding).Border(PopoverBorder, default(Color));
        Element wrap = Elements.Box(surface);
        PopupPlacedSide placed = PopupPlacedSide.Read();
        _ = Effect.Create(() =>
        {
            FluentTheme t = theme.Get();
            FluentColors c = t.Colors;
            FluentTextStyle body = t.Typography.Body1;
            float radius = t.Radii.BorderRadiusXLarge;

            // A new draw function for each theme, which draws the tail again in the theme's colors.
            _ = wrap.Draw((context, bounds) => DrawTail(context, bounds, placed, t));
            _ = wrap.CornerRadius(radius).Shadow(t.Shadows.Shadow16.Ambient);
            _ = surface
                .Background(c.ColorNeutralBackground1)
                .Foreground(c.ColorNeutralForeground1)
                .BorderPaint(c.ColorTransparentStroke)
                .CornerRadius(radius)
                .Shadow(t.Shadows.Shadow16.Key)
                .FontWeight(body.Weight)
                .FontSize(body.FontSize)
                .LineHeight(body.LineHeight);
        });
        return wrap;
    }
}
