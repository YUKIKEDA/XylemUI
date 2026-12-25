using TerraFX.Interop.DirectX;

namespace XylemUI.Rendering.D3D11;

/// <summary>
/// The shaders of stretched glyphs (<see cref="StretchedGlyph"/>, design §5.0.3, "Text whose scale moves"; the shadows of text,
/// roadmap row T14). They are compiled at the first frame that draws one, so that an app without them compiles nothing more, and
/// the renderers of a device share them.
/// </summary>
/// <remarks>
/// The image is read between its four nearest texels, and the place read is kept from the middle of its first texel to the middle of
/// its last: a neighbor on the page is not read, and the edge does not fade. The coverage is not corrected for the color, as text's is
/// (design §4.8). The instance's <c>Shape</c> holds the image's width in the low 16 bits and its height in the high 16.
/// </remarks>
internal sealed unsafe class StretchedShaders : IDisposable
{
    private ID3D11VertexShader* _vertex;
    private ID3D11PixelShader* _pixel;
    private ID3D11PixelShader* _statedPixel;

    /// <summary>
    /// Gets the HLSL source, which follows <see cref="QuadShaders.Source"/> and uses its registers, its structs, and its macros.
    /// </summary>
    public static ReadOnlySpan<byte> Source =>
        """

            #ifdef STATED
            #define STRETCHED_IN StatedOut
            float2 PlaceIn(StatedOut input) { return (input.local - input.rect.xy) / input.rect.zw; }
            #else
            #define STRETCHED_IN StretchedOut
            struct StretchedOut
            {
                float4 position : SV_Position; float4 color : COLOR; nointerpolation int4 atlas : ATLAS; nointerpolation uint shape : SHAPE;
                float2 place : PLACE;
            };
            StretchedOut VSStretched(VertexIn input)
            {
                float2 corner = float2(input.vertexId & 1, input.vertexId >> 1);
                float2 pixel = input.rect.xy + corner * input.rect.zw;
                StretchedOut output;
                output.position = float4(pixel.x * InverseSize.x * 2 - 1, 1 - pixel.y * InverseSize.y * 2, 0, 1);
                uint c = input.color;
                output.color = float4(c & 0xFF, (c >> 8) & 0xFF, (c >> 16) & 0xFF, c >> 24) / 255.0;
                output.atlas = int4(input.atlasOrigin & 0xFFFF, input.atlasOrigin >> 16, input.page, 0);
                output.shape = input.shape;
                output.place = corner;
                return output;
            }
            float2 PlaceIn(StretchedOut input) { return input.place; }
            #endif
            float ImageTexel(STRETCHED_IN input, int2 texel) { return Atlas.Load(int4(texel + input.atlas.xy, input.atlas.z, 0)); }
            float4 PSStretched(STRETCHED_IN input) : SV_Target
            {
                STATE_BEGIN(input)
                float2 size = float2(input.shape & 0xFFFF, input.shape >> 16);
                float2 t = clamp(PlaceIn(input) * size - 0.5, 0, size - 1);
                int2 i = int2(t);
                int2 j = min(i + 1, int2(size) - 1);
                float2 f = t - i;
                float top = lerp(ImageTexel(input, i), ImageTexel(input, int2(j.x, i.y)), f.x);
                float bottom = lerp(ImageTexel(input, int2(i.x, j.y)), ImageTexel(input, j), f.x);
                float alpha = input.color.a * lerp(top, bottom, f.y);
            #ifdef STATED
                alpha *= Coverage(input.local, input.rect, 0);
            #endif
                alpha = alpha CLIPPED;
                return float4(input.color.rgb * alpha, alpha);
            }
            """u8;

    /// <summary>
    /// Returns the vertex shader outside clips and transforms, which reads the instance as <see cref="QuadShaders.VertexEntry"/> does,
    /// so that its input layout serves both.
    /// </summary>
    /// <param name="device">The device.</param>
    /// <returns>The shader.</returns>
    public ID3D11VertexShader* Vertex(ID3D11Device* device)
    {
        if (_vertex is null)
        {
            _vertex = ShaderCompiler.CreateVertexShader(device, "VSStretched\0"u8, WithSource());
        }

        return _vertex;
    }

    /// <summary>
    /// Returns the pixel shader.
    /// </summary>
    /// <param name="device">The device.</param>
    /// <param name="stated">Whether the glyphs are inside a clip or a transform.</param>
    /// <returns>The shader.</returns>
    public ID3D11PixelShader* Pixel(ID3D11Device* device, bool stated)
    {
        ref ID3D11PixelShader* shader = ref _pixel;
        if (stated)
        {
            shader = ref _statedPixel;
        }

        if (shader is null)
        {
            shader = ShaderCompiler.CreatePixelShader(device, "PSStretched\0"u8, stated: stated, source: WithSource());
        }

        return shader;
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        if (_vertex is not null)
        {
            _ = _vertex->Release();
        }

        if (_pixel is not null)
        {
            _ = _pixel->Release();
        }

        if (_statedPixel is not null)
        {
            _ = _statedPixel->Release();
        }

        _vertex = null;
        _pixel = null;
        _statedPixel = null;
    }

    private static byte[] WithSource() => [.. QuadShaders.Source, .. Source];
}
