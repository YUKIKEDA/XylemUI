using System.Runtime.InteropServices;

namespace XylemUI.WebView.Native;

/// <summary>
/// A WebView2 handler made in C# (design §5.0.6, 11): a native COM object of one interface whose <c>Invoke</c> takes two arguments,
/// the form of every <c>Completed</c> and <c>EventHandler</c> interface of <c>WebView2.h</c>. Its first field points to a vtable of
/// <see cref="UnmanagedCallersOnlyAttribute"/> functions, as <c>.cursor/rules/interop.mdc</c> asks.
/// </summary>
/// <remarks>
/// The object counts its references as COM does. <see cref="Create"/> returns it with one, the caller's, which the caller lets go with
/// <see cref="Com.Release"/> once WebView2 took its own: the memory and the handle to the function go with the last reference.
/// </remarks>
internal static unsafe class ComHandler
{
    private static readonly void** Vtable = MakeVtable();

    /// <summary>
    /// Makes a handler of the interface <paramref name="iid"/>.
    /// </summary>
    /// <param name="iid">The interface's IID.</param>
    /// <param name="invoke">What <c>Invoke</c> does with its two arguments: an HRESULT or the sender, and the result or the arguments.</param>
    /// <returns>The object, with one reference.</returns>
    public static void* Create(in Guid iid, Action<nint, nint> invoke)
    {
        var body = (Body*)NativeMemory.AllocZeroed((nuint)sizeof(Body));
        body->Vtable = Vtable;
        body->References = 1;
        body->Iid = iid;
        body->Invoke = GCHandle.ToIntPtr(GCHandle.Alloc(invoke));
        return body;
    }

    private static void** MakeVtable()
    {
        var vtable = (void**)NativeMemory.Alloc((nuint)(4 * sizeof(void*)));
        vtable[0] = (delegate* unmanaged<Body*, Guid*, void**, int>)&QueryInterface;
        vtable[1] = (delegate* unmanaged<Body*, uint>)&AddRef;
        vtable[2] = (delegate* unmanaged<Body*, uint>)&Release;
        vtable[3] = (delegate* unmanaged<Body*, nint, nint, int>)&Invoke;
        return vtable;
    }

    [UnmanagedCallersOnly]
    private static int QueryInterface(Body* self, Guid* iid, void** result)
    {
        if (*iid == Com.IID_IUnknown || *iid == self->Iid)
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
            GCHandle.FromIntPtr(self->Invoke).Free();
            NativeMemory.Free(self);
        }

        return (uint)left;
    }

    // WebView2 calls a handler on the UI thread, from the window's message loop. An exception of the app's code is reported as the
    // window's other callbacks report theirs, and WebView2 is told S_OK: it does nothing with a failure of a handler.
    [UnmanagedCallersOnly]
    private static int Invoke(Body* self, nint first, nint second)
    {
        try
        {
            ((Action<nint, nint>)GCHandle.FromIntPtr(self->Invoke).Target!)(first, second);
        }
        catch (Exception exception) when (exception is not InvariantViolationException)
        {
            ErrorReporting.Report(exception, ExceptionSource.Window);
        }

        return 0;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Body
    {
        public void** Vtable;
        public int References;
        public Guid Iid;
        public nint Invoke;
    }
}
