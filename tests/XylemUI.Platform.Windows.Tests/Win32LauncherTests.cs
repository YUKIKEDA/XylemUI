using Microsoft.Win32;
using TerraFX.Interop.Windows;
using static TerraFX.Interop.Windows.Windows;

namespace XylemUI.Platform.Windows.Tests;

// The Windows host's launcher of URIs (row PL2, design §6.0, "URI を開く口"; its files and selections, row PL3, are in
// Win32LauncherTests.Files.cs): the URIs it refuses without the OS, the thread it calls ShellExecuteExW on, and the task that
// completes on the UI thread. No test opens a scheme that has no handler, which shows Windows' window to choose an app (question
// 12), nor a web page: the URIs given to the OS have a scheme registered for the test alone, whose handler shows no window and
// ends at once, and the one path given to it does not exist, which the OS refuses with no window (SEE_MASK_FLAG_NO_UI). Every
// test that gives the OS a URI or a path, or registers a scheme or a file type, runs on CI's runners alone (SkipUnlessCi).
[Collection(UiThreadGroup.Name)]
public sealed partial class Win32LauncherTests(UiThreadFixture ui)
{
    /// <summary>
    /// Skips a test that registers a URI scheme or a file type under HKCU, or gives a URI or a path to the shell, unless it runs on
    /// a CI runner: the owner decided that such a test does not touch the file associations of a machine someone works on (Issue
    /// #1093, https://github.com/YUKIKEDA/XylemUI/issues/1093#issuecomment-7456642255, question 3). GitHub Actions sets
    /// <c>GITHUB_ACTIONS</c> to <c>true</c> on every runner. The owner's Windows is checked by hand instead (the hand checks).
    /// </summary>
    private static void SkipUnlessCi() =>
        Assert.SkipUnless(
            Environment.GetEnvironmentVariable("GITHUB_ACTIONS") == "true",
            "Registers a file type or a URI scheme, or gives a path to the shell: runs on CI's runners only (Issue #1093)."
        );

    /// <summary>
    /// The host refuses a relative URI and a <c>file</c> URI in any case with <see langword="false"/>, before any thread or the OS,
    /// and refuses a null URI and a call off the UI thread with an exception (design §6.0, "URI を開く口", questions 2 and 4).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A Windows host on the UI thread.
    ///
    /// Steps:
    /// - Launch "docs/index.html" as a relative URI, "file:///C:/Windows/System32/calc.exe", and
    ///   "FILE:///C:/Windows/System32/calc.exe"; launch null; launch "https://example.com" from a worker thread.
    ///
    /// Expected:
    /// - The three tasks have completed with false when the calls return, with the loop never run.
    /// - Null throws <see cref="ArgumentNullException"/>; the worker's call throws <see cref="InvalidOperationException"/>.
    /// </remarks>
    [Fact]
    public void LaunchUriAsync_RefusedUris_CompleteFalseAtOnce_AndWrongCallsThrow() =>
        ui.Invoke(() =>
        {
            using var app = new Win32PlatformApp();
            Task<bool>[] refused =
            [
                app.LaunchUriAsync(new Uri("docs/index.html", UriKind.Relative)),
                app.LaunchUriAsync(new Uri("file:///C:/Windows/System32/calc.exe")),
                app.LaunchUriAsync(new Uri("FILE:///C:/Windows/System32/calc.exe")),
            ];
            Exception? offThread = null;
            var worker = new Thread(() =>
                offThread = Record.Exception(() =>
                {
                    _ = app.LaunchUriAsync(new Uri("https://example.com"));
                })
            );
            worker.Start();
            worker.Join();

            Assert.All(refused, task => Assert.False(!task.IsCompletedSuccessfully || task.Result));
            _ = Assert.Throws<ArgumentNullException>(() =>
            {
                _ = app.LaunchUriAsync(null!);
            });
            _ = Assert.IsType<InvalidOperationException>(offThread);
        });

    /// <summary>
    /// The host gives a URI to <c>ShellExecuteExW</c> on a thread of its own and returns at once; the task completes with true on
    /// the UI thread, from the loop's queue (design §6.0, "URI を開く口", question 3).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A CI runner (<see cref="SkipUnlessCi"/>): skipped on any other machine.
    /// - A scheme registered under HKCU for the test alone, whose "open" command runs
    ///   <c>rundll32.exe kernel32.dll,GetCurrentProcessId</c>, which shows no window and ends at once; the shell reports that
    ///   command for the scheme (<c>AssocQueryStringW</c>), so that the OS's window to choose an app cannot show. The key is deleted
    ///   after the test.
    /// - A Windows host on the UI thread. The loop's iteration hook quits with 1 after 5 s.
    ///
    /// Steps:
    /// - Launch "&lt;scheme&gt;:test"; read whether the task has completed. Run the loop; the task's continuation, run synchronously,
    ///   records its thread and result and quits with 0.
    ///
    /// Expected:
    /// - The task has not completed when the call returns.
    /// - The loop returns 0 before the watchdog; the continuation ran on the UI thread with true.
    /// </remarks>
    [Fact]
    [Trait("Category", "OsTiming")]
    public void LaunchUriAsync_RegisteredScheme_CompletesTrueOnTheUiThread() =>
        ui.Invoke(() =>
        {
            SkipUnlessCi();
            using var scheme = new TestScheme();
            Assert.Equal(scheme.Command, AssociatedCommand(scheme.Name));
            using var app = new Win32PlatformApp();
            using var watchdog = new LoopWatchdog();
            int uiThread = Environment.CurrentManagedThreadId;
            int completedOn = 0;
            bool result = false;
            Win32MessageLoop.IterationHook = () =>
            {
                if (watchdog.Expired)
                {
                    app.Quit(1);
                }
            };

            int code;
            bool completedAtOnce;
            try
            {
                Task<bool> task = app.LaunchUriAsync(new Uri(scheme.Name + ":test"));
                completedAtOnce = task.IsCompleted;
                _ = task.ContinueWith(
                    done =>
                    {
                        completedOn = Environment.CurrentManagedThreadId;
                        result = done.Result;
                        app.Quit(0);
                    },
                    CancellationToken.None,
                    TaskContinuationOptions.ExecuteSynchronously,
                    TaskScheduler.Default
                );
                code = app.Run();
            }
            finally
            {
                Win32MessageLoop.IterationHook = null;
            }

            Assert.False(completedAtOnce);
            Assert.False(watchdog.Expired);
            Assert.Equal(0, code);
            Assert.Equal(uiThread, completedOn);
            Assert.True(result);
        });

    /// <summary>
    /// The launcher calls what gives the URI to the OS on a new thread in COM's single-threaded apartment, not on the UI thread, and
    /// the task completes on the UI thread with what that call returned, false included (design §6.0, "URI を開く口", questions 3
    /// and 13).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A Windows host on the UI thread. The loop's iteration hook quits with 1 after 5 s.
    /// - Two launches of "https://example.com/docs" through the launcher's seam, in place of <c>ShellExecuteExW</c>: the first
    ///   records its thread's apartment and ID and returns true, the second records the same and returns false.
    ///
    /// Steps:
    /// - Start both; run the loop until both tasks completed, recording the thread each completed on.
    ///
    /// Expected:
    /// - Both calls ran in the single-threaded apartment, each on a thread that is not the UI thread, and the two threads differ.
    /// - The tasks completed on the UI thread, with true and false; the loop returns 0 before the watchdog.
    /// </remarks>
    [Fact]
    public void Start_OpensOnANewStaThread_AndCompletesWithItsResultOnTheUiThread() =>
        ui.Invoke(() =>
        {
            using var app = new Win32PlatformApp();
            using var watchdog = new LoopWatchdog();
            int uiThread = Environment.CurrentManagedThreadId;
            var uri = new Uri("https://example.com/docs");
            var apartments = new ApartmentState[2];
            var threads = new int[2];
            var completedOn = new int[2];
            var results = new bool?[2];
            Win32MessageLoop.IterationHook = () =>
            {
                if (watchdog.Expired)
                {
                    app.Quit(1);
                }
            };

            int code;
            try
            {
                for (int i = 0; i < 2; i++)
                {
                    int at = i;
                    Task<bool> task = Win32Launcher.Start(uri.AbsoluteUri, app.Dispatcher, _ =>
                    {
                        apartments[at] = Thread.CurrentThread.GetApartmentState();
                        threads[at] = Environment.CurrentManagedThreadId;
                        return at == 0;
                    });
                    _ = task.ContinueWith(
                        done =>
                        {
                            completedOn[at] = Environment.CurrentManagedThreadId;
                            results[at] = done.Result;
                            if (results[0] is not null && results[1] is not null)
                            {
                                app.Quit(0);
                            }
                        },
                        CancellationToken.None,
                        TaskContinuationOptions.ExecuteSynchronously,
                        TaskScheduler.Default
                    );
                }

                code = app.Run();
            }
            finally
            {
                Win32MessageLoop.IterationHook = null;
            }

            Assert.False(watchdog.Expired);
            Assert.Equal(0, code);
            Assert.Equal([ApartmentState.STA, ApartmentState.STA], apartments);
            Assert.DoesNotContain(uiThread, threads);
            Assert.NotEqual(threads[0], threads[1]);
            Assert.Equal([uiThread, uiThread], completedOn);
            Assert.Equal([true, false], results);
        });

    /// <summary>
    /// <c>ShellExecuteExW</c> returns false, with no window, for a path that does not exist, and the call gives that false back
    /// (design §6.0, "URI を開く口", question 2).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A CI runner (<see cref="SkipUnlessCi"/>): skipped on any other machine.
    /// - A path under a folder that does not exist, with an extension no app handles.
    ///
    /// Steps:
    /// - Open it.
    ///
    /// Expected:
    /// - False.
    /// </remarks>
    [Fact]
    public void OpenUri_PathThatDoesNotExist_ReturnsFalse() =>
        ui.Invoke(() =>
        {
            SkipUnlessCi();
            Assert.False(Win32Launcher.OpenUri(@"C:\xylemui-no-such-folder\none.xylemui-none"));
        });

    /// <summary>
    /// The OS takes a long URI of a registered scheme: one of 4,000 characters, about twice the 2,048 the review named, opens; one
    /// of 40,000 characters is refused with false and no window (design §6.0, "URI を開く口", question 2).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A CI runner (<see cref="SkipUnlessCi"/>): skipped on any other machine.
    /// - A scheme registered under HKCU for the test alone, as in the test above, which the shell reports.
    ///
    /// Steps:
    /// - Open "&lt;scheme&gt;:" followed by 4,000 "a"; then by 40,000 "a".
    ///
    /// Expected:
    /// - True, then false.
    /// </remarks>
    [Fact]
    [Trait("Category", "OsTiming")]
    public void OpenUri_LongUris_TakesOneOf4000Characters_AndRefusesOneOf40000() =>
        ui.Invoke(() =>
        {
            SkipUnlessCi();
            using var scheme = new TestScheme();
            Assert.Equal(scheme.Command, AssociatedCommand(scheme.Name));

            bool shorter = Win32Launcher.OpenUri(new Uri(scheme.Name + ":" + new string('a', 4000)).AbsoluteUri);
            bool longer = Win32Launcher.OpenUri(new Uri(scheme.Name + ":" + new string('a', 40000)).AbsoluteUri);

            Assert.True(shorter);
            Assert.False(longer);
        });

    // The "open" command the shell finds for a URI scheme, or null when it finds none.
    private static unsafe string? AssociatedCommand(string scheme)
    {
        char* buffer = stackalloc char[1024];
        uint length = 1024;
        fixed (
            char* name = scheme,
                verb = "open"
        )
        {
            HRESULT result = AssocQueryStringW(ASSOCF.ASSOCF_IS_PROTOCOL, ASSOCSTR.ASSOCSTR_COMMAND, name, verb, buffer, &length);
            return result.SUCCEEDED ? new string(buffer) : null;
        }
    }

    // A URI scheme registered under HKCU\Software\Classes for one test, with a name no other program uses, and deleted with the
    // test. Its handler is rundll32 calling a function that takes no argument and returns: no window, and it ends at once.
    private sealed class TestScheme : IDisposable
    {
        private const string Classes = @"Software\Classes\";

        public TestScheme()
        {
            Name = "xylemui-test-" + Guid.NewGuid().ToString("N")[..12];
            Command = $"\"{Path.Combine(Environment.SystemDirectory, "rundll32.exe")}\" kernel32.dll,GetCurrentProcessId";
            using RegistryKey key = Registry.CurrentUser.CreateSubKey(Classes + Name);
            key.SetValue(null, "URL:XylemUI test");
            key.SetValue("URL Protocol", string.Empty);
            using RegistryKey command = key.CreateSubKey(@"shell\open\command");
            command.SetValue(null, Command);
        }

        public string Name { get; }

        public string Command { get; }

        public void Dispose() => Registry.CurrentUser.DeleteSubKeyTree(Classes + Name, throwOnMissingSubKey: false);
    }
}
