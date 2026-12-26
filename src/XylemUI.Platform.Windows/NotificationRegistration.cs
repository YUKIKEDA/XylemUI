using TerraFX.Interop.Windows;
using static TerraFX.Interop.Windows.Windows;

namespace XylemUI.Platform.Windows;

/// <summary>
/// The app's notification keys under the current user (design §6.0.3, "通知", "HKCU に書く物", "動かした実行ファイル", "消す口"):
/// <c>AppUserModelId\{AppId}</c> with <c>DisplayName</c> and <c>CustomActivator</c>, and <c>CLSID\{CLSID}\LocalServer32</c> with
/// the command COM runs to start the app. Both are under <see cref="ClassesPath"/> of <c>HKEY_CURRENT_USER</c>, which is
/// <c>Software\Classes</c> for an app and a key of their own for the tests. Nothing here needs administrator rights.
/// </summary>
/// <param name="classesPath">The path under <c>HKEY_CURRENT_USER</c> that the two keys are written in.</param>
internal sealed unsafe class NotificationRegistration(string classesPath)
{
    /// <summary>The argument that marks a start by a pressed notification; COM adds <c>-Embedding</c> after it.</summary>
    public const string ActivatedArgument = "-XylemNotificationActivated";

    /// <summary>Gets the registration of an app: under <c>Software\Classes</c>.</summary>
    public static NotificationRegistration User { get; } = new(@"Software\Classes");

    /// <summary>Gets the path under <c>HKEY_CURRENT_USER</c> that the keys are written in.</summary>
    public string ClassesPath { get; } = classesPath;

    /// <summary>Returns the command written in <c>LocalServer32</c>: the executable's path in quotes, then the mark.</summary>
    /// <param name="executable">The executable's full path.</param>
    /// <returns>The command.</returns>
    public static string Command(string executable) => $"\"{executable}\" {ActivatedArgument}";

    /// <summary>
    /// Writes both keys, as the first <c>ShowNotification</c> of a process does (design §6.0.3, "HKCU に書く物").
    /// </summary>
    /// <param name="appId">The app's ID.</param>
    /// <param name="displayName">The name shown with the notifications.</param>
    /// <param name="executable">The executable's full path.</param>
    /// <returns><see langword="true"/> when every value was written.</returns>
    public bool Write(string appId, string displayName, string executable)
    {
        string clsid = NotificationClsid.Of(appId).ToString("B");
        return SetString($@"{ClassesPath}\AppUserModelId\{appId}", "DisplayName", displayName)
            && SetString($@"{ClassesPath}\AppUserModelId\{appId}", "CustomActivator", clsid)
            && SetString($@"{ClassesPath}\CLSID\{clsid}\LocalServer32", null, Command(executable));
    }

    /// <summary>
    /// Writes <c>LocalServer32</c> again when the key is there and names another path, as each start of the app does (design
    /// §6.0.3, "動かした実行ファイル"). A key that is not there stays absent, so that a removed registration stays removed.
    /// </summary>
    /// <param name="appId">The app's ID.</param>
    /// <param name="executable">The executable's full path now.</param>
    /// <returns><see langword="true"/> when the command was written again.</returns>
    public bool Repair(string appId, string executable)
    {
        string path = $@"{ClassesPath}\CLSID\{NotificationClsid.Of(appId):B}\LocalServer32";
        string command = Command(executable);
        return GetString(path, null) is { } written && written != command && SetString(path, null, command);
    }

    /// <summary>Reads the command in <c>LocalServer32</c>.</summary>
    /// <param name="appId">The app's ID.</param>
    /// <returns>The command; null when the key or its value is not there.</returns>
    public string? ReadCommand(string appId) => GetString($@"{ClassesPath}\CLSID\{NotificationClsid.Of(appId):B}\LocalServer32", null);

    /// <summary>Returns whether the app's <c>AppUserModelId</c> key is there.</summary>
    /// <param name="appId">The app's ID.</param>
    /// <returns><see langword="true"/> when the key opens.</returns>
    public bool HasAppKey(string appId) => GetString($@"{ClassesPath}\AppUserModelId\{appId}", "CustomActivator") is not null;

    /// <summary>
    /// Deletes both keys with what is under them (design §6.0.3, "消す口"). A key that is not there is no failure.
    /// </summary>
    /// <param name="appId">The app's ID.</param>
    /// <returns><see langword="true"/> when neither key is left.</returns>
    public bool Remove(string appId) =>
        DeleteTree($@"{ClassesPath}\CLSID\{NotificationClsid.Of(appId):B}") & DeleteTree($@"{ClassesPath}\AppUserModelId\{appId}");

    private static bool SetString(string keyPath, string? name, string value)
    {
        HKEY key;
        fixed (char* path = keyPath)
        {
            if (
                RegCreateKeyExW(HKEY.HKEY_CURRENT_USER, path, 0, null, 0, KEY.KEY_SET_VALUE, null, &key, null)
                != TerraFX.Interop.Windows.ERROR.ERROR_SUCCESS
            )
            {
                return false;
            }
        }

        try
        {
            fixed (char* valueName = name)
            {
                fixed (char* text = value)
                {
                    return RegSetValueExW(key, valueName, 0, REG.REG_SZ, (byte*)text, (uint)((value.Length + 1) * sizeof(char)))
                        == TerraFX.Interop.Windows.ERROR.ERROR_SUCCESS;
                }
            }
        }
        finally
        {
            _ = RegCloseKey(key);
        }
    }

    private static string? GetString(string keyPath, string? name)
    {
        fixed (char* path = keyPath)
        {
            return Get(path, name);
        }
    }

    private static string? Get(char* path, string? name)
    {
        fixed (char* valueName = name)
        {
            uint size = 0;
            if (
                RegGetValueW(HKEY.HKEY_CURRENT_USER, path, valueName, RRF.RRF_RT_REG_SZ, null, null, &size)
                    != TerraFX.Interop.Windows.ERROR.ERROR_SUCCESS
                || size < sizeof(char)
            )
            {
                return null;
            }

            char[] text = new char[size / sizeof(char)];
            fixed (char* buffer = text)
            {
                return
                    RegGetValueW(HKEY.HKEY_CURRENT_USER, path, valueName, RRF.RRF_RT_REG_SZ, null, buffer, &size)
                    == TerraFX.Interop.Windows.ERROR.ERROR_SUCCESS
                    ? new string(buffer)
                    : null;
            }
        }
    }

    private static bool DeleteTree(string keyPath)
    {
        fixed (char* path = keyPath)
        {
            int result = RegDeleteTreeW(HKEY.HKEY_CURRENT_USER, path);
            if (result == TerraFX.Interop.Windows.ERROR.ERROR_FILE_NOT_FOUND)
            {
                return true;
            }

            // With a subkey named, RegDeleteTreeW may leave the key itself; RegDeleteKeyW removes it, and finds nothing when it
            // went too. The CI test reads that neither key is left.
            if (result != TerraFX.Interop.Windows.ERROR.ERROR_SUCCESS)
            {
                return false;
            }

            int left = RegDeleteKeyW(HKEY.HKEY_CURRENT_USER, path);
            return left is TerraFX.Interop.Windows.ERROR.ERROR_SUCCESS or TerraFX.Interop.Windows.ERROR.ERROR_FILE_NOT_FOUND;
        }
    }
}
