using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace XylemUI.Desktop.Tests;

/// <summary>
/// Diagnostic, to be removed: a COM UI Automation client that counts the events of one id in a window's subtree, through
/// <c>IUIAutomation::AddAutomationEventHandler</c> with a handler of its own, beside the managed client of UIAutomationClient. It
/// runs on an MTA thread of its own from <see cref="Start"/> to <see cref="Stop"/>.
/// </summary>
internal sealed unsafe partial class UiaComEventCount : IDisposable
{
    // IUIAutomation (UIAutomationClient.h, IUIAutomationVtbl): ElementFromHandle is slot 6, AddAutomationEventHandler slot 32,
    // RemoveAutomationEventHandler slot 33. IUIAutomationElement: get_CurrentName is slot 23, get_CurrentControlType slot 21.
    private const int ElementFromHandleSlot = 6;
    private const int AddAutomationEventHandlerSlot = 32;
    private const int RemoveAutomationEventHandlerSlot = 33;
    private const int CurrentControlTypeSlot = 21;
    private const int CurrentNameSlot = 23;
    private const int ReleaseSlot = 2;
    private const int TreeScopeSubtree = 7;
    private const uint ClsctxInprocServer = 1;
    private const uint CoinitMultithreaded = 0;
    private const int NoInterface = unchecked((int)0x80004002);

    private static readonly Guid ClsidCuiAutomation8 = new("e22ad333-b25f-460c-83d0-0581107395c9");
    private static readonly Guid IidIuiAutomation = new("30cbe57d-d9d0-452a-ab13-7ac5ac4825ee");
    private static readonly Guid IidIUnknown = new("00000000-0000-0000-c000-000000000046");
    private static readonly Guid IidIuiAutomationEventHandler = new("146c3c17-f12e-4e22-8c27-f894b9b79c69");

    // The handler's vtable: IUnknown, then HandleAutomationEvent.
    private static readonly nint* Vtable = MakeVtable();

    private readonly List<string> _names = [];
    private readonly ManualResetEventSlim _ready = new();
    private readonly ManualResetEventSlim _stop = new();
    private Thread? _thread;
    private Exception? _error;

    /// <summary>
    /// Starts the client and waits until it listens for an event of an id in a window's subtree.
    /// </summary>
    /// <param name="hwnd">The window.</param>
    /// <param name="eventId">The event's id (UIA_LiveRegionChangedEventId is 20024).</param>
    /// <returns>The client.</returns>
    public static UiaComEventCount Start(nint hwnd, int eventId)
    {
        var count = new UiaComEventCount();
        count._thread = new Thread(() => count.Run(hwnd, eventId)) { IsBackground = true };
        count._thread.SetApartmentState(ApartmentState.MTA);
        count._thread.Start();

        // The window's UI thread answers the client's first request for the window's element: the loop runs while it waits.
        using (var watchdog = new LoopWatchdog())
        {
            LoopTestHelpers.RunLoop(watchdog, () => count._ready.IsSet, () => { });
        }

        return count;
    }

    /// <summary>
    /// Stops the client and gives the senders of the events it got, as "control type id 'name'", in order.
    /// </summary>
    /// <returns>The senders, or the error the client met.</returns>
    public string Stop()
    {
        _stop.Set();

        // Removing the handler may ask the window's UI thread too: the loop runs until the client's thread ends.
        using (var watchdog = new LoopWatchdog())
        {
            LoopTestHelpers.RunLoop(watchdog, () => !_thread!.IsAlive, () => { });
        }

        _thread!.Join();
        if (_error is not null)
        {
            return "error " + _error.Message;
        }

        lock (_names)
        {
            return string.Join(" | ", _names);
        }
    }

    /// <summary>
    /// Frees the client's events, after <see cref="Stop"/>.
    /// </summary>
    public void Dispose()
    {
        _ready.Dispose();
        _stop.Dispose();
    }

    private void Run(nint hwnd, int eventId)
    {
        int initialized = CoInitializeEx(null, CoinitMultithreaded);
        void* automation = null;
        void* root = null;
        var handle = GCHandle.Alloc(this);
        var handler = (Handler*)NativeMemory.Alloc((nuint)sizeof(Handler));
        handler->Vtable = Vtable;
        handler->Self = GCHandle.ToIntPtr(handle);
        bool added = false;
        try
        {
            Guid clsid = ClsidCuiAutomation8;
            Guid iid = IidIuiAutomation;
            Check(CoCreateInstance(&clsid, null, ClsctxInprocServer, &iid, &automation));
            Check(((delegate* unmanaged<void*, nint, void**, int>)Slot(automation, ElementFromHandleSlot))(automation, hwnd, &root));
            Check(
                ((delegate* unmanaged<void*, int, void*, int, void*, void*, int>)Slot(automation, AddAutomationEventHandlerSlot))(
                    automation,
                    eventId,
                    root,
                    TreeScopeSubtree,
                    null,
                    handler
                )
            );
            added = true;
            _ready.Set();
            _stop.Wait();
        }
        catch (Exception exception)
        {
            _error = exception;
            _ready.Set();
        }
        finally
        {
            if (added)
            {
                _ = ((delegate* unmanaged<void*, int, void*, void*, int>)Slot(automation, RemoveAutomationEventHandlerSlot))(
                    automation,
                    eventId,
                    root,
                    handler
                );
            }

            Release(root);
            Release(automation);

            // UIA holds no reference once the handler is removed; the memory and the handle go with the client.
            NativeMemory.Free(handler);
            handle.Free();
            if (initialized >= 0)
            {
                CoUninitialize();
            }
        }
    }

    private void Got(void* sender)
    {
        int type = 0;
        nint name = 0;
        _ = ((delegate* unmanaged<void*, int*, int>)Slot(sender, CurrentControlTypeSlot))(sender, &type);
        _ = ((delegate* unmanaged<void*, nint*, int>)Slot(sender, CurrentNameSlot))(sender, &name);
        string text = name == 0 ? string.Empty : Marshal.PtrToStringBSTR(name);
        if (name != 0)
        {
            Marshal.FreeBSTR(name);
        }

        lock (_names)
        {
            _names.Add($"at {Environment.TickCount64} {type} '{text}'");
        }
    }

    private static nint* MakeVtable()
    {
        var vtable = (nint*)NativeMemory.Alloc(4, (nuint)sizeof(nint));
        vtable[0] = (nint)(delegate* unmanaged<Handler*, Guid*, void**, int>)&QueryInterface;
        vtable[1] = (nint)(delegate* unmanaged<Handler*, uint>)&AddRef;
        vtable[2] = (nint)(delegate* unmanaged<Handler*, uint>)&ReleaseHandler;
        vtable[3] = (nint)(delegate* unmanaged<Handler*, void*, int, int>)&HandleAutomationEvent;
        return vtable;
    }

    [UnmanagedCallersOnly]
    private static int QueryInterface(Handler* self, Guid* iid, void** instance)
    {
        if (*iid == IidIUnknown || *iid == IidIuiAutomationEventHandler)
        {
            *instance = self;
            return 0;
        }

        *instance = null;
        return NoInterface;
    }

    // The client owns the handler's memory until it is removed, so the count is not kept.
    [UnmanagedCallersOnly]
    private static uint AddRef(Handler* self) => 1;

    [UnmanagedCallersOnly]
    private static uint ReleaseHandler(Handler* self) => 1;

    [UnmanagedCallersOnly]
    private static int HandleAutomationEvent(Handler* self, void* sender, int eventId)
    {
        try
        {
            ((UiaComEventCount)GCHandle.FromIntPtr(self->Self).Target!).Got(sender);
        }
        catch (Exception)
        {
            // A read that fails leaves the event out; the count is a diagnostic.
        }

        return 0;
    }

    private static void* Slot(void* instance, int slot) => (*(void***)instance)[slot];

    private static void Release(void* instance)
    {
        if (instance != null)
        {
            _ = ((delegate* unmanaged<void*, uint>)Slot(instance, ReleaseSlot))(instance);
        }
    }

    private static void Check(int result) => Marshal.ThrowExceptionForHR(result);

    [LibraryImport("ole32.dll")]
    private static partial int CoInitializeEx(void* reserved, uint coInit);

    [LibraryImport("ole32.dll")]
    private static partial void CoUninitialize();

    [LibraryImport("ole32.dll")]
    private static partial int CoCreateInstance(Guid* clsid, void* outer, uint context, Guid* iid, void** instance);

    // The COM object the client hands UIA: its vtable, then the handle of the client.
    [StructLayout(LayoutKind.Sequential)]
    private struct Handler
    {
        public nint* Vtable;
        public nint Self;
    }
}
