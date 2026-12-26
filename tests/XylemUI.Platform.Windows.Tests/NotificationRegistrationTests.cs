namespace XylemUI.Platform.Windows.Tests;

// The notification's keys under HKEY_CURRENT_USER (row D6, design §6.0.3, "HKCU に書く物", "動かした実行ファイル", "消す口"). The
// test writes under a key of its own, deletes it at the end, and runs on CI's runners only: the owner decided that a test does not
// change the registry of a machine someone works on (Issue #1093, question 3).
public sealed class NotificationRegistrationTests
{
    /// <summary>
    /// Writing makes both keys with the command that starts the executable; a start finds the command of another path and writes
    /// it again; removing deletes both keys, after which a start writes nothing (design §6.0.3, "HKCU に書く物", "動かした実行ファイル",
    /// and "消す口").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A CI runner; a registration under <c>Software\XylemUI.Tests\{a new GUID}\Classes</c> of the current user, deleted after the
    ///   test.
    ///
    /// Steps:
    /// - Repair before anything was written; write for "C:\Old\App.exe"; repair for "C:\Old\App.exe" and then for "C:\New\App.exe";
    ///   remove; repair for "C:\New\App.exe".
    ///
    /// Expected:
    /// - The first repair writes nothing and no key is there.
    /// - After writing, the app's key is there and the command is <c>"C:\Old\App.exe" -XylemNotificationActivated</c>.
    /// - The repair for the same path writes nothing; the one for the new path writes its command.
    /// - Removing leaves neither key, and the last repair writes nothing.
    /// </remarks>
    [Fact]
    public void WriteRepairRemove_KeepTheKeys_AsTheDesignSays()
    {
        Assert.SkipUnless(
            Environment.GetEnvironmentVariable("GITHUB_ACTIONS") == "true",
            "Writes under HKEY_CURRENT_USER: runs on CI's runners only (Issue #1093)."
        );
        string root = $@"Software\XylemUI.Tests\{Guid.NewGuid():N}";
        var registration = new NotificationRegistration(root + @"\Classes");
        const string appId = "XylemUI.Tests.Notifications";
        try
        {
            bool repairedBefore = registration.Repair(appId, @"C:\New\App.exe");
            bool keyBefore = registration.HasAppKey(appId);
            bool written = registration.Write(appId, "Tests", @"C:\Old\App.exe");
            string? command = registration.ReadCommand(appId);
            bool keyAfter = registration.HasAppKey(appId);
            bool repairedSame = registration.Repair(appId, @"C:\Old\App.exe");
            bool repairedNew = registration.Repair(appId, @"C:\New\App.exe");
            string? moved = registration.ReadCommand(appId);
            bool removed = registration.Remove(appId);
            bool repairedAfter = registration.Repair(appId, @"C:\New\App.exe");

            Assert.False(repairedBefore);
            Assert.False(keyBefore);
            Assert.True(written);
            Assert.True(keyAfter);
            Assert.Equal("\"C:\\Old\\App.exe\" -XylemNotificationActivated", command);
            Assert.False(repairedSame);
            Assert.True(repairedNew);
            Assert.Equal("\"C:\\New\\App.exe\" -XylemNotificationActivated", moved);
            Assert.True(removed);
            Assert.False(registration.HasAppKey(appId));
            Assert.Null(registration.ReadCommand(appId));
            Assert.False(repairedAfter);
        }
        finally
        {
            Microsoft.Win32.Registry.CurrentUser.DeleteSubKeyTree(root, throwOnMissingSubKey: false);
        }
    }
}
