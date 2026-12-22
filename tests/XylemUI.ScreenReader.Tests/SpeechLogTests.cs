using Xunit.Sdk;

namespace XylemUI.ScreenReader.Tests;

/// <summary>
/// How <see cref="SpeechLog"/> reads NVDA's watchdog entries and the keys it logged, from a log written here in NVDA's format: no NVDA and no window run.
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
    /// A character the review cursor spells is kept as the word NVDA's symbol table gave it, so a no-break space that the table did
    /// not read as a space would differ from a space; the names of two texts that differ only in a space at their end would not
    /// (the NVDA test of the date and time field, Issue #1538).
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
}
