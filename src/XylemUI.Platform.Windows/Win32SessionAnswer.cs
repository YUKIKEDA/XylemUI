using TerraFX.Interop.Windows;
using static TerraFX.Interop.Windows.Windows;

namespace XylemUI.Platform.Windows;

/// <summary>
/// What the host answers when the user's session ends (design §6.0.3, "OS の終了"): asks the app once per query, keeps that answer
/// for the windows that receive the same query, and gives Windows the app's reason to keep the session open while it refuses. It
/// makes no window: <see cref="Win32SessionWindow"/> passes it the messages, and the reasons go through <see cref="IReasons"/>.
/// </summary>
/// <param name="sessionEnd">What gives the app's answer; it may give <see langword="null"/>, which lets the session end and closes
/// nothing.</param>
/// <param name="time">The clock the answer's lifetime is read on.</param>
/// <param name="reasons">Where the reasons go: Windows' own, or a test's.</param>
internal sealed class Win32SessionAnswer(Func<ISessionEnd?> sessionEnd, TimeProvider time, Win32SessionAnswer.IReasons reasons)
{
    /// <summary>
    /// How long an answer stands for the windows that receive the same query after the first: Windows waits 5 seconds for an app's
    /// answer (Microsoft Learn, "Shutdown Changes for Windows Vista"), so a query that comes later is another, also when Windows
    /// sent no <c>WM_ENDSESSION</c> after the app refused (design §6.0.3, "覚えた答えの期限").
    /// </summary>
    internal static readonly TimeSpan AnswerLifetime = TimeSpan.FromSeconds(5);

    private HWND _blocked;
    private bool? _answer;
    private long _answeredAt;

    /// <summary>
    /// Where the reason to keep the session open goes: <c>ShutdownBlockReasonCreate</c> and <c>ShutdownBlockReasonDestroy</c>, or a
    /// test's record of them.
    /// </summary>
    internal interface IReasons
    {
        /// <summary>Gives Windows the reason with the window; returns whether Windows took it.</summary>
        /// <param name="hwnd">The window.</param>
        /// <param name="reason">The text.</param>
        /// <returns>Whether Windows took it.</returns>
        bool Create(HWND hwnd, string reason);

        /// <summary>Removes the reason given with the window.</summary>
        /// <param name="hwnd">The window.</param>
        void Destroy(HWND hwnd);
    }

    /// <summary>Gets the window the reason was given with; <c>HWND.NULL</c> while there is none.</summary>
    public HWND Blocked => _blocked;

    /// <summary>
    /// Answers a <c>WM_QUERYENDSESSION</c> (design §6.0.3, "聞く順"): the answer of a query less than 5 seconds old, else the app's
    /// answer. A forced end (<c>ENDSESSION_CRITICAL</c>) asks no one, and an app that throws lets the session end: an app cannot rely
    /// on stopping it (Microsoft Learn, "Shutdown Changes for Windows Vista").
    /// </summary>
    /// <param name="endSession">The message's <c>lParam</c>.</param>
    /// <param name="own">The window a reason goes with when the window that refused has none of its own: the session window.</param>
    /// <returns>Whether the session may end.</returns>
    public bool Query(uint endSession, HWND own)
    {
        long now = time.GetTimestamp();
        if (_answer is { } answer && time.GetElapsedTime(_answeredAt, now) < AnswerLifetime)
        {
            return answer;
        }

        Unblock();
        bool agreed = true;
        try
        {
            if ((endSession & ENDSESSION_CRITICAL) == 0 && sessionEnd() is { } app)
            {
                agreed = app.Query(out IPlatformWindow? blocker, out string? reason);
                if (!agreed && reason is not null)
                {
                    HWND hwnd = blocker is Win32PlatformWindow { Window.Hwnd: var blockerHwnd } ? blockerHwnd : own;
                    if (reasons.Create(hwnd, reason))
                    {
                        _blocked = hwnd;
                    }
                }
            }
        }
        catch (Exception exception)
        {
            ErrorReporting.Report(exception, ExceptionSource.Window);
            agreed = true;
        }

        _answer = agreed;
        _answeredAt = now;
        return agreed;
    }

    /// <summary>
    /// Handles a <c>WM_ENDSESSION</c> (design §6.0.3, "終わる時"): forgets the answer and removes the reason; ends the app when the
    /// session ends.
    /// </summary>
    /// <param name="ending">The message's <c>wParam</c>: whether the session ends.</param>
    public void End(bool ending)
    {
        _answer = null;
        Unblock();
        if (ending)
        {
            sessionEnd()?.End();
        }
    }

    /// <summary>Removes the reason when the window it was given with is being destroyed (design §6.0.3, "止める理由").</summary>
    /// <param name="hwnd">The window.</param>
    public void WindowDestroyed(HWND hwnd)
    {
        if (_blocked == hwnd)
        {
            Unblock();
        }
    }

    /// <summary>Removes the reason, if one was given.</summary>
    public void Unblock()
    {
        if (_blocked != HWND.NULL)
        {
            reasons.Destroy(_blocked);
            _blocked = HWND.NULL;
        }
    }

    /// <summary>
    /// Windows' own reasons. <c>ShutdownBlockReasonCreate</c> must be called on the thread that made the window, and Windows cuts a
    /// long text at <c>MAX_STR_BLOCKREASON</c> characters when it shows it (design §6.0.3, "止める理由").
    /// </summary>
    internal sealed unsafe class Win32Reasons : IReasons
    {
        /// <summary>Gets the one instance.</summary>
        public static Win32Reasons Instance { get; } = new();

        /// <inheritdoc/>
        public bool Create(HWND hwnd, string reason)
        {
            fixed (char* text = reason)
            {
                return ShutdownBlockReasonCreate(hwnd, text) != BOOL.FALSE;
            }
        }

        /// <inheritdoc/>
        public void Destroy(HWND hwnd) => _ = ShutdownBlockReasonDestroy(hwnd);
    }
}
