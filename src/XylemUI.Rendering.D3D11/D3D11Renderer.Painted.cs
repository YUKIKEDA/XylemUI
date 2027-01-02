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

    /// <summary>
    /// Gets the shaders for uneven scales of the renderer's device.
    /// </summary>
    internal UnevenShaders UnevenShaders => _resources!.Uneven;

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
        in PathRecord record,
        int index,
        Color color,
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
        bool isImage = record.Form == PathForm.Image;
        Vector4 rect = isImage ? new Vector4(record.PlaceLeft, record.PlaceTop, record.PlaceWidth, record.PlaceHeight) : PaintedPart(record, target);
        if (record.Form == PathForm.None || !(rect.Z > 0 && rect.W > 0))
        {
            return i;
        }

        int layer = isImage ? -1 : index;
        bool stated = TMode.States && state >= 0;
        draws = stated ? AddToStated(draws, i, PixelKind.Painted, stream, state, layer) : AddToDraw(draws, i, PixelKind.Painted, layer);
        _ = Matrix3x2.Invert(record.Transform, out Matrix3x2 inverse);
        rows[row] = new Vector4(inverse.M11, inverse.M12, inverse.M21, inverse.M22);
        rows[row + 1] = new Vector4(BrushRow(record.Brush), inverse.M31, inverse.M32, 0);
        rows[row + 2] = record.Box - new Vector4(move.X, move.Y, 0, 0);

        // A text scale of 0 is a quad in physical pixels, which the state's transform leaves (VSStated).
        Stated<TMode>(stream, i, state, 0);
        destination[i++] = new QuadInstance
        {
            Rect = rect - new Vector4(move.X, move.Y, 0, 0),
            Color = Faded<TMode>(record.Brush >= 0 ? Opaque : color, alpha),
            AtlasOrigin = isImage ? record.ImageOrigin : 0,
            Page = isImage ? record.ImagePage : 0,
            Shape = (uint)row,
        };
        return i;
    }

    // The band drawn for the blurred shadow of a wavy line until the paths' shaders are ready: the wave's height, in the share of the color
    // the wave covers of it. Painting the blurred wave on the CPU for each frame would stop the window (design §4.8, "文字の影"). A captured
    // list, which nothing draws again, has the wave. The band is whole, so the shape it is cut out under is smaller than nothing
    // (DisplayList.DrawRectShadow). Returns the next instance.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private int WriteBand<TMode>(
        in PathShadowCommand shadow,
        Span<QuadInstance> destination,
        int i,
        Span<Vector4> rows,
        int row,
        ref int draws,
        float alpha,
        in Vector4 move,
        Span<StateRef> stream,
        int state
    )
        where TMode : struct, IListMode
    {
        const float Share = 0.58f;
        ref readonly PathShadowRecord record = ref shadow.Shadow;
        Vector4 band = record.Band;
        float spread = (MathF.Max(band.Z, band.W) * 0.5f) + 64;
        Color color = shadow.Color;
        var even = new Color(color.R, color.G, color.B, (byte)MathF.Round(color.A * Share));
        var command = new ShadowCommand(
            band.X + spread,
            band.Y + spread,
            band.Z - (2 * spread),
            band.W - (2 * spread),
            default,
            even,
            Vector2.Zero,
            record.Sigma,
            spread,
            Inset: false
        );
        bool stated = TMode.States && state >= 0;
        draws = stated ? AddToStated(draws, i, PixelKind.Main, stream, state) : AddToDraw(draws, i, PixelKind.Main);
        Stated<TMode>(stream, i, state, 1);
        destination[i] = WriteShadow<TMode>(command, rows, row, alpha, move);
        _drewBand = true;
        return i + 1;
    }

    // The edges of the layer of a clip to a path, cut to what composites it or paints over it: nothing for a path that shows nothing, and the
    // picture's box for a painted one, which WriteKept covers the layer with.
    private static void CutToPainted(in PathRecord record, ref float left, ref float top, ref float right, ref float bottom)
    {
        if (record.Form == PathForm.None || (record.Form == PathForm.Cells && record.Cells is not { Cells.Length: > 0 }))
        {
            right = left;
        }
        else if (record.Form != PathForm.Cells)
        {
            left = MathF.Max(left, record.PlaceLeft);
            top = MathF.Max(top, record.PlaceTop);
            right = MathF.Min(right, record.PlaceLeft + record.PlaceWidth);
            bottom = MathF.Min(bottom, record.PlaceTop + record.PlaceHeight);
        }
    }

    // The last draw in the layer of a clip to a painted path: the path's picture over all of the layer, which keeps the covered part of what
    // is there (KeepBlend). The layer is then composited as any other. It is in no state: the picture is in the frame's pixels. Returns the
    // next instance.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private int WriteKept(DisplayList list, in GroupState group, Span<QuadInstance> destination, int i, Span<Vector4> rows, int row, ref int draws)
    {
        ref readonly PathRecord record = ref list.Paths[group.Path];
        bool isImage = record.Form == PathForm.Image;
        int layer = isImage ? -1 : group.Path;
        draws = AddRange(
            draws,
            i,
            new DrawRange
            {
                Start = i,
                Pixel = PixelKind.Painted,
                Layer = layer,
                Key = DrawKey(DrawOp.Draw, PixelKind.Painted, layer) | CutKey,
                Keep = true,
            }
        );
        Vector4 place = isImage
            ? new Vector4(record.PlaceLeft, record.PlaceTop, record.PlaceWidth, record.PlaceHeight)
            : PaintedPart(record, group.Bounds);
        rows[row] = default;
        rows[row + 1] = new Vector4(-1, 0, 0, 0);
        rows[row + 2] = default;
        destination[i++] = new QuadInstance
        {
            Rect = place - new Vector4(group.Bounds.X, group.Bounds.Y, 0, 0),
            Color = Opaque.Packed,
            AtlasOrigin = isImage ? record.ImageOrigin : 0,
            Page = isImage ? record.ImagePage : 0,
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
        ReadOnlySpan<byte> pixels = record.IsCutOut
            ? _pathImages!.PaintShadow(list, draw.Layer, part, _capturing)
            : _pathImages!.Paint(list, record, part, _capturing);
        _painted.Write(_device, _context, pixels, width, height);
        ID3D11ShaderResourceView* view = _painted.View;
        _context->PSSetShaderResources(0, 1, &view);
        _context->DrawInstanced(4, (uint)draw.Count, 0, (uint)draw.Start);
        view = _grayAtlas!.View;
        _context->PSSetShaderResources(0, 1, &view);
    }
}
