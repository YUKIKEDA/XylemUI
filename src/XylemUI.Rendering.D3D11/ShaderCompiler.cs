using System.Numerics;
using System.Text;
using TerraFX.Interop.DirectX;
using TerraFX.Interop.Windows;
using static TerraFX.Interop.DirectX.DirectX;

namespace XylemUI.Rendering.D3D11;

/// <summary>
/// Compiles the entry points of <see cref="QuadShaders"/> and <see cref="StretchedShaders"/> with <c>D3DCompile</c> and makes the
/// device's shaders of them. A device makes shaders on any thread, so these may be called on any.
/// </summary>
internal static unsafe class ShaderCompiler
{
    /// <summary>
    /// The rows of a state in the state buffer (row R4d), as <see cref="QuadShaders"/>' <c>VSStated</c> and <c>BeginState</c> read
    /// them: the transform's four linear elements; its move, the physical pixels a unit spans, and the number of rounded clips; the
    /// rectangle; then four rows a rounded clip.
    /// </summary>
    public const int StateRows = 3 + (4 * DisplayList.MaxRoundedClips);

    // The bytecode of each shader the process compiled, by its entry point, target, and macros: a device made after a lost one
    // makes its shaders from it with no D3DCompile (design §5.0.2, "シェーダ"). The threads of the stated shaders add to it too.
    private static readonly Dictionary<string, byte[]> Compiled = [];

    private static int _compiles;

    /// <summary>
    /// Gets how many times the process called <c>D3DCompile</c>, for the test that a second renderer on a device compiles nothing
    /// (design §6.0.1), and that a device made again after a loss compiles nothing either (design §5.0.2).
    /// </summary>
    internal static int Compiles => Volatile.Read(ref _compiles);

    /// <summary>
    /// Gets the bytes of the bytecode the process keeps (design §5.0.2, "シェーダ"); for the benchmarks.
    /// </summary>
    internal static long CompiledBytes
    {
        get
        {
            lock (Compiled)
            {
                long bytes = 0;
                foreach (byte[] code in Compiled.Values)
                {
                    bytes += code.Length;
                }

                return bytes;
            }
        }
    }

    // The bytecode of an entry point of QuadShaders, or of `source`, whose entry points have names of their own, compiled the first time
    // the process asks for it; `faded` defines FADED, for the variants of the groups that give their opacity to their children (row
    // R4c), and `stated` defines STATED and the rows of a state, for the commands inside a clip or a transform (R4d).
    private static byte[] Compile(
        ReadOnlySpan<byte> entry,
        ReadOnlySpan<byte> target,
        bool faded = false,
        bool stated = false,
        ReadOnlySpan<byte> source = default
    )
    {
        string key = $"{Encoding.ASCII.GetString(entry)}|{Encoding.ASCII.GetString(target)}|{faded}|{stated}";
        lock (Compiled)
        {
            if (Compiled.TryGetValue(key, out byte[]? known))
            {
                return known;
            }
        }

        byte[] code = CompileNow(entry, target, faded, stated, source);
        lock (Compiled)
        {
            Compiled[key] = code;
        }

        return code;
    }

    private static byte[] CompileNow(ReadOnlySpan<byte> entry, ReadOnlySpan<byte> target, bool faded, bool stated, ReadOnlySpan<byte> source)
    {
        source = source.IsEmpty ? QuadShaders.Source : source;
        ReadOnlySpan<byte> fadedName = "FADED\0"u8;
        ReadOnlySpan<byte> statedName = "STATED\0"u8;
        ReadOnlySpan<byte> rowsName = "STATE_ROWS\0"u8;
        ReadOnlySpan<byte> value = "1\0"u8;
        Span<byte> rows = stackalloc byte[8];
        _ = StateRows.TryFormat(rows, out int digits, default, System.Globalization.CultureInfo.InvariantCulture);
        rows[digits] = 0;
        ID3DBlob* code;
        ID3DBlob* errors = null;
        HRESULT result;
        D3D_SHADER_MACRO* macros = stackalloc D3D_SHADER_MACRO[4];
        fixed (byte* sourcePointer = source)
        {
            fixed (
                byte* fadedPointer = fadedName,
                    statedPointer = statedName,
                    rowsPointer = rowsName,
                    valuePointer = value,
                    rowsValue = rows,
                    entryPointer = entry,
                    targetPointer = target
            )
            {
                int count = 0;
                if (faded)
                {
                    macros[count++] = new D3D_SHADER_MACRO { Name = (sbyte*)fadedPointer, Definition = (sbyte*)valuePointer };
                }

                if (stated)
                {
                    macros[count++] = new D3D_SHADER_MACRO { Name = (sbyte*)statedPointer, Definition = (sbyte*)valuePointer };
                    macros[count++] = new D3D_SHADER_MACRO { Name = (sbyte*)rowsPointer, Definition = (sbyte*)rowsValue };
                }

                macros[count] = default;
                _ = Interlocked.Increment(ref _compiles);
                result = D3DCompile(
                    sourcePointer,
                    (nuint)source.Length,
                    null,
                    count > 0 ? macros : null,
                    null,
                    (sbyte*)entryPointer,
                    (sbyte*)targetPointer,
                    D3DCOMPILE.D3DCOMPILE_OPTIMIZATION_LEVEL3,
                    0,
                    &code,
                    &errors
                );
            }
        }

        if (result < 0)
        {
            string message = errors is null ? "no message" : Encoding.UTF8.GetString((byte*)errors->GetBufferPointer(), (int)errors->GetBufferSize());
            if (errors is not null)
            {
                _ = errors->Release();
            }

            throw new InvalidOperationException($"D3DCompile failed: {message}") { HResult = result };
        }

        if (errors is not null)
        {
            _ = errors->Release();
        }

        try
        {
            return new ReadOnlySpan<byte>(code->GetBufferPointer(), (int)code->GetBufferSize()).ToArray();
        }
        finally
        {
            _ = code->Release();
        }
    }

    /// <summary>
    /// Compiles the vertex shader of the commands outside every state and makes its input layout.
    /// </summary>
    /// <param name="device">The device.</param>
    /// <param name="inputLayout">The input layout: the elements of an instance.</param>
    /// <returns>The shader; the caller releases it and the layout.</returns>
    /// <exception cref="InvalidOperationException">The shader does not compile, or Direct3D could not make it.</exception>
    public static ID3D11VertexShader* CreateVertexShader(ID3D11Device* device, out ID3D11InputLayout* inputLayout)
    {
        byte[] bytecode = Compile(QuadShaders.VertexEntry, QuadShaders.VertexTarget);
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
    /// Compiles a vertex shader that reads the input layout of <see cref="CreateVertexShader(ID3D11Device*, out ID3D11InputLayout*)"/>.
    /// </summary>
    /// <param name="device">The device.</param>
    /// <param name="entry">The entry point's name, ended by a zero.</param>
    /// <param name="source">The HLSL source.</param>
    /// <returns>The shader; the caller releases it.</returns>
    /// <exception cref="InvalidOperationException">The shader does not compile, or Direct3D could not make it.</exception>
    public static ID3D11VertexShader* CreateVertexShader(ID3D11Device* device, ReadOnlySpan<byte> entry, ReadOnlySpan<byte> source)
    {
        byte[] bytecode = Compile(entry, QuadShaders.VertexTarget, source: source);
        fixed (byte* code = bytecode)
        {
            ID3D11VertexShader* shader;
            HResults.ThrowIfFailed(device->CreateVertexShader(code, (nuint)bytecode.Length, null, &shader), "ID3D11Device::CreateVertexShader");
            return shader;
        }
    }

    /// <summary>
    /// Compiles the vertex shader of the commands inside a clip or a transform, and makes its input layout: the instance's elements
    /// and, from the second vertex buffer, its state and text scale.
    /// </summary>
    /// <param name="device">The device.</param>
    /// <param name="inputLayout">The input layout.</param>
    /// <returns>The shader; the caller releases it and the layout.</returns>
    /// <exception cref="InvalidOperationException">
    /// The shader does not compile, or Direct3D could not make it or its input layout; nothing made is kept.
    /// </exception>
    public static ID3D11VertexShader* CreateStatedVertexShader(ID3D11Device* device, out ID3D11InputLayout* inputLayout)
    {
        byte[] bytecode = Compile(QuadShaders.StatedVertexEntry, QuadShaders.VertexTarget, stated: true);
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
    /// Returns the entry point of a kind of pixel shader; the faded kinds are compiled with <c>FADED</c> (<see cref="IsFaded"/>).
    /// </summary>
    /// <param name="kind">The kind.</param>
    /// <returns>The entry point's name, ended by a zero.</returns>
    public static ReadOnlySpan<byte> EntryOf(PixelKind kind) =>
        kind switch
        {
            PixelKind.ClearType => QuadShaders.ClearTypePixelEntry,
            PixelKind.Curve or PixelKind.CurveFaded => QuadShaders.CurvePixelEntry,
            PixelKind.Text or PixelKind.TextFaded => QuadShaders.TextPixelEntry,
            PixelKind.ClearTypeText => QuadShaders.ClearTypeTextPixelEntry,
            PixelKind.Layer => QuadShaders.LayerPixelEntry,
            PixelKind.Image => QuadShaders.ImagePixelEntry,
            _ => QuadShaders.PixelEntry,
        };

    /// <summary>
    /// Returns whether a kind of pixel shader multiplies a gradient by the opacity a group gave its children (row R4c).
    /// </summary>
    /// <param name="kind">The kind.</param>
    /// <returns>Whether it is compiled with <c>FADED</c>.</returns>
    public static bool IsFaded(PixelKind kind) => kind is PixelKind.Faded or PixelKind.CurveFaded or PixelKind.TextFaded;

    /// <summary>
    /// Compiles a pixel shader and makes it.
    /// </summary>
    /// <param name="device">The device.</param>
    /// <param name="entry">The entry point's name, ended by a zero.</param>
    /// <param name="faded">Whether <c>FADED</c> is defined.</param>
    /// <param name="stated">Whether <c>STATED</c> is defined.</param>
    /// <param name="source">The HLSL source; empty for <see cref="QuadShaders.Source"/>.</param>
    /// <returns>The shader; the caller releases it.</returns>
    /// <exception cref="InvalidOperationException">The shader does not compile, or Direct3D could not make it.</exception>
    public static ID3D11PixelShader* CreatePixelShader(
        ID3D11Device* device,
        ReadOnlySpan<byte> entry,
        bool faded = false,
        bool stated = false,
        ReadOnlySpan<byte> source = default
    )
    {
        byte[] bytecode = Compile(entry, QuadShaders.PixelTarget, faded, stated, source);
        fixed (byte* code = bytecode)
        {
            nuint size = (nuint)bytecode.Length;
            ID3D11PixelShader* shader;
            HResults.ThrowIfFailed(device->CreatePixelShader(code, size, null, &shader), "ID3D11Device::CreatePixelShader");
            return shader;
        }
    }
}
