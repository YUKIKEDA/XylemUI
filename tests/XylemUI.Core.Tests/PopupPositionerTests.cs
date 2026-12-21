using System.Numerics;

namespace XylemUI.Tests;

// The placement of a popup against its anchor (design §7.3, "Placement"): the xdg positioner's model, as Avalonia's
// ManagedPopupPositioner. The bounds are an 800 × 600 window.
public sealed class PopupPositionerTests
{
    private static readonly Rect Window = new(0, 0, 800, 600);
    private static readonly Size Popup = new(200, 100);

    /// <summary>
    /// Where the popup fits, it is placed with its gravity side at the anchor point, moved by the offset.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An anchor of 100 × 30 at (100, 100).
    ///
    /// Steps:
    /// - Place below from the left edge, with an offset of (5, 2); to the right from the top; at a point (300, 300).
    ///
    /// Expected:
    /// - (105, 132), (200, 100), and (300, 300), each 200 × 100, flipped on neither axis.
    /// </remarks>
    [Fact]
    public void Place_WhereItFits_PutsTheGravitySideAtTheAnchorPoint()
    {
        var anchor = new Rect(100, 100, 100, 30);

        Rect below = PopupPositioner.Place(
            PopupPlacement.Below with
            {
                Offset = new Vector2(5, 2),
            },
            anchor,
            Popup,
            Window,
            out bool belowX,
            out bool belowY
        );
        Rect right = PopupPositioner.Place(PopupPlacement.Right, anchor, Popup, Window, out bool rightX, out bool rightY);
        PopupPlacement point = PopupPlacement.AtPoint(new Vector2(300, 300));
        Rect atPoint = PopupPositioner.Place(point, point.AnchorRect!.Value, Popup, Window, out bool pointX, out bool pointY);

        Assert.Equal((new Rect(105, 132, 200, 100), false, false), (below, belowX, belowY));
        Assert.Equal((new Rect(200, 100, 200, 100), false, false), (right, rightX, rightY));
        Assert.Equal((new Rect(300, 300, 200, 100), false, false), (atPoint, pointX, pointY));
    }

    /// <summary>
    /// At each edge, a popup that does not fit flips to the other side of the anchor when it fits there, and slides into the bounds
    /// when it does not.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Anchors of 100 × 30 near each edge.
    ///
    /// Steps:
    /// - Place below from the left: at (0, 560) near the bottom; at (750, 100) near the right; with the gravity up and to the left at
    ///   (0, 10) near the top left; below a 100 × 590 anchor at (750, 5), which leaves room neither below nor above.
    ///
    /// Expected:
    /// - The bottom flips above: (0, 460). The right edge cannot flip, as to the left of the anchor's right edge (850) it would
    ///   span 650 to 850, past 800, so it slides: (600, 130). The top left flips down and to the right on both axes: (100, 40). The
    ///   last flips on neither axis and slides on both: (600, 500). Each tells the axes it flipped on: the bottom Y, the top left X
    ///   and Y, the others none.
    /// </remarks>
    [Fact]
    public void Place_AtTheEdges_FlipsWhereItFits_AndSlidesWhereItDoesNot()
    {
        Rect bottom = PopupPositioner.Place(PopupPlacement.Below, new Rect(0, 560, 100, 30), Popup, Window, out bool bottomX, out bool bottomY);
        Rect right = PopupPositioner.Place(PopupPlacement.Below, new Rect(750, 100, 100, 30), Popup, Window, out bool rightX, out bool rightY);
        var upLeft = new PopupPlacement(PopupAnchor.TopLeft, PopupAnchor.TopLeft);
        Rect topLeft = PopupPositioner.Place(upLeft, new Rect(0, 10, 100, 30), Popup, Window, out bool topLeftX, out bool topLeftY);
        Rect nowhere = PopupPositioner.Place(PopupPlacement.Below, new Rect(750, 5, 100, 590), Popup, Window, out bool nowhereX, out bool nowhereY);

        Assert.Equal((new Rect(0, 460, 200, 100), false, true), (bottom, bottomX, bottomY));
        Assert.Equal((new Rect(600, 130, 200, 100), false, false), (right, rightX, rightY));
        Assert.Equal((new Rect(100, 40, 200, 100), true, true), (topLeft, topLeftX, topLeftY));
        Assert.Equal((new Rect(600, 500, 200, 100), false, false), (nowhere, nowhereX, nowhereY));
    }

    /// <summary>
    /// A popup larger than the bounds slides to their start and is cut to them.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An anchor of 100 × 30 at (100, 100), and a popup of 1,000 × 700.
    ///
    /// Steps:
    /// - Place below; place below with no resize.
    ///
    /// Expected:
    /// - (0, 0, 800, 600); with no resize, slid to the end and past the start: (-200, -100, 1000, 700).
    /// </remarks>
    [Fact]
    public void Place_LargerThanTheBounds_SlidesAndIsCut()
    {
        var anchor = new Rect(100, 100, 100, 30);
        var large = new Size(1_000, 700);

        Rect cut = PopupPositioner.Place(PopupPlacement.Below, anchor, large, Window, out _, out _);
        PopupPlacement noResize = PopupPlacement.Below with
        {
            Adjustment = PopupAdjustment.All & ~(PopupAdjustment.ResizeX | PopupAdjustment.ResizeY),
        };
        Rect slid = PopupPositioner.Place(noResize, anchor, large, Window, out _, out _);

        Assert.Equal(new Rect(0, 0, 800, 600), cut);
        Assert.Equal(new Rect(-200, -100, 1_000, 700), slid);
    }

    /// <summary>
    /// The side of a popup outside its anchor on one axis is the side that faces the anchor, after a flip too, and the anchor's
    /// center along it is measured from the start of the popup's rectangle, unclamped (design §7.3, "The side it was placed on").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An anchor of 100 × 30 at (100, 100); the popup 200 × 100 in the 800 × 600 window.
    ///
    /// Steps:
    /// - Place below, above (anchor top, gravity up), to the right (a submenu's), and to the left (anchor left, gravity left), and
    ///   read the side of each; place below an anchor at (0, 560), which flips above; place below an anchor at (750, 100), which
    ///   slides left.
    ///
    /// Expected:
    /// - Below, Top at 50; above, Bottom at 50; to the right, Left at 15 (the anchor's vertical center 115, less the popup's top
    ///   100); to the left, Right at 15. The flipped one is Bottom at 50; the slid one is Top at 200 (the center 800, less 600).
    /// </remarks>
    [Fact]
    public void SideOf_OutsideOnOneAxis_IsTheSideThatFacesTheAnchor()
    {
        var anchor = new Rect(100, 100, 100, 30);
        var above = new PopupPlacement(PopupAnchor.TopLeft, PopupAnchor.TopRight);
        var left = new PopupPlacement(PopupAnchor.TopLeft, PopupAnchor.BottomLeft);

        Assert.Equal((PopupSide.Top, 50f), Side(PopupPlacement.Below, anchor));
        Assert.Equal((PopupSide.Bottom, 50f), Side(above, anchor));
        Assert.Equal((PopupSide.Left, 15f), Side(PopupPlacement.Right, anchor));
        Assert.Equal((PopupSide.Right, 15f), Side(left, new Rect(300, 100, 100, 30)));
        Assert.Equal((PopupSide.Bottom, 50f), Side(PopupPlacement.Below, new Rect(0, 560, 100, 30)));
        Assert.Equal((PopupSide.Top, 200f), Side(PopupPlacement.Below, new Rect(750, 100, 100, 30)));
    }

    /// <summary>
    /// A popup with no one side toward its anchor has none: corner to corner, centered on it, at a corner inside it, filling the
    /// window, and slid over it (design §7.3, "The side it was placed on"; Issue #1522's question 3).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The popup 200 × 100 in the 800 × 600 window.
    ///
    /// Steps:
    /// - Place at the point (300, 300) (corner to corner); centered on a 100 × 30 anchor at (100, 100); at the bottom right inside
    ///   the window's rectangle growing up and to the left, as a teaching tip with no target; with Fill; and below a 100 × 590
    ///   anchor at (750, 5), which leaves room neither below nor above and slides over it.
    ///
    /// Expected:
    /// - None for each, with the anchor's place 0.
    /// </remarks>
    [Fact]
    public void SideOf_NoOneSideTowardTheAnchor_IsNone()
    {
        PopupPlacement point = PopupPlacement.AtPoint(new Vector2(300, 300));
        var center = new PopupPlacement(PopupAnchor.Center, PopupAnchor.Center);
        var inside = new PopupPlacement(PopupAnchor.BottomRight, PopupAnchor.TopLeft);

        Assert.Equal((PopupSide.None, 0f), Side(point, point.AnchorRect!.Value));
        Assert.Equal((PopupSide.None, 0f), Side(center, new Rect(100, 100, 100, 30)));
        Assert.Equal((PopupSide.None, 0f), Side(inside, Window));
        Assert.Equal((PopupSide.None, 0f), Side(PopupPlacement.Fill, Window));
        Assert.Equal((PopupSide.None, 0f), Side(PopupPlacement.Below, new Rect(750, 5, 100, 590)));
    }

    // Places the popup against the anchor and returns the side and the anchor's place along it.
    private static (PopupSide Side, float AnchorAt) Side(in PopupPlacement placement, Rect anchor)
    {
        Rect placed = PopupPositioner.Place(placement, anchor, Popup, Window, out bool flippedX, out bool flippedY);
        PopupSide side = PopupPositioner.SideOf(placement, anchor, placed, flippedX, flippedY, out float anchorAt);
        return (side, anchorAt);
    }
}
