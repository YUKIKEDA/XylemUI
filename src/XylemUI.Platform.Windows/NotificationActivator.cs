using System.Runtime.InteropServices;
using TerraFX.Interop.Windows;
using static TerraFX.Interop.Windows.Windows;

namespace XylemUI.Platform.Windows;

/// <summary>
/// Which of a process's activations says that a pressed notification started it (design §6.0.3, "通知", "起動していない時"): in a
/// process whose command line holds <see cref="NotificationRegistration.ActivatedArgument"/>, the first one, and no other.
/// </summary>
/// <param name="startedByNotification">Whether the command line holds the mark.</param>
internal sealed class ActivationOrder(bool startedByNotification)
{
    private bool _first = startedByNotification;

    /// <summary>Returns whether the activation that arrived now started the process, and counts it.</summary>
    /// <returns><see langword="true"/> for the first activation of a process started by a notification.</returns>
    public bool Next()
    {
        bool first = _first;
        _first = false;
        return first;
    }
}

/// <summary>
/// The process's activator of pressed notifications (design §6.0.3, "通知", "押された時"): one native object that is both the
/// class factory COM finds by the app's CLSID and the <c>INotificationActivationCallback</c> the factory makes, registered on the
/// UI thread with <c>CoRegisterClassObject(CLSCTX_LOCAL_SERVER, REGCLS_MULTIPLEUSE)</c> and without <c>REGCLS_AGILE</c>. The UI
/// thread is a single-threaded apartment, so COM calls <c>Activate</c> on it from the loop's messages (Microsoft Learn,
/// "Single-Threaded Apartments"). <c>Activate</c> copies the arguments, posts them to the UI's queue, and returns <c>S_OK</c>, so
/// that the handler does not run inside a modal loop's message.
/// </summary>
internal static unsafe class NotificationActivator
{
    // CLASS_E_NOAGGREGATION in winerror.h, which TerraFX does not name.
    private const int ClassNoAggregation = unchecked((int)0x80040110);

    private static readonly void** FactoryTable = CreateFactoryTable();
    private static readonly void** CallbackTable = CreateCallbackTable();

    private static ComObject* _factory;
    private static ComObject* _callback;
    private static uint _cookie;
    private static ActivationOrder? _order;
    private static Action<string, bool>? _activated;

    /// <summary>Gets a value indicating whether the activator is registered.</summary>
    public static bool IsRegistered => _cookie != 0;

    /// <summary>
    /// Gets how many of the activator's native objects are alive: those of the registration, and those COM or a caller still holds
    /// after the revoke.
    /// </summary>
    internal static int LiveObjects { get; private set; }

    /// <summary>
    /// Registers the activator of <paramref name="clsid"/> with COM, before the loop runs and after the app's first function has
    /// returned: a process COM started registers within 60 seconds (Microsoft Learn, "LocalServer32").
    /// </summary>
    /// <param name="clsid">The app's CLSID (<see cref="NotificationClsid.Of"/>).</param>
    /// <param name="startedByNotification">Whether the command line holds the mark.</param>
    /// <param name="activated">
    /// What runs on the UI thread, from the queue, for each activation: the arguments and whether it started the process.
    /// </param>
    /// <exception cref="InvalidOperationException">It is registered already, or COM refused the registration.</exception>
    [UiThreadOnly]
    public static void Register(Guid clsid, bool startedByNotification, Action<string, bool> activated)
    {
        ArgumentNullException.ThrowIfNull(activated);
        UiThread.VerifyAccess();
        if (IsRegistered)
        {
            throw new InvalidOperationException("The notification activator is registered already.");
        }

        _factory = New(FactoryTable);
        _callback = New(CallbackTable);
        _order = new ActivationOrder(startedByNotification);
        _activated = activated;
        uint cookie;
        int result = CoRegisterClassObject(&clsid, (IUnknown*)_factory, (uint)CLSCTX.CLSCTX_LOCAL_SERVER, (uint)REGCLS.REGCLS_MULTIPLEUSE, &cookie);
        if (result < 0)
        {
            Drop();
            Com.ThrowIfFailed(result, "CoRegisterClassObject for the notification activator");
        }

        _cookie = cookie;
    }

    /// <summary>Takes the activator out of COM's table, as <c>Run</c> returns. Not registered, it does nothing.</summary>
    [UiThreadOnly]
    public static void Revoke()
    {
        UiThread.VerifyAccess();
        if (!IsRegistered)
        {
            return;
        }

        _ = CoRevokeClassObject(_cookie);
        _cookie = 0;
        Drop();
    }

    // Gives up the registration's reference to each object and forgets the handler. The revoke does not end every reference:
    // the callback that CreateInstance gave out is held by the caller's proxy, through the stub, until it releases it, and a call
    // can still come in through it; a client that got the class object before the revoke holds it too.
    // Each object is freed by its last Release, and Activate after the revoke does nothing.
    private static void Drop()
    {
        _order = null;
        _activated = null;
        ComObject* factory = _factory;
        ComObject* callback = _callback;
        _factory = null;
        _callback = null;
        _ = ReleaseObject(factory);
        _ = ReleaseObject(callback);
    }

    private static ComObject* New(void** table)
    {
        var made = (ComObject*)NativeMemory.Alloc((nuint)sizeof(ComObject));
        made->Table = table;
        made->References = 1;
        LiveObjects++;
        return made;
    }

    private static uint ReleaseObject(ComObject* self)
    {
        uint left = (uint)Interlocked.Decrement(ref self->References);
        if (left == 0)
        {
            NativeMemory.Free(self);
            LiveObjects--;
        }

        return left;
    }

    private static void** CreateFactoryTable()
    {
        // IUnknown, then IClassFactory in unknwn.h. One table for the process, never freed.
        void** table = (void**)NativeMemory.Alloc((nuint)(5 * sizeof(void*)));
        table[0] = (delegate* unmanaged<void*, Guid*, void**, int>)&FactoryQueryInterface;
        table[1] = (delegate* unmanaged<void*, uint>)&AddRef;
        table[2] = (delegate* unmanaged<void*, uint>)&Release;
        table[3] = (delegate* unmanaged<void*, IUnknown*, Guid*, void**, int>)&CreateInstance;
        table[4] = (delegate* unmanaged<void*, BOOL, int>)&LockServer;
        return table;
    }

    private static void** CreateCallbackTable()
    {
        // IUnknown, then INotificationActivationCallback in notificationactivationcallback.h.
        void** table = (void**)NativeMemory.Alloc((nuint)(4 * sizeof(void*)));
        table[0] = (delegate* unmanaged<void*, Guid*, void**, int>)&CallbackQueryInterface;
        table[1] = (delegate* unmanaged<void*, uint>)&AddRef;
        table[2] = (delegate* unmanaged<void*, uint>)&Release;
        table[3] = (delegate* unmanaged<void*, char*, char*, NOTIFICATION_USER_INPUT_DATA*, uint, int>)&Activate;
        return table;
    }

    [UnmanagedCallersOnly]
    private static int FactoryQueryInterface(void* self, Guid* iid, void** result)
    {
        bool known = *iid == IID.IID_IUnknown || *iid == __uuidof<IClassFactory>();
        return Give(self, known, result);
    }

    [UnmanagedCallersOnly]
    private static int CallbackQueryInterface(void* self, Guid* iid, void** result)
    {
        bool known = *iid == IID.IID_IUnknown || *iid == __uuidof<INotificationActivationCallback>();
        return Give(self, known, result);
    }

    // Gives the object out with a reference of the caller's, as QueryInterface and CreateInstance do.
    private static int Give(void* self, bool known, void** result)
    {
        if (!known)
        {
            *result = null;
            return E.E_NOINTERFACE;
        }

        _ = Interlocked.Increment(ref ((ComObject*)self)->References);
        *result = self;
        return S.S_OK;
    }

    [UnmanagedCallersOnly]
    private static uint AddRef(void* self) => (uint)Interlocked.Increment(ref ((ComObject*)self)->References);

    [UnmanagedCallersOnly]
    private static uint Release(void* self) => ReleaseObject((ComObject*)self);

    [UnmanagedCallersOnly]
    private static int CreateInstance(void* self, IUnknown* outer, Guid* iid, void** result)
    {
        *result = null;
        if (outer is not null)
        {
            return ClassNoAggregation;
        }

        if (_callback is null)
        {
            return E.E_UNEXPECTED;
        }

        bool known = *iid == IID.IID_IUnknown || *iid == __uuidof<INotificationActivationCallback>();
        return Give(_callback, known, result);
    }

    [UnmanagedCallersOnly]
    private static int LockServer(void* self, BOOL locked) => S.S_OK;

    [UnmanagedCallersOnly]
    private static int Activate(void* self, char* appUserModelId, char* invokedArgs, NOTIFICATION_USER_INPUT_DATA* data, uint count)
    {
        try
        {
            if (_activated is not { } activated || _order is not { } order)
            {
                return S.S_OK;
            }

            string arguments = invokedArgs is null ? string.Empty : new string(invokedArgs);
            bool started = order.Next();
            ((UiDispatcher)UiDispatcher.Current).PostCallback(
                static state =>
                {
                    var (handler, text, first) = ((Action<string, bool>, string, bool))state!;
                    handler(text, first);
                },
                (activated, arguments, started)
            );
        }
        catch (Exception exception)
        {
            ErrorReporting.Report(exception, ExceptionSource.Window);
        }

        return S.S_OK;
    }

    // A native COM object: its table, then its count of references, which COM's calls change on the UI thread and a proxy's
    // release may change on another.
    [StructLayout(LayoutKind.Sequential)]
    private struct ComObject
    {
        public void** Table;
        public int References;
    }
}
