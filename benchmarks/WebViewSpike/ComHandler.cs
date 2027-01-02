using System.Runtime.InteropServices;

namespace WebViewSpike;

// A WebView2 handler made in C#: a COM object of one interface whose Invoke takes two arguments (every Completed and EventHandler
// interface of WebView2.h has this form). It is the handler of spike NV0 (benchmarks/NativeViews/WebView2.cs), which the design's
// decision 11 says XylemUI.WebView will write with [UnmanagedCallersOnly] (design §5.0.6).
internal sealed unsafe class ComHandler : IDisposable
{
    private static readonly void** Vtable = MakeVtable();
    private readonly GCHandle _self;
    private Body* _body;

    public ComHandler(Guid iid, Action<nint, nint> invoke)
    {
        Invoke = invoke;
        _self = GCHandle.Alloc(this);
        _body = (Body*)NativeMemory.AllocZeroed((nuint)sizeof(Body));
        _body->Vtable = Vtable;
        _body->References = 1;
        _body->Iid = iid;
        _body->Self = GCHandle.ToIntPtr(_self);
    }

    public static Action<string>? Failed { get; set; }

    public void* Pointer => _body;

    private Action<nint, nint> Invoke { get; }

    public void Dispose()
    {
        if (_body == null)
        {
            return;
        }

        // The body is kept, since WebView2 may still hold it; only the managed side is let go.
        _body->Self = 0;
        _body = null;
        _self.Free();
    }

    private static void** MakeVtable()
    {
        var vtable = (void**)NativeMemory.Alloc((nuint)(4 * sizeof(void*)));
        vtable[0] = (delegate* unmanaged<Body*, Guid*, void**, int>)&QueryInterface;
        vtable[1] = (delegate* unmanaged<Body*, uint>)&AddRef;
        vtable[2] = (delegate* unmanaged<Body*, uint>)&Release;
        vtable[3] = (delegate* unmanaged<Body*, nint, nint, int>)&InvokeEntry;
        return vtable;
    }

    [UnmanagedCallersOnly]
    private static int QueryInterface(Body* self, Guid* iid, void** result)
    {
        if (*iid == Com.IID_IUnknown || *iid == self->Iid)
        {
            self->References++;
            *result = self;
            return 0;
        }

        *result = null;
        return Com.E_NOINTERFACE;
    }

    [UnmanagedCallersOnly]
    private static uint AddRef(Body* self) => (uint)++self->References;

    [UnmanagedCallersOnly]
    private static uint Release(Body* self) => (uint)Math.Max(0, --self->References);

    [UnmanagedCallersOnly]
    private static int InvokeEntry(Body* self, nint a, nint b)
    {
        try
        {
            if (self->Self != 0 && GCHandle.FromIntPtr(self->Self).Target is ComHandler handler)
            {
                handler.Invoke(a, b);
            }
        }
        catch (Exception exception)
        {
            Failed?.Invoke(exception.Message);
        }

        return 0;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Body
    {
        public void** Vtable;
        public int References;
        public Guid Iid;
        public nint Self;
    }
}

// Calls by vtable slot.
internal static unsafe class Com
{
    public const int E_NOINTERFACE = unchecked((int)0x80004002);

    public static readonly Guid IID_IUnknown = new("00000000-0000-0000-C000-000000000046");

    public static void* Slot(void* self, int slot) => (*(void***)self)[slot];

    public static uint Release(void* self) => self == null ? 0 : ((delegate* unmanaged<void*, uint>)Slot(self, 2))(self);

    public static int QueryInterface(void* self, Guid iid, void** result) =>
        ((delegate* unmanaged<void*, Guid*, void**, int>)Slot(self, 0))(self, &iid, result);

    public static void Check(int hr, string what)
    {
        if (hr < 0)
        {
            throw new InvalidOperationException($"{what} failed: 0x{hr:X8}");
        }
    }
}
