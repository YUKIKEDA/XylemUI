using Microsoft.Win32;
using TerraFX.Interop.Windows;

namespace XylemUI.Platform.Windows.Tests;

// How the password reveal policy is read from the registry (design §13.1, "見せるボタンのキーとポリシー"). No test writes a policy of
// Windows: each makes two keys of its own under HKEY_CURRENT_USER, which stand for the two roots, and deletes them after.
public sealed class Win32PasswordRevealTests
{
    private const string Policy = "CredUI";

    /// <summary>
    /// The first root's key decides when it opens: its DWORD other than 0 forbids, 0 or no value allows, and a value that is no
    /// DWORD keeps the value before. The second root is read only when the first has no key; with neither, showing is allowed.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Two keys of the test's own under HKEY_CURRENT_USER, standing for HKEY_LOCAL_MACHINE and HKEY_CURRENT_USER, deleted after.
    ///
    /// Steps:
    /// - Read with no policy key under either, from true. Give the second root the key with DWORD 1; read from false. Give the first
    ///   root the key with no value; read from true. Set the first's value to DWORD 0, then 2; read each from false. Set it to the
    ///   string "1"; read from true and from false.
    ///
    /// Expected:
    /// - false; true; false; false, true; true and false.
    /// </remarks>
    [Fact]
    public void ReadDisabled_TheFirstRootsKeyDecides_ADwordOnly()
    {
        string path = @"Software\XylemUI.Tests-PasswordReveal-" + Guid.NewGuid().ToString("N");
        using RegistryKey root = Registry.CurrentUser.CreateSubKey(path);
        try
        {
            using RegistryKey machine = root.CreateSubKey("machine");
            using RegistryKey user = root.CreateSubKey("user");
            bool Read(bool before) => ReadUnder(machine, user, before);

            bool neither = Read(true);
            using (RegistryKey userPolicy = user.CreateSubKey(Policy))
            {
                userPolicy.SetValue("DisablePasswordReveal", 1, RegistryValueKind.DWord);
            }

            bool fromUser = Read(false);
            using RegistryKey machinePolicy = machine.CreateSubKey(Policy);
            bool noValue = Read(true);
            machinePolicy.SetValue("DisablePasswordReveal", 0, RegistryValueKind.DWord);
            bool zero = Read(false);
            machinePolicy.SetValue("DisablePasswordReveal", 2, RegistryValueKind.DWord);
            bool two = Read(false);
            machinePolicy.SetValue("DisablePasswordReveal", "1", RegistryValueKind.String);
            (bool, bool) text = (Read(true), Read(false));

            Assert.False(neither);
            Assert.True(fromUser);
            Assert.False(noValue);
            Assert.Equal((false, true), (zero, two));
            Assert.Equal((true, false), text);
        }
        finally
        {
            Registry.CurrentUser.DeleteSubKeyTree(path, throwOnMissingSubKey: false);
        }
    }

    private static bool ReadUnder(RegistryKey machine, RegistryKey user, bool before) =>
        Win32PasswordReveal.ReadDisabledUnder(before, (HKEY)machine.Handle.DangerousGetHandle(), (HKEY)user.Handle.DangerousGetHandle(), Policy);
}
