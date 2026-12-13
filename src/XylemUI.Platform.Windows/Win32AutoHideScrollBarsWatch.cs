using System.Runtime.InteropServices;
using TerraFX.Interop.Windows;
using TerraFX.Interop.WinRT;
using static TerraFX.Interop.Windows.Windows;

namespace XylemUI.Platform.Windows;

/// <summary>
/// The host's handler of <c>IUISettings5::AutoHideScrollBarsChanged</c> (design §13.1, "The scroll group", row B10): Windows sends no
/// <c>WM_SETTINGCHANGE</c> to a top-level window when "Always show scrollbars" is turned on or off (the owner's check on PR #1314), so
/// the settings learn the change from this event. The <c>UISettings</c>, the handler, and the event's token live until
/// <see cref="Dispose"/>, which removes the handler, as WinUI keeps them in its core and removes the handler when the core is torn
/// down (microsoft-ui-xaml <c>3f2cbed9</c>, <c>dxaml/xcp/dxaml/lib/DXamlCoreLightup.cpp</c>, lines 31 to 78).
/// </summary>
/// <remarks>
/// The event comes on a thread of the thread pool (WinUI's comment at line 64 of that file), so the handler is agile, as WinUI's
/// <c>MakeAgileCallback</c> makes it with WRL's <c>FtmBase</c> (<c>dxaml/xcp/components/base/inc/wrlhelper.h</c>, lines 8 to 20), and
/// it only posts the settings' id to the UI thread's queue (<see cref="Win32PlatformSettings.PostReadAgain"/>).
/// </remarks>
internal sealed unsafe class Win32AutoHideScrollBarsWatch : IDisposable
{
    private IUISettings5* _settings;
    private AutoHideScrollBarsHandler* _handler;
    private EventRegistrationToken _token;

    private Win32AutoHideScrollBarsWatch(IUISettings5* settings, AutoHideScrollBarsHandler* handler, EventRegistrationToken token)
    {
        _settings = settings;
        _handler = handler;
        _token = token;
    }

    /// <summary>
    /// Gets the handler, for the tests: they call it as the event source does and count its references.
    /// </summary>
    internal AutoHideScrollBarsHandler* Handler => _handler;

    /// <summary>
    /// Adds a handler to a new <c>UISettings</c>' <c>AutoHideScrollBarsChanged</c> that posts the reading again of the settings whose
    /// id is given; <see langword="null"/> when <c>UISettings</c> cannot be made, has no <c>IUISettings5</c> (a Windows before 10
    /// version 1903), or the handler cannot be made or added: the settings then learn the value only when they read again for a
    /// message of a window.
    /// </summary>
    /// <param name="settingsId">The settings' id in <see cref="NativeHandleTable"/>.</param>
    /// <returns>The watch, which the settings dispose; or <see langword="null"/>.</returns>
    public static Win32AutoHideScrollBarsWatch? Start(nint settingsId)
    {
        IUISettings5* settings = Win32UISettings.Query<IUISettings5>();
        if (settings is null)
        {
            return null;
        }

        AutoHideScrollBarsHandler* handler = AutoHideScrollBarsHandler.Create(settingsId);
        if (handler is null)
        {
            _ = settings->Release();
            return null;
        }

        EventRegistrationToken token;
        if (
            settings->add_AutoHideScrollBarsChanged(
                (ITypedEventHandler<Pointer<IUISettings>, Pointer<IUISettingsAutoHideScrollBarsChangedEventArgs>>*)handler,
                &token
            ) < 0
        )
        {
            AutoHideScrollBarsHandler.Release(handler);
            _ = settings->Release();
            return null;
        }

        return new Win32AutoHideScrollBarsWatch(settings, handler, token);
    }

    /// <summary>
    /// Removes the handler and releases the <c>UISettings</c> and the owner's reference to the handler. A second call does nothing.
    /// </summary>
    /// <remarks>
    /// An event already on its way may still call the handler, which the event source keeps alive while it calls; the id it posts
    /// then resolves to nothing, since the settings release it with the watch.
    /// </remarks>
    public void Dispose()
    {
        if (_settings is null)
        {
            return;
        }

        _ = _settings->remove_AutoHideScrollBarsChanged(_token);
        _token = default;
        _ = _settings->Release();
        _settings = null;
        AutoHideScrollBarsHandler.Release(_handler);
        _handler = null;
    }
}

/// <summary>
/// The handler of <c>AutoHideScrollBarsChanged</c>: a native object of the delegate <c>TypedEventHandler&lt;UISettings,
/// UISettingsAutoHideScrollBarsChangedEventArgs&gt;</c>, whose first field points to a table of
/// <see cref="UnmanagedCallersOnlyAttribute"/> functions (.cursor/rules/interop.mdc). It counts its references with
/// <see cref="Interlocked"/>, since the event source calls and releases it on its own threads, and is freed when the count reaches 0.
/// </summary>
/// <remarks>
/// It is agile as WRL's <c>FtmBase</c> makes an object agile: it answers <c>IAgileObject</c>, and <c>IMarshal</c> through a
/// free-threaded marshaler it aggregates. A WinRT delegate derives from <c>IUnknown</c>, not <c>IInspectable</c>, so <c>Invoke</c>
/// is the fourth function of the table.
/// </remarks>
internal unsafe struct AutoHideScrollBarsHandler
{
    // TypedEventHandler<UISettings, UISettingsAutoHideScrollBarsChangedEventArgs>: the Windows SDK 10.0.26100.0's
    // winrt/windows.ui.viewmanagement.h, line 1421. TerraFX declares the generic interface without the IIDs of its instances.
    private static readonly Guid DelegateIid = new(0x808aef30, 0x2660, 0x51b0, 0x9c, 0x11, 0xf7, 0x5d, 0xd4, 0x20, 0x06, 0xb4);

    private static readonly void** Table = CreateTable();

    private void** _table;
    private int _references;
    private IUnknown* _marshaler;
    private nint _settingsId;

    /// <summary>
    /// Gets the number of references, for the tests.
    /// </summary>
    internal readonly int References => Volatile.Read(in _references);

    /// <summary>
    /// Allocates a handler with one reference, its owner's, and the free-threaded marshaler it aggregates.
    /// </summary>
    /// <param name="settingsId">The settings' id in <see cref="NativeHandleTable"/>, which the handler posts.</param>
    /// <returns>The handler, or <see langword="null"/> when the marshaler cannot be made.</returns>
    public static AutoHideScrollBarsHandler* Create(nint settingsId)
    {
        var handler = (AutoHideScrollBarsHandler*)NativeMemory.AllocZeroed((nuint)sizeof(AutoHideScrollBarsHandler));
        handler->_table = Table;
        handler->_references = 1;
        handler->_settingsId = settingsId;
        IUnknown* marshaler = null;
        if (CoCreateFreeThreadedMarshaler((IUnknown*)handler, &marshaler) < 0)
        {
            NativeMemory.Free(handler);
            return null;
        }

        handler->_marshaler = marshaler;
        return handler;
    }

    /// <summary>
    /// Releases a reference: the owner's, or one a test took.
    /// </summary>
    /// <param name="handler">The handler.</param>
    public static void Release(AutoHideScrollBarsHandler* handler) => _ = ReleaseThis(handler);

    /// <summary>
    /// Calls the handler's <c>Invoke</c> through its table, as the event source does, for the tests.
    /// </summary>
    /// <param name="handler">The handler.</param>
    /// <returns>The <c>HRESULT</c> it returned.</returns>
    internal static int InvokeThroughTable(AutoHideScrollBarsHandler* handler) =>
        ((delegate* unmanaged<AutoHideScrollBarsHandler*, void*, void*, int>)handler->_table[3])(handler, null, null);

    /// <summary>
    /// Takes a reference through the handler's table, for the tests.
    /// </summary>
    /// <param name="handler">The handler.</param>
    internal static void AddRefThroughTable(AutoHideScrollBarsHandler* handler) =>
        _ = ((delegate* unmanaged<AutoHideScrollBarsHandler*, uint>)handler->_table[1])(handler);

    private static uint ReleaseThis(AutoHideScrollBarsHandler* self)
    {
        int left = Interlocked.Decrement(ref self->_references);
        if (left == 0)
        {
            // The aggregated marshaler is released through its own IUnknown, which does not call back into this object.
            if (self->_marshaler is not null)
            {
                _ = self->_marshaler->Release();
            }

            NativeMemory.Free(self);
        }

        return (uint)left;
    }

    private static void** CreateTable()
    {
        // IUnknown, then the delegate's Invoke. One table for the process, never freed.
        void** table = (void**)NativeMemory.Alloc((nuint)(4 * sizeof(void*)));
        table[0] = (delegate* unmanaged<AutoHideScrollBarsHandler*, Guid*, void**, int>)&QueryInterface;
        table[1] = (delegate* unmanaged<AutoHideScrollBarsHandler*, uint>)&AddRef;
        table[2] = (delegate* unmanaged<AutoHideScrollBarsHandler*, uint>)&ReleaseCallback;
        table[3] = (delegate* unmanaged<AutoHideScrollBarsHandler*, void*, void*, int>)&Invoke;
        return table;
    }

    // The reference counting and the interface queries call nothing that throws (the IIDs are constants, the marshaler's query is
    // native code), so they have no catch.
    [UnmanagedCallersOnly]
    private static int QueryInterface(AutoHideScrollBarsHandler* self, Guid* iid, void** result)
    {
        if (*iid == IID.IID_IUnknown || *iid == DelegateIid || *iid == IID.IID_IAgileObject)
        {
            *result = self;
            _ = Interlocked.Increment(ref self->_references);
            return S.S_OK;
        }

        if (*iid == IID.IID_IMarshal)
        {
            // The aggregated marshaler's interface counts its references on this object (COM's aggregation).
            return self->_marshaler->QueryInterface(iid, result);
        }

        *result = null;
        return E.E_NOINTERFACE;
    }

    [UnmanagedCallersOnly]
    private static uint AddRef(AutoHideScrollBarsHandler* self) => (uint)Interlocked.Increment(ref self->_references);

    [UnmanagedCallersOnly]
    private static uint ReleaseCallback(AutoHideScrollBarsHandler* self) => ReleaseThis(self);

    // On a thread of the thread pool: the handle table has no lock and Core belongs to the UI thread, so only the id is posted
    // (design §2.12). ErrorReporting belongs to the UI thread too, so a post that fails (out of memory) returns its HRESULT to the
    // event source instead of being reported.
    [UnmanagedCallersOnly]
    private static int Invoke(AutoHideScrollBarsHandler* self, void* sender, void* args)
    {
        try
        {
            Win32PlatformSettings.PostReadAgain(self->_settingsId);
            return S.S_OK;
        }
        catch (Exception exception)
        {
            return exception.HResult;
        }
    }
}
