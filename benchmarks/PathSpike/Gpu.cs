using System.Diagnostics;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using TerraFX.Interop.DirectX;
using TerraFX.Interop.Windows;
using static TerraFX.Interop.DirectX.DirectX;

namespace PathSpike;

/// <summary>What one frame cost, in microseconds, and what it sent and drew.</summary>
internal record struct Cost(double Upload, double Gpu, double Wall, long Bytes, int Draws);

/// <summary>An offscreen D3D11 target that draws the three ways and reads the frame back. No window.</summary>
internal sealed unsafe class Gpu : IDisposable
{
    private const DXGI_FORMAT Color = DXGI_FORMAT.DXGI_FORMAT_R8G8B8A8_UNORM;

    private readonly ID3D11Device* _device;
    private readonly ID3D11DeviceContext* _context;
    private readonly ID3D11Texture2D* _target;
    private readonly ID3D11RenderTargetView* _targetView;
    private readonly ID3D11Texture2D* _readback;
    private readonly ID3D11Buffer* _constants;
    private readonly ID3D11VertexShader* _quadVertex;
    private readonly ID3D11VertexShader* _fanVertex;
    private readonly ID3D11PixelShader* _maskPixel;
    private readonly ID3D11PixelShader*[] _cellPixels = new ID3D11PixelShader*[4];
    private readonly ID3D11PixelShader* _fanPixel;
    private readonly ID3D11InputLayout* _quadLayout;
    private readonly ID3D11InputLayout* _fanLayout;
    private readonly ID3D11BlendState* _blend;
    private readonly ID3D11BlendState* _noColor;
    private readonly ID3D11RasterizerState* _raster;
    private readonly ID3D11DepthStencilState* _count;
    private readonly ID3D11DepthStencilState* _cover;
    private readonly ID3D11DepthStencilState* _plain;
    private readonly ID3D11Query* _disjoint;
    private readonly ID3D11Query* _start;
    private readonly ID3D11Query* _end;
    private readonly ID3D11Query* _done;
    private ID3D11Texture2D* _page;
    private ID3D11ShaderResourceView* _pageView;
    private ID3D11Texture2D* _samples;
    private ID3D11RenderTargetView* _samplesView;
    private ID3D11Texture2D* _stencil;
    private ID3D11DepthStencilView* _stencilView;
    private Dynamic _quads = new(D3D11_BIND_FLAG.D3D11_BIND_VERTEX_BUFFER);
    private Dynamic _corners = new(D3D11_BIND_FLAG.D3D11_BIND_VERTEX_BUFFER);
    private Dynamic _lines = new(D3D11_BIND_FLAG.D3D11_BIND_SHADER_RESOURCE);
    private Dynamic _grid = new(D3D11_BIND_FLAG.D3D11_BIND_SHADER_RESOURCE);
    private Dynamic _clip = new(D3D11_BIND_FLAG.D3D11_BIND_CONSTANT_BUFFER);
    private ID3D11Texture2D* _layer;
    private ID3D11RenderTargetView* _layerTarget;
    private ID3D11ShaderResourceView* _layerView;
    private Dynamic _places = new(D3D11_BIND_FLAG.D3D11_BIND_SHADER_RESOURCE);
    private long _bytes;

    public Gpu(bool warp)
    {
        D3D_FEATURE_LEVEL level = D3D_FEATURE_LEVEL.D3D_FEATURE_LEVEL_11_0;
        ID3D11Device* device;
        ID3D11DeviceContext* context;
        Check(
            D3D11CreateDevice(
                null,
                warp ? D3D_DRIVER_TYPE.D3D_DRIVER_TYPE_WARP : D3D_DRIVER_TYPE.D3D_DRIVER_TYPE_HARDWARE,
                HMODULE.NULL,
                0,
                &level,
                1,
                D3D11.D3D11_SDK_VERSION,
                &device,
                null,
                &context
            )
        );
        _device = device;
        _context = context;
        _target = Texture(Color, 1, Scene.Width, Scene.Height, D3D11_BIND_FLAG.D3D11_BIND_RENDER_TARGET);
        ID3D11RenderTargetView* targetView;
        Check(_device->CreateRenderTargetView((ID3D11Resource*)_target, null, &targetView));
        _targetView = targetView;

        var read = new D3D11_TEXTURE2D_DESC
        {
            Width = Scene.Width,
            Height = Scene.Height,
            MipLevels = 1,
            ArraySize = 1,
            Format = Color,
            SampleDesc = new DXGI_SAMPLE_DESC(1, 0),
            Usage = D3D11_USAGE.D3D11_USAGE_STAGING,
            CPUAccessFlags = (uint)D3D11_CPU_ACCESS_FLAG.D3D11_CPU_ACCESS_READ,
        };
        ID3D11Texture2D* readback;
        Check(_device->CreateTexture2D(&read, null, &readback));
        _readback = readback;

        var toClip = new Vector4(2f / Scene.Width, 2f / Scene.Height, 0, 0);
        var constants = new D3D11_BUFFER_DESC
        {
            ByteWidth = 16,
            Usage = D3D11_USAGE.D3D11_USAGE_IMMUTABLE,
            BindFlags = (uint)D3D11_BIND_FLAG.D3D11_BIND_CONSTANT_BUFFER,
        };
        var data = new D3D11_SUBRESOURCE_DATA { pSysMem = &toClip };
        ID3D11Buffer* buffer;
        Check(_device->CreateBuffer(&constants, &data, &buffer));
        _constants = buffer;

        _quadVertex = Vertex(Shaders.Quads, "QuadVertex", quads: true, out _quadLayout);
        _fanVertex = Vertex(Shaders.Fans, "FanVertex", quads: false, out _fanLayout);
        _maskPixel = Pixel(Shaders.Quads, "MaskPixel");
        for (int i = 0; i < _cellPixels.Length; i++)
        {
            _cellPixels[i] = Pixel($"#define SAMPLES {Math.Min(i, 2) * 16}\n#define STROKES {i / 3}\n{Shaders.Quads}", "CellPixel");
        }

        _fanPixel = Pixel(Shaders.Fans, "FanPixel");

        _blend = Blend(write: true);
        _noColor = Blend(write: false);
        var raster = new D3D11_RASTERIZER_DESC
        {
            FillMode = D3D11_FILL_MODE.D3D11_FILL_SOLID,
            CullMode = D3D11_CULL_MODE.D3D11_CULL_NONE,
            MultisampleEnable = true,
            DepthClipEnable = true,
        };
        ID3D11RasterizerState* rasterState;
        Check(_device->CreateRasterizerState(&raster, &rasterState));
        _raster = rasterState;
        _count = Stencil(
            D3D11_COMPARISON_FUNC.D3D11_COMPARISON_ALWAYS,
            D3D11_STENCIL_OP.D3D11_STENCIL_OP_INCR,
            D3D11_STENCIL_OP.D3D11_STENCIL_OP_DECR
        );
        _cover = Stencil(
            D3D11_COMPARISON_FUNC.D3D11_COMPARISON_NOT_EQUAL,
            D3D11_STENCIL_OP.D3D11_STENCIL_OP_ZERO,
            D3D11_STENCIL_OP.D3D11_STENCIL_OP_ZERO
        );
        _plain = Stencil(
            D3D11_COMPARISON_FUNC.D3D11_COMPARISON_ALWAYS,
            D3D11_STENCIL_OP.D3D11_STENCIL_OP_KEEP,
            D3D11_STENCIL_OP.D3D11_STENCIL_OP_KEEP
        );
        _disjoint = Query(D3D11_QUERY.D3D11_QUERY_TIMESTAMP_DISJOINT);
        _start = Query(D3D11_QUERY.D3D11_QUERY_TIMESTAMP);
        _end = Query(D3D11_QUERY.D3D11_QUERY_TIMESTAMP);
        _done = Query(D3D11_QUERY.D3D11_QUERY_EVENT);
    }

    /// <summary>Sends and draws one frame, and waits until the GPU has finished it.</summary>
    public Cost Draw(Way way, Scene scene)
    {
        _bytes = 0;
        long began = Stopwatch.GetTimestamp();
        _context->Begin((ID3D11Asynchronous*)_disjoint);
        _context->End((ID3D11Asynchronous*)_start);
        int draws = way switch
        {
            MaskWay mask => DrawMask(mask),
            CellWay cells => DrawCells(cells),
            FanWay fans => DrawFans(fans, scene),
            _ => throw new ArgumentException("The way is not known.", nameof(way)),
        };
        _context->End((ID3D11Asynchronous*)_end);
        _context->End((ID3D11Asynchronous*)_disjoint);
        _context->End((ID3D11Asynchronous*)_done);
        long sent = Stopwatch.GetTimestamp();
        _context->Flush();
        BOOL finished = false;
        while (_context->GetData((ID3D11Asynchronous*)_done, &finished, (uint)sizeof(BOOL), 0) != S.S_OK)
        {
            Thread.SpinWait(50);
        }

        long ended = Stopwatch.GetTimestamp();
        D3D11_QUERY_DATA_TIMESTAMP_DISJOINT disjoint;
        while (_context->GetData((ID3D11Asynchronous*)_disjoint, &disjoint, (uint)sizeof(D3D11_QUERY_DATA_TIMESTAMP_DISJOINT), 0) != S.S_OK) { }

        ulong start;
        ulong end;
        while (_context->GetData((ID3D11Asynchronous*)_start, &start, sizeof(ulong), 0) != S.S_OK) { }

        while (_context->GetData((ID3D11Asynchronous*)_end, &end, sizeof(ulong), 0) != S.S_OK) { }

        double gpu = disjoint.Disjoint ? double.NaN : (end - start) * 1e6 / disjoint.Frequency;
        return new Cost(Microseconds(began, sent), gpu, Microseconds(began, ended), _bytes, draws);
    }

    /// <summary>The red channel of the last frame, in bytes.</summary>
    public byte[] Read()
    {
        _context->CopyResource((ID3D11Resource*)_readback, (ID3D11Resource*)_target);
        D3D11_MAPPED_SUBRESOURCE mapped;
        Check(_context->Map((ID3D11Resource*)_readback, 0, D3D11_MAP.D3D11_MAP_READ, 0, &mapped));
        var red = new byte[Scene.Width * Scene.Height];
        for (int y = 0; y < Scene.Height; y++)
        {
            byte* row = (byte*)mapped.pData + (y * (nint)mapped.RowPitch);
            for (int x = 0; x < Scene.Width; x++)
            {
                red[(y * Scene.Width) + x] = row[x * 4];
            }
        }

        _context->Unmap((ID3D11Resource*)_readback, 0);
        return red;
    }

    // The process ends after the run, so only the device goes, with all it made.
    public void Dispose()
    {
        _context->ClearState();
        _context->Flush();
        _ = _context->Release();
        _ = _device->Release();
    }

    internal static void Check(HRESULT result, [CallerArgumentExpression(nameof(result))] string? call = null)
    {
        if (result < 0)
        {
            throw new InvalidOperationException($"0x{(int)result:X8} from {call}");
        }
    }

    private static double Microseconds(long from, long to) => (to - from) * 1e6 / Stopwatch.Frequency;

    private int DrawMask(MaskWay way)
    {
        if (_page is null)
        {
            _page = Texture(DXGI_FORMAT.DXGI_FORMAT_R8_UNORM, 1, MaskWay.PageWidth, MaskWay.PageHeight, D3D11_BIND_FLAG.D3D11_BIND_SHADER_RESOURCE);
            ID3D11ShaderResourceView* view;
            Check(_device->CreateShaderResourceView((ID3D11Resource*)_page, null, &view));
            _pageView = view;
        }

        // The texture is unbound first: an update of a bound texture makes the driver keep both versions.
        ID3D11ShaderResourceView* none = null;
        _context->PSSetShaderResources(0, 1, &none);
        fixed (byte* page = way.Page)
        {
            foreach ((int x, int y, int width, int height) in way.Dirty.Span)
            {
                var box = new D3D11_BOX(x, y, 0, x + width, y + height, 1);
                _context->UpdateSubresource(
                    (ID3D11Resource*)_page,
                    0,
                    &box,
                    page + ((nint)y * MaskWay.PageWidth) + x,
                    MaskWay.PageWidth,
                    0
                );
                _bytes += (long)width * height;
            }
        }

        way.Dirty.Count = 0;
        return DrawQuads(way, _maskPixel, _pageView, null);
    }

    private int DrawCells(CellWay way)
    {
        if (way.LinesChanged)
        {
            way.LinesChanged = false;
            Send(ref _lines, way.Lines.Span);
            if (way.Grid.Count > 0)
            {
                Send(ref _grid, way.Grid.Span);
            }
        }

        return DrawQuads(way, _cellPixels[way.Strokes ? 3 : way.Samples / 16], null, _lines.View);
    }

    private int DrawQuads(Way way, ID3D11PixelShader* pixel, ID3D11ShaderResourceView* page, ID3D11ShaderResourceView* lines)
    {
        Send(ref _quads, way.Quads.Span);
        ReadOnlySpan<Vector4> clip = [way.Clip.Place, way.Clip.Grid];
        Send(ref _clip, clip);
        ID3D11ShaderResourceView* noLayer = null;
        _context->PSSetShaderResources(3, 1, &noLayer);
        if (way.LayerQuads > 0)
        {
            Layer();
            Begin(_layerTarget, null, 0);
        }
        else
        {
            Begin(_targetView, null);
        }

        ID3D11Buffer* clipBuffer = _clip.Buffer;
        _context->PSSetConstantBuffers(1, 1, &clipBuffer);
        ID3D11ShaderResourceView* grid = _grid.View;
        _context->PSSetShaderResources(4, 1, &grid);
        _context->IASetInputLayout(_quadLayout);
        _context->IASetPrimitiveTopology(D3D_PRIMITIVE_TOPOLOGY.D3D11_PRIMITIVE_TOPOLOGY_TRIANGLESTRIP);
        uint stride = (uint)sizeof(Quad);
        uint offset = 0;
        ID3D11Buffer* quads = _quads.Buffer;
        _context->IASetVertexBuffers(0, 1, &quads, &stride, &offset);
        _context->VSSetShader(_quadVertex, null, 0);
        _context->PSSetShader(pixel, null, 0);
        ID3D11ShaderResourceView** views = stackalloc ID3D11ShaderResourceView*[2];
        views[0] = page;
        views[1] = lines;
        _context->PSSetShaderResources(0, 2, views);
        _context->OMSetBlendState(_blend, null, uint.MaxValue);
        if (way.LayerQuads == 0)
        {
            _context->DrawInstanced(4, (uint)way.Quads.Count, 0, 0);
            return 1;
        }

        _context->DrawInstanced(4, (uint)way.LayerQuads, 0, 0);
        Begin(_targetView, null);
        ID3D11ShaderResourceView* layer = _layerView;
        _context->PSSetShaderResources(3, 1, &layer);
        _context->DrawInstanced(4, (uint)(way.Quads.Count - way.LayerQuads), 0, (uint)way.LayerQuads);
        return 2;
    }

    // As large as the frame; the framework's own is as large as the group.
    private void Layer()
    {
        if (_layer is not null)
        {
            return;
        }

        _layer = Texture(Color, 1, Scene.Width, Scene.Height, D3D11_BIND_FLAG.D3D11_BIND_RENDER_TARGET | D3D11_BIND_FLAG.D3D11_BIND_SHADER_RESOURCE);
        ID3D11RenderTargetView* target;
        Check(_device->CreateRenderTargetView((ID3D11Resource*)_layer, null, &target));
        _layerTarget = target;
        ID3D11ShaderResourceView* view;
        Check(_device->CreateShaderResourceView((ID3D11Resource*)_layer, null, &view));
        _layerView = view;
    }

    private int DrawFans(FanWay way, Scene scene)
    {
        if (_samples is null)
        {
            _samples = Texture(Color, 4, Scene.Width, Scene.Height, D3D11_BIND_FLAG.D3D11_BIND_RENDER_TARGET);
            ID3D11RenderTargetView* view;
            Check(_device->CreateRenderTargetView((ID3D11Resource*)_samples, null, &view));
            _samplesView = view;
            _stencil = Texture(DXGI_FORMAT.DXGI_FORMAT_D24_UNORM_S8_UINT, 4, Scene.Width, Scene.Height, D3D11_BIND_FLAG.D3D11_BIND_DEPTH_STENCIL);
            ID3D11DepthStencilView* stencil;
            Check(_device->CreateDepthStencilView((ID3D11Resource*)_stencil, null, &stencil));
            _stencilView = stencil;
        }

        if (way.CornersChanged)
        {
            way.CornersChanged = false;
            Send(ref _corners, way.Corners.Span);
        }

        Send(ref _places, way.Places.Span);
        Begin(_samplesView, _stencilView);
        _context->ClearDepthStencilView(_stencilView, (uint)D3D11_CLEAR_FLAG.D3D11_CLEAR_STENCIL, 1, 0);
        _context->IASetInputLayout(_fanLayout);
        _context->IASetPrimitiveTopology(D3D_PRIMITIVE_TOPOLOGY.D3D11_PRIMITIVE_TOPOLOGY_TRIANGLELIST);
        uint stride = (uint)sizeof(Vector3);
        uint offset = 0;
        ID3D11Buffer* corners = _corners.Buffer;
        _context->IASetVertexBuffers(0, 1, &corners, &stride, &offset);
        _context->VSSetShader(_fanVertex, null, 0);
        ID3D11ShaderResourceView* places = _places.View;
        _context->VSSetShaderResources(2, 1, &places);
        int draws = 0;
        for (int i = 0; i < scene.Items.Length; i++)
        {
            int fan = way.FanCount(i);
            if (fan > 0)
            {
                _context->PSSetShader(null, null, 0);
                _context->OMSetBlendState(_noColor, null, uint.MaxValue);
                _context->OMSetDepthStencilState(_count, 0);
                _context->Draw((uint)fan, (uint)way.Start(i));
                draws++;
            }

            _context->PSSetShader(_fanPixel, null, 0);
            _context->OMSetBlendState(_blend, null, uint.MaxValue);
            _context->OMSetDepthStencilState(fan > 0 ? _cover : _plain, 0);
            _context->Draw(6, (uint)(way.Start(i) + fan));
            draws++;
        }

        _context->OMSetDepthStencilState(null, 0);
        _context->ResolveSubresource((ID3D11Resource*)_target, 0, (ID3D11Resource*)_samples, 0, Color);
        return draws;
    }

    private void Begin(ID3D11RenderTargetView* target, ID3D11DepthStencilView* stencil, float alpha = 1)
    {
        float* black = stackalloc float[4] { 0, 0, 0, alpha };
        _context->OMSetRenderTargets(1, &target, stencil);
        _context->ClearRenderTargetView(target, black);
        var viewport = new D3D11_VIEWPORT
        {
            Width = Scene.Width,
            Height = Scene.Height,
            MaxDepth = 1,
        };
        _context->RSSetViewports(1, &viewport);
        _context->RSSetState(_raster);
        ID3D11Buffer* constants = _constants;
        _context->VSSetConstantBuffers(0, 1, &constants);
    }

    private void Send<T>(ref Dynamic to, ReadOnlySpan<T> data)
        where T : unmanaged
    {
        ReadOnlySpan<byte> bytes = MemoryMarshal.AsBytes(data);
        to.Fit(_device, Math.Max(bytes.Length, 16));
        D3D11_MAPPED_SUBRESOURCE mapped;
        Check(_context->Map((ID3D11Resource*)to.Buffer, 0, D3D11_MAP.D3D11_MAP_WRITE_DISCARD, 0, &mapped));
        bytes.CopyTo(new Span<byte>(mapped.pData, bytes.Length));
        _context->Unmap((ID3D11Resource*)to.Buffer, 0);
        _bytes += bytes.Length;
    }

    private ID3D11Texture2D* Texture(DXGI_FORMAT format, uint samples, int width, int height, D3D11_BIND_FLAG bind)
    {
        var description = new D3D11_TEXTURE2D_DESC
        {
            Width = (uint)width,
            Height = (uint)height,
            MipLevels = 1,
            ArraySize = 1,
            Format = format,
            SampleDesc = new DXGI_SAMPLE_DESC(samples, 0),
            Usage = D3D11_USAGE.D3D11_USAGE_DEFAULT,
            BindFlags = (uint)bind,
        };
        ID3D11Texture2D* texture;
        Check(_device->CreateTexture2D(&description, null, &texture));
        return texture;
    }

    private ID3D11BlendState* Blend(bool write)
    {
        var description = default(D3D11_BLEND_DESC);
        description.RenderTarget[0] = new D3D11_RENDER_TARGET_BLEND_DESC
        {
            BlendEnable = write,
            SrcBlend = D3D11_BLEND.D3D11_BLEND_SRC_ALPHA,
            DestBlend = D3D11_BLEND.D3D11_BLEND_INV_SRC_ALPHA,
            BlendOp = D3D11_BLEND_OP.D3D11_BLEND_OP_ADD,
            SrcBlendAlpha = D3D11_BLEND.D3D11_BLEND_ONE,
            DestBlendAlpha = D3D11_BLEND.D3D11_BLEND_INV_SRC_ALPHA,
            BlendOpAlpha = D3D11_BLEND_OP.D3D11_BLEND_OP_ADD,
            RenderTargetWriteMask = write ? (byte)15 : (byte)0,
        };
        ID3D11BlendState* state;
        Check(_device->CreateBlendState(&description, &state));
        return state;
    }

    private ID3D11DepthStencilState* Stencil(D3D11_COMPARISON_FUNC test, D3D11_STENCIL_OP front, D3D11_STENCIL_OP back)
    {
        var description = new D3D11_DEPTH_STENCIL_DESC
        {
            DepthEnable = false,
            StencilEnable = true,
            StencilReadMask = 255,
            StencilWriteMask = 255,
            FrontFace = Face(test, front),
            BackFace = Face(test, back),
        };
        ID3D11DepthStencilState* state;
        Check(_device->CreateDepthStencilState(&description, &state));
        return state;

        static D3D11_DEPTH_STENCILOP_DESC Face(D3D11_COMPARISON_FUNC test, D3D11_STENCIL_OP pass) =>
            new()
            {
                StencilFailOp = D3D11_STENCIL_OP.D3D11_STENCIL_OP_KEEP,
                StencilDepthFailOp = D3D11_STENCIL_OP.D3D11_STENCIL_OP_KEEP,
                StencilPassOp = pass,
                StencilFunc = test,
            };
    }

    private ID3D11Query* Query(D3D11_QUERY kind)
    {
        var description = new D3D11_QUERY_DESC { Query = kind };
        ID3D11Query* query;
        Check(_device->CreateQuery(&description, &query));
        return query;
    }

    private ID3D11PixelShader* Pixel(string source, string entry)
    {
        ID3DBlob* code = Compile(source, entry, "ps_4_0");
        ID3D11PixelShader* shader;
        Check(_device->CreatePixelShader(code->GetBufferPointer(), code->GetBufferSize(), null, &shader));
        _ = code->Release();
        return shader;
    }

    private ID3D11VertexShader* Vertex(string source, string entry, bool quads, out ID3D11InputLayout* layout)
    {
        ID3DBlob* code = Compile(source, entry, "vs_4_0");
        ID3D11VertexShader* shader;
        Check(_device->CreateVertexShader(code->GetBufferPointer(), code->GetBufferSize(), null, &shader));
        ID3D11InputLayout* made;
        fixed (byte* names = "EDGES\0AUX\0DATA\0CORNER\0"u8)
        {
            D3D11_INPUT_ELEMENT_DESC* elements = stackalloc D3D11_INPUT_ELEMENT_DESC[3];
            if (quads)
            {
                elements[0] = Element(names, DXGI_FORMAT.DXGI_FORMAT_R32G32B32A32_FLOAT, 0, instance: true);
                elements[1] = Element(names + 6, DXGI_FORMAT.DXGI_FORMAT_R32G32B32A32_FLOAT, 16, instance: true);
                elements[2] = Element(names + 10, DXGI_FORMAT.DXGI_FORMAT_R32G32B32A32_UINT, 32, instance: true);
            }
            else
            {
                elements[0] = Element(names + 15, DXGI_FORMAT.DXGI_FORMAT_R32G32B32_FLOAT, 0, instance: false);
            }

            Check(_device->CreateInputLayout(elements, quads ? 3u : 1u, code->GetBufferPointer(), code->GetBufferSize(), &made));
        }

        _ = code->Release();
        layout = made;
        return shader;
    }

    private static D3D11_INPUT_ELEMENT_DESC Element(byte* name, DXGI_FORMAT format, uint offset, bool instance) =>
        new()
        {
            SemanticName = (sbyte*)name,
            Format = format,
            AlignedByteOffset = offset,
            InputSlotClass = instance
                ? D3D11_INPUT_CLASSIFICATION.D3D11_INPUT_PER_INSTANCE_DATA
                : D3D11_INPUT_CLASSIFICATION.D3D11_INPUT_PER_VERTEX_DATA,
            InstanceDataStepRate = instance ? 1u : 0u,
        };

    private static ID3DBlob* Compile(string source, string entry, string target)
    {
        byte[] text = Encoding.UTF8.GetBytes(source);
        ID3DBlob* code;
        ID3DBlob* errors;
        HRESULT result;
        fixed (byte* textPointer = text)
        fixed (byte* entryPointer = Encoding.UTF8.GetBytes(entry + "\0"))
        fixed (byte* targetPointer = Encoding.UTF8.GetBytes(target + "\0"))
        {
            result = D3DCompile(
                textPointer,
                (nuint)text.Length,
                null,
                null,
                null,
                (sbyte*)entryPointer,
                (sbyte*)targetPointer,
                D3DCOMPILE.D3DCOMPILE_OPTIMIZATION_LEVEL3,
                0,
                &code,
                &errors
            );
        }

        if (result < 0)
        {
            string message = errors is null ? "no message" : Encoding.UTF8.GetString((byte*)errors->GetBufferPointer(), (int)errors->GetBufferSize());
            throw new InvalidOperationException($"D3DCompile of {entry} failed: {message}");
        }

        return code;
    }

    /// <summary>A buffer the CPU writes whole, which grows to twice its size.</summary>
    private struct Dynamic(D3D11_BIND_FLAG bind)
    {
        private int _size;

        public ID3D11Buffer* Buffer { get; private set; }

        public ID3D11ShaderResourceView* View { get; private set; }

        public void Fit(ID3D11Device* device, int size)
        {
            if (size <= _size)
            {
                return;
            }

            if (View is not null)
            {
                _ = View->Release();
                View = null;
            }

            if (Buffer is not null)
            {
                _ = Buffer->Release();
            }

            _size = (Math.Max(size, _size * 2) + 15) & ~15;
            var description = new D3D11_BUFFER_DESC
            {
                ByteWidth = (uint)_size,
                Usage = D3D11_USAGE.D3D11_USAGE_DYNAMIC,
                BindFlags = (uint)bind,
                CPUAccessFlags = (uint)D3D11_CPU_ACCESS_FLAG.D3D11_CPU_ACCESS_WRITE,
            };
            ID3D11Buffer* buffer;
            Check(device->CreateBuffer(&description, null, &buffer));
            Buffer = buffer;
            if (bind != D3D11_BIND_FLAG.D3D11_BIND_SHADER_RESOURCE)
            {
                return;
            }

            var view = new D3D11_SHADER_RESOURCE_VIEW_DESC
            {
                Format = DXGI_FORMAT.DXGI_FORMAT_R32G32B32A32_FLOAT,
                ViewDimension = D3D_SRV_DIMENSION.D3D11_SRV_DIMENSION_BUFFER,
            };
            view.Buffer.FirstElement = 0;
            view.Buffer.NumElements = (uint)(_size / 16);
            ID3D11ShaderResourceView* created;
            Check(device->CreateShaderResourceView((ID3D11Resource*)buffer, &view, &created));
            View = created;
        }
    }
}
