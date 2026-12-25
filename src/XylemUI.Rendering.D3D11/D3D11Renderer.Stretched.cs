using System.Numerics;
using TerraFX.Interop.DirectX;

namespace XylemUI.Rendering.D3D11;

// The runs of stretched glyphs (StretchedGlyph, design §5.0.3; the shadows of text, roadmap row T14).
public sealed unsafe partial class D3D11Renderer
{
    private readonly StretchedShaders _stretched = new();

    // The vertex shader of a draw, with its input layout: outside states, in one, or a stretched glyph's outside states. Inside a
    // state, a stretched glyph's quad is a state's.
    private enum VertexKind : byte
    {
        Plain,
        Stated,
        Stretched,
    }

    private static VertexKind VertexOf(in DrawRange draw) =>
        draw.Stated ? VertexKind.Stated
        : draw.Pixel == PixelKind.Stretched ? VertexKind.Stretched
        : VertexKind.Plain;

    private void BindVertex(VertexKind kind)
    {
        _context->IASetInputLayout(kind == VertexKind.Stated ? Stated().Layout : _inputLayout);
        _context->VSSetShader(
            kind switch
            {
                VertexKind.Stated => Stated().Vertex,
                VertexKind.Stretched => _stretched.Vertex(_device),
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
        draws = stated ? AddToStated(draws, i, PixelKind.Stretched, stream) : AddToDraw(draws, i, PixelKind.Stretched);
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

    /// <summary>
    /// Makes the vertex shader of stretched glyphs, which <see cref="StretchedShaders"/> keeps.
    /// </summary>
    /// <param name="device">The device.</param>
    /// <param name="entry">The entry point, NUL-terminated.</param>
    /// <param name="source">The HLSL source.</param>
    /// <returns>The shader.</returns>
    internal static ID3D11VertexShader* CreateStretchedVertexShader(ID3D11Device* device, ReadOnlySpan<byte> entry, ReadOnlySpan<byte> source)
    {
        ID3DBlob* code = Compile(entry, QuadShaders.VertexTarget, source: source);
        try
        {
            ID3D11VertexShader* shader;
            HResults.ThrowIfFailed(
                device->CreateVertexShader(code->GetBufferPointer(), code->GetBufferSize(), null, &shader),
                "ID3D11Device::CreateVertexShader"
            );
            return shader;
        }
        finally
        {
            _ = code->Release();
        }
    }
}
