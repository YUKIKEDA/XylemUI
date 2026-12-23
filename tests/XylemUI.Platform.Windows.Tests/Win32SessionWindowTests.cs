using TerraFX.Interop.Windows;
using static TerraFX.Interop.Windows.Windows;

namespace XylemUI.Platform.Windows.Tests;

// The host's hidden top-level window (row D6, design §6.0.3, "OS の終了"): what it answers to WM_QUERYENDSESSION and what it does
// on WM_ENDSESSION. Each test sends the messages to its own window alone, never as a broadcast.
[Collection(UiThreadGroup.Name)]
public sealed class Win32SessionWindowTests(UiThreadFixture ui)
{
    /// <summary>
    /// The window is a top-level window that is never shown; it answers <c>WM_QUERYENDSESSION</c> with what its handler returns,
    /// passing the message's <c>lParam</c>, and passes <c>WM_ENDSESSION</c>'s <c>wParam</c> to its other handler (design §6.0.3,
    /// "受ける窓" and "終わる時").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A session window on the UI thread.
    ///
    /// Steps:
    /// - Read its parent and visibility. Send <c>WM_QUERYENDSESSION</c> with no handler; set a handler that records the
    ///   <c>lParam</c> and returns false, and send it with <c>ENDSESSION_LOGOFF</c>; then set one that returns true. Send
    ///   <c>WM_ENDSESSION</c> with true and with false.
    ///
    /// Expected:
    /// - The window has no parent and is not visible.
    /// - The answers are 1, 0, and 1; the handler saw <c>ENDSESSION_LOGOFF</c>.
    /// - The end handler saw true, then false.
    /// </remarks>
    [Fact]
    public void QueryAndEnd_GoToTheHandlers() =>
        ui.Invoke(() =>
        {
            using var window = new Win32SessionWindow();
            uint seen = 0;
            var ended = new List<bool>();

            Assert.Equal(HWND.NULL, GetParent(window.Hwnd));
            Assert.Equal(BOOL.FALSE, IsWindowVisible(window.Hwnd));
            nint withoutHandler = SendMessageW(window.Hwnd, WM.WM_QUERYENDSESSION, 0, 0);
            window.QueryEndSession = endSession =>
            {
                seen = endSession;
                return false;
            };
            nint refused = SendMessageW(window.Hwnd, WM.WM_QUERYENDSESSION, 0, unchecked((nint)ENDSESSION_LOGOFF));
            window.QueryEndSession = _ => true;
            nint allowed = SendMessageW(window.Hwnd, WM.WM_QUERYENDSESSION, 0, 0);
            window.EndSession = ended.Add;
            _ = SendMessageW(window.Hwnd, WM.WM_ENDSESSION, 1, 0);
            _ = SendMessageW(window.Hwnd, WM.WM_ENDSESSION, 0, 0);

            Assert.Equal(1, withoutHandler);
            Assert.Equal(0, refused);
            Assert.Equal(1, allowed);
            Assert.Equal(ENDSESSION_LOGOFF, seen);
            Assert.Equal([true, false], ended);
        });

    /// <summary>
    /// A reason given while the session is asked to end is taken by Windows on the window's thread, and removed at the next query
    /// and at <c>WM_ENDSESSION</c> (design §6.0.3, "止める理由").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A session window on the UI thread whose query handler gives a reason and refuses.
    ///
    /// Steps:
    /// - Send <c>WM_QUERYENDSESSION</c>; read the reason with <c>ShutdownBlockReasonQuery</c>. Send <c>WM_ENDSESSION</c> with
    ///   false; read the reason again.
    ///
    /// Expected:
    /// - After the query the reason is the text given; after <c>WM_ENDSESSION</c> there is none.
    /// </remarks>
    [Fact]
    public unsafe void Reason_IsShownWhileRefusing_AndRemovedAtTheEnd() =>
        ui.Invoke(() =>
        {
            using var window = new Win32SessionWindow();
            window.QueryEndSession = _ => !window.BlockShutdown("Saving the document");

            _ = SendMessageW(window.Hwnd, WM.WM_QUERYENDSESSION, 0, 0);
            string? during = Reason(window.Hwnd);
            _ = SendMessageW(window.Hwnd, WM.WM_ENDSESSION, 0, 0);
            string? after = Reason(window.Hwnd);

            Assert.Equal("Saving the document", during);
            Assert.Null(after);
        });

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
}
