using System.Numerics;
using TerraFX.Interop.DirectX;
using TerraFX.Interop.Windows;

namespace XylemUI.Rendering.D3D11;

/// <summary>
/// Makes the device's shaders from the bytecode of <c>QuadShaders.hlsl</c> (<see cref="QuadShaderBytecode"/>), which is compiled
/// before the build: an app starts with no compiler (design §5.2).
/// </summary>
internal static unsafe class QuadShaders
{
    /// <summary>
    /// The rows of a state in the state buffer (row R4d), as the source's <c>VSStated</c> and <c>BeginState</c> read
    /// them: the transform's four linear elements; its move, the physical pixels a unit spans, and the number of rounded clips; the
    /// rectangle; then four rows a rounded clip.
    /// </summary>
    public const int StateRows = 3 + (4 * DisplayList.MaxRoundedClips);

    /// <summary>
    /// Makes a vertex shader of commands outside every state, and its input layout.
    /// </summary>
    /// <param name="device">The device.</param>
    /// <param name="bytecode">The shader: the paths' or the other commands'.</param>
    /// <param name="inputLayout">The input layout: the elements of an instance.</param>
    /// <returns>The shader; the caller releases it and the layout.</returns>
    /// <exception cref="InvalidOperationException">Direct3D could not make the shader or its input layout.</exception>
    public static ID3D11VertexShader* CreateVertexShader(ID3D11Device* device, ReadOnlySpan<byte> bytecode, out ID3D11InputLayout* inputLayout)
    {
        fixed (byte* code = bytecode)
        {
            nuint size = (nuint)bytecode.Length;
            ID3D11VertexShader* shader;
            HResults.ThrowIfFailed(device->CreateVertexShader(code, size, null, &shader), "ID3D11Device::CreateVertexShader");

            // The semantic names in one pinned literal: "RECT" at 0, "COLOR" at 5, "ATLAS" at 11, "PAGE" at 17, "SHAPE" at 22.
            fixed (byte* names = "RECT\0COLOR\0ATLAS\0PAGE\0SHAPE\0"u8)
            {
                D3D11_INPUT_ELEMENT_DESC* elements = stackalloc D3D11_INPUT_ELEMENT_DESC[5];
                InstanceElements(elements, names);
                ID3D11InputLayout* layout;
                HRESULT made = CreateInputLayout(device, elements, 5, code, size, &layout);
                if (made < 0)
                {
                    // The shader is not stored by the caller yet, so its Dispose would not release it.
                    _ = shader->Release();
                    HResults.ThrowIfFailed(made, "ID3D11Device::CreateInputLayout");
                }

                inputLayout = layout;
                return shader;
            }
        }
    }

    /// <summary>
    /// Makes a vertex shader of commands inside a clip or a transform, and its input layout: the instance's elements
    /// and, from the second vertex buffer, its state and text scale.
    /// </summary>
    /// <param name="device">The device.</param>
    /// <param name="bytecode">The shader: the paths' or the other commands'.</param>
    /// <param name="inputLayout">The input layout.</param>
    /// <returns>The shader; the caller releases it and the layout.</returns>
    /// <exception cref="InvalidOperationException">
    /// Direct3D could not make the shader or its input layout; nothing made is kept.
    /// </exception>
    public static ID3D11VertexShader* CreateStatedVertexShader(ID3D11Device* device, ReadOnlySpan<byte> bytecode, out ID3D11InputLayout* inputLayout)
    {
        fixed (byte* code = bytecode)
        {
            nuint size = (nuint)bytecode.Length;
            ID3D11VertexShader* shader;
            HResults.ThrowIfFailed(device->CreateVertexShader(code, size, null, &shader), "ID3D11Device::CreateVertexShader");

            // "RECT" at 0, "COLOR" at 5, "ATLAS" at 11, "PAGE" at 17, "SHAPE" at 22, "STATE" at 28, "TEXELSCALE" at 34.
            fixed (byte* names = "RECT\0COLOR\0ATLAS\0PAGE\0SHAPE\0STATE\0TEXELSCALE\0"u8)
            {
                D3D11_INPUT_ELEMENT_DESC* elements = stackalloc D3D11_INPUT_ELEMENT_DESC[7];
                InstanceElements(elements, names);
                elements[5] = new D3D11_INPUT_ELEMENT_DESC
                {
                    SemanticName = (sbyte*)(names + 28),
                    Format = DXGI_FORMAT.DXGI_FORMAT_R32_UINT,
                    InputSlot = 1,
                    AlignedByteOffset = 0,
                    InputSlotClass = D3D11_INPUT_CLASSIFICATION.D3D11_INPUT_PER_INSTANCE_DATA,
                    InstanceDataStepRate = 1,
                };
                elements[6] = new D3D11_INPUT_ELEMENT_DESC
                {
                    SemanticName = (sbyte*)(names + 34),
                    Format = DXGI_FORMAT.DXGI_FORMAT_R32_FLOAT,
                    InputSlot = 1,
                    AlignedByteOffset = 4,
                    InputSlotClass = D3D11_INPUT_CLASSIFICATION.D3D11_INPUT_PER_INSTANCE_DATA,
                    InstanceDataStepRate = 1,
                };
                ID3D11InputLayout* layout;
                HRESULT made = CreateInputLayout(device, elements, 7, code, size, &layout);
                if (made < 0)
                {
                    // The shader made is released before the failure is thrown, as CreateVertexShader does (Issue #1157).
                    _ = shader->Release();
                    HResults.ThrowIfFailed(made, "ID3D11Device::CreateInputLayout");
                }

                inputLayout = layout;
                return shader;
            }
        }
    }

    /// <summary>
    /// Makes the vertex shader of stretched glyphs outside every state (row T14). It reads the instance as the first one does, so that
    /// the input layout of <see cref="CreateVertexShader"/> serves both.
    /// </summary>
    /// <param name="device">The device.</param>
    /// <returns>The shader; the caller releases it.</returns>
    /// <exception cref="InvalidOperationException">Direct3D could not make the shader.</exception>
    public static ID3D11VertexShader* CreateStretchedVertexShader(ID3D11Device* device)
    {
        ReadOnlySpan<byte> bytecode = QuadShaderBytecode.StretchedVertex;
        fixed (byte* code = bytecode)
        {
            ID3D11VertexShader* shader;
            HResults.ThrowIfFailed(device->CreateVertexShader(code, (nuint)bytecode.Length, null, &shader), "ID3D11Device::CreateVertexShader");
            return shader;
        }
    }

    // CreateInputLayout, through the test hook (CreationFaults), which fails it as a device lost or out of memory does.
    private static HRESULT CreateInputLayout(
        ID3D11Device* device,
        D3D11_INPUT_ELEMENT_DESC* elements,
        uint count,
        byte* code,
        nuint size,
        ID3D11InputLayout** layout
    )
    {
        HRESULT fault = CreationFaults.Result(FaultedObject.InputLayout);
        return fault < 0 ? fault : device->CreateInputLayout(elements, count, code, size, layout);
    }

    // The five elements of QuadInstance, from the first vertex buffer; `names` holds "RECT", "COLOR", "ATLAS", "PAGE", and "SHAPE"
    // at 0, 5, 11, 17, and 22.
    private static void InstanceElements(D3D11_INPUT_ELEMENT_DESC* elements, byte* names)
    {
        ReadOnlySpan<int> at = [0, 5, 11, 17, 22];
        for (int i = 0; i < 5; i++)
        {
            elements[i] = new D3D11_INPUT_ELEMENT_DESC
            {
                SemanticName = (sbyte*)(names + at[i]),
                Format = i == 0 ? DXGI_FORMAT.DXGI_FORMAT_R32G32B32A32_FLOAT : DXGI_FORMAT.DXGI_FORMAT_R32_UINT,
                AlignedByteOffset = i == 0 ? 0 : (uint)sizeof(Vector4) + (uint)(4 * (i - 1)),
                InputSlotClass = D3D11_INPUT_CLASSIFICATION.D3D11_INPUT_PER_INSTANCE_DATA,
                InstanceDataStepRate = 1,
            };
        }
    }

    /// <summary>
    /// Makes a pixel shader.
    /// </summary>
    /// <param name="device">The device.</param>
    /// <param name="kind">The kind.</param>
    /// <param name="stated">Whether it draws the commands inside a clip or a transform (row R4d).</param>
    /// <returns>The shader; the caller releases it.</returns>
    /// <exception cref="InvalidOperationException">Direct3D could not make the shader.</exception>
    public static ID3D11PixelShader* CreatePixelShader(ID3D11Device* device, PixelKind kind, bool stated)
    {
        ReadOnlySpan<byte> bytecode = QuadShaderBytecode.Pixel(kind, stated);
        fixed (byte* code = bytecode)
        {
            ID3D11PixelShader* shader;
            HResults.ThrowIfFailed(device->CreatePixelShader(code, (nuint)bytecode.Length, null, &shader), "ID3D11Device::CreatePixelShader");
            return shader;
        }
    }
}
