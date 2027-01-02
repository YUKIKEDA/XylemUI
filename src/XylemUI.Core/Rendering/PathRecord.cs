using System.Numerics;
using XylemUI.Text;

namespace XylemUI;

/// <summary>
/// A path in a <see cref="DisplayList"/>: of a command, or of a hit region (design §5.0, "The API of paths"). A path that is written
/// again keeps the points it had when the command was written, in the list's own arrays.
/// </summary>
internal struct PathRecord
{
    /// <summary>The path, and the key of what is computed from it.</summary>
    public PathGeometry Path;

    /// <summary>The path's version when the record was written.</summary>
    public int Version;

    /// <summary>The first of the copied commands, or -1 for a path that does not change, which has no copy.</summary>
    public int VerbStart;

    /// <summary>The number of the copied commands.</summary>
    public int VerbCount;

    /// <summary>The first of the copied points.</summary>
    public int PointStart;

    /// <summary>The number of the copied points.</summary>
    public int PointCount;

    /// <summary>Which points are inside a fill.</summary>
    public FillRule FillRule;

    /// <summary>Whether <see cref="Stroke"/> is drawn, and not the fill.</summary>
    public bool IsStroke;

    /// <summary>The stroke, in logical pixels.</summary>
    public Stroke Stroke;

    /// <summary>The gradient, as an index into the list's brushes, or -1.</summary>
    public int Brush;

    /// <summary>The box the gradient's fractions are of, in physical pixels: left, top, width, and height.</summary>
    public Vector4 Box;

    /// <summary>The top left of what is drawn, in logical pixels of the path.</summary>
    public Vector2 Low;

    /// <summary>The bottom right of what is drawn.</summary>
    public Vector2 High;

    /// <summary>Where the path's origin is, in the commands' physical pixels.</summary>
    public Vector2 Offset;

    /// <summary>Whether a pixel is painted whole when its center is inside, and not at all when it is not.</summary>
    public bool IsAliased;

    /// <summary>Whether what is around the path is drawn, and not its inside: the shape of a shadow.</summary>
    public bool IsCutOut;

    /// <summary>Whether the path is the shape a shadow is blurred from, after the one it is cut out of.</summary>
    public bool IsCast;

    /// <summary>The index of the shadow of a path that <see cref="IsCutOut"/>.</summary>
    public int Shadow;

    /// <summary>How many device pixels one of the commands' pixels is along the side the transform makes shorter, or 0 when it flattens
    /// the plane. At least half the mean of both sides, so that a path squeezed almost flat does not put all its edges in a few cells.</summary>
    public float Span;

    /// <summary>How many device pixels one of the commands' pixels is along the side the transform makes longer, for how finely curves are
    /// cut.</summary>
    public float LongSpan;

    /// <summary>From the commands' physical pixels to those of the frame: the state's transform, or none.</summary>
    public Matrix3x2 Transform;

    /// <summary>How the path is drawn, once <see cref="PathImages.Prepare"/> decided it.</summary>
    public PathForm Form;

    /// <summary>The left edge of the path's box in the frame, on a whole pixel, once <see cref="PathImages.Prepare"/> found it.</summary>
    public float PlaceLeft;

    /// <summary>The top edge of that box.</summary>
    public float PlaceTop;

    /// <summary>The width of that box.</summary>
    public float PlaceWidth;

    /// <summary>The height of that box.</summary>
    public float PlaceHeight;

    /// <summary>The image of a path whose form is <see cref="PathForm.Image"/>.</summary>
    public AtlasImage Image;

    /// <summary>Gets the page of <see cref="Image"/>.</summary>
    public readonly uint ImagePage => (uint)Image.Page;

    /// <summary>Gets the top left of <see cref="Image"/> on its page, as a glyph's quad gives it: the left edge in the low 16 bits.</summary>
    public readonly uint ImageOrigin => (uint)Image.X | ((uint)Image.Y << 16);

    /// <summary>The cells the renderer draws, once <see cref="PathCellBuilder.Prepare"/> gave them, or null for a path that shows nothing.</summary>
    public PathCells? Cells;

    /// <summary>
    /// Gets the most quads the path is drawn with: its cells, and for one that is cut out also the spaces between them, one more in a row
    /// than it has cells, and one above and one below.
    /// </summary>
    public readonly int MostQuads =>
        Cells is null ? 0
        : IsCutOut ? (2 * Cells.Cells.Length) + Cells.Rows + 2
        : Cells.Cells.Length;
}
