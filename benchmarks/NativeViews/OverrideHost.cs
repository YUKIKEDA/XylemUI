using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using TerraFX.Interop.Windows;

namespace NativeViews;

/// <summary>
/// Part uia with NV0_HOST=override: the window answers WM_GETOBJECT with its own root provider instead of AccessKit's, and
/// that provider implements IRawElementProviderHwndOverride, as WebView2's documentation of
/// ICoreWebView2Environment4::GetAutomationProviderForWindow asks of a host: when UIA meets the WebView's input window, the
/// host gives WebView2's provider for it. This shows whether the page's tree reaches UIA through that provider (decision 8).
/// Vtable order from the Windows SDK 10.0.26100.0 header uiautomationcore.h.
/// </summary>
internal static unsafe partial class OverrideHost
{
    private const int UiaRootObjectId = -25;
    private static readonly Guid IID_IUnknown = new("00000000-0000-0000-C000-000000000046");
    private static readonly Guid IID_IRawElementProviderSimple = new("d6dd68d1-86fd-4332-8666-9abedea2d24c");
    private static readonly Guid IID_IRawElementProviderHwndOverride = new("1d5df27c-8947-4425-b8d9-79787bb460b8");

    [StructLayout(LayoutKind.Sequential)]
    private struct Object
    {
        public void** Simple;
        public void** Override;
    }

    private static Object* s_object;
    private static HWND s_window;
    private static void* s_webView;
    private static nint s_input;

    [LibraryImport("uiautomationcore.dll")]
    private static partial nint UiaReturnRawElementProvider(nint hwnd, nuint wParam, nint lParam, void* provider);

    [LibraryImport("uiautomationcore.dll")]
    private static partial int UiaHostProviderFromHwnd(nint hwnd, void** provider);

    [LibraryImport("oleaut32.dll")]
    private static partial nint SysAllocString([MarshalAs(UnmanagedType.LPWStr)] string text);

    /// <summary>Answers the window's WM_GETOBJECT; <paramref name="webView"/> is WebView2's provider, AddRef'd.</summary>
    public static void Attach(Window window, void* webView, nint input)
    {
        s_window = window.Handle;
        s_webView = webView;
        s_input = input;
        void** simple = (void**)NativeMemory.Alloc(7, (nuint)sizeof(void*));
        simple[0] = (delegate* unmanaged<void*, Guid*, void**, int>)&QueryInterface;
        simple[1] = (delegate* unmanaged<void*, uint>)&AddRef;
        simple[2] = (delegate* unmanaged<void*, uint>)&Release;
        simple[3] = (delegate* unmanaged<void*, int*, int>)&ProviderOptions;
        simple[4] = (delegate* unmanaged<void*, int, void**, int>)&PatternProvider;
        simple[5] = (delegate* unmanaged<void*, int, ProviderWalk.Variant*, int>)&PropertyValue;
        simple[6] = (delegate* unmanaged<void*, void**, int>)&HostProvider;
        void** over = (void**)NativeMemory.Alloc(4, (nuint)sizeof(void*));
        over[0] = simple[0];
        over[1] = simple[1];
        over[2] = simple[2];
        over[3] = (delegate* unmanaged<void*, nint, void**, int>)&OverrideFor;
        s_object = (Object*)NativeMemory.Alloc(1, (nuint)sizeof(Object));
        s_object->Simple = simple;
        s_object->Override = over;
        window.GetObject = (wParam, lParam) =>
            (int)lParam.Value == UiaRootObjectId
                ? new LRESULT(UiaReturnRawElementProvider(s_window, (nuint)wParam.Value, lParam.Value, &s_object->Simple))
                : null;
    }

    public static void Detach(Window window)
    {
        window.GetObject = null;
        Native.Release(s_webView);
        s_webView = null;
    }

    [UnmanagedCallersOnly]
    private static int QueryInterface(void* self, Guid* iid, void** result)
    {
        if (*iid == IID_IUnknown || *iid == IID_IRawElementProviderSimple)
        {
            *result = &s_object->Simple;
            return 0;
        }

        if (*iid == IID_IRawElementProviderHwndOverride)
        {
            *result = &s_object->Override;
            return 0;
        }

        *result = null;
        return Native.E_NOINTERFACE;
    }

    [UnmanagedCallersOnly]
    private static uint AddRef(void* self) => 1;

    [UnmanagedCallersOnly]
    private static uint Release(void* self) => 1;

    // ServerSideProvider | UseComThreading.
    [UnmanagedCallersOnly]
    private static int ProviderOptions(void* self, int* options)
    {
        *options = 0x2 | 0x20;
        return 0;
    }

    [UnmanagedCallersOnly]
    private static int PatternProvider(void* self, int pattern, void** result)
    {
        *result = null;
        return 0;
    }

    [UnmanagedCallersOnly]
    private static int PropertyValue(void* self, int property, ProviderWalk.Variant* value)
    {
        *value = default;
        if (property == 30005)
        {
            value->Type = 8;
            value->Value = SysAllocString("NV0 override host");
        }

        return 0;
    }

    [UnmanagedCallersOnly]
    private static int HostProvider(void* self, void** result) => UiaHostProviderFromHwnd(s_window, result);

    [UnmanagedCallersOnly]
    private static int OverrideFor(void* self, nint hwnd, void** result)
    {
        bool match = hwnd == s_input && s_webView != null;
        Console.WriteLine($"override_for hwnd={hwnd} input={hwnd == s_input} given={match}");
        if (match)
        {
            _ = ((delegate* unmanaged<void*, uint>)Native.Slot(s_webView, 1))(s_webView);
            *result = s_webView;
        }
        else
        {
            *result = null;
        }

        return 0;
    }
}
