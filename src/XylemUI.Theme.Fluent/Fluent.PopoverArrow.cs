using System.Numerics;

namespace XylemUI.Theme.Fluent;

// The popover's arrow, which the teaching tip's tail and the InfoLabel's flyout draw (design §13.1): Fluent v9's withArrow at microsoft/fluentui 1f59fc2, from
// the side the popup was placed on (design §7.3, "The side it was placed on"). The arrow of a height is the outer half of a square of
// the height × √2 turned by 45°, cut along the inner edge of the surface's border, on which its center is (react-positioning's
// createArrowStyles.ts lines 73 to 139: the square's ::before clipped to a triangle, its absolute offsets counted from the surface's
// padding box); its center at least 8 from the ends of its side (arrowPadding, 2 × popoverSurfaceBorderRadius, react-popover's
// usePopover.ts line 269); the popup moved the height further from its anchor (mergeArrowOffset, usePopover.ts lines 280 to 282).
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

    // The arrow of a popover's surface, drawn in two parts so that Fluent's order holds: its shadow, by the box around the surface
    // before the surface, as Fluent's drop-shadow falls from the surface and the arrow together; and its fill, by a box over the
    // surface, which covers the surface's border along the arrow's base as Fluent's arrow inside the surface does. Each draw
    // function is made once, and a theme switches between two of each, so that drawing again with a new theme allocates nothing
    // (as Fluent.Progress.cs does).
    private sealed class PopoverArrow
    {
        private readonly PopupPlacedSide _placed;
        private readonly float _edge;
        private readonly DrawFunc _shadow;
        private readonly DrawFunc _shadowAgain;
        private readonly DrawFunc _fill;
        private readonly DrawFunc _fillAgain;
        private FluentTheme _theme = null!;
        private bool _flip;

        public PopoverArrow(PopupPlacedSide placed, float height)
        {
            (_placed, _edge) = (placed, 1.414f * height);
            (_shadow, _shadowAgain) = (Shadow, ShadowAgain);
            (_fill, _fillAgain) = (Fill, FillAgain);
            Front = Elements.Box().Absolute(0, 0, 0, 0);
        }

        // The box over the surface that draws the arrow's fill: the last child of the box around the surface, as large as it.
        public Element Front { get; }

        // Takes the theme and sets the two draw functions on the box around the surface and on the front box, the other of each
        // pair than before, so that both are drawn again.
        public void Take(FluentTheme theme, Element around)
        {
            _theme = theme;
            _flip = !_flip;
            _ = around.Draw(_flip ? _shadowAgain : _shadow);
            _ = Front.Draw(_flip ? _fillAgain : _fill);
        }

        private void ShadowAgain(DrawingContext context, Rect bounds) => Shadow(context, bounds);

        private void FillAgain(DrawingContext context, Rect bounds) => Fill(context, bounds);

        // The surface's two shadows of shadow16 under the arrow, their offsets turned back by the arrow's turn so that they fall as
        // the surface's do; cut only along the border's inner edge, as the surface covers the inner half, and reaching past the blur
        // on the other three sides, so that the shadow fades out with no step.
        private void Shadow(DrawingContext context, Rect bounds)
        {
            if (!Place(bounds, out float x, out float y, out float turn))
            {
                return;
            }

            FluentShadow shadow = _theme.Shadows.Shadow16;
            var corner = new CornerRadii(_theme.Radii.BorderRadiusSmall, 0, 0, 0);
            Rect clip = Outside(x, y, _edge + Reach(shadow.Ambient) + Reach(shadow.Key));
            using DrawingScope outside = context.PushClip(clip.X, clip.Y, clip.Width, clip.Height, default);
            using DrawingScope turned = context.PushTransform(Matrix3x2.CreateRotation(turn) * Matrix3x2.CreateTranslation(x, y));
            context.DrawShadow(-_edge / 2, -_edge / 2, _edge, _edge, corner, Unturned(shadow.Ambient, turn));
            context.DrawShadow(-_edge / 2, -_edge / 2, _edge, _edge, corner, Unturned(shadow.Key, turn));
        }

        // The arrow's fill: the surface's background with its border, the corner at the tip of borderRadiusSmall
        // (createArrowStyles.ts lines 79 to 100); and its hit region, as the arrow is a part of the popup: a press on it lands in the
        // popup, so it does not light-dismiss the popup and does not reach what is under it, as WinUI's TailPolygon in the teaching
        // tip's container (TeachingTip.xaml line 353) and Fluent's arrow in the surface (the owner's decision 3 of PR #1549).
        private void Fill(DrawingContext context, Rect bounds)
        {
            if (!Place(bounds, out float x, out float y, out float turn))
            {
                return;
            }

            FluentColors colors = _theme.Colors;
            var corner = new CornerRadii(_theme.Radii.BorderRadiusSmall, 0, 0, 0);
            Rect clip = Outside(x, y, _edge);
            using DrawingScope outside = context.PushClip(clip.X, clip.Y, clip.Width, clip.Height, default);
            using DrawingScope turned = context.PushTransform(Matrix3x2.CreateRotation(turn) * Matrix3x2.CreateTranslation(x, y));
            context.FillRect(
                -_edge / 2,
                -_edge / 2,
                _edge,
                _edge,
                new Paint(colors.ColorNeutralBackground1),
                corner,
                new Border(new BorderWidths(PopoverBorder, PopoverBorder, PopoverBorder, PopoverBorder), new Paint(colors.ColorTransparentStroke))
            );
            context.HitRegion(-_edge / 2, -_edge / 2, _edge, _edge, corner);
        }

        // Where the arrow's center is and how far it turns: on the inner edge of the border of the side the popup was placed on, at
        // the anchor's center, kept ArrowPadding from the side's ends, turned to point out of the side (createArrowStyles.ts lines
        // 103 to 119); false where the popup has no side.
        private bool Place(Rect bounds, out float x, out float y, out float turn)
        {
            PopupSide side = _placed.Side;
            (x, y, turn) = (0, 0, 0);
            if (side == PopupSide.None)
            {
                return false;
            }

            bool across = side is PopupSide.Top or PopupSide.Bottom;
            float length = across ? bounds.Width : bounds.Height;
            float least = ArrowPadding + (_edge / 2);
            float at = Math.Max(least, Math.Min(_placed.AnchorAt, length - least));
            (x, y, float turns) = side switch
            {
                PopupSide.Top => (bounds.X + at, bounds.Y + PopoverBorder, 0.125f),
                PopupSide.Right => (bounds.X + bounds.Width - PopoverBorder, bounds.Y + at, 0.375f),
                PopupSide.Bottom => (bounds.X + at, bounds.Y + bounds.Height - PopoverBorder, 0.625f),
                _ => (bounds.X + PopoverBorder, bounds.Y + at, 0.875f),
            };
            turn = turns * 2 * MathF.PI;
            return true;
        }

        // The clip to the side of the border's inner edge away from the surface, reaching a distance from the arrow's center: for the
        // fill, the square's edge, which leaves its outer half, as Fluent clips the square to a triangle.
        private Rect Outside(float x, float y, float reach) =>
            _placed.Side switch
            {
                PopupSide.Top => new Rect(x - reach, y - reach, 2 * reach, reach),
                PopupSide.Bottom => new Rect(x - reach, y, 2 * reach, reach),
                PopupSide.Left => new Rect(x - reach, y - reach, reach, 2 * reach),
                _ => new Rect(x, y - reach, reach, 2 * reach),
            };

        // How far a shadow reaches past the shape that casts it: its offset and three standard deviations of its blur, half the
        // blur radius each (ShadowCommand.Sigma), past which less than 0.3 % of it is left.
        private static float Reach(BoxShadow shadow) => shadow.Offset.Length() + shadow.Spread + (1.5f * shadow.BlurRadius);

        // A shadow whose offset is turned back by the turn, so that inside the turn it falls as it does outside it.
        private static BoxShadow Unturned(BoxShadow shadow, float turn) =>
            shadow with
            {
                Offset = Vector2.Transform(shadow.Offset, Matrix3x2.CreateRotation(-turn)),
            };
    }
}
