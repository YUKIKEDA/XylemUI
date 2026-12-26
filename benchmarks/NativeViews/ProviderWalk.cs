using System.Runtime.InteropServices;

namespace NativeViews;

/// <summary>
/// Walks the UIA provider WebView2 gives the host (part uia, question 5): the tree a host that places the provider under
/// its own node (design §5.0.6, decision 8) would show. Raw vtable calls, slot numbers from the Windows SDK 10.0.26100.0
/// header uiautomationcore.h: IRawElementProviderSimple 3 get_ProviderOptions, 4 GetPatternProvider, 5 GetPropertyValue;
/// IRawElementProviderFragment 3 Navigate, 4 GetRuntimeId, 5 get_BoundingRectangle.
/// </summary>
internal static unsafe partial class ProviderWalk
{
    private static readonly Guid IID_IRawElementProviderSimple = new("d6dd68d1-86fd-4332-8666-9abedea2d24c");
    private static readonly Guid IID_IRawElementProviderFragment = new("f7063da8-8359-439c-9297-bbc5299a7d87");
    private const int NavigateNextSibling = 1;
    private const int NavigateFirstChild = 3;
    private const int ControlTypePropertyId = 30003;
    private const int NamePropertyId = 30005;
    private const int NativeWindowHandlePropertyId = 30020;
    private const int ProviderOptionsSlot = 3;
    private const int HostRawElementProviderSlot = 6;
    private const int VT_I4 = 3;
    private const int VT_BSTR = 8;

    [StructLayout(LayoutKind.Sequential)]
    internal struct Variant
    {
        public ushort Type;
        public ushort Reserved1;
        public ushort Reserved2;
        public ushort Reserved3;
        public nint Value;
        public nint Value2;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct UiaRect
    {
        public double Left;
        public double Top;
        public double Width;
        public double Height;
    }

    [LibraryImport("oleaut32.dll")]
    private static partial int VariantClear(Variant* variant);

    [LibraryImport("oleaut32.dll")]
    private static partial int SafeArrayGetUBound(nint* array, uint dimension, out int bound);

    [LibraryImport("oleaut32.dll")]
    private static partial int SafeArrayGetLBound(nint* array, uint dimension, out int bound);

    [LibraryImport("oleaut32.dll")]
    private static partial int SafeArrayGetElement(nint* array, int* index, void* value);

    [LibraryImport("oleaut32.dll")]
    private static partial int SafeArrayDestroy(nint* array);

    /// <summary>The window of the provider's host provider (UiaHostProviderFromHwnd), from the last walk; 0 if none.</summary>
    public static nint HostWindow { get; private set; }

    /// <summary>Writes one line per element, indented by depth; returns the number of elements.</summary>
    public static int Walk(void* provider, int maxDepth, int maxElements)
    {
        Host(provider);
        int count = 0;
        Visit(provider, 0, maxDepth, maxElements, ref count);
        return count;
    }

    private static void Visit(void* element, int depth, int maxDepth, int maxElements, ref int count)
    {
        if (count >= maxElements)
        {
            return;
        }

        count++;
        void* simple = null;
        string name = "?";
        int type = 0;
        if (Native.QueryInterface(element, IID_IRawElementProviderSimple, &simple) >= 0)
        {
            name = Property(simple, NamePropertyId, out _) ?? "";
            _ = Property(simple, ControlTypePropertyId, out type);
            Native.Release(simple);
        }

        void* fragment = null;
        int hr = Native.QueryInterface(element, IID_IRawElementProviderFragment, &fragment);
        string rect = "none";
        if (hr >= 0)
        {
            UiaRect r;
            if (((delegate* unmanaged<void*, UiaRect*, int>)Native.Slot(fragment, 5))(fragment, &r) >= 0)
            {
                rect = $"{(int)r.Left},{(int)r.Top},{(int)r.Width}x{(int)r.Height}";
            }
        }

        Console.WriteLine($"uia_provider {new string(' ', depth * 2)}type={type} name=\"{name}\" fragment={hr >= 0} rect={rect}");
        if (hr < 0)
        {
            return;
        }

        // IRawElementProviderFragment 6 GetEmbeddedFragmentRoots (a SAFEARRAY of IUnknown) and 8 get_FragmentRoot.
        nint* roots = null;
        int rootsHr = ((delegate* unmanaged<void*, nint**, int>)Native.Slot(fragment, 6))(fragment, &roots);
        int rootCount = -1;
        if (rootsHr >= 0 && roots != null)
        {
            _ = SafeArrayGetUBound(roots, 1, out int upper);
            _ = SafeArrayGetLBound(roots, 1, out int lower);
            rootCount = upper - lower + 1;
            for (int i = lower; i <= upper && depth < maxDepth; i++)
            {
                void* embedded = null;
                if (SafeArrayGetElement(roots, &i, &embedded) >= 0 && embedded != null)
                {
                    Console.WriteLine($"uia_provider {new string(' ', depth * 2)}embedded_root {i}");
                    Visit(embedded, depth + 1, maxDepth, maxElements, ref count);
                    Native.Release(embedded);
                }
            }

            _ = SafeArrayDestroy(roots);
        }

        void* root = null;
        int rootHr = ((delegate* unmanaged<void*, void**, int>)Native.Slot(fragment, 8))(fragment, &root);
        Console.WriteLine(
            $"uia_provider {new string(' ', depth * 2)}embedded_roots_hr=0x{rootsHr:X8} count={rootCount} fragment_root_hr=0x{rootHr:X8} root={root != null} root_is_self={root == element}"
        );
        Native.Release(root);

        if (depth < maxDepth)
        {
            void* child = null;
            int navigate = ((delegate* unmanaged<void*, int, void**, int>)Native.Slot(fragment, 3))(fragment, NavigateFirstChild, &child);
            if (navigate < 0)
            {
                Console.WriteLine($"uia_provider {new string(' ', depth * 2)}navigate_first_child hr=0x{navigate:X8}");
            }

            while (child != null && count < maxElements)
            {
                Visit(child, depth + 1, maxDepth, maxElements, ref count);
                void* childFragment = null;
                void* next = null;
                if (Native.QueryInterface(child, IID_IRawElementProviderFragment, &childFragment) >= 0)
                {
                    _ = ((delegate* unmanaged<void*, int, void**, int>)Native.Slot(childFragment, 3))(childFragment, NavigateNextSibling, &next);
                    Native.Release(childFragment);
                }

                Native.Release(child);
                child = next;
            }

            Native.Release(child);
        }

        Native.Release(fragment);
    }

    // WinUI's WebView2-Accessibility.md (microsoft-ui-xaml@12170c9e01): the provider's get_HostRawElementProvider calls
    // UiaHostProviderFromHwnd with the WebView's input window, so UIA reaches the page through that window.
    private static void Host(void* provider)
    {
        void* simple = null;
        if (Native.QueryInterface(provider, IID_IRawElementProviderSimple, &simple) < 0)
        {
            Console.WriteLine("uia_provider_host simple=False");
            return;
        }

        int options = 0;
        int optionsHr = ((delegate* unmanaged<void*, int*, int>)Native.Slot(simple, ProviderOptionsSlot))(simple, &options);
        void* host = null;
        int hr = ((delegate* unmanaged<void*, void**, int>)Native.Slot(simple, HostRawElementProviderSlot))(simple, &host);
        nint window = 0;
        if (host != null)
        {
            void* hostSimple = null;
            if (Native.QueryInterface(host, IID_IRawElementProviderSimple, &hostSimple) >= 0)
            {
                _ = Property(hostSimple, NativeWindowHandlePropertyId, out int handle);
                window = handle;
                Native.Release(hostSimple);
            }

            Native.Release(host);
        }

        HostWindow = window;
        Console.WriteLine($"uia_provider_host options_hr=0x{optionsHr:X8} options=0x{options:X} host_hr=0x{hr:X8} host={host != null} hwnd={window}");
        Native.Release(simple);
    }

    private static string? Property(void* simple, int id, out int number)
    {
        number = 0;
        Variant value = default;
        if (((delegate* unmanaged<void*, int, Variant*, int>)Native.Slot(simple, 5))(simple, id, &value) < 0)
        {
            return null;
        }

        string? text = null;
        if (value.Type == VT_BSTR && value.Value != 0)
        {
            text = Marshal.PtrToStringBSTR(value.Value);
        }
        else if (value.Type == VT_I4)
        {
            number = (int)value.Value;
        }

        _ = VariantClear(&value);
        return text;
    }
}
