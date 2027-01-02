using System.Runtime.InteropServices;

namespace XylemUI.WebView.Native;

/// <summary>
/// The options of a WebView2 environment (<c>ICoreWebView2EnvironmentOptions</c>), which the app gives the loader as a COM object of
/// its own: the language of the pages and of WebView2's menus (design §5.0.6, 26), and the version of the SDK, which the loader
/// compares with the runtime's. The SDK's C++ helper of <c>WebView2EnvironmentOptions.h</c> (1.0.4402.50) sets the same version,
/// <c>CORE_WEBVIEW_TARGET_PRODUCT_VERSION</c> of line 33, in its constructor (line 259).
/// </summary>
/// <remarks>
/// The object counts its references as <see cref="ComHandler"/> does; the caller lets go of its own after the loader's call. The
/// setters are not called by the loader and return <c>E_NOTIMPL</c>.
/// </remarks>
internal static unsafe class EnvironmentOptions
{
    /// <summary>The version of the SDK XylemUI is built against.</summary>
    public const string TargetVersion = "159.0.4402.50";

    private const int E_NOTIMPL = unchecked((int)0x80004001);

    private static readonly void** Vtable = MakeVtable();

    /// <summary>
    /// Makes the options.
    /// </summary>
    /// <param name="language">The language, as <c>ja-JP</c>; empty for WebView2's own choice.</param>
    /// <returns>The object, with one reference.</returns>
    public static void* Create(string language)
    {
        var body = (Body*)NativeMemory.AllocZeroed((nuint)sizeof(Body));
        body->Vtable = Vtable;
        body->References = 1;
        body->Language = Marshal.StringToCoTaskMemUni(language);
        return body;
    }

    private static void** MakeVtable()
    {
        var vtable = (void**)NativeMemory.Alloc((nuint)(11 * sizeof(void*)));
        vtable[0] = (delegate* unmanaged<Body*, Guid*, void**, int>)&QueryInterface;
        vtable[1] = (delegate* unmanaged<Body*, uint>)&AddRef;
        vtable[2] = (delegate* unmanaged<Body*, uint>)&Release;
        vtable[3] = (delegate* unmanaged<Body*, char**, int>)&GetEmpty;
        vtable[4] = (delegate* unmanaged<Body*, char*, int>)&PutString;
        vtable[5] = (delegate* unmanaged<Body*, char**, int>)&GetLanguage;
        vtable[6] = (delegate* unmanaged<Body*, char*, int>)&PutString;
        vtable[7] = (delegate* unmanaged<Body*, char**, int>)&GetTargetVersion;
        vtable[8] = (delegate* unmanaged<Body*, char*, int>)&PutString;
        vtable[9] = (delegate* unmanaged<Body*, int*, int>)&GetFalse;
        vtable[10] = (delegate* unmanaged<Body*, int, int>)&PutBool;
        return vtable;
    }

    [UnmanagedCallersOnly]
    private static int QueryInterface(Body* self, Guid* iid, void** result)
    {
        if (*iid == Com.IID_IUnknown || *iid == WebView2.Options.Iid)
        {
            Interlocked.Increment(ref self->References);
            *result = self;
            return 0;
        }

        *result = null;
        return Com.E_NOINTERFACE;
    }

    [UnmanagedCallersOnly]
    private static uint AddRef(Body* self) => (uint)Interlocked.Increment(ref self->References);

    [UnmanagedCallersOnly]
    private static uint Release(Body* self)
    {
        int left = Interlocked.Decrement(ref self->References);
        if (left == 0)
        {
            Marshal.FreeCoTaskMem(self->Language);
            NativeMemory.Free(self);
        }

        return (uint)left;
    }

    // Every string a getter returns is the caller's, which frees it with CoTaskMemFree.
    [UnmanagedCallersOnly]
    private static int GetEmpty(Body* self, char** value)
    {
        *value = (char*)Marshal.StringToCoTaskMemUni(string.Empty);
        return 0;
    }

    [UnmanagedCallersOnly]
    private static int GetLanguage(Body* self, char** value)
    {
        *value = (char*)Marshal.StringToCoTaskMemUni(new string((char*)self->Language));
        return 0;
    }

    [UnmanagedCallersOnly]
    private static int GetTargetVersion(Body* self, char** value)
    {
        *value = (char*)Marshal.StringToCoTaskMemUni(TargetVersion);
        return 0;
    }

    [UnmanagedCallersOnly]
    private static int GetFalse(Body* self, int* value)
    {
        *value = 0;
        return 0;
    }

    [UnmanagedCallersOnly]
    private static int PutString(Body* self, char* value) => E_NOTIMPL;

    [UnmanagedCallersOnly]
    private static int PutBool(Body* self, int value) => E_NOTIMPL;

    [StructLayout(LayoutKind.Sequential)]
    private struct Body
    {
        public void** Vtable;
        public int References;
        public nint Language;
    }
}
