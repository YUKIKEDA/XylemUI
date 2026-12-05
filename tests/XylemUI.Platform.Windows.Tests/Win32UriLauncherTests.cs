using Microsoft.Win32;
using TerraFX.Interop.Windows;
using static TerraFX.Interop.Windows.Windows;

namespace XylemUI.Platform.Windows.Tests;

// The Windows host's URI launcher (row PL2, design §6.0, "URI を開く口"): the URIs it refuses without the OS, the thread it calls
// ShellExecuteExW on, and the task that completes on the UI thread. No test opens a scheme that has no handler, which shows
// Windows' window to choose an app (question 12), nor a web page: the one URI given to the OS has a scheme registered for the test
// alone, whose handler shows no window and ends at once.
[Collection(UiThreadGroup.Name)]
public sealed class Win32UriLauncherTests(UiThreadFixture ui)
{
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
