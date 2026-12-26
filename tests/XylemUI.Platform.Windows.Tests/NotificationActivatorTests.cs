using TerraFX.Interop.Windows;
using static TerraFX.Interop.Windows.Windows;

namespace XylemUI.Platform.Windows.Tests;

// The activator of pressed notifications (row D6, design §6.0.3, "押された時", "起動していない時", "二重の呼び出し").
[Collection(UiThreadGroup.Name)]
public sealed class NotificationActivatorTests(UiThreadFixture ui)
{
    /// <summary>
    /// In a process started by a notification, only the first activation says so; in another process, none does (design §6.0.3,
    /// "起動していない時").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - None.
    ///
    /// Steps:
    /// - Count three activations of a process started by a notification and two of one that was not.
    ///
    /// Expected:
    /// - The first process gives true, false, false; the second gives false, false.
    /// </remarks>
    [Fact]
    public void Order_OnlyTheFirstOfAStartedProcessSaysSo()
    {
        var started = new ActivationOrder(startedByNotification: true);
        var running = new ActivationOrder(startedByNotification: false);

        Assert.Equal([true, false, false], [started.Next(), started.Next(), started.Next()]);
        Assert.Equal([false, false], [running.Next(), running.Next()]);
    }

    /// <summary>
    /// COM finds the registered activator by its CLSID; each call of <c>Activate</c> returns <c>S_OK</c> at once and reaches the
    /// handler once, later, from the UI's queue, with the arguments as they were given (design §6.0.3, "押された時" and
    /// "二重の呼び出し").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A CI runner: the test registers a class object with COM. A Windows host on the UI thread; the activator registered under
    ///   a CLSID of the test's own, as for a process started by a notification. The loop's watchdog stops it after 5 s.
    ///
    /// Steps:
    /// - Make the callback with <c>CoCreateInstance(CLSCTX_INPROC_SERVER)</c>; call <c>Activate</c> twice, with "a&amp;b=1" and with
    ///   "保存"; read the handler's calls; run the loop until two calls arrive; revoke.
    ///
    /// Expected:
    /// - Both calls return <c>S_OK</c> and the handler has not run when they return.
    /// - The handler ran with ("a&amp;b=1", true) and then ("保存", false); after the revoke the activator is not registered.
    ///
    /// Source of the in-process lookup: Microsoft Learn, "REGCLS enumeration" (combaseapi.h), says that a class object registered
    /// with <c>REGCLS_MULTIPLEUSE</c> and <c>CLSCTX_LOCAL_SERVER</c> is also registered as an in-process server, whether
    /// <c>CLSCTX_INPROC_SERVER</c> is set or not (its table: <c>CLSCTX_LOCAL_SERVER</c> with <c>REGCLS_MULTIPLEUSE</c> is
    /// "In-process/local"). The test asks for the in-process server, so COM gives the registered object of this apartment without
    /// the SCM or the registry. It does not prove the call from another process, which comes through the STA's messages (design
    /// §6.0.3, "押された時"); the implementation PR's hand check presses a real notification for that.
    /// </remarks>
    [Fact]
    [Trait("Category", "OsTiming")]
    public unsafe void Activate_ReachesTheHandlerOnceEach_FromTheQueue() =>
        ui.Invoke(() =>
        {
            Assert.SkipUnless(
                Environment.GetEnvironmentVariable("GITHUB_ACTIONS") == "true",
                "Registers a class object with COM: runs on CI's runners only."
            );
            using var app = new Win32PlatformApp();
            Guid clsid = NotificationClsid.NameBased(NotificationClsid.AppIds, "XylemUI.Tests." + Guid.NewGuid().ToString("N"));
            var calls = new List<(string, bool)>();
            NotificationActivator.Register(clsid, startedByNotification: true, (text, first) => calls.Add((text, first)));
            try
            {
                INotificationActivationCallback* callback;
                Guid iid = __uuidof<INotificationActivationCallback>();
                int made = CoCreateInstance(&clsid, null, (uint)CLSCTX.CLSCTX_INPROC_SERVER, &iid, (void**)&callback);
                Assert.True(made >= 0, $"CoCreateInstance failed (0x{made:X8}).");
                int first;
                int second;
                fixed (char* a = "a&b=1")
                {
                    first = callback->Activate(null, a, null, 0);
                }

                fixed (char* b = "保存")
                {
                    second = callback->Activate(null, b, null, 0);
                }

                _ = callback->Release();
                int ranBefore = calls.Count;
                using var watchdog = new LoopWatchdog();
                LoopTestHelpers.RunLoop(watchdog, () => calls.Count == 2, () => { });

                Assert.Equal(S.S_OK, first);
                Assert.Equal(S.S_OK, second);
                Assert.Equal(0, ranBefore);
                Assert.False(watchdog.Expired);
                Assert.Equal([("a&b=1", true), ("保存", false)], calls);
            }
            finally
            {
                NotificationActivator.Revoke();
            }

            Assert.False(NotificationActivator.IsRegistered);
        });
}
