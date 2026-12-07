using Microsoft.Win32;
using TerraFX.Interop.Windows;
using static TerraFX.Interop.Windows.Windows;

namespace XylemUI.Platform.Windows.Tests;

// The Windows host's launcher of files and selections (row PL3, design §6.0, "ファイルを開く口と選んで示す口"): the paths it refuses
// without the OS, the forms of path the OS takes, the thread it calls the OS on, and what it does when Explorer cannot select an
// item. No test shows a window (question 10): the files given to ShellExecuteExW have a type registered for the test alone, whose
// handler shows no window and ends at once; no test opens a folder or a type with no handler, which show Explorer and Windows'
// window to choose an app; SHOpenFolderAndSelectItems, which shows Explorer, is called only for a path the shell cannot parse,
// where it is not reached, and the tests of what it does put a function of their own in its place.
public sealed partial class Win32LauncherTests
{
    /// <summary>
    /// The host refuses a path that is not fully qualified with <see langword="false"/> in both methods, before any thread or the
    /// OS, and refuses a null path and a call off the UI thread with an exception (design §6.0, "ファイルを開く口と選んで示す口",
    /// question 2 and "結果").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A Windows host on the UI thread.
    ///
    /// Steps:
    /// - Open and reveal each of "docs\report.txt", "C:foo", "", "https://example.com", and "shell:Downloads"; open and reveal null;
    ///   open and reveal "C:\x\y.txt" from a worker thread.
    ///
    /// Expected:
    /// - The ten tasks have completed with false when the calls return, with the loop never run.
    /// - Null throws <see cref="ArgumentNullException"/>; each of the worker's calls throws <see cref="InvalidOperationException"/>.
    /// </remarks>
    [Fact]
    public void FileMethods_RefusedPaths_CompleteFalseAtOnce_AndWrongCallsThrow() =>
        ui.Invoke(() =>
        {
            using var app = new Win32PlatformApp();
            var refused = new List<Task<bool>>();
            foreach (string path in (string[])[@"docs\report.txt", "C:foo", string.Empty, "https://example.com", "shell:Downloads"])
            {
                refused.Add(app.LaunchFileAsync(path));
                refused.Add(app.RevealPathAsync(path));
            }

            Exception? openOffThread = null;
            Exception? revealOffThread = null;
            var worker = new Thread(() =>
            {
                openOffThread = Record.Exception(() =>
                {
                    _ = app.LaunchFileAsync(@"C:\x\y.txt");
                });
                revealOffThread = Record.Exception(() =>
                {
                    _ = app.RevealPathAsync(@"C:\x\y.txt");
                });
            });
            worker.Start();
            worker.Join();

            Assert.All(refused, task => Assert.False(!task.IsCompletedSuccessfully || task.Result));
            _ = Assert.Throws<ArgumentNullException>(() =>
            {
                _ = app.LaunchFileAsync(null!);
            });
            _ = Assert.Throws<ArgumentNullException>(() =>
            {
                _ = app.RevealPathAsync(null!);
            });
            _ = Assert.IsType<InvalidOperationException>(openOffThread);
            _ = Assert.IsType<InvalidOperationException>(revealOffThread);
        });

    /// <summary>
    /// The host gives a file to <c>ShellExecuteExW</c> with the type's default verb on a thread of its own and returns at once; the
    /// task completes with true on the UI thread, from the loop's queue (design §6.0, "ファイルを開く口と選んで示す口", question 7).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A CI runner (<see cref="SkipUnlessCi"/>): skipped on any other machine.
    /// - A file type registered under HKCU for the test alone, whose "open" command runs
    ///   <c>rundll32.exe kernel32.dll,GetCurrentProcessId</c>, which shows no window and ends at once; the shell reports that
    ///   command for the type with no verb named (<c>AssocQueryStringW</c>), so that the OS's window to choose an app cannot show.
    ///   The keys and the file are deleted after the test.
    /// - A Windows host on the UI thread. The loop's iteration hook quits with 1 after 5 s.
    ///
    /// Steps:
    /// - Open a file of that type; read whether the task has completed. Run the loop; the task's continuation, run synchronously,
    ///   records its thread and result and quits with 0.
    ///
    /// Expected:
    /// - The task has not completed when the call returns.
    /// - The loop returns 0 before the watchdog; the continuation ran on the UI thread with true.
    /// </remarks>
    [Fact]
    [Trait("Category", "OsTiming")]
    public void LaunchFileAsync_RegisteredType_CompletesTrueOnTheUiThread() =>
        ui.Invoke(() =>
        {
            SkipUnlessCi();
            using var type = new TestFileType();
            Assert.Equal(type.Command, AssociatedFileCommand(type.Extension));
            using var folder = new TestFolder();
            string file = folder.File("a" + type.Extension);
            using var app = new Win32PlatformApp();
            (bool completedAtOnce, int code, int completedOn, bool result) = RunUntilDone(app, () => app.LaunchFileAsync(file));

            Assert.False(completedAtOnce);
            Assert.Equal(0, code);
            Assert.Equal(Environment.CurrentManagedThreadId, completedOn);
            Assert.True(result);
        });

    /// <summary>
    /// The host opens a file with the type's default verb, not with <c>open</c>: a type whose one verb is not <c>open</c> opens
    /// (design §6.0, "ファイルを開く口と選んで示す口", question 6).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A CI runner (<see cref="SkipUnlessCi"/>): skipped on any other machine.
    /// - A file type registered under HKCU for the test alone whose one verb, its default, is "xylemui-run" and runs the handler of
    ///   the tests above; the shell reports that command for the type with no verb named, and none for "open". A file of that type in
    ///   a folder made for the test.
    ///
    /// Steps:
    /// - Open the file.
    ///
    /// Expected:
    /// - True.
    /// </remarks>
    [Fact]
    [Trait("Category", "OsTiming")]
    public void OpenFile_UsesTheTypesDefaultVerb() =>
        ui.Invoke(() =>
        {
            SkipUnlessCi();
            using var type = new TestFileType("xylemui-run");
            Assert.Equal(type.Command, AssociatedFileCommand(type.Extension));
            Assert.Null(AssociatedFileCommand(type.Extension, "open"));
            using var folder = new TestFolder();

            Assert.True(Win32Launcher.OpenFile(folder.File("a" + type.Extension)));
        });

    /// <summary>
    /// <c>ShellExecuteExW</c> with no verb returns false, with no window, for a file that does not exist and for a device path the
    /// OS has no device for, and the call gives that false back (design §6.0, "ファイルを開く口と選んで示す口", question 17 of the
    /// design PR #1098, and the edge cases).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A CI runner (<see cref="SkipUnlessCi"/>): skipped on any other machine.
    /// - A file type registered under HKCU for the test alone, as in the test above; a folder made for the test.
    ///
    /// Steps:
    /// - Open a file of that type in the folder that was not made, and "\\.\XylemUINoSuchDevice".
    ///
    /// Expected:
    /// - False, twice.
    /// </remarks>
    [Fact]
    public void OpenFile_PathsThatDoNotExist_ReturnFalse() =>
        ui.Invoke(() =>
        {
            SkipUnlessCi();
            using var type = new TestFileType();
            using var folder = new TestFolder();

            Assert.False(Win32Launcher.OpenFile(Path.Combine(folder.Path, "none" + type.Extension)));
            Assert.False(Win32Launcher.OpenFile(@"\\.\XylemUINoSuchDevice"));
        });

    /// <summary>
    /// The forms of a fully qualified path that <c>ShellExecuteExW</c> takes for a file that exists (design §6.0,
    /// "ファイルを開く口と選んで示す口", "パスの端の場合"): every form tried, the plain path, <c>/</c> as the separator, a UNC path, a
    /// symbolic link, a path past MAX_PATH with and without <c>\\?\</c>, and the file's path after <c>\\?\</c> or
    /// <c>\\.\</c>; the host passes each as it is, and the OS reads it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A CI runner (<see cref="SkipUnlessCi"/>): skipped on any other machine.
    /// - A file type registered under HKCU for the test alone, as in the tests above; a file of that type in a folder made for the
    ///   test, a symbolic link to it, and a file of that type in a folder deep enough that its path has more than 260 characters.
    ///   A UNC path reaches the file through the drive's administrative share on this machine (<c>\\localhost\C$</c>); the case is
    ///   skipped when the share cannot be read, as is the link when the account may not make one.
    ///
    /// Steps:
    /// - Open the path of the case.
    ///
    /// Expected:
    /// - The answer of the case.
    /// </remarks>
    /// <param name="form">The form of the path.</param>
    /// <param name="expected">Whether the OS takes it.</param>
    [Theory]
    [InlineData(PathForm.Plain, true)]
    [InlineData(PathForm.Slashes, true)]
    [InlineData(PathForm.Unc, true)]
    [InlineData(PathForm.UncWithPrefix, true)]
    [InlineData(PathForm.SymbolicLink, true)]
    [InlineData(PathForm.Long, true)]
    [InlineData(PathForm.LongWithPrefix, true)]
    [InlineData(PathForm.Prefix, true)]
    [InlineData(PathForm.Device, true)]
    public void OpenFile_PathForms(PathForm form, bool expected) =>
        ui.Invoke(() =>
        {
            SkipUnlessCi();
            using var type = new TestFileType();
            Assert.Equal(type.Command, AssociatedFileCommand(type.Extension));
            using var folder = new TestFolder();
            string path = PathOf(form, folder, type.Extension);

            Assert.Equal(expected, Win32Launcher.OpenFile(path));
        });

    /// <summary>
    /// The forms of a fully qualified path that <c>SHParseDisplayName</c>, the first call of the reveal, parses (design §6.0,
    /// "ファイルを開く口と選んで示す口", "パスの端の場合" and question 8): a path it cannot parse gives false with nothing opened,
    /// and one it parses goes on to <c>SHOpenFolderAndSelectItems</c>. The shell parses a path past MAX_PATH, a UNC path, a link, a
    /// folder with or without a separator at the end, and a drive's root, and does not parse <c>/</c> as the separator nor a path
    /// after <c>\\?\</c> or <c>\\.\</c>, which the open takes. The reveal writes the first two forms as the shell parses them
    /// (<see cref="Win32Launcher.ShellPath"/>, the owner's decision on PR #1102), and those parse; a path after <c>\\.\</c> stays,
    /// and the reveal gives false for it. The test parses alone and frees the ID list, so that no window shows.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A CI runner (<see cref="SkipUnlessCi"/>): skipped on any other machine.
    /// - The files of the test above, a folder, and the drive's root; the UNC and the link cases are skipped as above.
    ///
    /// Steps:
    /// - Parse the path of the case; parse it as the reveal writes it.
    ///
    /// Expected:
    /// - The two answers of the case.
    /// </remarks>
    /// <param name="form">The form of the path.</param>
    /// <param name="expected">Whether the shell parses it as it is.</param>
    /// <param name="expectedAsTheRevealWritesIt">Whether the shell parses it as the reveal writes it.</param>
    [Theory]
    [InlineData(PathForm.Plain, true, true)]
    [InlineData(PathForm.Slashes, false, true)]
    [InlineData(PathForm.Unc, true, true)]
    [InlineData(PathForm.UncWithPrefix, false, true)]
    [InlineData(PathForm.SymbolicLink, true, true)]
    [InlineData(PathForm.Long, true, true)]
    [InlineData(PathForm.LongWithPrefix, false, true)]
    [InlineData(PathForm.Prefix, false, true)]
    [InlineData(PathForm.Device, false, false)]
    [InlineData(PathForm.Folder, true, true)]
    [InlineData(PathForm.FolderWithSeparator, true, true)]
    [InlineData(PathForm.DriveRoot, true, true)]
    [InlineData(PathForm.Missing, false, false)]
    public void ParseDisplayName_PathForms(PathForm form, bool expected, bool expectedAsTheRevealWritesIt) =>
        ui.Invoke(() =>
        {
            SkipUnlessCi();
            using var folder = new TestFolder();
            string path = PathOf(form, folder, ".xylemui-test");

            Assert.Equal(expected, Parses(path));
            Assert.Equal(expectedAsTheRevealWritesIt, Parses(Win32Launcher.ShellPath(path)));
        });

    /// <summary>
    /// The host's reveal of a path that does not exist completes with false on the UI thread, with no window: the shell cannot parse
    /// the path, and nothing is opened (design §6.0, "ファイルを開く口と選んで示す口", question 8).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A CI runner (<see cref="SkipUnlessCi"/>): skipped on any other machine.
    /// - A folder made for the test. A Windows host on the UI thread. The loop's iteration hook quits with 1 after 5 s.
    ///
    /// Steps:
    /// - Reveal a file in the folder that was not made; read whether the task has completed. Run the loop until the task completes;
    ///   ask the select call of the same path directly.
    ///
    /// Expected:
    /// - The task has not completed when the call returns.
    /// - The loop returns 0 before the watchdog; the continuation ran on the UI thread with false.
    /// - The select call reports that the path was not parsed.
    /// </remarks>
    [Fact]
    [Trait("Category", "OsTiming")]
    public void RevealPathAsync_PathThatDoesNotExist_CompletesFalseOnTheUiThread() =>
        ui.Invoke(() =>
        {
            SkipUnlessCi();
            using var folder = new TestFolder();
            string missing = Path.Combine(folder.Path, "none.xylemui-none");
            using var app = new Win32PlatformApp();
            (bool completedAtOnce, int code, int completedOn, bool result) = RunUntilDone(app, () => app.RevealPathAsync(missing));

            Assert.False(completedAtOnce);
            Assert.Equal(0, code);
            Assert.Equal(Environment.CurrentManagedThreadId, completedOn);
            Assert.False(result);
            Assert.Equal(Win32Launcher.Selection.NotParsed, Win32Launcher.Select(missing));
        });

    /// <summary>
    /// The reveal calls the shell on a new thread in COM's single-threaded apartment, not on the UI thread: a selection that works
    /// gives true with no folder opened, a path the shell cannot parse gives false with none, and a selection that fails opens the
    /// folder above the item on the same thread and gives what that call returned, false included; each task completes on the UI
    /// thread (design §6.0, "ファイルを開く口と選んで示す口", questions 7 and 8, and question 24 of the design PR #1098).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A Windows host on the UI thread. The loop's iteration hook quits with 1 after 5 s.
    /// - Four reveals of "C:\x\y.txt" through the seam, in place of the shell: the select functions report selected, not parsed, not
    ///   selected, and not selected; the folder functions return true and false. Every function records its thread's apartment and
    ///   ID; the folder functions record the folder they were given.
    ///
    /// Steps:
    /// - Start the four; run the loop until all completed, recording the thread each completed on.
    ///
    /// Expected:
    /// - Every call ran in the single-threaded apartment on a thread that is not the UI thread, the folder function of a reveal on
    ///   the thread of its select function; the four reveals ran on four threads.
    /// - The first two opened no folder; the last two opened "C:\x".
    /// - The tasks completed on the UI thread with true, false, true, and false; the loop returns 0 before the watchdog.
    /// </remarks>
    [Fact]
    public void Start_Reveal_RunsOnAStaThread_AndOpensTheFolderAboveWhenTheSelectionFails() =>
        ui.Invoke(() =>
        {
            using var app = new Win32PlatformApp();
            using var watchdog = new LoopWatchdog();
            int uiThread = Environment.CurrentManagedThreadId;
            Win32Launcher.Selection[] selections =
            [
                Win32Launcher.Selection.Selected,
                Win32Launcher.Selection.NotParsed,
                Win32Launcher.Selection.NotSelected,
                Win32Launcher.Selection.NotSelected,
            ];
            bool[] opens = [true, true, true, false];
            var apartments = new ApartmentState[4];
            var selectThreads = new int[4];
            var openThreads = new int[4];
            var openApartments = new ApartmentState?[4];
            var folders = new string?[4];
            var completedOn = new int[4];
            var results = new bool?[4];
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
                for (int i = 0; i < 4; i++)
                {
                    int at = i;
                    Task<bool> task = Win32Launcher.Start(@"C:\x\y.txt", app.Dispatcher, path =>
                        Win32Launcher.Reveal(
                            path,
                            _ =>
                            {
                                apartments[at] = Thread.CurrentThread.GetApartmentState();
                                selectThreads[at] = Environment.CurrentManagedThreadId;
                                return selections[at];
                            },
                            folder =>
                            {
                                openApartments[at] = Thread.CurrentThread.GetApartmentState();
                                openThreads[at] = Environment.CurrentManagedThreadId;
                                folders[at] = folder;
                                return opens[at];
                            }
                        )
                    );
                    _ = task.ContinueWith(
                        done =>
                        {
                            completedOn[at] = Environment.CurrentManagedThreadId;
                            results[at] = done.Result;
                            if (Array.TrueForAll(results, result => result is not null))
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
            Assert.All(apartments, apartment => Assert.Equal(ApartmentState.STA, apartment));
            Assert.DoesNotContain(uiThread, selectThreads);
            Assert.Equal(4, selectThreads.Distinct().Count());
            Assert.Equal([null, null, ApartmentState.STA, ApartmentState.STA], openApartments);
            Assert.Equal([0, 0, selectThreads[2], selectThreads[3]], openThreads);
            Assert.Equal([null, null, @"C:\x", @"C:\x"], folders);
            Assert.Equal([uiThread, uiThread, uiThread, uiThread], completedOn);
            Assert.Equal([true, false, true, false], results);
        });

    /// <summary>
    /// When the selection fails, the folder opened is the one above the item, a separator at the end of the path naming the item
    /// itself; a path with no folder above it, a drive's root or a share's root, opens nothing and gives false (design §6.0,
    /// "ファイルを開く口と選んで示す口", question 8, and question 21 asked again on PR #1102). The shell selected a drive's root on
    /// the owner's machine, so for a drive's root this is the case of a selection that fails all the same.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A select function that reports that the path was parsed and not selected; a folder function that records its folder and
    ///   returns true.
    ///
    /// Steps:
    /// - Reveal the path of the case.
    ///
    /// Expected:
    /// - The folder of the case was opened and the result is true; for a case with no folder, nothing was opened and the result is
    ///   false.
    /// </remarks>
    /// <param name="path">The path revealed.</param>
    /// <param name="expected">The folder opened; null for none.</param>
    [Theory]
    [InlineData(@"C:\x\y.txt", @"C:\x")]
    [InlineData(@"C:\x\", @"C:\")]
    [InlineData(@"C:\x", @"C:\")]
    [InlineData("C:/x/y.txt", @"C:\x")]
    [InlineData(@"\\server\share\y.txt", @"\\server\share")]
    [InlineData(@"\\?\C:\x\y.txt", @"C:\x")]
    [InlineData(@"\\?\UNC\server\share\y.txt", @"\\server\share")]
    [InlineData(@"\\.\C:\x\y.txt", @"\\.\C:\x")]
    [InlineData(@"C:\", null)]
    [InlineData(@"\\?\C:\", null)]
    [InlineData(@"\\server\share", null)]
    [InlineData(@"\\server\share\", null)]
    public void Reveal_SelectionFails_OpensTheFolderAbove(string path, string? expected)
    {
        string? opened = null;

        bool result = Win32Launcher.Reveal(
            path,
            _ => Win32Launcher.Selection.NotSelected,
            folder =>
            {
                opened = folder;
                return true;
            }
        );

        Assert.Equal(expected, opened);
        Assert.Equal(expected is not null, result);
    }

    /// <summary>
    /// The reveal gives the shell the path in the form it parses: <c>/</c> as <c>\</c>, a drive path or a UNC path without
    /// <c>\\?\</c>; a path after <c>\\.\</c>, a <c>\\?\</c> path that is neither, and a plain path stay as they are (design §6.0,
    /// "ファイルを開く口と選んで示す口", "パスの端の場合"; the owner's decision on PR #1102). The open is given the path unchanged.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A select function that records the path it is given and reports the item selected.
    ///
    /// Steps:
    /// - Reveal the path of the case.
    ///
    /// Expected:
    /// - The select function was given the path of the case.
    /// </remarks>
    /// <param name="path">The path revealed.</param>
    /// <param name="expected">The path the shell is given.</param>
    [Theory]
    [InlineData(@"C:\x\y.txt", @"C:\x\y.txt")]
    [InlineData("C:/x/y.txt", @"C:\x\y.txt")]
    [InlineData("//server/share/y.txt", @"\\server\share\y.txt")]
    [InlineData(@"\\?\C:\x\y.txt", @"C:\x\y.txt")]
    [InlineData(@"\\?\c:\x\y.txt", @"c:\x\y.txt")]
    [InlineData(@"\\?\C:/x/y.txt", @"C:\x\y.txt")]
    [InlineData(@"\\?\UNC\server\share\y.txt", @"\\server\share\y.txt")]
    [InlineData(@"\\?\unc\server\share\y.txt", @"\\server\share\y.txt")]
    [InlineData(@"\\?\Volume{0b4c2d6e-0000-0000-0000-100000000000}\y.txt", @"\\?\Volume{0b4c2d6e-0000-0000-0000-100000000000}\y.txt")]
    [InlineData(@"\\?\C:", @"\\?\C:")]
    [InlineData(@"\\.\C:\x\y.txt", @"\\.\C:\x\y.txt")]
    public void Reveal_GivesTheShellThePathInTheFormItParses(string path, string expected)
    {
        string? given = null;

        bool result = Win32Launcher.Reveal(
            path,
            item =>
            {
                given = item;
                return Win32Launcher.Selection.Selected;
            },
            _ => throw new InvalidOperationException("The selection worked; no folder is opened.")
        );

        Assert.True(result);
        Assert.Equal(expected, given);
    }

    // Runs the loop until the task the call starts completes, with a watchdog: whether it had completed when the call returned, the
    // loop's code, the thread the task completed on, and its result.
    private static (bool CompletedAtOnce, int Code, int CompletedOn, bool Result) RunUntilDone(Win32PlatformApp app, Func<Task<bool>> call)
    {
        using var watchdog = new LoopWatchdog();
        int completedOn = 0;
        bool result = false;
        Win32MessageLoop.IterationHook = () =>
        {
            if (watchdog.Expired)
            {
                app.Quit(1);
            }
        };

        try
        {
            Task<bool> task = call();
            bool completedAtOnce = task.IsCompleted;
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
            int code = app.Run();
            return (completedAtOnce, watchdog.Expired ? -1 : code, completedOn, result);
        }
        finally
        {
            Win32MessageLoop.IterationHook = null;
        }
    }

    // The path of a form, made in the folder: a file of the type's extension for the file forms.
    private static string PathOf(PathForm form, TestFolder folder, string extension)
    {
        switch (form)
        {
            case PathForm.Folder:
                return folder.Path;
            case PathForm.FolderWithSeparator:
                return folder.Path + @"\";
            case PathForm.DriveRoot:
                return Path.GetPathRoot(folder.Path)!;
            case PathForm.Missing:
                return Path.Combine(folder.Path, "none" + extension);
            case PathForm.Long:
            case PathForm.LongWithPrefix:
                string deep = folder.Folder(new string('d', 100), new string('e', 100));
                string longFile = TestFolder.FileIn(deep, new string('f', 60) + extension);
                Assert.True(longFile.Length > 260);
                return form == PathForm.Long ? longFile : @"\\?\" + longFile;
            default:
                break;
        }

        string file = folder.File("a" + extension);
        switch (form)
        {
            case PathForm.Slashes:
                return file.Replace('\\', '/');
            case PathForm.Prefix:
                return @"\\?\" + file;
            case PathForm.Device:
                return @"\\.\" + file;
            case PathForm.Unc:
            case PathForm.UncWithPrefix:
                string unc = $@"\\localhost\{file[0]}${file[2..]}";
                Assert.SkipUnless(File.Exists(unc), "The drive's administrative share cannot be read on this machine.");
                return form == PathForm.Unc ? unc : @"\\?\UNC\" + unc[2..];
            case PathForm.SymbolicLink:
                string link = Path.Combine(folder.Path, "link" + extension);
                try
                {
                    _ = File.CreateSymbolicLink(link, file);
                }
                catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
                {
                    Assert.Skip("This account may not make a symbolic link: " + exception.Message);
                }

                return link;
            default:
                return file;
        }
    }

    // Whether SHParseDisplayName parses a path; the ID list it makes is freed at once.
    private static unsafe bool Parses(string path)
    {
        ITEMIDLIST* item = null;
        fixed (char* name = path)
        {
            if (SHParseDisplayName(name, null, &item, 0, null).FAILED)
            {
                return false;
            }
        }

        ILFree(item);
        return true;
    }

    // The command the shell finds for a file type and a verb, the default verb when none is named, or null when it finds none.
    private static unsafe string? AssociatedFileCommand(string extension, string? verb = null)
    {
        char* buffer = stackalloc char[1024];
        uint length = 1024;
        fixed (
            char* name = extension,
                action = verb
        )
        {
            HRESULT result = AssocQueryStringW(ASSOCF.ASSOCF_NONE, ASSOCSTR.ASSOCSTR_COMMAND, name, action, buffer, &length);
            return result.SUCCEEDED ? new string(buffer) : null;
        }
    }

    /// <summary>
    /// The forms of path the edge cases give the OS.
    /// </summary>
    public enum PathForm
    {
        /// <summary>A file's plain path from a drive's root.</summary>
        Plain,

        /// <summary>The file's path with <c>/</c> as the separator.</summary>
        Slashes,

        /// <summary>The file through the drive's administrative share on this machine.</summary>
        Unc,

        /// <summary>That UNC path written after <c>\\?\UNC\</c>.</summary>
        UncWithPrefix,

        /// <summary>A symbolic link to the file.</summary>
        SymbolicLink,

        /// <summary>A file whose plain path has more than 260 characters.</summary>
        Long,

        /// <summary>That file with <c>\\?\</c> before its path.</summary>
        LongWithPrefix,

        /// <summary>The file with <c>\\?\</c> before its path.</summary>
        Prefix,

        /// <summary>The file with <c>\\.\</c> before its path.</summary>
        Device,

        /// <summary>The folder made for the test.</summary>
        Folder,

        /// <summary>That folder with a separator at the end.</summary>
        FolderWithSeparator,

        /// <summary>The root of the folder's drive.</summary>
        DriveRoot,

        /// <summary>A file in the folder that was not made.</summary>
        Missing,
    }

    // A file type registered under HKCU\Software\Classes for one test, with an extension no other program uses, and deleted with
    // the test. Its one verb, "open" unless the test names another, which is then the type's default verb, runs rundll32 calling a
    // function that takes no argument and returns: no window, and it ends at once.
    private sealed class TestFileType : IDisposable
    {
        private const string Classes = @"Software\Classes\";
        private readonly string _programId;

        public TestFileType(string verb = "open")
        {
            string id = Guid.NewGuid().ToString("N")[..12];
            Extension = ".xylemui-test-" + id;
            _programId = "XylemUI.Test." + id;
            Command = $"\"{Path.Combine(Environment.SystemDirectory, "rundll32.exe")}\" kernel32.dll,GetCurrentProcessId";
            using (RegistryKey key = Registry.CurrentUser.CreateSubKey(Classes + Extension))
            {
                key.SetValue(null, _programId);
            }

            using (RegistryKey shell = Registry.CurrentUser.CreateSubKey(Classes + _programId + @"\shell"))
            {
                shell.SetValue(null, verb);
            }

            using RegistryKey command = Registry.CurrentUser.CreateSubKey(Classes + _programId + $@"\shell\{verb}\command");
            command.SetValue(null, Command);
        }

        public string Extension { get; }

        public string Command { get; }

        public void Dispose()
        {
            Registry.CurrentUser.DeleteSubKeyTree(Classes + Extension, throwOnMissingSubKey: false);
            Registry.CurrentUser.DeleteSubKeyTree(Classes + _programId, throwOnMissingSubKey: false);
        }
    }

    // A folder under the user's temporary folder for one test, deleted with what is in it.
    private sealed class TestFolder : IDisposable
    {
        public TestFolder()
        {
            Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "xylemui-launch-" + Guid.NewGuid().ToString("N")[..12]);
            _ = Directory.CreateDirectory(Path);
        }

        public string Path { get; }

        // Makes a file in the folder and returns its path.
        public string File(string name) => FileIn(Path, name);

        // Makes a file in a folder under this one and returns its path.
        public static string FileIn(string folder, string name)
        {
            string file = System.IO.Path.Combine(folder, name);
            System.IO.File.WriteAllText(file, "XylemUI");
            return file;
        }

        // Makes folders under this one, each in the one before, and returns the last one's path.
        public string Folder(params string[] names)
        {
            string folder = System.IO.Path.Combine([Path, .. names]);
            _ = Directory.CreateDirectory(folder);
            return folder;
        }

        public void Dispose() => Directory.Delete(Path, recursive: true);
    }
}
