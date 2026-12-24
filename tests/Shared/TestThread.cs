using System.Runtime.ExceptionServices;

namespace XylemUI.TestSupport;

/// <summary>
/// A thread that a test starts and joins: what its body throws is kept, and thrown again on the test's thread by <see cref="Join()"/>.
/// Every test project links this file.
/// </summary>
/// <remarks>
/// On a bare <see cref="Thread"/> the exception goes unhandled, and the run never ends: xUnit's handler holds the thread until the
/// whole run has ended, while the test waits for the thread (Issue #1737).
/// </remarks>
public sealed class TestThread
{
    private readonly Thread _thread;
    private ExceptionDispatchInfo? _error;

    private TestThread(Action body) =>
        _thread = new Thread(() =>
        {
            try
            {
                body();
            }
            catch (Exception exception)
            {
                _error = ExceptionDispatchInfo.Capture(exception);
            }
        })
        {
            // One that never ends fails its test, and does not hold the process.
            IsBackground = true,
        };

    /// <summary>
    /// Starts a thread.
    /// </summary>
    /// <param name="body">What it runs.</param>
    /// <param name="apartment">Its COM apartment, set on Windows alone; <see cref="ApartmentState.Unknown"/> leaves the default.</param>
    /// <returns>The thread, which the test joins.</returns>
    public static TestThread Start(Action body, ApartmentState apartment = ApartmentState.Unknown)
    {
        var thread = new TestThread(body);
        if (OperatingSystem.IsWindows() && apartment != ApartmentState.Unknown)
        {
            thread._thread.SetApartmentState(apartment);
        }

        thread._thread.Start();
        return thread;
    }

    /// <summary>
    /// Waits until the body has ended, and throws again what it threw.
    /// </summary>
    public void Join()
    {
        _thread.Join();
        _error?.Throw();
    }

    /// <summary>
    /// Waits until the body has ended, but no longer than a limit, and throws again what it threw.
    /// </summary>
    /// <param name="limit">The longest wait.</param>
    /// <returns><see langword="true"/> when the body has ended.</returns>
    public bool Join(TimeSpan limit)
    {
        if (!_thread.Join(limit))
        {
            return false;
        }

        _error?.Throw();
        return true;
    }
}
