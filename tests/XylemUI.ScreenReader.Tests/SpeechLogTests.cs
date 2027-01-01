using Xunit.Sdk;

namespace XylemUI.ScreenReader.Tests;

/// <summary>
/// How <see cref="SpeechLog"/> reads NVDA's watchdog entries, the keys it logged, and its checks of the focus, from a log written here in NVDA's format: no NVDA and no window run.
/// </summary>
public sealed class SpeechLogTests
{
    private const int Sample = 10;
    private const int Reader = 20;

    // A run of three steps, with a mark each second from 10:00:00 and the end at 10:00:06. NVDA logs the keys of steps 1 and 2. In
    // step 1 another process's event comes first, then the core stands still from 10:00:01.200 for 1.5 s (a recovery); in step 3 it stands still for 0.62 s, which the
    // watchdog waits out without a recovery.
    private const string Log = """
        IO - speech.speech.speak (10:00:00.500) - MainThread (1):
        Speaking [LangChangeCommand ('en'), 'Sample', 'window', CancellableSpeech (still valid)]
        IO - inputCore.InputManager.executeGesture (10:00:01.010) - winInputHook (2):
        Input: kb(laptop):tab
        DEBUG - IAccessibleHandler.winEventToNVDAEvent (10:00:01.100) - MainThread (1):
        Creating NVDA event from winEvent: EVENT_OBJECT_FOCUS, window 1 (Other), objectID 1, childID 0, process 99 (other), use cache False
        IO - speech.speech.speak (10:00:01.150) - MainThread (1):
        Speaking [LangChangeCommand ('en'), 'Other window', CancellableSpeech (still valid)]
        DEBUG - watchdog._waitUntilNormalCoreAliveTimeout (10:00:01.700) - watchdog (3):
        Potential freeze, waiting up to 10 seconds.
        IO - inputCore.InputManager.executeGesture (10:00:02.010) - winInputHook (2):
        Input: kb(laptop):tab
        INFO - watchdog.waitForFreezeRecovery (10:00:02.300) - watchdog (3):
        Starting freeze recovery after 1.1 seconds.
        DEBUGWARNING - watchdog.waitForFreezeRecovery (10:00:02.300) - watchdog (3):
        Listing stacks for Python threads:
        Python stack for thread 1 (MainThread):
          File "core.pyc", line 10, in main
        INFO - watchdog.waitForFreezeRecovery (10:00:02.700) - watchdog (3):
        Recovered from freeze after 1.5 seconds.
        DEBUG - watchdog._waitUntilNormalCoreAliveTimeout (10:00:03.800) - watchdog (3):
        Recovered from potential freeze after 0.62 seconds.
        """;

    private static readonly DateTime Day = new(2026, 12, 20, 0, 0, 0, DateTimeKind.Local);

    /// <summary>
    /// The kept log has the watchdog's entries after another process's event, and the stall goes to the step it began in.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A log in NVDA's format with another process's event and its speech in step 1, then the watchdog's entries of a stall that
    ///   began in step 1 and lasted 1.5 s, logged in step 2, and of a 0.62-s stall in step 3.
    ///
    /// Steps:
    /// - Read the log, and fail it to write the kept log and the transcript.
    ///
    /// Expected:
    /// - Step 1 stood still 1.5 s, step 2 none, step 3 0.62 s; the transcript marks step 1 "NVDA froze 1.5 s" and step 3 "NVDA froze
    ///   0.6 s", and step 2 not.
    /// - The kept log has each watchdog entry, the stacks' lines too, and not the other window's speech.
    /// </remarks>
    [Fact]
    public void Read_WatchdogEntries_KeepsThemAndMarksTheStepTheStallBeganIn()
    {
        string folder = Path.Combine(Path.GetTempPath(), "xylem-speechlog-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            string log = Path.Combine(folder, "nvda.log");
            string kept = Path.Combine(folder, "kept.log");
            File.WriteAllText(log, Log.ReplaceLineEndings("\n") + "\n");
            List<(DateTime Time, int Step)> marks =
            [
                (Day.AddHours(10), 0),
                (Day.AddHours(10).AddSeconds(1), 1),
                (Day.AddHours(10).AddSeconds(2), 2),
                (Day.AddHours(10).AddSeconds(3), 3),
                (Day.AddHours(10).AddSeconds(6), -1),
            ];

            SpeechLog speech = SpeechLog.Read("Sample", "en", ["tab", "tab", "wait:600"], log, kept, marks, Sample, Reader);

            Assert.Equal(1.5, speech.FrozeFrom(1), 3);
            Assert.Equal(0, speech.FrozeFrom(2));
            Assert.Equal(0.62, speech.FrozeFrom(3), 3);
            FailException failure = Assert.Throws<FailException>(() => speech.Fail("Checked."));
            Assert.Contains("[1 tab] (NVDA froze 1.5 s) (1 of other windows)\n", failure.Message, StringComparison.Ordinal);
            Assert.Contains("[2 tab]\n", failure.Message, StringComparison.Ordinal);
            Assert.Contains("[3 wait:600] (NVDA froze 0.6 s)\n", failure.Message, StringComparison.Ordinal);

            string written = File.ReadAllText(kept);
            Assert.Contains("Potential freeze, waiting up to 10 seconds.", written, StringComparison.Ordinal);
            Assert.Contains("Starting freeze recovery after 1.1 seconds.", written, StringComparison.Ordinal);
            Assert.Contains("  File \"core.pyc\", line 10, in main", written, StringComparison.Ordinal);
            Assert.Contains("Recovered from freeze after 1.5 seconds.", written, StringComparison.Ordinal);
            Assert.Contains("Recovered from potential freeze after 0.62 seconds.", written, StringComparison.Ordinal);
            Assert.DoesNotContain("Other window", written, StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    /// <summary>
    /// An announcement passes when it was spoken once and NVDA did not stop its speech after it, and fails when it was stopped,
    /// spoken twice, spoken inside another utterance, or not spoken.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A log in NVDA's format of one step for each case: NVDA stops its speech for the key, then speaks "Select date" and "Month
    ///   list" and, by the case, stops, speaks the name again alone, or in "Select date grouping"; or speaks "Month list" alone. The
    ///   next step's key stops the speech.
    ///
    /// Steps:
    /// - Read the log and check the step for "Select date".
    ///
    /// Expected:
    /// - Only the first passes; the others fail with their reason.
    /// </remarks>
    /// <param name="after">What NVDA logs after the first utterance: nothing, a stop, or speech.</param>
    /// <param name="said">Whether the first utterance is the name.</param>
    /// <param name="failure">What the failure says, or none.</param>
    [Theory]
    [InlineData("", true, null)]
    [InlineData("SpeechManager- Cancel", true, "NVDA stopped its speech after \"Select date\"")]
    [InlineData("Speaking ['Select date']", true, "in 2 utterances")]
    [InlineData("Speaking ['Select date', 'grouping']", true, "in 2 utterances")]
    [InlineData("", false, "in 0 utterances")]
    public void AssertSaidOnceAndNotCutOff_FailsForAStoppedARepeatedAndAMissingName(string after, bool said, string? failure)
    {
        string folder = Path.Combine(Path.GetTempPath(), "xylem-speechlog-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            string text = $"""
                DEBUG - speech.manager.SpeechManager.cancel (10:00:01.010) - MainThread (1):
                SpeechManager- Cancel
                IO - speech.speech.speak (10:00:01.100) - MainThread (1):
                Speaking ['{(said ? "Select date" : "Month list")}']
                DEBUG - speech.manager.SpeechManager.cancel (10:00:01.200) - MainThread (1):
                {after}
                IO - speech.speech.speak (10:00:01.300) - MainThread (1):
                Speaking ['Month', 'list']
                DEBUG - speech.manager.SpeechManager.cancel (10:00:03.010) - MainThread (1):
                SpeechManager- Cancel
                """;
            string log = Path.Combine(folder, "nvda.log");
            File.WriteAllText(log, text.ReplaceLineEndings("\n") + "\n");
            List<(DateTime Time, int Step)> marks =
            [
                (Day.AddHours(10), 0),
                (Day.AddHours(10).AddSeconds(1), 1),
                (Day.AddHours(10).AddSeconds(2), 2),
                (Day.AddHours(10).AddSeconds(3), 3),
                (Day.AddHours(10).AddSeconds(6), -1),
            ];

            SpeechLog speech = SpeechLog.Read(
                "Sample",
                "en",
                ["enter", "wait:400", "down"],
                log,
                Path.Combine(folder, "kept.log"),
                marks,
                Sample,
                Reader
            );
            void Check() => speech.AssertSaidOnceAndNotCutOff(1, 2, "日付の選択", "Select date");

            if (failure is null)
            {
                Check();
            }
            else
            {
                Assert.Contains(failure, Assert.Throws<FailException>(Check).Message, StringComparison.Ordinal);
            }
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    /// <summary>
    /// A character the review cursor spells is kept as the word NVDA's symbol table gave it, so a no-break space that the table did
    /// not read as a space would differ from a space; the names of two texts that differ only in a space at their end would not.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A log in NVDA's format of four steps: a spelled space ("space", as NVDA logs it after characterProcessing), a spelled
    ///   no-break space left as the character (as NVDA would log it with no entry for it), and the names ", " and ",\xa0" of two
    ///   text objects, each as Python writes the string.
    ///
    /// Steps:
    /// - Read the log.
    ///
    /// Expected:
    /// - Step 1 is "space" and step 2 nothing, so the two differ; steps 3 and 4 are both ",", since each string is trimmed.
    /// </remarks>
    [Fact]
    public void Read_SpelledCharacters_KeepsTheWordsNotTheCharacters()
    {
        const string Spelled = """
            IO - speech.speech.speak (10:00:01.100) - MainThread (1):
            Speaking [CharacterModeCommand(True), 'space', EndUtteranceCommand()]
            IO - speech.speech.speak (10:00:02.100) - MainThread (1):
            Speaking [CharacterModeCommand(True), '\xa0', EndUtteranceCommand()]
            IO - speech.speech.speak (10:00:03.100) - MainThread (1):
            Speaking [', ']
            IO - speech.speech.speak (10:00:04.100) - MainThread (1):
            Speaking [',\xa0']
            """;
        string folder = Path.Combine(Path.GetTempPath(), "xylem-speechlog-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            string log = Path.Combine(folder, "nvda.log");
            File.WriteAllText(log, Spelled.ReplaceLineEndings("\n") + "\n");
            List<(DateTime Time, int Step)> marks =
            [
                (Day.AddHours(10), 0),
                (Day.AddHours(10).AddSeconds(1), 1),
                (Day.AddHours(10).AddSeconds(2), 2),
                (Day.AddHours(10).AddSeconds(3), 3),
                (Day.AddHours(10).AddSeconds(4), 4),
                (Day.AddHours(10).AddSeconds(5), -1),
            ];

            SpeechLog speech = SpeechLog.Read(
                "Sample",
                "en",
                ["nvda+period", "nvda+period", "nvda+shift+left", "nvda+shift+left"],
                log,
                Path.Combine(folder, "kept.log"),
                marks,
                Sample,
                Reader
            );

            Assert.Equal(["space"], speech[1]);
            Assert.Empty(speech[2]);
            Assert.False(speech[2].SequenceEqual(speech[1]));
            Assert.Equal([","], speech[3]);
            Assert.Equal([","], speech[4]);
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    /// <summary>
    /// A step whose key NVDA did not log as its input is marked in the transcript; a step whose key it logged, and a wait, are not.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A log in NVDA's format of three steps, Tab, Space, and a wait, with a mark each second from 10:00:00 and the end at
    ///   10:00:05: NVDA logs the Tab as its input and speaks its focus, and logs nothing of the Space, as NVDA's hook missed the key
    ///   in run 51062747341.
    ///
    /// Steps:
    /// - Read the log, and fail it to write the transcript.
    ///
    /// Expected:
    /// - NVDA received the Tab and not the Space; the transcript marks the Space "NVDA did not receive the key", and not the Tab or
    ///   the wait.
    /// </remarks>
    [Fact]
    public void Read_AKeyNvdaDidNotLog_IsMarkedInTheTranscript()
    {
        const string missed = """
            IO - inputCore.InputManager.executeGesture (10:00:01.010) - winInputHook (2):
            Input: kb(laptop):tab
            IO - speech.speech.speak (10:00:01.050) - MainThread (1):
            Speaking [LangChangeCommand ('en'), 'Privacy', 'button', 'collapsed', CancellableSpeech (still valid)]
            """;
        string folder = Path.Combine(Path.GetTempPath(), "xylem-speechlog-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            string log = Path.Combine(folder, "nvda.log");
            string kept = Path.Combine(folder, "kept.log");
            File.WriteAllText(log, missed.ReplaceLineEndings("\n") + "\n");
            List<(DateTime Time, int Step)> marks =
            [
                (Day.AddHours(10), 0),
                (Day.AddHours(10).AddSeconds(1), 1),
                (Day.AddHours(10).AddSeconds(2), 2),
                (Day.AddHours(10).AddSeconds(3), 3),
                (Day.AddHours(10).AddSeconds(5), -1),
            ];

            SpeechLog speech = SpeechLog.Read("Sample", "en", ["tab", "space", "wait:400"], log, kept, marks, Sample, Reader);

            Assert.Equal((true, false), (speech.Received(1), speech.Received(2)));
            FailException failure = Assert.Throws<FailException>(() => speech.Fail("Checked."));
            Assert.Contains("[1 tab]\n  Privacy button collapsed\n", failure.Message, StringComparison.Ordinal);
            Assert.Contains("[2 space] (NVDA did not receive the key)\n", failure.Message, StringComparison.Ordinal);
            Assert.Contains("[3 wait:400]\n", failure.Message, StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    /// <summary>
    /// A run that stops early marks no step after it as a key NVDA missed: a step whose mark turned to -1, and the steps never sent.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A log in NVDA's format in which NVDA logs the Tab of step 1 and speaks its focus; marks for the start, step 1 at 10:00:01,
    ///   and -1 at 10:00:02, as <c>NvdaRun.Drive</c> leaves them when another window took the foreground before step 2 had ended:
    ///   step 2's mark turned to -1, and step 3 was never sent.
    ///
    /// Steps:
    /// - Read the log for the steps Tab, Space, and Tab, and fail it to write the transcript.
    ///
    /// Expected:
    /// - NVDA received step 1's key; the transcript has steps 2 and 3 with no mark.
    /// </remarks>
    [Fact]
    public void Read_ARunThatStoppedEarly_MarksNoUnsentStep()
    {
        const string stopped = """
            IO - inputCore.InputManager.executeGesture (10:00:01.010) - winInputHook (2):
            Input: kb(laptop):tab
            IO - speech.speech.speak (10:00:01.050) - MainThread (1):
            Speaking [LangChangeCommand ('en'), 'Privacy', 'button', 'collapsed', CancellableSpeech (still valid)]
            """;
        string folder = Path.Combine(Path.GetTempPath(), "xylem-speechlog-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            string log = Path.Combine(folder, "nvda.log");
            string kept = Path.Combine(folder, "kept.log");
            File.WriteAllText(log, stopped.ReplaceLineEndings("\n") + "\n");
            List<(DateTime Time, int Step)> marks =
            [
                (Day.AddHours(10), 0),
                (Day.AddHours(10).AddSeconds(1), 1),
                (Day.AddHours(10).AddSeconds(2), -1),
            ];

            SpeechLog speech = SpeechLog.Read("Sample", "en", ["tab", "space", "tab"], log, kept, marks, Sample, Reader);

            Assert.True(speech.Received(1));
            FailException failure = Assert.Throws<FailException>(() => speech.Fail("Checked."));
            Assert.Contains("[1 tab]\n  Privacy button collapsed\n", failure.Message, StringComparison.Ordinal);
            Assert.Contains("[2 space]\n", failure.Message, StringComparison.Ordinal);
            Assert.Contains("[3 tab]\n", failure.Message, StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    /// <summary>
    /// A focus event of the sample that NVDA took and dropped stays a lost utterance, and its failure says why; a check of the focus
    /// slower than <see cref="SpeechLog.SlowCheckMs"/>, and a step that did not finish, are marked; the CI summary lists both
    /// (Issue #1585).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A log in NVDA's format of three right arrows, with a mark each second from 10:00:01 and the end at 10:00:06: NVDA checks
    ///   Copy's focus in 0 ms and speaks it; it checks Paste's from 10:00:02.020, the answer comes after the next key at 10:00:03.345,
    ///   and NVDA drops the event, as in run 51083101811; it checks Bold's in 150 ms and speaks it. Step 3 did not finish in time.
    ///
    /// Steps:
    /// - Read the log; assert each step's utterance; fail it to write the transcript; write the summary twice to a new file.
    ///
    /// Expected:
    /// - Copy and Bold pass. Paste fails, and its message says that NVDA took Paste's focus event after step 2 and dropped it, its
    ///   check having answered no after 1325 ms.
    /// - The transcript marks step 2 with the drop, step 3 with the 150-ms check and the step that did not finish, and not step 1.
    /// - The summary has its title once and a line for each write: 3 checks, the longest 1325 ms, and steps 2 and 3 marked.
    /// </remarks>
    [Fact]
    public void Read_AFocusEventNvdaDropped_FailsWithTheReasonAndMarksTheSlowCheck()
    {
        const string element = "with automationID [None], className [None] and frameworkID XylemUI";
        const string handler = "DEBUG - UIAHandler.UIAHandler.IUIAutomationFocusChangedEventHandler_HandleFocusChangedEvent";
        string dropped = $"""
            IO - inputCore.InputManager.executeGesture (10:00:01.010) - winInputHook (2):
            Input: kb(laptop):rightArrow
            {handler} (10:00:01.014) - Dummy-7 (5):
            handleFocusChangedEvent called with element Copy button {element}
            {handler} (10:00:01.020) - Dummy-7 (5):
            Created object <NVDAObjects.UIA.UIA object at 0x01> for element Copy button {element}
            {handler} (10:00:01.020) - Dummy-7 (5):
            handleFocusChangedEvent: Queuing NVDA gainFocus event for obj <NVDAObjects.UIA.UIA object at 0x01>
            IO - speech.speech.speak (10:00:01.030) - MainThread (1):
            Speaking [LangChangeCommand ('en'), 'Copy', 'button', CancellableSpeech (still valid)]
            IO - inputCore.InputManager.executeGesture (10:00:02.010) - winInputHook (2):
            Input: kb(laptop):rightArrow
            {handler} (10:00:02.014) - Dummy-7 (5):
            handleFocusChangedEvent called with element Paste button {element}
            {handler} (10:00:02.020) - Dummy-7 (5):
            Created object <NVDAObjects.UIA.UIA object at 0x02> for element Paste button {element}
            IO - inputCore.InputManager.executeGesture (10:00:03.010) - winInputHook (2):
            Input: kb(laptop):rightArrow
            {handler} (10:00:03.345) - Dummy-7 (5):
            HandleFocusChangedEvent: NVDAObject chose to ignore event
            {handler} (10:00:03.350) - Dummy-8 (5):
            handleFocusChangedEvent called with element Bold button {element}
            {handler} (10:00:03.352) - Dummy-8 (5):
            Created object <NVDAObjects.UIA.UIA object at 0x03> for element Bold button {element}
            {handler} (10:00:03.502) - Dummy-8 (5):
            handleFocusChangedEvent: Queuing NVDA gainFocus event for obj <NVDAObjects.UIA.UIA object at 0x03>
            IO - speech.speech.speak (10:00:03.510) - MainThread (1):
            Speaking [LangChangeCommand ('en'), 'Bold', 'toggle button', 'pressed', CancellableSpeech (still valid)]
            """;
        string folder = Path.Combine(Path.GetTempPath(), "xylem-speechlog-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            string log = Path.Combine(folder, "nvda.log");
            string kept = Path.Combine(folder, "kept.log");
            string summary = Path.Combine(folder, "summary.md");
            File.WriteAllText(log, dropped.ReplaceLineEndings("\n") + "\n");
            List<(DateTime Time, int Step)> marks =
            [
                (Day.AddHours(10), 0),
                (Day.AddHours(10).AddSeconds(1), 1),
                (Day.AddHours(10).AddSeconds(2), 2),
                (Day.AddHours(10).AddSeconds(3), 3),
                (Day.AddHours(10).AddSeconds(6), -1),
            ];
            Dictionary<int, string> unsettled = new() { [3] = "a still log" };

            SpeechLog speech = SpeechLog.Read("Commands", "en", ["right", "right", "right"], log, kept, marks, Sample, Reader, unsettled);

            speech.AssertSaid(1, "Copy button");
            speech.AssertSaid(3, "Bold toggle button pressed");
            FailException lost = Assert.Throws<FailException>(() => speech.AssertSaid(2, "Paste button"));
            Assert.StartsWith(
                "After step 2 (right) of Commands, NVDA did not say \"Paste button\". NVDA took the focus event of \"Paste button\" after "
                    + "step 2 and dropped it: its check whether the element had the focus answered no after 1325 ms.\n",
                lost.Message,
                StringComparison.Ordinal
            );
            Assert.Contains("[1 right]\n  Copy button\n", lost.Message, StringComparison.Ordinal);
            Assert.Contains(
                "[2 right] (NVDA dropped the focus event of \"Paste button\": its check of the focus answered no after 1325 ms)\n",
                lost.Message,
                StringComparison.Ordinal
            );
            Assert.Contains(
                "[3 right] (NVDA's check of the focus of \"Bold button\" took 150 ms) (the step did not finish in 6 s: it waited for a "
                    + "still log)\n",
                lost.Message,
                StringComparison.Ordinal
            );

            speech.WriteSummary("Commands", summary);
            speech.WriteSummary("Commands", summary);
            string written = File.ReadAllText(summary);
            const string line = "| Commands | en | 3 | 1325 ms | 2 (Paste button, 1325 ms, dropped); 3 (Bold button, 150 ms) |\n";
            Assert.Equal(1, written.Split("### NVDA's focus checks").Length - 1);
            Assert.Equal(2, written.Split(line).Length - 1);
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }
}
