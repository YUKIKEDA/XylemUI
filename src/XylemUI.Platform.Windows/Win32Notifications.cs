using TerraFX.Interop.Windows;
using TerraFX.Interop.WinRT;
using static TerraFX.Interop.Windows.Windows;
using static TerraFX.Interop.WinRT.WinRT;

namespace XylemUI.Platform.Windows;

/// <summary>
/// The app's notifications on Windows (design §6.0.3, "通知"): toasts shown with <c>CreateToastNotifierWithId(AppId)</c> through
/// WinRT's vtables (作り手の選択: no WinRT projection, as <see cref="Win32UISettings"/>), the keys under HKCU that let a press start
/// the app (<see cref="NotificationRegistration"/>), and the activator that takes the presses (<see cref="NotificationActivator"/>).
/// The process's AppUserModelID is not set (Issue #164, comment 8089521992), so the taskbar groups the app's buttons as before.
/// <para>
/// <see cref="Start"/> prepares the parts of a toast on a thread-pool thread (決定, PR #2059, comment 8111982721): the first
/// WinRT activation of the toast classes and the notifier of the app's ID took 310 to 423 ms on the UI thread of a new process,
/// and about 5 ms after they were made once on another thread. <see cref="Show"/> keeps its meaning: it waits for a preparation
/// that has not ended, uses the parts it made (agile, or through agile references resolved on the UI thread), and makes them
/// itself when the preparation failed, so its own failure is what it reports.
/// </para>
/// </summary>
/// <param name="registration">Where the keys are written: <see cref="NotificationRegistration.User"/>, or a test's own root.</param>
internal sealed unsafe class Win32Notifications(NotificationRegistration registration) : IPlatformNotifications
{
    private const string ManagerClass = "Windows.UI.Notifications.ToastNotificationManager";
    private const string ToastClass = "Windows.UI.Notifications.ToastNotification";
    private const string XmlClass = "Windows.Data.Xml.Dom.XmlDocument";

    private readonly HashSet<string> _registered = [];
    private bool? _elevated;

    // The preparation Start began, and the parts it made once the UI thread took them.
    private Task<ToastParts>? _preparing;
    private ToastParts? _parts;

    /// <summary>
    /// Gets what makes the parts of a toast for an app ID, on the preparation's thread: <see cref="ToastParts.Make"/> unless a test
    /// gives its own.
    /// </summary>
    internal Func<string, ToastParts> MakeParts { get; init; } = ToastParts.Make;

    /// <inheritdoc/>
    [UiThreadOnly]
    public bool Show(string appId, string? displayName, AppNotification notification)
    {
        ArgumentNullException.ThrowIfNull(appId);
        ArgumentNullException.ThrowIfNull(notification);
        UiThread.VerifyAccess();
        string xml = ToastXml.Write(notification.Title, notification.Body, notification.Arguments);

        // Windows shows nothing of an elevated process (Issue #164, comment 8089520154; Windows App SDK's IsSupported).
        if (_elevated ??= IsElevated())
        {
            return false;
        }

        string executable = Environment.ProcessPath ?? throw new InvalidOperationException("The process has no executable path.");
        if (!_registered.Contains(appId))
        {
            if (!registration.Write(appId, displayName ?? Path.GetFileNameWithoutExtension(executable), executable))
            {
                throw new InvalidOperationException($"The registration of the notifications of '{appId}' could not be written.");
            }

            _ = _registered.Add(appId);
        }

        ShowToast(appId, xml, notification.Tag, TakeParts(appId));
        return true;
    }

    /// <inheritdoc/>
    [UiThreadOnly]
    public void RemoveRegistration(string appId)
    {
        ArgumentNullException.ThrowIfNull(appId);
        UiThread.VerifyAccess();
        ClearHistory(appId);
        _ = registration.Remove(appId);
        _ = _registered.Remove(appId);
    }

    /// <inheritdoc/>
    [UiThreadOnly]
    public void Start(string appId, Action<NotificationActivation> activated)
    {
        ArgumentNullException.ThrowIfNull(appId);
        ArgumentNullException.ThrowIfNull(activated);
        UiThread.VerifyAccess();
        if (Environment.ProcessPath is { } executable)
        {
            _ = registration.Repair(appId, executable);
        }

        bool started = Array.IndexOf(Environment.GetCommandLineArgs(), NotificationRegistration.ActivatedArgument) >= 0;
        NotificationActivator.Register(NotificationClsid.Of(appId), started, (arguments, first) =>
            activated(new NotificationActivation(arguments, first))
        );

        // An elevated process shows nothing, so it prepares nothing.
        if (!(_elevated ??= IsElevated()))
        {
            Prepare(appId);
        }
    }

    /// <inheritdoc/>
    [UiThreadOnly]
    public void Stop()
    {
        NotificationActivator.Revoke();
        _ = TakeParts(null);
        _parts?.Dispose();
        _parts = null;
    }

    /// <summary>
    /// Begins to make the parts of a toast for <paramref name="appId"/> on a thread-pool thread; <see cref="Start"/> does it for a
    /// process that is not elevated. A preparation already begun is replaced once it ends.
    /// </summary>
    /// <param name="appId">The app's ID.</param>
    [UiThreadOnly]
    internal void Prepare(string appId)
    {
        UiThread.VerifyAccess();
        _ = TakeParts(null);
        Func<string, ToastParts> make = MakeParts;
        _preparing = Task.Run(() => make(appId));
    }

    /// <summary>
    /// Gets the prepared parts for an app ID, once the preparation ended: the UI thread waits for one that has not, which needs
    /// nothing of the UI thread, so the wait ends. A preparation that failed, or that made the parts of another ID, gives none:
    /// the show makes them itself and reports its own failure.
    /// </summary>
    /// <param name="appId">The app's ID; <see langword="null"/> to end the preparation and keep what it made.</param>
    /// <returns>The parts, or <see langword="null"/>.</returns>
    internal ToastParts? TakeParts(string? appId)
    {
        if (_preparing is { } preparing)
        {
            _preparing = null;
            ToastParts? made = null;
            try
            {
                made = preparing.GetAwaiter().GetResult();
            }
            catch (InvalidOperationException)
            {
                // The show makes the parts itself, and its failure is the one the app sees.
            }

            if (made is not null)
            {
                _parts?.Dispose();
                _parts = made;
            }
        }

        if (appId is null || _parts?.AppId != appId)
        {
            return null;
        }

        _parts.Resolve();
        return _parts;
    }

    // Shows a toast with the prepared parts where there are some, and makes the others here.
    private static void ShowToast(string appId, string xml, string? tag, ToastParts? parts)
    {
        IToastNotifier* notifier = null;
        IXmlDocument* document = null;
        IToastNotificationFactory* factory = null;
        IToastNotification* toast = null;
        bool ownFactory = parts is not { ToastFactory: not 0 };
        bool ownNotifier = parts is not { Notifier: not 0 };
        try
        {
            document = ReadXml(xml);
            factory = ownFactory ? Factory<IToastNotificationFactory>(ToastClass) : (IToastNotificationFactory*)parts!.ToastFactory;
            Com.ThrowIfFailed(factory->CreateToastNotification(document, &toast), "IToastNotificationFactory::CreateToastNotification");
            if (tag is not null)
            {
                SetTag(toast, tag);
            }

            notifier = ownNotifier ? Notifier(appId) : (IToastNotifier*)parts!.Notifier;
            Com.ThrowIfFailed(notifier->Show(toast), "IToastNotifier::Show");
        }
        finally
        {
            Release(toast);
            if (ownFactory)
            {
                Release(factory);
            }

            Release(document);
            if (ownNotifier)
            {
                Release(notifier);
            }
        }
    }

    private static IToastNotifier* Notifier(string appId)
    {
        IToastNotificationManagerStatics* manager = Factory<IToastNotificationManagerStatics>(ManagerClass);
        try
        {
            IToastNotifier* notifier;
            using var id = new WinRTString(appId);
            Com.ThrowIfFailed(manager->CreateToastNotifierWithId(id.Value, &notifier), "CreateToastNotifierWithId");
            return notifier;
        }
        finally
        {
            Release(manager);
        }
    }

    private static void ClearHistory(string appId)
    {
        IToastNotificationManagerStatics2* manager = null;
        IToastNotificationHistory* history = null;
        try
        {
            manager = Factory<IToastNotificationManagerStatics2>(ManagerClass);
            Com.ThrowIfFailed(manager->get_History(&history), "IToastNotificationManagerStatics2::get_History");
            using var id = new WinRTString(appId);
            Com.ThrowIfFailed(history->ClearWithId(id.Value), "IToastNotificationHistory::ClearWithId");
        }
        finally
        {
            Release(history);
            Release(manager);
        }
    }

    private static IXmlDocument* ReadXml(string xml)
    {
        IInspectable* instance = null;
        IXmlDocumentIO* io = null;
        IXmlDocument* document = null;
        try
        {
            using (var name = new WinRTString(XmlClass))
            {
                Com.ThrowIfFailed(RoActivateInstance(name.Value, &instance), "RoActivateInstance of XmlDocument");
            }

            Guid ioIid = __uuidof<IXmlDocumentIO>();
            Com.ThrowIfFailed(instance->QueryInterface(&ioIid, (void**)&io), "XmlDocument's IXmlDocumentIO");
            using (var text = new WinRTString(xml))
            {
                Com.ThrowIfFailed(io->LoadXml(text.Value), "IXmlDocumentIO::LoadXml");
            }

            Guid documentIid = __uuidof<IXmlDocument>();
            Com.ThrowIfFailed(instance->QueryInterface(&documentIid, (void**)&document), "XmlDocument's IXmlDocument");
            IXmlDocument* result = document;
            document = null;
            return result;
        }
        finally
        {
            Release(document);
            Release(io);
            Release(instance);
        }
    }

    private static void SetTag(IToastNotification* toast, string tag)
    {
        IToastNotification2* tagged = null;
        try
        {
            Guid iid = __uuidof<IToastNotification2>();
            Com.ThrowIfFailed(toast->QueryInterface(&iid, (void**)&tagged), "ToastNotification's IToastNotification2");
            using var value = new WinRTString(tag);
            Com.ThrowIfFailed(tagged->put_Tag(value.Value), "IToastNotification2::put_Tag");
        }
        finally
        {
            Release(tagged);
        }
    }

    private static T* Factory<T>(string className)
        where T : unmanaged, TerraFX.Interop.INativeGuid
    {
        T* factory = null;
        using var name = new WinRTString(className);
        Guid iid = __uuidof<T>();
        Com.ThrowIfFailed(RoGetActivationFactory(name.Value, &iid, (void**)&factory), $"RoGetActivationFactory of {className}");
        return factory;
    }

    private static void Release<T>(T* pointer)
        where T : unmanaged
    {
        if (pointer is not null)
        {
            _ = ((IUnknown*)pointer)->Release();
        }
    }

    /// <summary>Returns whether the process runs elevated, as an administrator through UAC or with UAC off.</summary>
    /// <returns><see langword="true"/> when the process token is elevated.</returns>
    internal static bool IsElevated()
    {
        HANDLE token;
        if (OpenProcessToken(GetCurrentProcess(), TOKEN.TOKEN_QUERY, &token) == BOOL.FALSE)
        {
            return false;
        }

        try
        {
            TOKEN_ELEVATION elevation;
            uint size;
            return GetTokenInformation(token, TOKEN_INFORMATION_CLASS.TokenElevation, &elevation, (uint)sizeof(TOKEN_ELEVATION), &size) != BOOL.FALSE
                && elevation.TokenIsElevated != 0;
        }
        finally
        {
            _ = CloseHandle(token);
        }
    }

    /// <summary>
    /// The parts of a toast made ahead on a thread-pool thread: the toast factory and the notifier of an app ID. Neither is agile
    /// on every version of Windows (on Windows 11 neither answers <c>IAgileObject</c>; on a CI runner the factory does), so each is
    /// kept as it is when it is agile, and otherwise through an agile reference (<c>RoGetAgileReference</c>) that
    /// <see cref="Resolve"/> turns into a proxy of the UI thread's apartment. Making them also loads what the first XML document
    /// needs.
    /// </summary>
    internal sealed class ToastParts : IDisposable
    {
        private IAgileReference* _factoryReference;
        private IAgileReference* _notifierReference;

        private ToastParts(string appId)
        {
            AppId = appId;
        }

        /// <summary>Gets the app ID of the notifier.</summary>
        public string AppId { get; }

        /// <summary>Gets the kept <c>IToastNotificationFactory</c>; 0 until <see cref="Resolve"/> when it is not agile.</summary>
        public nint ToastFactory { get; private set; }

        /// <summary>Gets the kept <c>IToastNotifier</c> of the app ID; 0 until <see cref="Resolve"/> when it is not agile.</summary>
        public nint Notifier { get; private set; }

        /// <summary>
        /// Makes the parts for an app ID, on the calling thread.
        /// </summary>
        /// <param name="appId">The app's ID.</param>
        /// <returns>The parts.</returns>
        /// <exception cref="InvalidOperationException">WinRT could not make one of them.</exception>
        public static ToastParts Make(string appId)
        {
            var parts = new ToastParts(appId);
            IToastNotificationFactory* factory = null;
            IToastNotifier* notifier = null;
            try
            {
                Release(ReadXml("<toast/>"));
                factory = Factory<IToastNotificationFactory>(ToastClass);
                notifier = Win32Notifications.Notifier(appId);
                parts.ToastFactory = Keep((IUnknown*)factory, __uuidof<IToastNotificationFactory>(), out parts._factoryReference);
                parts.Notifier = Keep((IUnknown*)notifier, __uuidof<IToastNotifier>(), out parts._notifierReference);
                return parts;
            }
            catch
            {
                parts.Dispose();
                throw;
            }
            finally
            {
                Release(notifier);
                Release(factory);
            }
        }

        /// <summary>
        /// Turns the parts kept through agile references into proxies of the calling thread's apartment, on the thread that uses
        /// them (the UI thread). A part that cannot be resolved is left at 0, and the show makes its own.
        /// </summary>
        public void Resolve()
        {
            if (ToastFactory == 0)
            {
                ToastFactory = Resolved(ref _factoryReference, __uuidof<IToastNotificationFactory>());
            }

            if (Notifier == 0)
            {
                Notifier = Resolved(ref _notifierReference, __uuidof<IToastNotifier>());
            }
        }

        /// <inheritdoc/>
        public void Dispose()
        {
            Release((IUnknown*)ToastFactory);
            Release((IUnknown*)Notifier);
            Release(_factoryReference);
            Release(_notifierReference);
            ToastFactory = 0;
            Notifier = 0;
            _factoryReference = null;
            _notifierReference = null;
        }

        // The object itself when it is agile, with a reference of its own; otherwise 0 and an agile reference to it.
        private static nint Keep(IUnknown* pointer, Guid iid, out IAgileReference* reference)
        {
            reference = null;
            IUnknown* agile = null;
            Guid agileIid = IID.IID_IAgileObject;
            if (pointer->QueryInterface(&agileIid, (void**)&agile) >= 0)
            {
                _ = agile->Release();
                _ = pointer->AddRef();
                return (nint)pointer;
            }

            IAgileReference* made;
            Com.ThrowIfFailed(RoGetAgileReference(AgileReferenceOptions.AGILEREFERENCE_DEFAULT, &iid, pointer, &made), "RoGetAgileReference");
            reference = made;
            return 0;
        }

        private static nint Resolved(ref IAgileReference* reference, Guid iid)
        {
            if (reference is null)
            {
                return 0;
            }

            void* resolved = null;
            int result = reference->Resolve(&iid, &resolved);
            _ = reference->Release();
            reference = null;
            return result >= 0 ? (nint)resolved : 0;
        }
    }

    // An HSTRING that owns its copy of a string, deleted at the end of its scope.
    private readonly struct WinRTString : IDisposable
    {
        public WinRTString(string text)
        {
            HSTRING value;
            fixed (char* chars = text)
            {
                Com.ThrowIfFailed(WindowsCreateString(chars, (uint)text.Length, &value), "WindowsCreateString");
            }

            Value = value;
        }

        public HSTRING Value { get; }

        public void Dispose() => _ = WindowsDeleteString(Value);
    }
}
