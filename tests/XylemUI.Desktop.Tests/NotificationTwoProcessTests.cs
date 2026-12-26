using System.Collections.Concurrent;
using System.Diagnostics;
using TerraFX.Interop.Windows;
using XylemUI.Platform.Windows;
using static TerraFX.Interop.Windows.Windows;

namespace XylemUI.Desktop.Tests;

// Two processes of the same app, each with its notification activator registered by XylemApp.Run (row D6, design §6.0.3,
// "2 つのプロセス"). The processes are the fixture XylemUI.Fixtures.Notifications.
public sealed class NotificationTwoProcessTests
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(30);

    /// <summary>
    /// With two processes of one app running, each press COM delivers reaches one of them and never both; once the one that took
    /// the presses has quit, a press reaches the other; once both have quit and the registration is removed, COM finds no
    /// activator (design §6.0.3, "2 つのプロセス").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A CI runner: the test writes the app's keys under HKEY_CURRENT_USER, as the first <c>ShowNotification</c> does, with an
    ///   app ID of its own, and removes them at the end; the processes register class objects with COM. A real press always
    ///   comes after a show, so the keys are there.
    /// - The fixture, built.
    ///
    /// Steps:
    /// - Write the keys for the fixture. Start process A and wait until it is ready; then process B.
    /// - Press twice, "1" and "2", as the notification platform does: <c>CoCreateInstance(CLSCTX_LOCAL_SERVER)</c> of the app's
    ///   CLSID and <c>Activate</c> with the app's ID. Wait for each press to arrive.
    /// - Quit the process that took "2" and wait for it to end; press "3". Quit the other; remove the keys; press "4". Write which
    ///   process took each press to the test's output and to the run's summary.
    ///
    /// Expected:
    /// - Presses "1" to "3" return <c>S_OK</c>; "1" and "2" each reach exactly one process; "3" reaches the process that did not
    ///   quit; nothing reaches a process twice.
    /// - Press "4" fails: <c>CoCreateInstance</c> returns an error.
    ///
    /// The caller here is the test, where for a real press it is the notification platform of Windows; that the choice of the
    /// process does not depend on the caller is an inference from COM's table of running class objects (design §6.0.3,
    /// "2 つのプロセス"), not a measurement.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [Fact]
    public async Task TwoProcesses_EachPressReachesOne_AndTheOtherOnceItHasQuit()
    {
        Assert.SkipUnless(
            Environment.GetEnvironmentVariable("GITHUB_ACTIONS") == "true",
            "Writes under HKEY_CURRENT_USER and registers class objects with COM: runs on CI's runners only (Issue #1093)."
        );
        string appId = "XylemUI.Tests." + Guid.NewGuid().ToString("N");
        Guid clsid = NotificationClsid.Of(appId);
        var lines = new BlockingCollection<string>();
        try
        {
            Assert.True(NotificationRegistration.User.Write(appId, "XylemUI tests", FixturePath()), "The keys were not written.");
            using Process a = Start(appId, "A", lines);
            Assert.Equal("ready A", Next(lines, "A's start"));
            using Process b = Start(appId, "B", lines);
            Assert.Equal("ready B", Next(lines, "B's start"));

            string tookFirst = PressAndRead(appId, clsid, "1", lines);
            string tookSecond = PressAndRead(appId, clsid, "2", lines);
            bool secondToA = tookSecond == "activated A 2";
            await QuitAsync(secondToA ? a : b);
            string tookThird = PressAndRead(appId, clsid, "3", lines);
            await QuitAsync(secondToA ? b : a);
            Assert.True(NotificationRegistration.User.Remove(appId), "The keys were not removed.");
            int fourth = Press(appId, clsid, "4");
            string report =
                $"Two processes of one app: \"1\" went to {Taker(tookFirst)}, \"2\" to {Taker(tookSecond)}, \"3\" to {Taker(tookThird)} after {Taker(tookSecond)} quit; "
                + $"with none left and no keys, CoCreateInstance gave 0x{fourth:X8}.";
            Console.WriteLine(report);
            TestContext.Current.TestOutputHelper?.WriteLine(report);
            if (Environment.GetEnvironmentVariable("GITHUB_STEP_SUMMARY") is { Length: > 0 } path)
            {
                await File.AppendAllTextAsync(path, $"- {report}{Environment.NewLine}", TestContext.Current.CancellationToken);
            }

            Assert.Contains(tookFirst, (string[])["activated A 1", "activated B 1"]);
            Assert.Contains(tookSecond, (string[])["activated A 2", "activated B 2"]);
            Assert.Equal(secondToA ? "activated B 3" : "activated A 3", tookThird);
            Assert.Empty(lines);
            Assert.True(fourth < 0, $"CoCreateInstance gave 0x{fourth:X8} with no process left.");
        }
        finally
        {
            _ = NotificationRegistration.User.Remove(appId);
        }
    }

    // A press that must return S_OK, and the line of the process that took it.
    private static string PressAndRead(string appId, Guid clsid, string arguments, BlockingCollection<string> lines)
    {
        int result = Press(appId, clsid, arguments);
        Assert.True(result == S.S_OK, $"The press \"{arguments}\" gave 0x{result:X8}.");
        return Next(lines, $"the press \"{arguments}\"");
    }

    // The fixture's executable, of the tests' configuration.
    private static string FixturePath()
    {
#if DEBUG
        const string Configuration = "Debug";
#else
        const string Configuration = "Release";
#endif
        return Path.Combine(
            RepositoryRoot(),
            "tests",
            "Fixtures",
            "XylemUI.Fixtures.Notifications",
            "bin",
            Configuration,
            "net10.0-windows10.0.22000.0",
            "XylemUI.Fixtures.Notifications.exe"
        );
    }

    // The fixture's process, whose output lines go to the shared list.
    private static Process Start(string appId, string name, BlockingCollection<string> lines)
    {
        var start = new ProcessStartInfo(FixturePath()) { RedirectStandardInput = true, RedirectStandardOutput = true };
        start.ArgumentList.Add(appId);
        start.ArgumentList.Add(name);
        var process = new Process { StartInfo = start };
        process.OutputDataReceived += (_, line) =>
        {
            if (line.Data is { Length: > 0 } text)
            {
                lines.Add(text);
            }
        };
        _ = process.Start();
        process.BeginOutputReadLine();
        return process;
    }

    private static string Next(BlockingCollection<string> lines, string after) =>
        lines.TryTake(out string? line, Wait) ? line : throw new TimeoutException($"No line came from the processes within {Wait} after {after}.");

    // "activated A 1" names the process A.
    private static string Taker(string line) => line.Split(' ')[1];

    // Quits the process through its input; Run revokes its activator as it returns. Waiting without a time also waits for the end
    // of its output.
    private static async Task QuitAsync(Process process)
    {
        await process.StandardInput.WriteLineAsync("quit");
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        limit.CancelAfter(Wait);
        await process.WaitForExitAsync(limit.Token);
        process.WaitForExit();
        Assert.Equal(0, process.ExitCode);
    }

    // A press as the notification platform makes it, from a thread of its own in the multithreaded apartment: the class object
    // of the CLSID from COM's table of running servers, and its Activate with the app's ID and an empty array of inputs. The
    // proxy refuses a null ID or array (RPC_X_NULL_REF_POINTER, 0x800706F4, CI's run of ade72122).
    private static unsafe int Press(string appId, Guid clsid, string arguments)
    {
        int result = 0;
        var thread = new Thread(() =>
        {
            Guid id = clsid;
            int initialized = CoInitializeEx(null, (uint)COINIT.COINIT_MULTITHREADED);
            try
            {
                INotificationActivationCallback* callback;
                Guid iid = __uuidof<INotificationActivationCallback>();
                result = CoCreateInstance(&id, null, (uint)CLSCTX.CLSCTX_LOCAL_SERVER, &iid, (void**)&callback);
                if (result >= 0)
                {
                    NOTIFICATION_USER_INPUT_DATA none = default;
                    fixed (char* name = appId)
                    {
                        fixed (char* text = arguments)
                        {
                            result = callback->Activate(name, text, &none, 0);
                        }
                    }

                    _ = callback->Release();
                }
            }
            finally
            {
                if (initialized >= 0)
                {
                    CoUninitialize();
                }
            }
        });
        thread.Start();
        thread.Join();
        return result;
    }

    private static string RepositoryRoot()
    {
        for (DirectoryInfo? at = new(AppContext.BaseDirectory); at is not null; at = at.Parent)
        {
            if (File.Exists(Path.Combine(at.FullName, "XylemUI.slnx")))
            {
                return at.FullName;
            }
        }

        throw new InvalidOperationException("The tests run outside the repository.");
    }
}
