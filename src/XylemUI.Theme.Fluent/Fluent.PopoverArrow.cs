using System.Numerics;

namespace XylemUI.Theme.Fluent;

// The popover's arrow, which the teaching tip's tail and the info button's popover draw (design §13.1): Fluent v9's withArrow at
// microsoft/fluentui 1f59fc2, from the side the popup was placed on (design §7.3, "The side it was placed on"). The arrow of a height
// is a square of the height × √2 turned by 45° (react-positioning's createArrowStyles.ts, createArrowHeightStyles, lines 131 to
// 139), its center on the inner edge of the surface's border, as its absolute offsets count from the surface's padding box; its
// center at least 8 from the ends of its side (arrowPadding, 2 × popoverSurfaceBorderRadius, react-popover's usePopover.ts line
// 269); the popup moved the height further from its anchor (mergeArrowOffset, usePopover.ts lines 280 to 282).
public static partial class Fluent
{
    private const float ArrowPadding = 8;

    // The placement moved by the arrow's height away from the anchor, on the one axis where the anchor point and the gravity are on
    // the same end (design §7.3, "The side it was placed on"); a placement outside the anchor on no axis or on both has no arrow and
    // stays as it is. The offset turns with the flip, as the placement's own does.
    private static PopupPlacement WithArrow(PopupPlacement placement, float height)
    {
        int x = ArrowEnd(placement.Anchor, placement.Gravity, horizontal: true);
        int y = ArrowEnd(placement.Anchor, placement.Gravity, horizontal: false);
        if ((x == 0) == (y == 0))
        {
            return placement;
        }

        return placement with
        {
            Offset = placement.Offset + new Vector2(x * height, y * height),
        };
    }

    // The end of the anchor a placement puts the popup out past on an axis: 1 for the right or the bottom, -1 for the left or the
    // top, 0 for neither.
    private static int ArrowEnd(PopupAnchor anchor, PopupAnchor gravity, bool horizontal)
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

    // Draws the arrow of a height on the side the popup was placed on, behind the surface, which covers its inner half: the
    // surface's background with its border, the corner at the tip of borderRadiusSmall (createArrowStyles.ts lines 79 to 100),
    // turned to point out of the side (lines 103 to 119), at the anchor's center, kept ArrowPadding from the side's ends.
    private static void DrawArrow(DrawingContext context, Rect bounds, PopupPlacedSide placed, FluentTheme theme, float height)
    {
        PopupSide side = placed.Side;
        if (side == PopupSide.None)
        {
            return;
        }

        float edge = 1.414f * height;
        bool across = side is PopupSide.Top or PopupSide.Bottom;
        float length = across ? bounds.Width : bounds.Height;
        float least = ArrowPadding + (edge / 2);
        float at = Math.Max(least, Math.Min(placed.AnchorAt, length - least));
        (float x, float y, float turns) = side switch
        {
            PopupSide.Top => (bounds.X + at, bounds.Y + PopoverBorder, 0.125f),
            PopupSide.Right => (bounds.X + bounds.Width - PopoverBorder, bounds.Y + at, 0.375f),
            PopupSide.Bottom => (bounds.X + at, bounds.Y + bounds.Height - PopoverBorder, 0.625f),
            _ => (bounds.X + PopoverBorder, bounds.Y + at, 0.875f),
        };

        FluentColors colors = theme.Colors;
        var corner = new CornerRadii(theme.Radii.BorderRadiusSmall, 0, 0, 0);
        using DrawingScope turned = context.PushTransform(Matrix3x2.CreateRotation(turns * 2 * MathF.PI) * Matrix3x2.CreateTranslation(x, y));
        context.FillRect(
            -edge / 2,
            -edge / 2,
            edge,
            edge,
            new Paint(colors.ColorNeutralBackground1),
            corner,
            new Border(new BorderWidths(PopoverBorder, PopoverBorder, PopoverBorder, PopoverBorder), new Paint(colors.ColorTransparentStroke))
        );

        // The arrow is a part of the popup: a press on it lands in the popup, so it does not light-dismiss the popup and does not
        // reach what is under it, as WinUI's TailPolygon in the teaching tip's container (TeachingTip.xaml line 353) and Fluent's
        // arrow in the surface (the owner's decision 3 of PR #1549).
        context.HitRegion(-edge / 2, -edge / 2, edge, edge, corner);
    }
}
