namespace XylemUI.ScreenReader.Tests;

/// <summary>
/// When <see cref="StepWatch"/> lets the next key go, fed entries in NVDA's format at times given here: no NVDA, no window, and no
/// clock run (Issue #1585).
/// </summary>
public sealed class StepWatchTests
{
    private const string Input = """
        IO - inputCore.InputManager.executeGesture (15:05:29.418) - winInputHook (6644):
        Input: kb(laptop):rightArrow

        """;

    private const string Called = """
        DEBUG - UIAHandler.UIAHandler.IUIAutomationFocusChangedEventHandler_HandleFocusChangedEvent (15:05:29.422) - Dummy-7 (9508):
        handleFocusChangedEvent called with element Paste button with automationID [None], className [None] and frameworkID XylemUI
        DEBUG - UIAHandler.UIAHandler.IUIAutomationFocusChangedEventHandler_HandleFocusChangedEvent (15:05:29.430) - Dummy-7 (9508):
        Created object <NVDAObjects.UIA.UIA object at 0x01> for element Paste button with automationID [None], className [None] and frameworkID XylemUI

        """;

    private const string Queued = """
        DEBUG - UIAHandler.UIAHandler.IUIAutomationFocusChangedEventHandler_HandleFocusChangedEvent (15:05:29.431) - Dummy-7 (9508):
        handleFocusChangedEvent: Queuing NVDA gainFocus event for obj <NVDAObjects.UIA.UIA object at 0x01>

        """;

    private const string Spoken = """
        IO - speech.speech.speak (15:05:29.440) - MainThread (488):
        Speaking [LangChangeCommand ('en'), 'Paste', 'button', CancellableSpeech (still valid)]

        """;

    private const string Navigated = """
        IO - inputCore.InputManager.executeGesture (15:04:45.505) - winInputHook (6644):
        Input: kb(laptop):NVDA+shift+rightArrow

        """;

    private const string Document = """
        IO - speech.speech.speak (15:04:46.175) - MainThread (488):
        Speaking [LangChangeCommand ('en'), 'document', CancellableSpeech (still valid)]

        """;

    private const string Ignored = """
        DEBUG - UIAHandler.UIAHandler.IUIAutomationFocusChangedEventHandler_HandleFocusChangedEvent (15:05:30.755) - Dummy-7 (9508):
        HandleFocusChangedEvent: NVDAObject chose to ignore event

        """;

    /// <summary>
    /// A focus that NVDA speaks ends the step <see cref="StepWatch.Quiet"/> after the speech, not at a fixed time after the key.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A step started at 0 ms.
    ///
    /// Steps:
    /// - Feed the key's input at 5 ms, the focus event and NVDA's object at 10 ms, the queuing of gainFocus at 12 ms, and the speech
    ///   at 20 ms; ask whether the step is done at 19 ms, 219 ms, and 220 ms.
    ///
    /// Expected:
    /// - Not done at 19 ms (the speech has not come) nor at 219 ms; done at 220 ms, the speech's 20 ms and the 200 ms of quiet.
    /// </remarks>
    [Fact]
    public void IsDone_AFocusSpoken_EndsTheQuietTimeAfterTheSpeech()
    {
        var watch = new StepWatch();
        watch.Start(Ms(0));
        watch.Feed(Text(Input), Ms(5));
        watch.Feed(Text(Called), Ms(10));
        watch.Feed(Text(Queued), Ms(12));

        Assert.False(watch.IsDone(Ms(19)));
        watch.Feed(Text(Spoken), Ms(20));
        Assert.False(watch.IsDone(Ms(219)));
        Assert.True(watch.IsDone(Ms(220)));
    }

    /// <summary>
    /// While NVDA's check of a focus waits for the sample's answer, the step goes on waiting past the quiet time: the shape of Issue
    /// #1585, where the next key went 0.6 s after the last and NVDA dropped the focus event.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A step started at 0 ms.
    ///
    /// Steps:
    /// - Feed the key's input at 4 ms and the focus event and NVDA's object at 12 ms; ask at 1,000 ms. Feed "chose to ignore event"
    ///   at 1,337 ms; ask at 1,536 ms and 1,537 ms.
    ///
    /// Expected:
    /// - Not done at 1,000 ms, and not over its limit; what it waits for is "the end of a focus event NVDA took".
    /// - Not done at 1,536 ms; done at 1,537 ms, 200 ms after the drop.
    /// </remarks>
    [Fact]
    public void IsDone_AFocusCheckWithoutAnswer_WaitsForTheAnswer()
    {
        var watch = new StepWatch();
        watch.Start(Ms(0));
        watch.Feed(Text(Input), Ms(4));
        watch.Feed(Text(Called), Ms(12));

        Assert.False(watch.IsDone(Ms(1_000)));
        Assert.False(watch.IsOver(Ms(1_000)));
        Assert.Equal("the end of a focus event NVDA took", watch.Waiting);
        watch.Feed(Text(Ignored), Ms(1_337));
        Assert.False(watch.IsDone(Ms(1_536)));
        Assert.True(watch.IsDone(Ms(1_537)));
    }

    /// <summary>
    /// A step that is silent on purpose, whose key NVDA logs and after which nothing comes, ends <see cref="StepWatch.Quiet"/> after
    /// the key's input, long before <see cref="StepWatch.Limit"/>.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A step started at 0 ms.
    ///
    /// Steps:
    /// - Feed the key's input at 3 ms; ask at 202 ms and 203 ms.
    ///
    /// Expected:
    /// - Not done at 202 ms; done at 203 ms.
    /// </remarks>
    [Fact]
    public void IsDone_ASilentStep_EndsTheQuietTimeAfterTheInput()
    {
        var watch = new StepWatch();
        watch.Start(Ms(0));
        watch.Feed(Text(Input), Ms(3));

        Assert.False(watch.IsDone(Ms(202)));
        Assert.True(watch.IsDone(Ms(203)));
    }

    /// <summary>
    /// A key of NVDA's own, which moves no focus, keeps the step from ending until NVDA has spoken: the shape of Issue #2318, where
    /// NVDA spoke nothing for 0.67 s after an object navigation key and the two next keys went before its speech.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A step started at 0 ms.
    ///
    /// Steps:
    /// - Feed the input of nvda+shift+right at 1 ms; ask at 201 ms and 670 ms. Feed its speech at 670 ms; ask at 869 ms and 870 ms.
    ///
    /// Expected:
    /// - Not done at 201 ms, the quiet time after the input, nor at 670 ms; not done at 869 ms; done at 870 ms, the speech's 670 ms
    ///   and the 200 ms of quiet.
    /// </remarks>
    [Fact]
    public void IsDone_AKeyOfNvdaSpokenLate_WaitsForTheSpeech()
    {
        var watch = new StepWatch();
        watch.Start(Ms(0));
        watch.Feed(Text(Navigated), Ms(1));

        Assert.False(watch.IsDone(Ms(201)));
        Assert.False(watch.IsDone(Ms(670)));
        watch.Feed(Text(Document), Ms(670));
        Assert.False(watch.IsDone(Ms(869)));
        Assert.True(watch.IsDone(Ms(870)));
    }

    /// <summary>
    /// A key of NVDA's own that NVDA does not speak ends the step at its limit, which says what it waited for.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A step started at 0 ms.
    ///
    /// Steps:
    /// - Feed the input of nvda+shift+right at 1 ms; ask at 14,999 ms and 15,000 ms.
    ///
    /// Expected:
    /// - Not done at either; over its limit at 15,000 ms and not at 14,999 ms; it waits for "the speech of NVDA's command".
    /// </remarks>
    [Fact]
    public void IsOver_AKeyOfNvdaNotSpoken_ReachesTheLimitAndSaysWhatItWaitedFor()
    {
        var watch = new StepWatch();
        watch.Start(Ms(0));
        watch.Feed(Text(Navigated), Ms(1));

        Assert.False(watch.IsDone(Ms(15_000)));
        Assert.False(watch.IsOver(Ms(14_999)));
        Assert.True(watch.IsOver(Ms(15_000)));
        Assert.Equal("the speech of NVDA's command", watch.Waiting);
    }

    /// <summary>
    /// A key that NVDA does not log keeps the step from ending until its limit, which says what it waited for (the shape of run
    /// 51062747341, where NVDA's keyboard hook took no key for 5 s).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A step started at 0 ms.
    ///
    /// Steps:
    /// - Feed nothing; ask at 14,999 ms and 15,000 ms.
    ///
    /// Expected:
    /// - Not done at either; over its limit at 15,000 ms and not at 14,999 ms; it waits for "NVDA's input of the key".
    /// </remarks>
    [Fact]
    public void IsOver_NoInput_ReachesTheLimitAndSaysWhatItWaitedFor()
    {
        var watch = new StepWatch();
        watch.Start(Ms(0));

        Assert.False(watch.IsDone(Ms(14_999)));
        Assert.False(watch.IsOver(Ms(14_999)));
        Assert.False(watch.IsDone(Ms(15_000)));
        Assert.True(watch.IsOver(Ms(15_000)));
        Assert.Equal("NVDA's input of the key", watch.Waiting);
    }

    /// <summary>
    /// The wait at the start ends <see cref="StepWatch.Quiet"/> after NVDA spoke the sample's window, not after another window's speech
    /// or a key (Issue #2022).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A watch that waits from 0 ms for the window "Paste".
    ///
    /// Steps:
    /// - Feed the speech of a window "Terminal" at 5 ms and a key's input at 10 ms; ask at 1,000 ms. Feed the speech that holds "Paste"
    ///   at 1,100 ms; ask at 1,299 ms and 1,300 ms. Start a step at 1,300 ms and ask at 1,600 ms.
    ///
    /// Expected:
    /// - Not done at 1,000 ms, when it waits for "NVDA's reading of the window", nor at 1,299 ms; done at 1,300 ms.
    /// - The step waits for its own key's input.
    /// </remarks>
    [Fact]
    public void StartWindow_TheWindowSpoken_EndsTheQuietTimeAfterIt()
    {
        var watch = new StepWatch();
        watch.StartWindow("Paste", Ms(0));
        watch.Feed(Text(Spoken).Replace("'Paste'", "'Terminal'", StringComparison.Ordinal), Ms(5));
        watch.Feed(Text(Input), Ms(10));

        Assert.False(watch.IsDone(Ms(1_000)));
        Assert.Equal("NVDA's reading of the window", watch.Waiting);
        watch.Feed(Text(Spoken), Ms(1_100));
        Assert.False(watch.IsDone(Ms(1_299)));
        Assert.True(watch.IsDone(Ms(1_300)));
        watch.Start(Ms(1_300));
        Assert.False(watch.IsDone(Ms(1_600)));
        Assert.Equal("NVDA's input of the key", watch.Waiting);
    }

    /// <summary>
    /// A line read before its end waits for the rest: NVDA's log can be read while it writes an entry.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A step started at 0 ms.
    ///
    /// Steps:
    /// - Feed the key's input cut in its body line at 5 ms ("Input: kb(lap"), and ask at 300 ms; feed the rest at 301 ms, and ask at
    ///   501 ms.
    ///
    /// Expected:
    /// - Not done at 300 ms, since the input is not whole; done at 501 ms.
    /// </remarks>
    [Fact]
    public void Feed_ALineCutInTwo_ReadsItWhole()
    {
        var watch = new StepWatch();
        watch.Start(Ms(0));
        string input = Text(Input);
        int cut = input.IndexOf("kb(lap", StringComparison.Ordinal) + "kb(lap".Length;
        watch.Feed(input[..cut], Ms(5));

        Assert.False(watch.IsDone(Ms(300)));
        watch.Feed(input[cut..], Ms(301));
        Assert.True(watch.IsDone(Ms(501)));
    }

    /// <summary>
    /// A step that waits for an utterance ends with it, however long after the key it comes, and not with another one.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A step started at 0 ms that waits for "Paste button".
    ///
    /// Steps:
    /// - Feed the key's input at 5 ms; the speech "document" at 250 ms; the speech "Paste button" at 800 ms. Ask whether the step is done
    ///   at 230 ms, 600 ms, 999 ms, and 1000 ms, and what it waits for at 600 ms.
    ///
    /// Expected:
    /// - Not done at 230 ms, although the log has been still for more than 200 ms, nor at 600 ms, where it waits for the speech "Paste
    ///   button"; not done at 999 ms, and done at 1000 ms, the speech's 800 ms and the 200 ms of quiet.
    /// </remarks>
    [Fact]
    public void IsDone_AnUtteranceAwaited_EndsTheQuietTimeAfterIt()
    {
        var watch = new StepWatch();
        watch.Start(Ms(0), awaited: ["Paste button"]);
        watch.Feed(Text(Input), Ms(5));
        Assert.False(watch.IsDone(Ms(230)));

        watch.Feed(Text(Document), Ms(250));
        Assert.False(watch.IsDone(Ms(600)));
        Assert.Equal("the speech \"Paste button\"", watch.Waiting);

        watch.Feed(Text(Spoken), Ms(800));
        Assert.False(watch.IsDone(Ms(999)));
        Assert.True(watch.IsDone(Ms(1000)));
    }

    private static TimeSpan Ms(int milliseconds) => TimeSpan.FromMilliseconds(milliseconds);

    private static string Text(string entries) => entries.ReplaceLineEndings("\n");
}
