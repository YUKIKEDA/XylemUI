using System.Numerics;
using XylemUI.Text;

namespace XylemUI;

/// <summary>
/// What a node's drawing function writes with (design §5.0, "Hit regions and DrawingContext"; row R4e): the display list's commands,
/// under the same names, and the node's hit regions. Scopes end with <c>using</c> on the <see cref="DrawingScope"/> a push returns.
/// It is called each time the display list is built, so what it draws and where it is hit are made again together.
/// </summary>
/// <remarks>
/// The framework makes it for the node it draws (row V1); it holds the list and the node and allocates nothing.
/// </remarks>
public readonly ref struct DrawingContext
{
    private readonly DisplayList _list;
    private readonly NodeHandle _node;
    private readonly WindowFrames? _frames;
    private readonly Color _text;

    /// <summary>
    /// Initializes a new instance of the <see cref="DrawingContext"/> struct for a node.
    /// </summary>
    /// <param name="list">The display list of the frame.</param>
    /// <param name="node">The node drawn, whose hit regions it writes.</param>
    /// <param name="frames">The window's frames, whose tree's text tools and glyph atlas lay out and draw a <see cref="TextLayout"/>;
    /// <see langword="null"/> for a context with no window, which draws no text layout.</param>
    /// <param name="text">The text color the draw stage resolved for the node (its ancestors' and its own <c>Foreground</c> and
    /// pseudo-states, design §5.0, "The color of text"), which a text layout whose style has no color is drawn in.</param>
    internal DrawingContext(DisplayList list, NodeHandle node, WindowFrames? frames = null, Color text = default)
    {
        _list = list;
        _node = node;
        _frames = frames;
        _text = text;
    }

    /// <summary>
    /// Shapes a text layout and breaks it into lines at a width (design §3.2, "Text from a draw function"). The same text, style, and
    /// width hit its caches.
    /// </summary>
    /// <param name="layout">The text.</param>
    /// <param name="maxWidth">The width the lines break at, in logical pixels; <see cref="float.PositiveInfinity"/> for the hard
    /// breaks only.</param>
    /// <returns>The size of the lines' box, in logical pixels.</returns>
    /// <exception cref="InvalidOperationException">The window's tree has no text tools, or the context has no window.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="maxWidth"/> is negative or not a number.</exception>
    public Size LayoutText(TextLayout layout, float maxWidth)
    {
        ArgumentNullException.ThrowIfNull(layout);
        if (!(maxWidth >= 0))
        {
            throw new ArgumentOutOfRangeException(nameof(maxWidth), maxWidth, "The width is a number at or above 0.");
        }

        TextContext context = _frames?.Tree.Text
            ?? throw new InvalidOperationException("The window's tree has no text tools to lay the text out with.");
        if (layout.Placed is { } placed && !LayoutEngine.IsShaped(layout.Leaf))
        {
            placed.Forget();
        }

        Size size = LayoutEngine.LayOutText(context, layout.Leaf, maxWidth);
        layout.Laid = true;
        layout.LaidWidth = maxWidth;
        return size;
    }

    /// <summary>
    /// Draws the lines <see cref="LayoutText"/> made last, with the top left of their box at a point, in the color of the layout's
    /// style; a style with no color draws in the text color the node drawn resolves (its ancestors' and its own <c>Foreground</c>
    /// and pseudo-states; for a text node, its own color first, as its own text takes, design §5.0, "The color of text").
    /// </summary>
    /// <param name="layout">The text.</param>
    /// <param name="x">The left edge, in logical pixels.</param>
    /// <param name="y">The top edge.</param>
    /// <exception cref="InvalidOperationException">The text was not laid out since it last changed, or the context has no window.</exception>
    public void DrawText(TextLayout layout, float x, float y)
    {
        ArgumentNullException.ThrowIfNull(layout);
        DrawText(layout, x, y, layout.Leaf.Color ?? _text);
    }

    /// <summary>
    /// Draws the lines <see cref="LayoutText"/> made last, with the top left of their box at a point, in a color given over the
    /// style's.
    /// </summary>
    /// <param name="layout">The text.</param>
    /// <param name="x">The left edge, in logical pixels.</param>
    /// <param name="y">The top edge.</param>
    /// <param name="color">The color of the text.</param>
    /// <exception cref="InvalidOperationException">The text was not laid out since it last changed, or the context has no window.</exception>
    public void DrawText(TextLayout layout, float x, float y, Color color)
    {
        ArgumentNullException.ThrowIfNull(layout);
        if (!layout.Laid || _frames is null)
        {
            throw new InvalidOperationException("The text is laid out with LayoutText before it is drawn.");
        }

        if (_frames.Tree.Text is { } context)
        {
            // A text the app keeps may have been shaped before the fonts changed: it is shaped and broken again at the width it was
            // laid out at, so that it never draws with a font the OS removed, which is closed once the windows drew (design §4.5,
            // "フォントを持つ物と、閉じた後も安全な形"). The glyphs it placed are of the old fonts, and are placed again. So is a text whose
            // direction changed since, which may put its parts in another order (design §4.2).
            if (!LayoutEngine.IsShaped(layout.Leaf))
            {
                layout.Placed?.Forget();
                _ = LayoutEngine.LayOutText(context, layout.Leaf, layout.LaidWidth);
            }

            // The alignment may have changed since, which needs no other layout (TextLayout.SetAlignment). The places kept for a text of
            // one line stay right: its line is the last, which is never widened.
            LayoutEngine.JustifyLines(context, layout.Leaf);
        }

        _frames.DrawLaidText(layout, x, y, color);
    }

    /// <summary>
    /// Appends the hit region of the node drawn: a rectangle with rounded corners, given in logical pixels, in the clips and the
    /// transform open now. A point hits it where a shape of the same rectangle covers half a pixel or more (design §7, "Hit
    /// testing").
    /// </summary>
    /// <param name="x">The left edge, in logical pixels.</param>
    /// <param name="y">The top edge.</param>
    /// <param name="width">The width.</param>
    /// <param name="height">The height.</param>
    /// <param name="radii">The radius of each corner; when the two on a side sum past it, all are scaled down as CSS does.</param>
    /// <exception cref="ArgumentOutOfRangeException">
    /// An edge is not a number, or the width, the height, or a radius is negative or not a number.
    /// </exception>
    public void HitRegion(float x, float y, float width, float height, in CornerRadii radii) => _list.HitRegion(_node, x, y, width, height, radii);

    /// <inheritdoc cref="DisplayList.FillPath(PathGeometry, in Paint)"/>
    public void FillPath(PathGeometry path, in Paint fill) => _list.FillPath(path, fill);

    /// <inheritdoc cref="DisplayList.DrawPath(PathGeometry, in Stroke)"/>
    public void DrawPath(PathGeometry path, in Stroke stroke) => _list.DrawPath(path, stroke);

    /// <summary>
    /// Writes a hit region of the node: the inside of a path, given in logical pixels, in the clips and the transform open now. A point on
    /// an edge hits, and one in a hole of the path does not.
    /// </summary>
    /// <param name="path">The path. One that is written again is hit as it is now.</param>
    public void HitRegion(PathGeometry path) => _list.HitRegion(_node, path);

    /// <summary>
    /// Writes a hit region of the node: a line along a path, given in logical pixels, in the clips and the transform open now. The spaces
    /// between its dashes do not hit.
    /// </summary>
    /// <param name="path">The path. One that is written again is hit as it is now.</param>
    /// <param name="stroke">The line. For a thin line that is easy to press, pass a wider one than is drawn.</param>
    /// <exception cref="ArgumentOutOfRangeException">
    /// The width is negative or not a finite number, or the miter limit is less than 1 or not a finite number.
    /// </exception>
    /// <exception cref="ArgumentException">A length of the dashes is negative or not a finite number, or all are 0.</exception>
    public void HitRegion(PathGeometry path, in Stroke stroke) => _list.HitRegion(_node, path, stroke);

    /// <inheritdoc cref="DisplayList.NativeView(INativeView, float, float, float, float, NodeHandle)"/>
    internal void NativeView(INativeView view, float x, float y, float width, float height) => _list.NativeView(view, x, y, width, height, _node);

    /// <inheritdoc cref="DisplayList.PushOpacity(float)"/>
    /// <returns>The scope, whose <see cref="DrawingScope.Dispose"/> ends the group.</returns>
    public DrawingScope PushOpacity(float alpha)
    {
        _list.PushOpacity(alpha);
        return new DrawingScope(_list);
    }

    /// <inheritdoc cref="DisplayList.PushClip(float, float, float, float, in CornerRadii)"/>
    /// <returns>The scope, whose <see cref="DrawingScope.Dispose"/> ends the clip.</returns>
    public DrawingScope PushClip(float x, float y, float width, float height, in CornerRadii radii)
    {
        _list.PushClip(x, y, width, height, radii);
        return new DrawingScope(_list);
    }

    /// <inheritdoc cref="DisplayList.PushClip(PathGeometry)"/>
    /// <returns>The scope, whose <see cref="DrawingScope.Dispose"/> ends the clip.</returns>
    public DrawingScope PushClip(PathGeometry path)
    {
        _list.PushClip(path);
        return new DrawingScope(_list);
    }

    /// <inheritdoc cref="DisplayList.PushClipOut(float, float, float, float, in CornerRadii)"/>
    /// <returns>The scope, whose <see cref="DrawingScope.Dispose"/> ends the clip.</returns>
    public DrawingScope PushClipOut(float x, float y, float width, float height, in CornerRadii radii)
    {
        _list.PushClipOut(x, y, width, height, radii);
        return new DrawingScope(_list);
    }

    /// <inheritdoc cref="DisplayList.PushTransform(in Matrix3x2)"/>
    /// <returns>The scope, whose <see cref="DrawingScope.Dispose"/> ends the transform.</returns>
    public DrawingScope PushTransform(in Matrix3x2 transform)
    {
        _list.PushTransform(transform);
        return new DrawingScope(_list);
    }

    /// <inheritdoc cref="DisplayList.FillRect(float, float, float, float, Color)"/>
    public void FillRect(float x, float y, float width, float height, Color color) => _list.FillRect(x, y, width, height, color);

    /// <inheritdoc cref="DisplayList.DrawSurface"/>
    internal void DrawSurface(float x, float y, float width, float height, ExternalSurface surface, System.Numerics.Vector4 source) =>
        _list.DrawSurface(x, y, width, height, surface, source);

    /// <inheritdoc cref="DisplayList.DrawImage(float, float, float, float, ImageHandle, System.Numerics.Vector4)"/>
    internal void DrawImage(float x, float y, float width, float height, ImageHandle image, System.Numerics.Vector4 source) =>
        _list.DrawImage(x, y, width, height, image, source);

    /// <inheritdoc cref="DisplayList.FillRect(float, float, float, float, in Paint, in CornerRadii, Border?)"/>
    public void FillRect(float x, float y, float width, float height, in Paint fill, in CornerRadii radii, Border? border = null) =>
        _list.FillRect(x, y, width, height, fill, radii, border);

    /// <inheritdoc cref="DisplayList.FillLine(float, float, float, float, LineAxis, in Paint, in CornerRadii, bool)"/>
    public void FillLine(
        float x,
        float y,
        float width,
        float height,
        LineAxis axis,
        in Paint fill,
        in CornerRadii radii = default,
        bool fromEnd = false
    ) => _list.FillLine(x, y, width, height, axis, fill, radii, fromEnd);

    /// <inheritdoc cref="DisplayList.DrawShadow(float, float, float, float, in CornerRadii, in BoxShadow)"/>
    public void DrawShadow(float x, float y, float width, float height, in CornerRadii radii, in BoxShadow shadow) =>
        _list.DrawShadow(x, y, width, height, radii, shadow);

    /// <inheritdoc cref="DisplayList.DrawShadow(PathGeometry, in PathShadow)"/>
    public void DrawShadow(PathGeometry path, in PathShadow shadow) => _list.DrawShadow(path, shadow);

    /// <inheritdoc cref="DisplayList.DrawLine(float, float, float, float, in Stroke)"/>
    public void DrawLine(float x1, float y1, float x2, float y2, in Stroke stroke) => _list.DrawLine(x1, y1, x2, y2, stroke);

    /// <inheritdoc cref="DisplayList.FillEllipse(float, float, float, float, in Paint)"/>
    public void FillEllipse(float centerX, float centerY, float radiusX, float radiusY, in Paint fill) =>
        _list.FillEllipse(centerX, centerY, radiusX, radiusY, fill);

    /// <inheritdoc cref="DisplayList.DrawEllipse(float, float, float, float, in Stroke)"/>
    public void DrawEllipse(float centerX, float centerY, float radiusX, float radiusY, in Stroke stroke) =>
        _list.DrawEllipse(centerX, centerY, radiusX, radiusY, stroke);

    /// <inheritdoc cref="DisplayList.DrawArc(float, float, float, float, float, in Stroke)"/>
    public void DrawArc(float centerX, float centerY, float radius, float startAngle, float sweepAngle, in Stroke stroke) =>
        _list.DrawArc(centerX, centerY, radius, startAngle, sweepAngle, stroke);

    /// <inheritdoc cref="DisplayList.FillSector(float, float, float, float, float, in Paint)"/>
    public void FillSector(float centerX, float centerY, float radius, float startAngle, float sweepAngle, in Paint fill) =>
        _list.FillSector(centerX, centerY, radius, startAngle, sweepAngle, fill);

    /// <inheritdoc cref="DisplayList.GlyphRun(ReadOnlySpan{GlyphInstance}, Color, GlyphCoverage)"/>
    public void GlyphRun(ReadOnlySpan<GlyphInstance> glyphs, Color color, GlyphCoverage coverage = GlyphCoverage.Gray) =>
        _list.GlyphRun(glyphs, color, coverage);

    /// <inheritdoc cref="DisplayList.DrawText(ReadOnlySpan{ShapedGlyph}, Font, float, GlyphAtlas, float, float, Color, GlyphCoverage, bool)"/>
    public float DrawText(
        ReadOnlySpan<ShapedGlyph> glyphs,
        Font font,
        float size,
        GlyphAtlas atlas,
        float x,
        float baseline,
        Color color,
        GlyphCoverage coverage = GlyphCoverage.Gray,
        bool aliased = false
    ) => _list.DrawText(glyphs, font, size, atlas, x, baseline, color, coverage, aliased);

    /// <inheritdoc cref="DisplayList.DrawText(ReadOnlySpan{ShapedGlyph}, Font, float, GlyphAtlas, float, float, GradientBrush, float, float, float, float, GlyphCoverage, bool)"/>
    public float DrawText(
        ReadOnlySpan<ShapedGlyph> glyphs,
        Font font,
        float size,
        GlyphAtlas atlas,
        float x,
        float baseline,
        GradientBrush brush,
        float boxX,
        float boxY,
        float boxWidth,
        float boxHeight,
        GlyphCoverage coverage = GlyphCoverage.Gray,
        bool aliased = false
    ) => _list.DrawText(glyphs, font, size, atlas, x, baseline, brush, boxX, boxY, boxWidth, boxHeight, coverage, aliased);
}
