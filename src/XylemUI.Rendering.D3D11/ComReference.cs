using TerraFX.Interop.Windows;

namespace XylemUI.Rendering.D3D11;

/// <summary>
/// Releases COM references that may be null.
/// </summary>
internal static unsafe class ComReference
{
    /// <summary>
    /// Releases a reference; does nothing for null.
    /// </summary>
    /// <param name="reference">The reference.</param>
    public static void Release(IUnknown* reference)
    {
        if (reference is not null)
        {
            _ = reference->Release();
        }
    }
}
