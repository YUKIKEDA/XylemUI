using TerraFX.Interop.Windows;
using static TerraFX.Interop.Windows.Windows;

namespace XylemUI.Platform.Windows;

/// <summary>
/// Opens a URI or a file and selects an item in Explorer on a thread of its own (design §6.0, "URI を開く口", questions 3, 8, and
/// 12, and "ファイルを開く口と選んで示す口", questions 6 to 8): one new thread in COM's single-threaded apartment for each call,
/// whose result is posted to the UI thread's queue, where the task completes.
/// </summary>
/// <remarks>
/// On the UI thread <c>ShellExecuteExW</c> stopped it for 308.8 ms the first time in the process and 9.45 ms after for a URI
/// (medians of the spike of Issue #1064), and for 118.1 ms and 48.1 ms for a file; <c>SHOpenFolderAndSelectItems</c> stopped it
/// for 378.0 ms when it opened a window (Issue #1093, <c>docs/benchmarks/pl3-design.md</c>). In the owner's hand checks (PR
/// #1102) a reveal took 1327.9 ms to 13483.1 ms, and where its stages were timed this call took all but 25 ms to 97 ms of it.
/// Making the thread stops it for
/// 0.223 ms to 0.663 ms. The thread is not kept between calls, so that none waits while nothing is opened. Shell extensions need
/// the single-threaded apartment (Microsoft Learn's <c>ShellExecuteW</c>), <c>SHOpenFolderAndSelectItems</c> needs COM initialized,
/// and .NET puts a new thread in the multithreaded apartment unless it is told otherwise, so the thread is set to the
/// single-threaded apartment before it starts, as .NET's <c>Process</c> does for its own call of <c>ShellExecuteExW</c>.
/// </remarks>
internal sealed unsafe class Win32Launcher
{
    private readonly string _target;
    private readonly UiDispatcher _dispatcher;
    private readonly Func<string, bool> _call;
    private readonly TaskCompletionSource<bool> _done = new();
    private bool _result;

    private Win32Launcher(string target, UiDispatcher dispatcher, Func<string, bool> call)
    {
        _target = target;
        _dispatcher = dispatcher;
        _call = call;
    }

    /// <summary>
    /// What <see cref="Select"/> did.
    /// </summary>
    internal enum Selection
    {
        /// <summary>The shell parsed the path and selected the item in a window of Explorer.</summary>
        Selected,

        /// <summary>The shell could not parse the path, as for a path that does not exist; nothing was opened.</summary>
        NotParsed,

        /// <summary>The shell parsed the path but could not open the folder and select the item.</summary>
        NotSelected,
    }

    /// <summary>
    /// Starts the thread that gives a URI to the OS's default app for it with the verb <c>open</c>.
    /// </summary>
    /// <param name="uri">The URI, absolute, which <see cref="Launcher.Accepts"/> took.</param>
    /// <param name="dispatcher">The UI thread's queue, where the result is posted.</param>
    /// <returns>The task of <see cref="Start"/>.</returns>
    public static Task<bool> LaunchUri(Uri uri, UiDispatcher dispatcher) => Start(uri.AbsoluteUri, dispatcher, OpenUri);

    /// <summary>
    /// Starts the thread that opens a file or a folder with the OS's default app for it, with the type's default verb.
    /// </summary>
    /// <param name="path">The path, which <see cref="Launcher.AcceptsPath"/> took.</param>
    /// <param name="dispatcher">The UI thread's queue, where the result is posted.</param>
    /// <returns>The task of <see cref="Start"/>.</returns>
    public static Task<bool> LaunchFile(string path, UiDispatcher dispatcher) => Start(path, dispatcher, OpenFile);

    /// <summary>
    /// Starts the thread that opens the folder holding an item in Explorer and selects the item (<see cref="Reveal(string)"/>).
    /// </summary>
    /// <param name="path">The path, which <see cref="Launcher.AcceptsPath"/> took.</param>
    /// <param name="dispatcher">The UI thread's queue, where the result is posted.</param>
    /// <returns>The task of <see cref="Start"/>.</returns>
    public static Task<bool> RevealPath(string path, UiDispatcher dispatcher) => Start(path, dispatcher, Reveal);

    /// <summary>
    /// Starts the thread that gives <paramref name="target"/> to <paramref name="call"/>: the real calls of the OS, or, for the tests,
    /// a function that reads the thread the call runs on and returns what the test chooses.
    /// </summary>
    /// <param name="target">The URI's or the path's text.</param>
    /// <param name="dispatcher">The UI thread's queue, where the result is posted.</param>
    /// <param name="call">What gives the target to the OS, called on the new thread.</param>
    /// <returns>
    /// A task that completes on the UI thread with what <paramref name="call"/> returned; a completed <see langword="false"/> when
    /// the thread could not be made or started (design §6.0, "URI を開く口", "失敗と終わり").
    /// </returns>
    /// <remarks>
    /// The thread is a background thread, so that it does not keep the process from ending. A result that arrives after the loop
    /// ended is never run (design §2.12), and its task does not complete.
    /// </remarks>
    internal static Task<bool> Start(string target, UiDispatcher dispatcher, Func<string, bool> call)
    {
        var launch = new Win32Launcher(target, dispatcher, call);
        try
        {
            var thread = new Thread(launch.Run) { IsBackground = true, Name = "XylemUI launch" };
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
        }
        catch (Exception exception) when (exception is OutOfMemoryException or ThreadStartException)
        {
            // The OS made no thread, or the runtime could not put it in the apartment (Thread.Start's documented failures).
            return Task.FromResult(false);
        }

        return launch._done.Task;
    }

    /// <summary>
    /// Gives a URI to the OS's default app for it with <c>ShellExecuteExW</c> and the verb <c>open</c> (design §6.0, "URI を開く口",
    /// question 27), on the calling thread.
    /// </summary>
    /// <param name="uri">The URI.</param>
    /// <returns>Whether the OS took it.</returns>
    internal static bool OpenUri(string uri) => Execute(uri, "open");

    /// <summary>
    /// Opens a file or a folder with <c>ShellExecuteExW</c> and no verb, so that the type's default verb is used, then <c>open</c>,
    /// then the first verb registered (design §6.0, "ファイルを開く口と選んで示す口", question 6), on the calling thread.
    /// </summary>
    /// <param name="path">The path.</param>
    /// <returns>Whether the OS took it.</returns>
    internal static bool OpenFile(string path) => Execute(path, null);

    /// <summary>
    /// Opens the folder that holds an item in Explorer and selects the item, on the calling thread (design §6.0,
    /// "ファイルを開く口と選んで示す口", question 8).
    /// </summary>
    /// <param name="path">The item's path.</param>
    /// <returns>The result of <see cref="Reveal(string, Func{string, Selection}, Func{string, bool})"/>.</returns>
    internal static bool Reveal(string path) => Reveal(path, Select, OpenFile);

    /// <summary>
    /// Writes the path in the form the shell parses (<see cref="ShellPath"/>) and selects the item with <paramref name="select"/>;
    /// when the shell parsed the path but could not select the item, opens the folder that holds it with
    /// <paramref name="openFolder"/> (design §6.0, "ファイルを開く口と選んで示す口", question 8, and question 21 of the design PR
    /// #1098). The tests pass their own two functions.
    /// </summary>
    /// <param name="path">The item's path.</param>
    /// <param name="select">What parses the path and selects the item.</param>
    /// <param name="openFolder">What opens a folder, given the folder that holds the item.</param>
    /// <returns>
    /// <see langword="true"/> when the item was selected; <see langword="false"/> when the path was not parsed, or when it was not
    /// selected and has no folder above it; otherwise what <paramref name="openFolder"/> returned. A drive's root is not such a
    /// path on the owner's machine: the shell opened "This PC" with the drive selected (PR #1102).
    /// </returns>
    internal static bool Reveal(string path, Func<string, Selection> select, Func<string, bool> openFolder)
    {
        path = ShellPath(path);
        switch (select(path))
        {
            case Selection.Selected:
                return true;
            case Selection.NotParsed:
                return false;
            default:
                // A separator at the end names the item itself, not a folder under it.
                string? parent = Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(path));
                return parent is not null && openFolder(parent);
        }
    }

    /// <summary>
    /// Writes a path in the form the shell parses, for the reveal alone (design §6.0, "ファイルを開く口と選んで示す口", "パスの端の場合";
    /// the owner's decision on PR #1102): <c>/</c> becomes <c>\</c>, <c>\\?\X:\</c> becomes <c>X:\</c>, and <c>\\?\UNC\</c> becomes
    /// <c>\\</c>. <c>SHParseDisplayName</c> parsed none of the first three forms on CI's runner, while <c>ShellExecuteExW</c> opened
    /// them all, so that a path the open takes is one the reveal selects. A path after <c>\\.\</c> stays, as it names no folder of
    /// the shell's.
    /// </summary>
    /// <param name="path">The path, fully qualified.</param>
    /// <returns>The path the shell is given; <paramref name="path"/> itself when nothing changes.</returns>
    internal static string ShellPath(string path)
    {
        if (path.Contains('/', StringComparison.Ordinal))
        {
            path = path.Replace('/', '\\');
        }

        if (path.StartsWith(@"\\?\UNC\", StringComparison.OrdinalIgnoreCase))
        {
            return @"\\" + path[8..];
        }

        bool drive = path.Length >= 7 && path.StartsWith(@"\\?\", StringComparison.Ordinal) && char.IsAsciiLetter(path[4]);
        return drive && path[5] == ':' && path[6] == '\\' ? path[4..] : path;
    }

    /// <summary>
    /// Parses a path into one item's ID list with <c>SHParseDisplayName</c> and gives it to <c>SHOpenFolderAndSelectItems</c> with no
    /// child, which opens the parent folder and selects that item (Microsoft Learn: "If cidl is zero, then pidlFolder must point to
    /// a fully specified ITEMIDLIST describing a single item to select."), on the calling thread, which COM has initialized.
    /// </summary>
    /// <param name="path">The item's path.</param>
    /// <returns>What the shell did.</returns>
    internal static Selection Select(string path)
    {
        ITEMIDLIST* item = null;
        fixed (char* name = path)
        {
            // The string is pinned for the call, which copies what it reads into the ID list it returns.
            if (SHParseDisplayName(name, null, &item, 0, null).FAILED)
            {
                return Selection.NotParsed;
            }
        }

        try
        {
            return SHOpenFolderAndSelectItems(item, 0, null, 0).SUCCEEDED ? Selection.Selected : Selection.NotSelected;
        }
        finally
        {
            // The ID list is the shell's allocation and this call's alone; it is freed whether the selection worked or not.
            ILFree(item);
        }
    }

    // ShellExecuteExW on the calling thread, which waits until the OS has taken the target (SEE_MASK_NOASYNC) and shows no window
    // of an error (SEE_MASK_FLAG_NO_UI). A null verb is the type's default verb.
    private static bool Execute(string target, string? verb)
    {
        // Both strings are pinned for the call, which reads them before it returns; a null string pins as a null pointer.
        fixed (
            char* file = target,
                action = verb
        )
        {
            var info = new SHELLEXECUTEINFOW
            {
                cbSize = (uint)sizeof(SHELLEXECUTEINFOW),
                fMask = SEE.SEE_MASK_NOASYNC | SEE.SEE_MASK_FLAG_NO_UI,
                lpVerb = action,
                lpFile = file,
                nShow = SW.SW_SHOWNORMAL,
            };
            return ShellExecuteExW(&info) != BOOL.FALSE;
        }
    }

    // The thread's body: the result goes to the UI thread's queue, and the task completes there (design §2.12).
    private void Run()
    {
        _result = _call(_target);
        _dispatcher.PostCallback(static state => ((Win32Launcher)state!).Complete(), this);
    }

    private void Complete() => _done.SetResult(_result);
}
