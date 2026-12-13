using TerraFX.Interop.Windows;
using TerraFX.Interop.WinRT;
using static TerraFX.Interop.Windows.Windows;
using static TerraFX.Interop.WinRT.WinRT;

namespace XylemUI.Platform.Windows;

/// <summary>
/// Makes WinRT's <c>UISettings</c> for one reading (design §13.2, "WinRT の呼び方"): activated with <c>RoActivateInstance</c> and
/// called through its vtable, with no WinRT projection (spike #888, <c>docs/benchmarks/th1-os-appearance.md</c>).
/// </summary>
internal static unsafe class Win32UISettings
{
    private const string ClassName = "Windows.UI.ViewManagement.UISettings";

    /// <summary>
    /// Activates a <c>UISettings</c> and asks it for an interface.
    /// </summary>
    /// <typeparam name="T">The interface: <c>IUISettings3</c> for the colors, <c>IUISettings5</c> for the scroll bars.</typeparam>
    /// <returns>A reference to the interface that the caller releases; <see langword="null"/> when the activation or the
    /// <c>QueryInterface</c> fails (a Windows without the interface).</returns>
    public static T* Query<T>()
        where T : unmanaged, TerraFX.Interop.INativeGuid
    {
        IInspectable* instance = null;

        // The string is a reference to the pinned constant, which outlives the activation: nothing to delete.
        fixed (char* name = ClassName)
        {
            HSTRING_HEADER header;
            HSTRING id;
            if (
                WindowsCreateStringReference(name, (uint)ClassName.Length, &header, &id) < 0
                || RoActivateInstance(id, &instance) < 0
                || instance is null
            )
            {
                return null;
            }
        }

        T* result = null;
        Guid iid = __uuidof<T>();
        int hr = instance->QueryInterface(&iid, (void**)&result);
        _ = instance->Release();
        return hr < 0 ? null : result;
    }
}
