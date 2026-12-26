namespace XylemUI.Platform.Windows.Tests;

// The app's notifications on Windows (row D6, design §6.0.3, "通知"): a real toast and the registration under HKCU. The tests run
// on CI's runners only: the owner decided that a test does not change the registry of a machine someone works on (Issue #1093,
// question 3), and no notification is shown there either.
[Collection(UiThreadGroup.Name)]
public sealed class Win32NotificationsTests(UiThreadFixture ui)
{
    /// <summary>
    /// Showing a notification registers the app and shows it, and removing the registration deletes the keys; an elevated process
    /// shows nothing, writes nothing, and returns false (design §6.0.3, "HKCU に書く物", "消す口", "権限の高いプロセス").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A CI runner; an app ID of its own, whose keys the test deletes at the end.
    ///
    /// Steps:
    /// - Show a notification with a tag; read the keys; show it again; remove the registration; read the keys.
    ///
    /// Expected:
    /// - Not elevated: both shows return true; the app's key and the command of the current executable are there after them, and
    ///   neither key after the removal.
    /// - Elevated (as CI's runners are when UAC is off): both shows return false, and no key is there at any point.
    /// </remarks>
    [Fact]
    public void Show_RegistersAndShows_AndRemoveDeletes() =>
        ui.Invoke(() =>
        {
            Assert.SkipUnless(
                Environment.GetEnvironmentVariable("GITHUB_ACTIONS") == "true",
                "Writes under HKEY_CURRENT_USER and shows a notification: runs on CI's runners only (Issue #1093)."
            );
            string appId = "XylemUI.Tests." + Guid.NewGuid().ToString("N");
            var notifications = new Win32Notifications(NotificationRegistration.User);
            var notification = new AppNotification("XylemUI test", "A notification of a test") { Tag = "test" };
            try
            {
                bool[] shown = [notifications.Show(appId, "XylemUI tests", notification)];
                (bool, string?) written = (NotificationRegistration.User.HasAppKey(appId), NotificationRegistration.User.ReadCommand(appId));
                shown = [.. shown, notifications.Show(appId, "XylemUI tests", notification)];
                notifications.RemoveRegistration(appId);

                bool elevated = Win32Notifications.IsElevated();
                Assert.Equal([!elevated, !elevated], shown);
                Assert.Equal(elevated ? (false, null) : (true, NotificationRegistration.Command(Environment.ProcessPath!)), written);
                Assert.False(NotificationRegistration.User.HasAppKey(appId));
                Assert.Null(NotificationRegistration.User.ReadCommand(appId));
            }
            finally
            {
                _ = NotificationRegistration.User.Remove(appId);
            }
        });
}
