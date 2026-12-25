using TerraFX.Interop.DirectX;
using TerraFX.Interop.Windows;

namespace XylemUI.Rendering.D3D11;

/// <summary>
/// The shaders of paths (row R5), those outside states and those in one, each pair compiled when the first path needs it: a process
/// without paths compiles nothing more. They belong to the device, so the windows of a process compile them once.
/// </summary>
/// <param name="device">The device, which outlives this.</param>
internal sealed unsafe class PathShaders(ID3D11Device* device) : IDisposable
{
    private Pair _plain;
    private Pair _stated;

    /// <summary>
    /// Makes a pair the shaders of the draws that follow.
    /// </summary>
    /// <param name="context">The device's immediate context.</param>
    /// <param name="stated">Whether the draws are inside a clip or a transform.</param>
    /// <exception cref="InvalidOperationException">A shader does not compile, or Direct3D could not make it.</exception>
    public void Set(ID3D11DeviceContext* context, bool stated)
    {
        ref Pair pair = ref stated ? ref _stated : ref _plain;
        if (pair.Pixel is null)
        {
            pair.Vertex = stated
                ? ShaderCompiler.CreateStatedVertexShader(device, QuadShaders.PathVertexEntry, out pair.Layout)
                : ShaderCompiler.CreateVertexShader(device, QuadShaders.PathVertexEntry, out pair.Layout);
            try
            {
                pair.Pixel = ShaderCompiler.CreatePixelShader(device, QuadShaders.PathPixelEntry, stated: stated, path: true);
            }
            catch
            {
                Release(ref pair);
                throw;
            }
        }

        context->IASetInputLayout(pair.Layout);
        context->VSSetShader(pair.Vertex, null, 0);
        context->PSSetShader(pair.Pixel, null, 0);
    }

    /// <summary>
    /// Releases the shaders made.
    /// </summary>
    public void Dispose()
    {
        Release(ref _plain);
        Release(ref _stated);
    }

    private static void Release(ref Pair pair)
    {
        ComReference.Release((IUnknown*)pair.Pixel);
        ComReference.Release((IUnknown*)pair.Layout);
        ComReference.Release((IUnknown*)pair.Vertex);
        pair = default;
    }

    private struct Pair
    {
        public ID3D11VertexShader* Vertex;
        public ID3D11InputLayout* Layout;
        public ID3D11PixelShader* Pixel;
    }
}
