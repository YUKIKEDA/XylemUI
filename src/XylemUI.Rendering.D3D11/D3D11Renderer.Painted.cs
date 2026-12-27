using System.Numerics;
using System.Runtime.CompilerServices;
using TerraFX.Interop.DirectX;
using XylemUI.Text;

namespace XylemUI.Rendering.D3D11;

// The paths painted on the CPU (design §5.0, "Small paths painted once"; row R5): the images in the glyph atlas of small ones that do not
// change, and, until the paths' shaders are ready, each of the others for its draw.
public sealed unsafe partial class D3D11Renderer
{
    private PathImages? _pathImages;
    private PaintedTexture _painted;

    // Whether a list is drawn into an image, whose paths are painted as they are: nothing draws it again when the shaders are ready.
    private bool _capturing;

    /// <summary>
    /// Gets the forms of the paths, or null before the first.
    /// </summary>
    internal PathImages? PathImages => _pathImages;

    /// <summary>
    /// Gets the paths' shaders of the renderer's device.
    /// </summary>
    internal PathShaders PathShaders => _resources!.Paths;

    // Lets the memory go that painting paths for their draws took, at the first draw with the shaders ready.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private void FreePainted()
    {
        if (_resources!.Paths.IsReady)
        {
            _painted.Dispose();
            _pathImages!.Trim();
        }
    }

    // Decides how the paths of a list are drawn, and paints the new images into the atlas before it is uploaded.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private void PreparePaths(DisplayList list, GlyphAtlas? atlas)
    {
        PathShaders shaders = _resources!.Paths;
        shaders.Make(_device, _pixelShaders!);
        _pathImages ??= new PathImages();
        _pathImages.Prepare(list, atlas, shaders.IsReady);
    }

    // The part of a path's box that is in a target, in the frame's pixels: left, top, width, and height.
    private static Vector4 PaintedPart(in PathRecord record, in Vector4 target)
    {
        float left = MathF.Max(record.PlaceLeft, target.X);
        float top = MathF.Max(record.PlaceTop, target.Y);
        float right = MathF.Min(record.PlaceLeft + record.PlaceWidth, target.X + target.Z);
        float bottom = MathF.Min(record.PlaceTop + record.PlaceHeight, target.Y + target.W);
        return new Vector4(left, top, right - left, bottom - top);
    }

    // The instance of a painted path, on whole pixels, and its three rows, as QuadShaders' PSPainted reads them. One that is not in the atlas
    // is a draw of its own, whose layer is the path's index. Returns the next instance.
    private int WritePainted<TMode>(
        in PathCommand command,
        Span<QuadInstance> destination,
        int i,
        Span<Vector4> rows,
        int row,
        ref int draws,
        float alpha,
        in Vector4 move,
        Span<StateRef> stream,
        int state,
        in Vector4 target
    )
        where TMode : struct, IListMode
    {
        ref readonly PathRecord record = ref command.Record;
        bool isImage = record.Form == PathForm.Image;
        Vector4 rect = isImage ? new Vector4(record.PlaceLeft, record.PlaceTop, record.PlaceWidth, record.PlaceHeight) : PaintedPart(record, target);
        if (record.Form == PathForm.None || !(rect.Z > 0 && rect.W > 0))
        {
            return i;
        }

        int layer = isImage ? -1 : command.Index;
        bool stated = TMode.States && state >= 0;
        draws = stated ? AddToStated(draws, i, PixelKind.Painted, stream, layer) : AddToDraw(draws, i, PixelKind.Painted, layer);
        _ = Matrix3x2.Invert(record.Transform, out Matrix3x2 inverse);
        rows[row] = new Vector4(inverse.M11, inverse.M12, inverse.M21, inverse.M22);
        rows[row + 1] = new Vector4(BrushRow(record.Brush), inverse.M31, inverse.M32, 0);
        rows[row + 2] = record.Box - new Vector4(move.X, move.Y, 0, 0);

        // A text scale of 0 is a quad in physical pixels, which the state's transform leaves (VSStated).
        Stated<TMode>(stream, i, state, 0);
        destination[i++] = new QuadInstance
        {
            Rect = rect - new Vector4(move.X, move.Y, 0, 0),
            Color = Faded<TMode>(record.Brush >= 0 ? Opaque : command.Color, alpha),
            AtlasOrigin = isImage ? (uint)record.Image.X | ((uint)record.Image.Y << 16) : 0,
            Page = isImage ? (uint)record.Image.Page : 0,
            Shape = (uint)row,
        };
        return i;
    }

    // Paints a path and draws it. The next one is painted over it: the context keeps the order.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private void DrawPainted(DisplayList list, in DrawRange draw, in Vector4 target)
    {
        ref readonly PathRecord record = ref list.Paths[draw.Layer];
        Vector4 part = PaintedPart(record, target);
        int width = (int)part.Z;
        int height = (int)part.W;
        ReadOnlySpan<byte> pixels = _pathImages!.Paint(list, record, part, _capturing);
        _painted.Write(_device, _context, pixels, width, height);
        ID3D11ShaderResourceView* view = _painted.View;
        _context->PSSetShaderResources(0, 1, &view);
        _context->DrawInstanced(4, (uint)draw.Count, 0, (uint)draw.Start);
        view = _grayAtlas.View;
        _context->PSSetShaderResources(0, 1, &view);
    }
}
