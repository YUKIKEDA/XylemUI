using TerraFX.Interop.Windows;
using static TerraFX.Interop.Windows.Windows;

namespace XylemUI.Platform.Windows.Tests;

// The answer the host gives when the user's session ends (row D6, design §6.0.3, "OS の終了"), without a window: the app's answer,
// how long it stands, and the reason to keep the session open, on a test clock and through a record of the reasons Windows is given.
public sealed class Win32SessionAnswerTests
{
    private static readonly HWND Own = (HWND)(nint)0x10;

    /// <summary>
    /// An answer stands for the queries of the next 5 seconds, which ask the app nothing; a query 5 seconds after the first is another
    /// and asks the app again; <c>WM_ENDSESSION</c> forgets the answer at once (design §6.0.3, "覚えた答えの期限").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An answer on a test clock whose app refuses.
    ///
    /// Steps:
    /// - Query; advance 4,999 ms and query; let the app agree; advance 1 ms and query. Let the app refuse; query at once; end with
    ///   false; query.
    ///
    /// Expected:
    /// - The answers are false, false, true, true, and false.
    /// - The app was asked once by the query at 4,999 ms, twice by the query just after the agreement, and 3 times at the end.
    /// </remarks>
    [Fact]
    public void Answer_StandsFiveSeconds_AndEndSessionForgetsIt()
    {
        var time = new TestTime();
        var app = new FakeSessionEnd { Agrees = false };
        var answer = new Win32SessionAnswer(() => app, time, new Reasons());

        bool first = answer.Query(ENDSESSION_LOGOFF, Own);
        time.Advance(TimeSpan.FromMilliseconds(4999));
        bool within = answer.Query(ENDSESSION_LOGOFF, Own);
        int askedWithin = app.Queries;
        app.Agrees = true;
        time.Advance(TimeSpan.FromMilliseconds(1));
        bool after = answer.Query(ENDSESSION_LOGOFF, Own);
        app.Agrees = false;
        bool stillAgreed = answer.Query(ENDSESSION_LOGOFF, Own);
        int askedAfter = app.Queries;
        answer.End(ending: false);
        bool afterEnd = answer.Query(ENDSESSION_LOGOFF, Own);

        Assert.Equal((false, false, true, true, false), (first, within, after, stillAgreed, afterEnd));
        Assert.Equal((1, 2, 3), (askedWithin, askedAfter, app.Queries));
    }

    /// <summary>
    /// A refusal with a text gives Windows the reason with the session window when the app names no window of its own; the reason
    /// goes at the next query, at <c>WM_ENDSESSION</c>, and when its window is destroyed, and a reason Windows did not take is not
    /// removed; a refusal without a text and an agreement give none (design §6.0.3, "止める理由").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An answer on a test clock, with a record of the reasons Windows is given, whose app refuses with "Saving".
    ///
    /// Steps:
    /// - Query; advance 5 s and query; end with false. Query; tell that another window is destroyed and read the window of the
    ///   reason, then tell that the session window is destroyed. Let Windows refuse the reasons; advance 5 s, so that the next
    ///   query is a new one and not the one the app answered, query, and end with false. Let
    ///   Windows take them again; let the app refuse without a text and query; let it agree, advance 5 s, and query.
    ///
    /// Expected:
    /// - The reason's window after the other window's destruction is the session window, and there is none at the end.
    /// - The record is: create, destroy (at the next query), create, destroy (at the end), create, destroy (at the window's
    ///   destruction), and one create that Windows refused, with nothing after it.
    /// </remarks>
    [Fact]
    public void Reason_IsGivenWhileRefusing_AndRemovedAtTheNextQueryTheEndAndTheWindowsDestruction()
    {
        var time = new TestTime();
        var app = new FakeSessionEnd { Agrees = false, Reason = "Saving" };
        var reasons = new Reasons();
        var answer = new Win32SessionAnswer(() => app, time, reasons);

        _ = answer.Query(0, Own);
        time.Advance(Win32SessionAnswer.AnswerLifetime);
        _ = answer.Query(0, Own);
        answer.End(ending: false);
        _ = answer.Query(0, Own);
        answer.WindowDestroyed((HWND)(nint)0x20);
        HWND blockedBefore = answer.Blocked;
        answer.WindowDestroyed(Own);
        reasons.Takes = false;
        time.Advance(Win32SessionAnswer.AnswerLifetime);
        _ = answer.Query(0, Own);
        answer.End(ending: false);
        reasons.Takes = true;
        app.Reason = null;
        _ = answer.Query(0, Own);
        app.Agrees = true;
        time.Advance(Win32SessionAnswer.AnswerLifetime);
        _ = answer.Query(0, Own);

        Assert.Equal(Own, blockedBefore);
        Assert.Equal(HWND.NULL, answer.Blocked);
        Assert.Equal(
            ["create 16 Saving", "destroy 16", "create 16 Saving", "destroy 16", "create 16 Saving", "destroy 16", "refused 16 Saving"],
            reasons.Log
        );
    }

    /// <summary>
    /// A forced end (<c>ENDSESSION_CRITICAL</c>) asks no one and lets the session end, and removes a reason that stands; an app with
    /// no answer lets the session end too (design §6.0.3, "lParam の印").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An answer on a test clock whose app refuses with a text; another whose app gives none.
    ///
    /// Steps:
    /// - Query the first; advance 5 s and query it with <c>ENDSESSION_CRITICAL</c>. Query the second.
    ///
    /// Expected:
    /// - false, true, and true; the first app was asked once, and its reason was given and then removed.
    /// </remarks>
    [Fact]
    public void ForcedEnd_AndNoApp_LetTheSessionEnd()
    {
        var time = new TestTime();
        var app = new FakeSessionEnd { Agrees = false, Reason = "Saving" };
        var reasons = new Reasons();
        var answer = new Win32SessionAnswer(() => app, time, reasons);
        var none = new Win32SessionAnswer(() => null, time, new Reasons());

        bool refused = answer.Query(0, Own);
        time.Advance(Win32SessionAnswer.AnswerLifetime);
        bool forced = answer.Query(ENDSESSION_CRITICAL, Own);
        bool withoutApp = none.Query(0, Own);

        Assert.Equal((false, true, true), (refused, forced, withoutApp));
        Assert.Equal(1, app.Queries);
        Assert.Equal(["create 16 Saving", "destroy 16"], reasons.Log);
    }

    // A record of the reasons Windows is given, which takes them unless told not to.
    private sealed class Reasons : Win32SessionAnswer.IReasons
    {
        public bool Takes { get; set; } = true;

        public List<string> Log { get; } = [];

        public bool Create(HWND hwnd, string reason)
        {
            Log.Add($"{(Takes ? "create" : "refused")} {(nint)hwnd} {reason}");
            return Takes;
        }

        public void Destroy(HWND hwnd) => Log.Add($"destroy {(nint)hwnd}");
    }

    // An app that answers as told and counts what it was asked.
    private sealed class FakeSessionEnd : ISessionEnd
    {
        public bool Agrees { get; set; }

        public string? Reason { get; set; }

        public int Queries { get; private set; }

        public bool Query(out IPlatformWindow? blocker, out string? reason)
        {
            Queries++;
            blocker = null;
            reason = Agrees ? null : Reason;
            return Agrees;
        }

        public void End() { }
    }
}
