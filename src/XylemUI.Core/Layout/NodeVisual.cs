using System.Numerics;

namespace XylemUI;

/// <summary>
/// What the draw stage draws for a node besides its children (design §5.0, "The draw stage and the frame drive"): the box's shadow,
/// background, corner radii, and border paint, and a draw function of the user's. Only a node with any of them has one
/// (<see cref="UiNode.Visual"/>); the tree makes it at the first setter and keeps it, so that a change allocates nothing.
/// </summary>
/// <remarks>
/// Only the tree writes it (<see cref="UiTree.SetBackground"/> and the others), so a change always marks the node and no two nodes
/// share one. The border's widths are the layout's (<see cref="LayoutStyle.Border"/>); this holds only their paint.
/// </remarks>
internal sealed class NodeVisual
{
    private float _opacity = 1;
    private Matrix3x2? _transform;
    private NodeClips? _clips;
    private NodeRareLook? _rare;

    /// <summary>
    /// Gets or sets the shadow under the box; <see langword="null"/> for none.
    /// </summary>
    public BoxShadow? Shadow
    {
        get => _rare?.Shadow;
        internal set => RareFor(value is not null)?.Shadow = value;
    }

    /// <summary>
    /// Gets or sets the box's background; <see langword="null"/> for none.
    /// </summary>
    public Paint? Background { get; internal set; }

    /// <summary>
    /// Gets or sets the box's corner radii, which its shadow, background, and border take.
    /// </summary>
    public CornerRadii Radii { get; internal set; }

    /// <summary>
    /// Gets the corner radii the frame draws the box with, which its hit region, its content's clip, and its ring take: the ones on
    /// their way to <see cref="Radii"/> while a transition moves them (design §2.14, "Transitions"). Read after the box is drawn.
    /// </summary>
    internal CornerRadii DrawnRadii => Transitions is { } moving ? moving.ShownRadii : Radii;

    /// <summary>
    /// Gets or sets the paint of the box's border, drawn at the widths the layout gave it; <see langword="null"/> for none.
    /// </summary>
    public Paint? BorderPaint { get; internal set; }

    /// <summary>
    /// Gets or sets the user's draw function, called after the box and before the children; <see langword="null"/> for none.
    /// </summary>
    public DrawFunc? Draw { get; internal set; }

    /// <summary>
    /// Gets or sets the color the text leaves of the subtree take when they have none of their own; <see langword="null"/> takes the
    /// parent's (design §5.0, "Opacity, transforms, and pseudo-states").
    /// </summary>
    public Color? Foreground { get; internal set; }

    /// <summary>
    /// Gets or sets the shadows the text leaves of the subtree take when they have none of their own; <see langword="null"/> takes the
    /// parent's (design §4.8, row T14).
    /// </summary>
    public TextShadows? TextShadows
    {
        get => _rare?.TextShadows;
        internal set => SetRare(DrawnSize, value);
    }

    /// <summary>
    /// Gets or sets the opacity of the node and its subtree, from 0 to 1.
    /// </summary>
    public float Opacity
    {
        get => _opacity;
        internal set => SetScope(value, _transform);
    }

    /// <summary>
    /// Gets or sets the transform of the node and its subtree, about the center of the node's border box; <see langword="null"/>
    /// for none. It changes no layout.
    /// </summary>
    public Matrix3x2? Transform
    {
        get => _transform;
        internal set => SetScope(_opacity, value);
    }

    /// <summary>
    /// Gets or sets the rounded rectangle cut out of the node and its subtree, from the node's border box; <see langword="null"/>
    /// for none (design §5.0, "The clip that cuts out", row R11).
    /// </summary>
    public NodeClipOut? ClipOut
    {
        get => _clips?.CutOut;
        internal set => SetClipOut(value);
    }

    /// <summary>
    /// Gets the node's clips, or <see langword="null"/> when it never had one: the cut-out above, and the path the node and its subtree
    /// are cut to (design §5.0, "An element's clip to a path", row R5).
    /// </summary>
    public NodeClips? Clips => _clips;

    /// <summary>
    /// Gets a value indicating whether the node has an opacity below 1, a transform, or a clip of its own, so that the draw stage
    /// pushes a scope around its subtree. The draw stage reads it instead of the two values, which a frame would otherwise copy for every node (row V1c).
    /// </summary>
    internal bool Scoped { get; private set; }

    /// <summary>
    /// Gets or sets the width and the height the draw stage reads as the node's own box in place of its layout's, from the same top
    /// left (design §5.0, "The drawn size", row R14); <see langword="null"/> for none. The layout, and the children's places in it,
    /// do not change.
    /// </summary>
    public NodeDrawnSize? DrawnSize
    {
        get => _rare?.DrawnSize;
        internal set => SetRare(value, TextShadows);
    }

    /// <summary>
    /// Gets or sets the looks of the node's pseudo-states; <see langword="null"/> for none.
    /// </summary>
    public PseudoStyles? States { get; internal set; }

    /// <summary>
    /// Gets or sets the paint values that follow their changes over a duration (design §2.14); <see langword="null"/> for none.
    /// </summary>
    internal NodeTransitions? Transitions { get; set; }

    /// <summary>
    /// Gets or sets how far a <c>Show</c>'s part is in, 0 to 1 (design §2.14, "The entry and exit of Show"): it multiplies the
    /// opacity, apart from the node's own; 1 when the node is no entering or leaving part.
    /// </summary>
    internal float Presence
    {
        get => _rare?.Presence ?? 1;
        set => RareFor(value != 1)?.Presence = value;
    }

    /// <summary>
    /// Gets or sets where the part is when it is wholly out, in logical pixels: the node is moved by it times 1 − <see cref="Presence"/>.
    /// </summary>
    internal Vector2 PresenceOffset
    {
        get => _rare?.PresenceOffset ?? Vector2.Zero;
        set => RareFor(value != Vector2.Zero)?.PresenceOffset = value;
    }

    /// <summary>
    /// Gets or sets a value indicating whether <see cref="PresenceOffset"/> is in parts of the node's laid-out size rather than in
    /// logical pixels (<see cref="ShowMotion.FadeSlideBySize"/>).
    /// </summary>
    internal bool PresenceBySize
    {
        get => _rare?.PresenceBySize ?? false;
        set => RareFor(value)?.PresenceBySize = value;
    }

    /// <summary>
    /// Gets or sets the node's scale when the part is wholly out (<see cref="ShowMotion.OutScale"/>): the node is scaled about its
    /// center by it, moved toward 1 by <see cref="Presence"/>.
    /// </summary>
    internal float PresenceScale
    {
        get => _rare?.PresenceScale ?? 1;
        set => RareFor(value != 1)?.PresenceScale = value;
    }

    // The rare look, made for a value that is not the default; none while it was never made and the value is the default.
    private NodeRareLook? RareFor(bool isSet) => isSet ? _rare ??= new NodeRareLook() : _rare;

    // The record of the two is made for the first of them, and stays.
    private void SetRare(NodeDrawnSize? drawnSize, TextShadows? textShadows)
    {
        if (_rare is null && drawnSize is null && textShadows is null)
        {
            return;
        }

        _rare ??= new NodeRareLook();
        (_rare.DrawnSize, _rare.TextShadows) = (drawnSize, textShadows);
    }

    /// <summary>
    /// Sets the path the node is cut to.
    /// </summary>
    /// <param name="path">The path; <see langword="null"/> for none.</param>
    /// <returns>Whether anything changed.</returns>
    internal bool SetClipPath(PathGeometry? path)
    {
        if (path is null && _clips is null)
        {
            return false;
        }

        bool isChanged = (_clips ??= new NodeClips()).SetPath(path);
        SetScope(_opacity, _transform);
        return isChanged;
    }

    /// <summary>
    /// Sets the function that writes the path the node is cut to for its size.
    /// </summary>
    /// <param name="shape">The function.</param>
    /// <param name="fillRule">Which points are inside the path.</param>
    /// <returns>Whether anything changed.</returns>
    internal bool SetClipShape(ClipShape shape, FillRule fillRule)
    {
        bool isChanged = (_clips ??= new NodeClips()).SetShape(shape, fillRule);
        SetScope(_opacity, _transform);
        return isChanged;
    }

    private void SetClipOut(NodeClipOut? value)
    {
        if (value is not null || _clips is not null)
        {
            (_clips ??= new NodeClips()).CutOut = value;
            SetScope(_opacity, _transform);
        }
    }

    private void SetScope(float opacity, Matrix3x2? transform)
    {
        _opacity = opacity;
        _transform = transform;
        Scoped = opacity != 1 || transform is not null || _clips is { CutOut: not null } or { IsCutToPath: true };
    }
}

/// <summary>
/// The parts of a node's look that few nodes have, so that the look of the others does not grow by them (design §5.0, "The look of a
/// box is one reference"): the drawn size, the text's shadows, the box's shadow, and the presence of a <c>Show</c>'s part in its
/// motion. A box with a background and no more has no record (row Q32, Issue #1384).
/// </summary>
internal sealed class NodeRareLook
{
    /// <summary>
    /// Gets or sets the drawn size (<see cref="NodeVisual.DrawnSize"/>).
    /// </summary>
    public NodeDrawnSize? DrawnSize { get; set; }

    /// <summary>
    /// Gets or sets the shadows of the subtree's text (<see cref="NodeVisual.TextShadows"/>).
    /// </summary>
    public TextShadows? TextShadows { get; set; }

    /// <summary>
    /// Gets or sets the shadow under the box (<see cref="NodeVisual.Shadow"/>).
    /// </summary>
    public BoxShadow? Shadow { get; set; }

    /// <summary>
    /// Gets or sets how far a <c>Show</c>'s part is in (<see cref="NodeVisual.Presence"/>).
    /// </summary>
    public float Presence { get; set; } = 1;

    /// <summary>
    /// Gets or sets where the part is when it is wholly out (<see cref="NodeVisual.PresenceOffset"/>).
    /// </summary>
    public Vector2 PresenceOffset { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the offset is in parts of the node's size (<see cref="NodeVisual.PresenceBySize"/>).
    /// </summary>
    public bool PresenceBySize { get; set; }

    /// <summary>
    /// Gets or sets the node's scale when the part is wholly out (<see cref="NodeVisual.PresenceScale"/>).
    /// </summary>
    public float PresenceScale { get; set; } = 1;
}

/// <summary>
/// The rounded rectangle a node cuts out of itself and its subtree (design §5.0, "The clip that cuts out", row R11): its place from
/// the node's border box and its size, in logical pixels, and its corner radii. Its width and height are above 0.
/// </summary>
/// <param name="box">The rectangle, from the top left of the node's border box.</param>
/// <param name="radii">The radius of each corner.</param>
internal sealed class NodeClipOut(Rect box, CornerRadii radii)
{
    /// <summary>
    /// Gets the rectangle, from the top left of the node's border box.
    /// </summary>
    public Rect Box { get; } = box;

    /// <summary>
    /// Gets the radius of each corner.
    /// </summary>
    public CornerRadii Radii { get; } = radii;
}

/// <summary>
/// The mark of a child of a strip's item, or of a table row's cell, that stays at the visible start of its span (<see
/// cref="ElementExtensions.PinToSpanStart"/>), with the shift the accessibility tree took last, so that a scroll that leaves the
/// shift marks nothing.
/// </summary>
internal sealed class SpanPin
{
    /// <summary>
    /// Gets or sets the shift the accessibility tree last placed the node, or a node inside it, with.
    /// </summary>
    public float Taken { get; set; }

    /// <summary>
    /// Returns how far the draw, the hit test, and the accessibility tree move a marked child across: by min(edge − the item's
    /// start, the item's length − the child's length), and at least 0 (design §3.4, "項目の中の子を、見えている始まりの端に留める");
    /// the item is the strip's item or the cell the child is in, and the edge the viewport's start, or the frozen columns' end when
    /// columns are frozen. A child of a frozen column's cell, which stays itself, and a node in neither are not moved.
    /// </summary>
    /// <param name="tree">The tree.</param>
    /// <param name="child">A live node with the mark.</param>
    /// <returns>The shift, in logical pixels.</returns>
    public static float ShiftOf(UiTree tree, NodeHandle child)
    {
        NodeHandle item = tree.Nodes.GetRef(child).Parent;
        NodeHandle holder = item.IsNone ? default : tree.Nodes.GetRef(item).Parent;
        if (holder.IsNone)
        {
            return 0;
        }

        float edge;
        switch (tree.Nodes.GetRef(holder).Layout.Style.Algorithm)
        {
            case LayoutAlgorithm.Spans { Host: { } strip }:
                edge = strip.PinEdge;
                break;
            case LayoutAlgorithm.Cells { Host: { } row } when !row.IsFrozen(item):
                edge = row.PinEdge;
                break;
            default:
                return 0;
        }

        Rect box = tree.Nodes.GetRef(item).Layout.Rect;
        return Math.Max(0, Math.Min(edge - box.X, box.Width - tree.Nodes.GetRef(child).Layout.Rect.Width));
    }

    /// <summary>
    /// Marks the marked children of a strip's items, or of a row's cells, for the accessibility tree, when their shift is not the one
    /// it took: their boxes there are where they are drawn.
    /// </summary>
    /// <param name="tree">The tree.</param>
    /// <param name="holder">The live strip or row.</param>
    public static void MarkIn(UiTree tree, NodeHandle holder)
    {
        for (NodeHandle item = tree.Nodes.GetRef(holder).FirstChild; !item.IsNone; item = tree.Nodes.GetRef(item).NextSibling)
        {
            for (NodeHandle child = tree.Nodes.GetRef(item).FirstChild; !child.IsNone; child = tree.Nodes.GetRef(child).NextSibling)
            {
                if (tree.SpanPinOf(child) is { } pin && !ShiftOf(tree, child).Equals(pin.Taken))
                {
                    tree.MarkAccessibilityMoved(child);
                }
            }
        }
    }
}

/// <summary>
/// The width and the height a node is drawn, hit, and given to assistive technology at in place of its layout's (design §5.0, "The
/// drawn size", row R14). An axis that is NaN keeps the layout's; the other is 0 or more and finite. The tree makes one at a node's
/// first drawn size and writes it again after, so that a change allocates nothing.
/// </summary>
internal sealed class NodeDrawnSize
{
    /// <summary>
    /// Gets or sets the width; NaN for the layout's.
    /// </summary>
    public float Width { get; internal set; } = float.NaN;

    /// <summary>
    /// Gets or sets the height; NaN for the layout's.
    /// </summary>
    public float Height { get; internal set; } = float.NaN;

    /// <summary>
    /// Returns a box with this size on each axis that has one, at the box's top left.
    /// </summary>
    /// <param name="box">The node's box as the layout gave it.</param>
    /// <returns>The box the node is drawn at.</returns>
    public Rect Apply(Rect box) => new(box.X, box.Y, float.IsNaN(Width) ? box.Width : Width, float.IsNaN(Height) ? box.Height : Height);
}

/// <summary>
/// Draws a node's content of the user's (design §5.0, "The draw stage and the frame drive").
/// </summary>
/// <param name="context">The context to draw and write hit regions in.</param>
/// <param name="bounds">The node's border box, in absolute logical pixels.</param>
public delegate void DrawFunc(DrawingContext context, Rect bounds);
