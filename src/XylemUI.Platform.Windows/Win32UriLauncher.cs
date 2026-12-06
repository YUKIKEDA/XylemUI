using TerraFX.Interop.Windows;
using static TerraFX.Interop.Windows.Windows;

namespace XylemUI.Platform.Windows;

/// <summary>
/// Opens a URI with <c>ShellExecuteExW</c> on a thread of its own (design §6.0, "URI を開く口", questions 3, 8, and 12): one new
/// thread in COM's single-threaded apartment for each call, whose result is posted to the UI thread's queue, where the task
/// completes.
/// </summary>
/// <remarks>
/// On the UI thread the call stopped it for 308.8 ms the first time in the process and 9.45 ms after (medians of the spike of Issue
/// #1064); making the thread stops it for 0.223 ms. The thread is not kept between calls, so that none waits while no URI is
/// opened. Shell extensions need the single-threaded apartment (Microsoft Learn's <c>ShellExecuteW</c>), and .NET puts a new
/// thread in the multithreaded one unless it is told otherwise, so the thread is set to the single-threaded apartment before it
/// starts, as .NET's <c>Process</c> does for its own call of <c>ShellExecuteExW</c>.
/// </remarks>
internal sealed unsafe class Win32UriLauncher
{
    private readonly string _uri;
    private readonly UiDispatcher _dispatcher;
    private readonly Func<string, bool> _open;
    private readonly TaskCompletionSource<bool> _done = new();
    private bool _result;

    private Win32UriLauncher(string uri, UiDispatcher dispatcher, Func<string, bool> open)
    {
        _uri = uri;
        _dispatcher = dispatcher;
        _open = open;
    }

    /// <summary>
    /// Starts the thread that gives a URI to the OS.
    /// </summary>
    /// <param name="uri">The URI, absolute, which <see cref="UriLauncher.Accepts"/> took.</param>
    /// <param name="dispatcher">The UI thread's queue, where the result is posted.</param>
    /// <returns>
    /// A task that completes on the UI thread with what <c>ShellExecuteExW</c> returned; a completed <see langword="false"/> when the
    /// thread could not be made or started (design §6.0, "URI を開く口", "失敗と終わり").
    /// </returns>
    /// <remarks>
    /// The thread is a background thread, so that it does not keep the process from ending. A result that arrives after the loop
    /// ended is never run (design §2.12), and its task does not complete.
    /// </remarks>
    public static Task<bool> Start(Uri uri, UiDispatcher dispatcher) => Start(uri, dispatcher, Open);

    /// <summary>
    /// Starts the thread that gives a URI to <paramref name="open"/> in place of the OS: the tests' seam, which reads the thread the
    /// call runs on and returns what the test chooses.
    /// </summary>
    /// <param name="uri">The URI, absolute.</param>
    /// <param name="dispatcher">The UI thread's queue, where the result is posted.</param>
    /// <param name="open">What gives the URI to the OS, called on the new thread.</param>
    /// <returns>A task that completes on the UI thread with what <paramref name="open"/> returned.</returns>
    internal static Task<bool> Start(Uri uri, UiDispatcher dispatcher, Func<string, bool> open)
    {
        var launch = new Win32UriLauncher(uri.AbsoluteUri, dispatcher, open);
        try
        {
            var thread = new Thread(launch.Run) { IsBackground = true, Name = "XylemUI URI launch" };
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
    /// Gives a URI to the OS's default app for it with <c>ShellExecuteExW</c>, on the calling thread, which waits until the OS has
    /// taken it (<c>SEE_MASK_NOASYNC</c>) and shows no window of an error (<c>SEE_MASK_FLAG_NO_UI</c>).
    /// </summary>
    /// <param name="uri">The URI.</param>
    /// <returns>Whether the OS took it.</returns>
    internal static bool Open(string uri)
    {
        fixed (
            char* file = uri,
                verb = "open"
        )
        {
            var info = new SHELLEXECUTEINFOW
            {
                cbSize = (uint)sizeof(SHELLEXECUTEINFOW),
                fMask = SEE.SEE_MASK_NOASYNC | SEE.SEE_MASK_FLAG_NO_UI,
                lpVerb = verb,
                lpFile = file,
                nShow = SW.SW_SHOWNORMAL,
            };
            return ShellExecuteExW(&info) != BOOL.FALSE;
        }
    }

    // The thread's body: the result goes to the UI thread's queue, and the task completes there (design §2.12).
    private void Run()
    {
        _result = _open(_uri);
        _dispatcher.PostCallback(static state => ((Win32UriLauncher)state!).Complete(), this);
    }

    private void Complete() => _done.SetResult(_result);
}
