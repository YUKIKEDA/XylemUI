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
    /// - Show a notification with a tag; read the keys; show it again; remove the registration; read the keys. The time of each
    ///   show goes to the run's summary page, and is not judged.
    ///
    /// Expected:
    /// - Not elevated: both shows return true; the app's key and the command of the current executable are there after them, and
    ///   neither key after the removal.
    /// - Elevated (as CI's runners are when UAC is off): both shows return false, and no key is there at any point.
    /// </remarks>
    [Fact]
    public void Show_RegistersAndShows_AndRemoveDeletes()
    {
        // Read here: the UI thread is not the test's, and the job's log shows only what the test's own output was given.
        ITestOutputHelper? output = TestContext.Current.TestOutputHelper;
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
                long start = TimeProvider.System.GetTimestamp();
                bool[] shown = [notifications.Show(appId, "XylemUI tests", notification)];
                TimeSpan first = TimeProvider.System.GetElapsedTime(start);
                (bool, string?) written = (NotificationRegistration.User.HasAppKey(appId), NotificationRegistration.User.ReadCommand(appId));
                start = TimeProvider.System.GetTimestamp();
                shown = [.. shown, notifications.Show(appId, "XylemUI tests", notification)];
                TimeSpan second = TimeProvider.System.GetElapsedTime(start);
                Summary(
                    output,
                    $"ShowNotification on the runner: first {first.TotalMilliseconds:F1} ms (with the registration), second {second.TotalMilliseconds:F1} ms; elevated: {Win32Notifications.IsElevated()}."
                );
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

    // The job's log and the run's summary page, where the times of the first show are read (PR #2059's measurements): the test
    // does not judge them.
    private static void Summary(ITestOutputHelper? output, string line)
    {
        output?.WriteLine(line);
        if (Environment.GetEnvironmentVariable("GITHUB_STEP_SUMMARY") is { Length: > 0 } path)
        {
            File.AppendAllText(path, $"- {line}{Environment.NewLine}");
        }
    }
}
