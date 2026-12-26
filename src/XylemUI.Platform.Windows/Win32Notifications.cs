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
/// </summary>
/// <param name="registration">Where the keys are written: <see cref="NotificationRegistration.User"/>, or a test's own root.</param>
internal sealed unsafe class Win32Notifications(NotificationRegistration registration) : IPlatformNotifications
{
    private const string ManagerClass = "Windows.UI.Notifications.ToastNotificationManager";
    private const string ToastClass = "Windows.UI.Notifications.ToastNotification";
    private const string XmlClass = "Windows.Data.Xml.Dom.XmlDocument";

    private readonly HashSet<string> _registered = [];
    private bool? _elevated;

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

        ShowToast(appId, xml, notification.Tag);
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
    }

    /// <inheritdoc/>
    [UiThreadOnly]
    public void Stop() => NotificationActivator.Revoke();

    private static void ShowToast(string appId, string xml, string? tag)
    {
        IToastNotificationManagerStatics* manager = null;
        IToastNotifier* notifier = null;
        IXmlDocument* document = null;
        IToastNotificationFactory* factory = null;
        IToastNotification* toast = null;
        try
        {
            manager = Factory<IToastNotificationManagerStatics>(ManagerClass);
            document = ReadXml(xml);
            factory = Factory<IToastNotificationFactory>(ToastClass);
            Com.ThrowIfFailed(factory->CreateToastNotification(document, &toast), "IToastNotificationFactory::CreateToastNotification");
            if (tag is not null)
            {
                SetTag(toast, tag);
            }

            using (var id = new WinRTString(appId))
            {
                Com.ThrowIfFailed(manager->CreateToastNotifierWithId(id.Value, &notifier), "CreateToastNotifierWithId");
            }

            Com.ThrowIfFailed(notifier->Show(toast), "IToastNotifier::Show");
        }
        finally
        {
            Release(toast);
            Release(factory);
            Release(document);
            Release(notifier);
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
