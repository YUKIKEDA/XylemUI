namespace XylemUI.Platform.Windows.Tests;

// The preparation of a toast's parts on a thread-pool thread at the start (design §6.0.3, "最初の通知の準備"; 決定, PR #2059,
// comment 8111982721). The tests make the WinRT objects of a toast and a notifier of an app ID that is not registered: they show
// no notification and write no key, so they run on any machine.
[Collection(UiThreadGroup.Name)]
public sealed class NotificationPreparationTests(UiThreadFixture ui)
{
    private const string AppId = "XylemUI.Tests.NotRegistered";

    /// <summary>
    /// The parts made on a thread-pool thread are both usable on the UI thread once resolved there: each is kept as it is when it
    /// is agile, and through an agile reference when it is not (on Windows 11 neither is agile; on a CI runner the factory is).
    /// Which ones were agile goes to the test's output.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An app ID with no registration.
    ///
    /// Steps:
    /// - Make the parts on a thread-pool thread; resolve them on the UI thread.
    ///
    /// Expected:
    /// - The parts are of the app ID, and the toast factory and the notifier are both there.
    /// </remarks>
    [Fact]
    public async Task Parts_MadeOnAnotherThread_ResolveOnTheUiThread()
    {
        ITestOutputHelper? output = TestContext.Current.TestOutputHelper;
        Win32Notifications.ToastParts parts = await Task.Run(
            () => Win32Notifications.ToastParts.Make(AppId),
            TestContext.Current.CancellationToken
        );
        output?.WriteLine($"Agile when made: toast factory {parts.ToastFactory != 0}, notifier {parts.Notifier != 0}.");

        (nint Factory, nint Notifier) resolved = default;

        // Resolved and released on the UI thread, whose apartment the proxies belong to.
        ui.Invoke(() =>
        {
            try
            {
                parts.Resolve();
                resolved = (parts.ToastFactory, parts.Notifier);
            }
            finally
            {
                parts.Dispose();
            }
        });

        Assert.Equal(AppId, parts.AppId);
        Assert.NotEqual(0, resolved.Factory);
        Assert.NotEqual(0, resolved.Notifier);
    }

    /// <summary>
    /// A show that comes before the preparation ended waits for it and takes what it made, which was made once.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Notifications whose preparation waits 100 ms on its thread before it makes the parts, and counts its calls.
    ///
    /// Steps:
    /// - Prepare for the app ID; take the parts at once on the UI thread; take them again.
    ///
    /// Expected:
    /// - The first take gives the parts of the app ID; the second the same parts; the preparation ran once.
    /// </remarks>
    [Fact]
    public void TakeBeforeThePreparationEnded_WaitsForIt() =>
        ui.Invoke(() =>
        {
            int made = 0;
            var notifications = new Win32Notifications(NotificationRegistration.User)
            {
                MakeParts = id =>
                {
                    Interlocked.Increment(ref made);
                    using var late = new ManualResetEventSlim();
                    _ = late.Wait(TimeSpan.FromMilliseconds(100));
                    return Win32Notifications.ToastParts.Make(id);
                },
            };
            try
            {
                notifications.Prepare(AppId);
                Win32Notifications.ToastParts? first = notifications.TakeParts(AppId);
                Win32Notifications.ToastParts? second = notifications.TakeParts(AppId);

                Assert.Equal(AppId, first?.AppId);
                Assert.Same(first, second);
                Assert.Equal(1, made);
            }
            finally
            {
                notifications.Stop();
            }
        });

    /// <summary>
    /// A preparation that fails throws nothing where it was begun, and gives no parts: the show makes them itself and reports its
    /// own failure. Parts of another app ID are not used.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Notifications whose preparation throws as a failed WinRT call does.
    ///
    /// Steps:
    /// - Prepare; take the parts. Then prepare with real parts for the app ID and take the parts of another ID.
    ///
    /// Expected:
    /// - Preparing threw nothing; both takes give none.
    /// </remarks>
    [Fact]
    public void FailedPreparation_GivesNoParts() =>
        ui.Invoke(() =>
        {
            bool fails = true;
            var notifications = new Win32Notifications(NotificationRegistration.User)
            {
                MakeParts = id =>
                    fails
                        ? throw new InvalidOperationException("RoGetActivationFactory failed with 0x80040154.")
                        : Win32Notifications.ToastParts.Make(id),
            };
            try
            {
                notifications.Prepare(AppId);
                Win32Notifications.ToastParts? failed = notifications.TakeParts(AppId);
                fails = false;
                notifications.Prepare(AppId);
                Win32Notifications.ToastParts? other = notifications.TakeParts(AppId + ".Other");

                Assert.Null(failed);
                Assert.Null(other);
            }
            finally
            {
                notifications.Stop();
            }
        });
}
