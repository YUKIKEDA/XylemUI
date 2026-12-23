using TerraFX.Interop.Windows;
using static TerraFX.Interop.Windows.Windows;

namespace XylemUI.Platform.Windows.Tests;

// The host's hidden top-level window (row D6, design §6.0.3, "OS の終了"): what it answers to WM_QUERYENDSESSION and what it does
// on WM_ENDSESSION. Each test sends the messages to its own window alone, never as a broadcast; it runs in CI only, since it makes a
// hidden top-level window.
[Collection(UiThreadGroup.Name)]
public sealed class Win32SessionWindowTests(UiThreadFixture ui)
{
    /// <summary>
    /// The window is a top-level window that is never shown. It asks the app once per query and gives that answer to the windows
    /// that receive the same query, until <c>WM_ENDSESSION</c>; <c>WM_ENDSESSION</c> with true ends the app, and with false only
    /// forgets the answer (design §6.0.3, "受ける窓", "聞く順", and "終わる時").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A session window on the UI thread whose app refuses.
    ///
    /// Steps:
    /// - Read its parent and visibility. Send <c>WM_QUERYENDSESSION</c> with <c>ENDSESSION_LOGOFF</c> twice; send
    ///   <c>WM_ENDSESSION</c> with false; let the app agree, and send the query again; send <c>WM_ENDSESSION</c> with true.
    ///
    /// Expected:
    /// - The window has no parent and is not visible.
    /// - The answers are 0, 0, and 1; the app was asked twice, and ended once.
    /// </remarks>
    [Fact]
    public void QueryAndEnd_AskTheAppOncePerQuery() =>
        ui.Invoke(() =>
        {
            var app = new FakeSessionEnd { Agrees = false };
            using var window = new Win32SessionWindow(() => app);

            Assert.Equal(HWND.NULL, GetParent(window.Hwnd));
            Assert.Equal(BOOL.FALSE, IsWindowVisible(window.Hwnd));
            nint first = SendMessageW(window.Hwnd, WM.WM_QUERYENDSESSION, 0, unchecked((nint)ENDSESSION_LOGOFF));
            nint second = SendMessageW(window.Hwnd, WM.WM_QUERYENDSESSION, 0, unchecked((nint)ENDSESSION_LOGOFF));
            int endsAfterRefusal = SendEnd(window, ending: false, app);
            app.Agrees = true;
            nint third = SendMessageW(window.Hwnd, WM.WM_QUERYENDSESSION, 0, 0);
            int endsAtTheEnd = SendEnd(window, ending: true, app);

            Assert.Equal(0, first);
            Assert.Equal(0, second);
            Assert.Equal(1, third);
            Assert.Equal(2, app.Queries);
            Assert.Equal(0, endsAfterRefusal);
            Assert.Equal(1, endsAtTheEnd);
        });

    /// <summary>
    /// A forced end (<c>ENDSESSION_CRITICAL</c>) asks no window and lets the session end, and an app with no answer lets it end too
    /// (design §6.0.3, "lParam の印").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A session window on the UI thread whose app refuses; another whose app gives none.
    ///
    /// Steps:
    /// - Send <c>WM_QUERYENDSESSION</c> with <c>ENDSESSION_CRITICAL</c> to the first; the plain query to the second.
    ///
    /// Expected:
    /// - Both answer 1, and the first app was not asked.
    /// </remarks>
    [Fact]
    public void ForcedEnd_AndNoApp_LetTheSessionEnd() =>
        ui.Invoke(() =>
        {
            var app = new FakeSessionEnd { Agrees = false };
            nint forced;
            using (var window = new Win32SessionWindow(() => app))
            {
                forced = SendMessageW(window.Hwnd, WM.WM_QUERYENDSESSION, 0, unchecked((nint)ENDSESSION_CRITICAL));
            }

            using var none = new Win32SessionWindow(() => null);
            nint withoutApp = SendMessageW(none.Hwnd, WM.WM_QUERYENDSESSION, 0, 0);

            Assert.Equal(1, forced);
            Assert.Equal(1, withoutApp);
            Assert.Equal(0, app.Queries);
        });

    /// <summary>
    /// The text the app gives when it refuses is taken by Windows on the window's thread, and removed at <c>WM_ENDSESSION</c>
    /// (design §6.0.3, "止める理由").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A session window on the UI thread whose app refuses with a text and no window of its own.
    ///
    /// Steps:
    /// - Send <c>WM_QUERYENDSESSION</c>; read the reason with <c>ShutdownBlockReasonQuery</c>. Send <c>WM_ENDSESSION</c> with
    ///   false; read the reason again.
    ///
    /// Expected:
    /// - After the query the reason is the text given; after <c>WM_ENDSESSION</c> there is none.
    /// </remarks>
    [Fact]
    public void Reason_IsShownWhileRefusing_AndRemovedAtTheEnd() =>
        ui.Invoke(() =>
        {
            var app = new FakeSessionEnd { Agrees = false, Reason = "Saving the document" };
            using var window = new Win32SessionWindow(() => app);

            _ = SendMessageW(window.Hwnd, WM.WM_QUERYENDSESSION, 0, 0);
            string? during = Reason(window.Hwnd);
            _ = SendMessageW(window.Hwnd, WM.WM_ENDSESSION, 0, 0);
            string? after = Reason(window.Hwnd);

            Assert.Equal("Saving the document", during);
            Assert.Null(after);
        });

    private static int SendEnd(Win32SessionWindow window, bool ending, FakeSessionEnd app)
    {
        int before = app.Ends;
        _ = SendMessageW(window.Hwnd, WM.WM_ENDSESSION, ending ? 1u : 0u, 0);
        return app.Ends - before;
    }

    private static unsafe string? Reason(HWND hwnd)
    {
        uint length = 0;
        if (ShutdownBlockReasonQuery(hwnd, null, &length) == BOOL.FALSE || length == 0)
        {
            return null;
        }

        char* text = stackalloc char[(int)length];
        return ShutdownBlockReasonQuery(hwnd, text, &length) == BOOL.FALSE ? null : new string(text);
    }

    // An app that answers as told and counts what it was asked.
    private sealed class FakeSessionEnd : ISessionEnd
    {
        public bool Agrees { get; set; }

        public string? Reason { get; init; }

        public int Queries { get; private set; }

        public int Ends { get; private set; }

        public bool Query(out IPlatformWindow? blocker, out string? reason)
        {
            Queries++;
            blocker = null;
            reason = Agrees ? null : Reason;
            return Agrees;
        }

        public void End() => Ends++;
    }
}
