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

    private static void** _factory;
    private static void** _callback;
    private static uint _cookie;
    private static ActivationOrder? _order;
    private static Action<string, bool>? _activated;

    /// <summary>Gets a value indicating whether the activator is registered.</summary>
    public static bool IsRegistered => _cookie != 0;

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

        _factory = (void**)NativeMemory.Alloc((nuint)sizeof(void*));
        *_factory = FactoryTable;
        _callback = (void**)NativeMemory.Alloc((nuint)sizeof(void*));
        *_callback = CallbackTable;
        _order = new ActivationOrder(startedByNotification);
        _activated = activated;
        uint cookie;
        int result = CoRegisterClassObject(&clsid, (IUnknown*)_factory, (uint)CLSCTX.CLSCTX_LOCAL_SERVER, (uint)REGCLS.REGCLS_MULTIPLEUSE, &cookie);
        if (result < 0)
        {
            Free();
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
        Free();
    }

    // The two objects live from Register to Revoke and count no references: COM's references end with the revoke, and an
    // activation in flight holds the callback only during the call.
    private static void Free()
    {
        NativeMemory.Free(_factory);
        NativeMemory.Free(_callback);
        _factory = null;
        _callback = null;
        _order = null;
        _activated = null;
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
        *result = known ? self : null;
        return known ? S.S_OK : E.E_NOINTERFACE;
    }

    [UnmanagedCallersOnly]
    private static int CallbackQueryInterface(void* self, Guid* iid, void** result)
    {
        bool known = *iid == IID.IID_IUnknown || *iid == __uuidof<INotificationActivationCallback>();
        *result = known ? self : null;
        return known ? S.S_OK : E.E_NOINTERFACE;
    }

    [UnmanagedCallersOnly]
    private static uint AddRef(void* self) => 2;

    [UnmanagedCallersOnly]
    private static uint Release(void* self) => 1;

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
        *result = known ? _callback : null;
        return known ? S.S_OK : E.E_NOINTERFACE;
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
}
