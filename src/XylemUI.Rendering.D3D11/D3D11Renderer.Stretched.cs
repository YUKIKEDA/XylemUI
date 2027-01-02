using System.Numerics;
using TerraFX.Interop.DirectX;

namespace XylemUI.Rendering.D3D11;

// The runs of stretched glyphs (StretchedGlyph, design §5.0.3; the shadows of text, roadmap row T14).
public sealed unsafe partial class D3D11Renderer
{
    // The device's, shared by its renderers (D3D11DeviceResources); null while the device is lost.
    private ID3D11VertexShader* _stretchedVertexShader;

    // The vertex shader of a draw, with its input layout: outside states or in one, a stretched glyph's outside states, or a
    // path's outside states or in one (row R5). Inside a state, a stretched glyph's quad is a state's.
    private enum VertexKind : byte
    {
        Plain,
        Stated,
        Stretched,
        Path,
        StatedPath,
    }

    private static VertexKind VertexOf(in DrawRange draw) =>
        draw.Pixel == PixelKind.Path ? (draw.Stated ? VertexKind.StatedPath : VertexKind.Path)
        : draw.Stated ? VertexKind.Stated
        : draw.Pixel == PixelKind.Stretched ? VertexKind.Stretched
        : VertexKind.Plain;

    private void BindVertex(VertexKind kind)
    {
        _context->IASetInputLayout(
            kind switch
            {
                VertexKind.Stated => _statedInputLayout,
                VertexKind.Path => _resources!.Paths.InputLayout,
                VertexKind.StatedPath => _resources!.Paths.StatedInputLayout,
                _ => _inputLayout,
            }
        );
        _context->VSSetShader(
            kind switch
            {
                VertexKind.Stated => _statedVertexShader,
                VertexKind.Stretched => _stretchedVertexShader,
                VertexKind.Path => _resources!.Paths.VertexShader,
                VertexKind.StatedPath => _resources!.Paths.StatedVertexShader,
                _ => _vertexShader,
            },
            null,
            0
        );
    }

    // The instances of a run of stretched glyphs; returns the index after them. As WriteGlyphRun, inside a state the quads are given in
    // the commands' coordinates.
    private int WriteStretched<TMode>(
        ref DisplayListReader reader,
        Span<QuadInstance> destination,
        int i,
        ref int draws,
        float alpha,
        in Vector4 move,
        Span<StateRef> stream,
        int state,
        float textScale
    )
        where TMode : struct, IListMode
    {
        ReadOnlySpan<StretchedGlyph> glyphs = reader.ReadStretchedGlyphs(out Color color);
        bool stated = TMode.States && state >= 0;
        draws = stated ? AddToStated(draws, i, PixelKind.Stretched, stream, state) : AddToDraw(draws, i, PixelKind.Stretched);
        uint packed = Faded<TMode>(color, alpha);
        float unit = stated ? 1 / textScale : 1;
        foreach (ref readonly StretchedGlyph glyph in glyphs)
        {
            Stated<TMode>(stream, i, state, textScale);
            var rect = new Vector4(glyph.X, glyph.Y, glyph.Width, glyph.Height);
            destination[i++] = new QuadInstance
            {
                Rect = stated ? rect * unit : Moved<TMode>(rect, move),
                Color = packed,
                AtlasOrigin = (uint)glyph.AtlasX | ((uint)glyph.AtlasY << 16),
                Page = (uint)glyph.Page,
                Shape = (uint)glyph.ImageWidth | ((uint)glyph.ImageHeight << 16),
            };
        }

        return i;
    }
}
