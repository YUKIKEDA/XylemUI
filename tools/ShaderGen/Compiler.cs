using System.Diagnostics;
using System.Runtime.Versioning;
using System.Text;
using TerraFX.Interop.DirectX;
using TerraFX.Interop.Windows;
using static TerraFX.Interop.DirectX.DirectX;

namespace XylemUI.Tools.ShaderGen;

/// <summary>
/// Compiles the shaders with Windows' own <c>d3dcompiler_47.dll</c>, the compiler <c>fxc</c> runs.
/// </summary>
[SupportedOSPlatform("windows")]
internal static unsafe class Compiler
{
    // Reflection data, debug information, and test blobs: Direct3D needs none of them to make a shader or an input layout, and the
    // first two hold the compiler's name.
    private const uint Strip = (uint)(
        D3DCOMPILER_STRIP_FLAGS.D3DCOMPILER_STRIP_REFLECTION_DATA
        | D3DCOMPILER_STRIP_FLAGS.D3DCOMPILER_STRIP_DEBUG_INFO
        | D3DCOMPILER_STRIP_FLAGS.D3DCOMPILER_STRIP_TEST_BLOBS
    );

    /// <summary>Gets the version of the compiler, for the message of a test that finds other bytes.</summary>
    public static string Version =>
        FileVersionInfo.GetVersionInfo(Path.Combine(Environment.SystemDirectory, "d3dcompiler_47.dll")).FileVersion ?? "unknown";

    /// <summary>
    /// Compiles a shader.
    /// </summary>
    /// <param name="source">The HLSL source.</param>
    /// <param name="shader">The shader.</param>
    /// <returns>The bytecode, stripped.</returns>
    /// <exception cref="InvalidDataException">The shader does not compile.</exception>
    public static byte[] Compile(string source, Shader shader)
    {
        byte[] text = Encoding.UTF8.GetBytes(source.ReplaceLineEndings("\n"));
        byte[] entry = Encoding.ASCII.GetBytes(shader.Entry + "\0");
        byte[] target = Encoding.ASCII.GetBytes(shader.Target + "\0");
        byte[] names = Encoding.ASCII.GetBytes(string.Concat(shader.Macros.Select(static macro => macro + "\0")) + "\0");
        D3D_SHADER_MACRO* macros = stackalloc D3D_SHADER_MACRO[shader.Macros.Length + 1];
        ID3DBlob* code = null;
        ID3DBlob* errors = null;
        ID3DBlob* stripped = null;
        try
        {
            fixed (
                byte* textPointer = text,
                    entryPointer = entry,
                    targetPointer = target,
                    namesPointer = names,
                    one = "1\0"u8
            )
            {
                byte* name = namesPointer;
                for (int i = 0; i < shader.Macros.Length; i++)
                {
                    macros[i] = new D3D_SHADER_MACRO { Name = (sbyte*)name, Definition = (sbyte*)one };
                    name += shader.Macros[i].Length + 1;
                }

                macros[shader.Macros.Length] = default;
                HRESULT compiled = D3DCompile(
                    textPointer,
                    (nuint)text.Length,
                    null,
                    macros,
                    null,
                    (sbyte*)entryPointer,
                    (sbyte*)targetPointer,
                    D3DCOMPILE.D3DCOMPILE_OPTIMIZATION_LEVEL3,
                    0,
                    &code,
                    &errors
                );
                if (compiled < 0)
                {
                    string message = errors is null
                        ? "no message"
                        : Encoding.UTF8.GetString((byte*)errors->GetBufferPointer(), (int)errors->GetBufferSize());
                    throw new InvalidDataException($"{shader.Name} does not compile: {message}");
                }
            }

            HRESULT result = D3DStripShader(code->GetBufferPointer(), code->GetBufferSize(), Strip, &stripped);
            return result < 0
                ? throw new InvalidDataException($"D3DStripShader failed for {shader.Name}: 0x{result.Value:X8}")
                : new ReadOnlySpan<byte>(stripped->GetBufferPointer(), (int)stripped->GetBufferSize()).ToArray();
        }
        finally
        {
            Release(stripped);
            Release(errors);
            Release(code);
        }
    }

    private static void Release(ID3DBlob* blob)
    {
        if (blob is not null)
        {
            _ = blob->Release();
        }
    }
}
