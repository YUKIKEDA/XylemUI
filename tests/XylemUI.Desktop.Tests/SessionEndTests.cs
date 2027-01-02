using XylemUI.Testing.XUnit;
using static XylemUI.Elements;

namespace XylemUI.Desktop.Tests;

// The end of the user's session (row D6, design §6.0.3, "OS の終了"), through HeadlessApp.EndSession, which asks the windows as the
// Windows host does at WM_QUERYENDSESSION and ends the app as it does at WM_ENDSESSION.
public sealed class SessionEndTests
{
    /// <summary>
    /// The end of the session asks every window in the order they opened with <see cref="WindowCloseReason.OSShutdown"/>, also after
    /// one cancelled; one that cancels keeps every window open, and the text of the first that cancelled with one is kept. When none
    /// cancels, the windows close in the reverse order without being asked again, and the app ends with 0.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An app of four windows that log what they are asked and that they closed, while a flag is set: the first writes a text
    ///   and does not cancel, the second cancels with no text, the third cancels with "Third", the fourth cancels with "Fourth", and
    ///   the second tries to quit inside its question.
    ///
    /// Steps:
    /// - End the session; clear the flag; end it again; end it once more.
    ///
    /// Expected:
    /// - The first returns false: the four were asked with <see cref="WindowCloseReason.OSShutdown"/> in the order they opened, all
    ///   are open, the reason is "Third", and the app runs on. The quit inside the question returned false.
    /// - The second returns true: asked once each, then closed in the reverse order; the reason is null and the exit code 0.
    /// - The third, after the app ended, returns true.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task EndSession_ClosesEveryWindow_OrNone()
    {
        var log = new List<string>();
        var nested = new List<bool>();
        bool cancel = true;
        await using HeadlessApp app = await HeadlessApp.StartAsync(Box);
        _ = app.OpenWindow(Box);
        _ = app.OpenWindow(Box);
        _ = app.OpenWindow(Box);
        WindowHandle[] windows = [.. XylemApp.Windows];
        string?[] texts = ["First", null, "Third", "Fourth"];
        for (int i = 0; i < windows.Length; i++)
        {
            int index = i;
            windows[i].Closing += (_, question) =>
            {
                log.Add($"{index} {question.Reason}");
                if (cancel)
                {
                    question.ShutdownBlockReason = texts[index];
                    question.Cancel = index > 0;
                }

                if (index == 1)
                {
                    nested.Add(XylemApp.Quit(9));
                }
            };
            windows[i].Closed += (_, _) => log.Add($"{index} closed");
        }

        bool first = app.EndSession();
        string[] asked = [.. log];
        bool allOpen = windows.All(window => window.IsOpen);
        string? reason = app.ShutdownBlockReason;
        int? codeAfterFirst = app.ExitCode;
        log.Clear();
        cancel = false;
        bool second = app.EndSession();
        bool third = app.EndSession();

        string[] questions = ["0 OSShutdown", "1 OSShutdown", "2 OSShutdown", "3 OSShutdown"];
        Assert.False(first);
        Assert.Equal(questions, asked);
        Assert.True(allOpen);
        Assert.Equal("Third", reason);
        Assert.Null(codeAfterFirst);
        Assert.Equal([false, false], nested);
        Assert.True(second);
        Assert.Equal([.. questions, "3 closed", "2 closed", "1 closed", "0 closed"], log);
        Assert.Null(app.ShutdownBlockReason);
        Assert.Equal(0, app.ExitCode);
        Assert.True(third);
    }

    /// <summary>
    /// An app with no window open lets the session end, and ends with 0 (design §6.0.3, "窓が無い時").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An app with <see cref="QuitMode.Explicit"/> whose one window closed.
    ///
    /// Steps:
    /// - End the session.
    ///
    /// Expected:
    /// - It returns true, the reason is null, and the exit code is 0.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task EndSession_WithNoWindow_EndsTheApp()
    {
        await using HeadlessApp app = await HeadlessApp.StartAsync(Box, new HeadlessOptions { QuitMode = QuitMode.Explicit });
        app.Windows[0].Close();
        int? beforeEnd = app.ExitCode;

        bool ended = app.EndSession();

        Assert.Null(beforeEnd);
        Assert.True(ended);
        Assert.Null(app.ShutdownBlockReason);
        Assert.Equal(0, app.ExitCode);
    }

    /// <summary>
    /// The windows a window owns are asked before it, with the same reason, and one that cancels keeps the session open with its own
    /// text; its owner is not asked then (design §6.0.1, "聞く順", and §6.0.3, "OS の終了").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A headless app whose window has a Window element, open. Both record their questions; the owned window cancels with a text.
    ///
    /// Steps:
    /// - End the session; let the owned window agree, and end it again.
    ///
    /// Expected:
    /// - The first end asks the owned window alone with OSShutdown, closes none, and keeps its text.
    /// - The second asks the owned window and then its owner, and the app ends with the exit code 0.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task EndSession_AsksTheOwnedWindowsFirst()
    {
        var log = new List<string>();
        bool cancel = true;
        var options = new OwnedWindowOptions
        {
            Closing = question =>
            {
                log.Add($"owned {question.Reason}");
                question.Cancel = cancel;
                question.ShutdownBlockReason = "Owned";
            },
        };
        await using HeadlessApp app = await HeadlessApp.StartAsync(() => Window(Signal.Create(true), Box, options));
        _ = app.PumpAndSettle();
        app.Windows[0].Handle!.Closing += (_, question) => log.Add($"owner {question.Reason}");

        bool first = app.EndSession();
        string[] asked = [.. log];
        int open = app.Windows.Count;
        string? reason = app.ShutdownBlockReason;
        log.Clear();
        cancel = false;
        bool second = app.EndSession();

        Assert.False(first);
        Assert.Equal(["owned OSShutdown"], asked);
        Assert.Equal(2, open);
        Assert.Equal("Owned", reason);
        Assert.True(second);
        Assert.Equal(["owned OSShutdown", "owner OSShutdown"], log);
        Assert.Equal(0, app.ExitCode);
    }
}
