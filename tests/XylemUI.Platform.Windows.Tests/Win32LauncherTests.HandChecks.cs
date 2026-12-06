namespace XylemUI.Platform.Windows.Tests;

// The two checks the owner makes by hand once in the implementation PR of row PL3 (design §6.0, "ファイルを開く口と選んで示す口",
// question 10 and question 11 of the design PR #1098): what only a window on the screen shows. They show Explorer and Windows'
// window to choose an app, so they run only when XYLEMUI_HAND_CHECK is 1, which no gate sets; each writes what the OS returned to
// xylemui-hand-check\result.txt under the user's temporary folder, and leaves the files it made there for the owner to look at.
public sealed partial class Win32LauncherTests
{
    private static readonly string HandCheckFolder = Path.Combine(Path.GetTempPath(), "xylemui-hand-check");

    /// <summary>
    /// The owner's check of the real <c>SHOpenFolderAndSelectItems</c> (question 10) and of a drive's root (the premise of question
    /// 21 of the design PR #1098): the reveal of a file opens its folder in Explorer with the file selected, and what the reveal of
    /// the drive's root does.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - XYLEMUI_HAND_CHECK is 1. A file "xylemui-reveal.txt" made in the hand checks' folder.
    ///
    /// Steps:
    /// - On a thread in the single-threaded apartment, reveal the file with the host's reveal; then reveal the root of its drive.
    ///   Write both results and times to the result file.
    ///
    /// Expected:
    /// - The owner sees an Explorer window of the hand checks' folder with "xylemui-reveal.txt" selected, and reports what the
    ///   reveal of the root showed; the result file has both results.
    /// </remarks>
    [Fact]
    public void HandCheck_RevealPath_OpensTheFolderWithTheFileSelected()
    {
        SkipUnlessHandCheck();
        _ = Directory.CreateDirectory(HandCheckFolder);
        string file = Path.Combine(HandCheckFolder, "xylemui-reveal.txt");
        File.WriteAllText(file, "XylemUI hand check of RevealPathAsync");
        string root = Path.GetPathRoot(file)!;

        string fileResult = OnStaThread(() => Win32Launcher.Reveal(file));
        string rootResult = OnStaThread(() => Win32Launcher.Reveal(root));
        string rootSelection = OnStaThread(() => Win32Launcher.Select(root) == Win32Launcher.Selection.Selected);

        WriteHandCheck(
            $"reveal {file}: {fileResult}",
            $"reveal {root}: {rootResult}",
            $"select {root} (SHOpenFolderAndSelectItems succeeded): {rootSelection}"
        );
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
        double milliseconds = TimeProvider.System.GetElapsedTime(start).TotalMilliseconds;
        return ended ? $"{result} in {milliseconds:F1} ms" : "still running after 2 minutes";
    }

    private static void WriteHandCheck(params string[] lines) =>
        File.AppendAllLines(
            Path.Combine(HandCheckFolder, "result.txt"),
            [$"{TimeProvider.System.GetLocalNow():O} {Environment.OSVersion}", .. lines]
        );
}
