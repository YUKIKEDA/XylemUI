using TerraFX.Interop.Windows;
using static TerraFX.Interop.Windows.Windows;

namespace XylemUI.Platform.Windows.Tests;

// The two checks the owner makes by hand once in the implementation PR of row PL3 (design §6.0, "ファイルを開く口と選んで示す口",
// question 10 and question 11 of the design PR #1098): what only a window on the screen shows. They show Explorer and Windows'
// window to choose an app, so they run only when XYLEMUI_HAND_CHECK is 1, which no gate sets; each writes what the OS returned to
// xylemui-hand-check\result.txt under the user's temporary folder, and leaves the files it made there for the owner to look at.
public sealed partial class Win32LauncherTests
{
    private static readonly string HandCheckFolder = Path.Combine(Path.GetTempPath(), "xylemui-hand-check");

    /// <summary>
    /// The owner's check of the real <c>SHOpenFolderAndSelectItems</c> (question 10) and of a drive's root (question 21 of the design
    /// PR #1098, asked again on PR #1102): the reveal of a file opens its folder in Explorer with the file selected, and the reveal of
    /// the drive's root opens "This PC" with the drive selected. Each reveal's time is split by stage (question 24 of PR #1102): the
    /// first reveal in a process took 13483.1 ms on the owner's machine, and the second 1382.7 ms.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - XYLEMUI_HAND_CHECK is 1. A file "xylemui-reveal.txt" made in the hand checks' folder.
    ///
    /// Steps:
    /// - Count Explorer's folder windows open (class "CabinetWClass").
    /// - On a thread in the single-threaded apartment, reveal the file through the host's reveal with a select function that does
    ///   what <see cref="Win32Launcher.Select"/> does and times its two calls; then do the same for the root of its drive. Write
    ///   each result, its time, the windows counted before it, and the times of the stages to the result file.
    ///
    /// Expected:
    /// - The owner sees an Explorer window of the hand checks' folder with "xylemui-reveal.txt" selected, and a window of "This
    ///   PC" with the drive selected; the result file has both lines.
    /// </remarks>
    [Fact]
    public void HandCheck_RevealPath_OpensTheFolderWithTheFileSelected()
    {
        SkipUnlessHandCheck();
        _ = Directory.CreateDirectory(HandCheckFolder);
        string file = Path.Combine(HandCheckFolder, "xylemui-reveal.txt");
        File.WriteAllText(file, "XylemUI hand check of RevealPathAsync");
        string root = Path.GetPathRoot(file)!;

        string fileResult = RevealTimed(file);
        string rootResult = RevealTimed(root);

        WriteHandCheck($"reveal {file}: {fileResult}", $"reveal {root}: {rootResult}");
    }

    /// <summary>
    /// The owner's check of what <c>ShellExecuteExW</c> returns for a file whose type no app handles, while Windows' window to
    /// choose an app stays (question 11 of the design PR #1098).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - XYLEMUI_HAND_CHECK is 1. A file "xylemui-no-app.xylemui-no-app-7f3a" made in the hand checks' folder, a type no app
    ///   handles.
    ///
    /// Steps:
    /// - On a thread in the single-threaded apartment, open the file with the host's open call. Write the result and the time to
    ///   the result file.
    ///
    /// Expected:
    /// - The owner sees Windows' window to choose an app and closes it without choosing; the result file has the result.
    /// </remarks>
    [Fact]
    public void HandCheck_LaunchFile_TypeWithNoApp_ReturnsWhatTheOsGives()
    {
        SkipUnlessHandCheck();
        _ = Directory.CreateDirectory(HandCheckFolder);
        string file = Path.Combine(HandCheckFolder, "xylemui-no-app.xylemui-no-app-7f3a");
        File.WriteAllText(file, "XylemUI hand check of LaunchFileAsync");

        WriteHandCheck($"open {file}: {OnStaThread(() => Win32Launcher.OpenFile(file))}");
    }

    private static void SkipUnlessHandCheck() =>
        Assert.SkipUnless(
            Environment.GetEnvironmentVariable("XYLEMUI_HAND_CHECK") == "1",
            "A check the owner makes by hand: it shows Explorer or Windows' window to choose an app."
        );

    // Reveals a path through the host's reveal (its ShellPath and its fallback to the folder above) with a select function that times
    // its stages, and returns "<result> in <ms> ms (Explorer windows before: <n>; start <ms> ms, parse <ms> ms 0x<hr>, select <ms>
    // ms 0x<hr>[, open folder <ms> ms <result>])". "start" is from the thread's start to the parse, which includes COM's start on
    // the thread.
    private static string RevealTimed(string path)
    {
        int windowsBefore = ExplorerWindows();
        var stages = new List<string>();
        long start = TimeProvider.System.GetTimestamp();
        string result = OnStaThread(() =>
        {
            stages.Add($"start {Milliseconds(start)}");
            return Win32Launcher.Reveal(
                path,
                item => TimedSelect(item, stages),
                folder =>
                {
                    long open = TimeProvider.System.GetTimestamp();
                    bool opened = Win32Launcher.OpenFile(folder);
                    stages.Add($"open folder {Milliseconds(open)} {opened}");
                    return opened;
                }
            );
        });

        // The list is read only after the thread ended (OnStaThread joined it); a call still running is reported without it.
        return result.StartsWith("still", StringComparison.Ordinal)
            ? result
            : $"{result} (Explorer windows before: {windowsBefore}; {string.Join(", ", stages)})";
    }

    // What Win32Launcher.Select does, with the time of each of its two calls and their HRESULTs.
    private static unsafe Win32Launcher.Selection TimedSelect(string path, List<string> stages)
    {
        ITEMIDLIST* item = null;
        long parse = TimeProvider.System.GetTimestamp();
        HRESULT parsed;
        fixed (char* name = path)
        {
            parsed = SHParseDisplayName(name, null, &item, 0, null);
        }

        stages.Add($"parse {Milliseconds(parse)} 0x{parsed.Value:X8}");
        if (parsed.FAILED)
        {
            return Win32Launcher.Selection.NotParsed;
        }

        try
        {
            long select = TimeProvider.System.GetTimestamp();
            HRESULT selected = SHOpenFolderAndSelectItems(item, 0, null, 0);
            stages.Add($"select {Milliseconds(select)} 0x{selected.Value:X8}");
            return selected.SUCCEEDED ? Win32Launcher.Selection.Selected : Win32Launcher.Selection.NotSelected;
        }
        finally
        {
            ILFree(item);
        }
    }

    // The number of Explorer's folder windows open on the desktop (class "CabinetWClass").
    private static unsafe int ExplorerWindows()
    {
        int count = 0;
        HWND window = HWND.NULL;
        fixed (char* name = "CabinetWClass")
        {
            while ((window = FindWindowExW(HWND.NULL, window, name, null)) != HWND.NULL)
            {
                count++;
            }
        }

        return count;
    }

    private static string Milliseconds(long start) => $"{TimeProvider.System.GetElapsedTime(start).TotalMilliseconds:F1} ms";

    // Runs the call on a new thread in the single-threaded apartment, as the host does, and returns its result and its time; a call
    // still running after two minutes is reported so.
    private static string OnStaThread(Func<bool> call)
    {
        bool? result = null;
        var thread = new Thread(() => result = call()) { IsBackground = true };
        thread.SetApartmentState(ApartmentState.STA);
        long start = TimeProvider.System.GetTimestamp();
        thread.Start();
        bool ended = thread.Join(TimeSpan.FromMinutes(2));
        return ended ? $"{result} in {Milliseconds(start)}" : "still running after 2 minutes";
    }

    private static void WriteHandCheck(params string[] lines) =>
        File.AppendAllLines(
            Path.Combine(HandCheckFolder, "result.txt"),
            [$"{TimeProvider.System.GetLocalNow():O} {Environment.OSVersion}", .. lines]
        );
}
