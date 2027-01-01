using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace XylemUI.ScreenReader.Tests;

/// <summary>
/// What NVDA spoke in one run, by step: each utterance is the strings of one <c>Speaking [...]</c> entry joined by spaces, with its
/// commands (<c>LangChangeCommand</c>, <c>CancellableSpeech</c>) left out, as "Dialog ボタン". An entry belongs to the last step sent
/// before its time; step 0 is the start, before the first key.
/// </summary>
/// <remarks>
/// NVDA speaks for windows behind the sample too (a browser's live region, a notification), and its log does not say whose speech
/// an entry is. With <c>[debugLog] MSAA</c> and <c>UIA</c> on (nvda.ini), it logs each window event it turns into its own event,
/// with the event's process, and each UI Automation event, with the element's framework (<c>XylemUI</c> for the sample's): an entry
/// after an event of another process or framework is not the sample's. Such speech is never shown or written: the transcript of a
/// failure and the kept log have the sample's alone. The assertions still read it, in memory, since the attribution misses some of
/// the sample's speech: an event that NVDA logs from neither source (a property change, at times) counts as the last logged
/// event's, and on 2026-12-20, on a desktop with other windows busy, two of ten tests a run failed when the assertions read the
/// sample's speech alone. The entries before the first event are the start's reading of the focus, which the foreground check
/// covers. Events of NVDA's own windows, and UI Automation events of the framework <c>Win32</c> (a window's host element, the
/// sample's too) or of none, say nothing of whose the speech after them is.
/// </remarks>
internal sealed partial class SpeechLog
{
    /// <summary>
    /// The time from NVDA's question whether an element of the sample has the focus to its answer above which a step is marked.
    /// Of the 630 such checks in the logs that CI kept from 2026-12-20 to 2026-12-22, 629 were answered within 1 ms, and the other
    /// in 1,325 ms (Issue #1585); 100 ms is also the delay that a person still takes as at once.
    /// </summary>
    public const double SlowCheckMs = 100;

    private const string SummaryTitle = "### NVDA's focus checks";

    private const string FocusHandler = "UIAHandler.UIAHandler.IUIAutomationFocusChangedEventHandler_HandleFocusChangedEvent";

    private readonly string _sample;
    private readonly string _locale;
    private readonly string[] _steps;
    private readonly List<string>[] _speech;

    // The utterances of _speech that came after an event of the sample, which alone are shown.
    private readonly List<string>[] _shown;

    // The count of utterances of _speech each time NVDA stopped its speech ("SpeechManager- Cancel", [debugLog] speechManager): those
    // before it that the synthesizer had not finished are cut off.
    private readonly List<int>[] _stopped;

    // The seconds NVDA's core stood still from each step, by its watchdog's "Recovered from ... freeze after X seconds."
    private readonly double[] _froze;

    // Whether NVDA logged the key of each step as its input ("Input: kb(laptop):tab"): a key that NVDA's keyboard hook did not
    // take in time goes to the window without it.
    private readonly bool[] _received;

    // Whether each step was sent with its mark: a run that stops early (another window took the foreground, or a failure) sends
    // none of the steps after it, and a step whose mark turned to -1 has its lines dropped; neither is a key NVDA missed.
    private readonly bool[] _sent;

    // NVDA's checks whether an element of the sample has the focus, each with the time to the answer and whether NVDA dropped the
    // focus event for it (StepWatch has the handler's entries).
    private readonly List<(int Step, string Element, double Ms, bool Dropped)> _checks = [];

    // The focus handler open on each of NVDA's threads: the element, its step, whether it is the sample's, and when NVDA asked.
    private readonly Dictionary<string, (string Element, int Step, bool Sample, DateTime? Asked)> _checking = new(StringComparer.Ordinal);

    // The steps that did not finish in StepWatch.Limit, with what they waited for.
    private readonly Dictionary<int, string> _unsettled;
    private readonly string _kept;
    private readonly StringBuilder _lines = new();
    private readonly int _process;
    private readonly int _reader;

    // Whether the last event that NVDA logged was the sample's; null before the first.
    private bool? _sampleEvent;

    private SpeechLog(string sample, string locale, string[] steps, string kept, int process, int reader, Dictionary<int, string> unsettled)
    {
        _unsettled = unsettled;
        _sample = sample;
        _locale = locale;
        _steps = steps;
        _kept = kept;
        _process = process;
        _reader = reader;
        _speech = new List<string>[steps.Length + 1];
        _shown = new List<string>[steps.Length + 1];
        _stopped = new List<int>[steps.Length + 1];
        _froze = new double[steps.Length + 1];
        _received = new bool[steps.Length + 1];
        _sent = new bool[steps.Length + 1];
        for (int i = 0; i < _speech.Length; i++)
        {
            _speech[i] = [];
            _shown[i] = [];
            _stopped[i] = [];
        }
    }

    /// <summary>
    /// Gets the utterances after a step, in the order NVDA spoke them.
    /// </summary>
    /// <param name="step">The step's number, from 1; 0 for the start.</param>
    public IReadOnlyList<string> this[int step] => _speech[step];

    /// <summary>
    /// Gets the seconds that NVDA's core stood still from the step, as its watchdog logged them; 0 when it did not.
    /// </summary>
    /// <param name="step">The step's number, from 1; 0 for the start.</param>
    /// <returns>The seconds.</returns>
    public double FrozeFrom(int step) => _froze[step];

    /// <summary>
    /// Gets whether NVDA logged the step's key as its input; a wait and the start have no key.
    /// </summary>
    /// <param name="step">The step's number, from 1.</param>
    /// <returns>Whether NVDA received the key.</returns>
    public bool Received(int step) => _received[step];

    /// <summary>
    /// Returns the text in the run's locale: NVDA's own words and the framework's are Japanese in a run in <c>ja</c> and English in
    /// a run in <c>en</c>, around the sample's names, which are English in both.
    /// </summary>
    /// <param name="ja">The text in a run in <c>ja</c>.</param>
    /// <param name="en">The text in a run in <c>en</c>.</param>
    /// <returns>The text of the run's locale.</returns>
    public string InLocale(string ja, string en) => _locale == "ja" ? ja : en;

    /// <summary>
    /// Fails unless NVDA spoke the utterance of the run's locale, whole, after the step.
    /// </summary>
    /// <param name="step">The step's number, from 1; 0 for the start.</param>
    /// <param name="ja">The utterance in a run in <c>ja</c>.</param>
    /// <param name="en">The utterance in a run in <c>en</c>.</param>
    public void AssertSaid(int step, string ja, string en) => AssertSaid(step, InLocale(ja, en));

    /// <summary>
    /// Fails unless NVDA spoke the utterance of the run's locale, whole, after one of the steps from the first to the last.
    /// </summary>
    /// <param name="first">The first step's number.</param>
    /// <param name="last">The last step's number.</param>
    /// <param name="ja">The utterance in a run in <c>ja</c>.</param>
    /// <param name="en">The utterance in a run in <c>en</c>.</param>
    public void AssertSaid(int first, int last, string ja, string en) => AssertSaid(first, last, InLocale(ja, en));

    /// <summary>
    /// Fails unless NVDA spoke the utterance, whole, after the step.
    /// </summary>
    /// <param name="step">The step's number, from 1; 0 for the start.</param>
    /// <param name="utterance">The utterance.</param>
    public void AssertSaid(int step, string utterance)
    {
        if (!_speech[step].Contains(utterance))
        {
            Fail($"After step {step} ({StepName(step)}) of {_sample}, NVDA did not say \"{utterance}\".{DroppedIn(step, step)}");
        }
    }

    /// <summary>
    /// Fails unless NVDA spoke the utterance, whole, after one of the steps from the first to the last: for an announcement that
    /// NVDA speaks after a wait, as a polite live region.
    /// </summary>
    /// <param name="first">The first step's number.</param>
    /// <param name="last">The last step's number.</param>
    /// <param name="utterance">The utterance.</param>
    public void AssertSaid(int first, int last, string utterance)
    {
        for (int step = first; step <= last; step++)
        {
            if (_speech[step].Contains(utterance))
            {
                return;
            }
        }

        Fail($"After steps {first} to {last} of {_sample}, NVDA did not say \"{utterance}\".{DroppedIn(first, last)}");
    }

    /// <summary>
    /// Fails when an utterance after the step holds the text.
    /// </summary>
    /// <param name="step">The step's number, from 1; 0 for the start.</param>
    /// <param name="text">The text.</param>
    public void AssertNotSaid(int step, string text)
    {
        if (_speech[step].Exists(said => said.Contains(text, StringComparison.Ordinal)))
        {
            Fail($"After step {step} ({StepName(step)}) of {_sample}, NVDA said \"{text}\".");
        }
    }

    /// <summary>
    /// Fails unless NVDA spoke the text of the run's locale, as a whole utterance, exactly once after the steps from the first to the
    /// last, and did not stop its speech after it: for an announcement that a change of the focus follows, which must not cut it off.
    /// </summary>
    /// <param name="first">The first step's number.</param>
    /// <param name="last">The last step's number.</param>
    /// <param name="ja">The utterance in a run in <c>ja</c>.</param>
    /// <param name="en">The utterance in a run in <c>en</c>.</param>
    public void AssertSaidOnceAndNotCutOff(int first, int last, string ja, string en)
    {
        string text = InLocale(ja, en);
        (int whole, int holding) = (0, 0);
        bool cut = false;
        for (int step = first; step <= last; step++)
        {
            int at = _speech[step].IndexOf(text);
            holding += _speech[step].Count(said => said.Contains(text, StringComparison.Ordinal));
            whole += at >= 0 ? 1 : 0;
            cut |= whole > 0 && _stopped[step].Exists(count => count > at);
        }

        if (whole != 1 || holding != 1)
        {
            Fail(
                $"After steps {first} to {last} of {_sample}, NVDA said \"{text}\" in {holding} utterances, not in one of its own.{DroppedIn(first, last)}"
            );
        }

        // NVDA stops its speech at each key, so a run without one entry does not have them in its log.
        if (Array.TrueForAll(_stopped, static at => at.Count == 0))
        {
            Fail("NVDA's log does not say when it stopped its speech ([debugLog] speechManager in nvda.ini).");
        }

        if (cut)
        {
            Fail($"After steps {first} to {last} of {_sample}, NVDA stopped its speech after \"{text}\".");
        }
    }

    /// <summary>
    /// Fails when an utterance after the step is the text and nothing else: for a role that NVDA speaks without a name.
    /// </summary>
    /// <param name="step">The step's number, from 1; 0 for the start.</param>
    /// <param name="text">The text.</param>
    public void AssertNotSaidAlone(int step, string text)
    {
        if (_speech[step].Contains(text))
        {
            Fail($"After step {step} ({StepName(step)}) of {_sample}, NVDA said \"{text}\" alone.");
        }
    }

    /// <summary>
    /// Fails when an utterance after one of the steps from the first to the last is the text of the run's locale and nothing else: for
    /// a node of a live region whose name NVDA must not speak on its own.
    /// </summary>
    /// <param name="first">The first step's number.</param>
    /// <param name="last">The last step's number.</param>
    /// <param name="ja">The text in a run in <c>ja</c>.</param>
    /// <param name="en">The text in a run in <c>en</c>.</param>
    public void AssertNotSaidAlone(int first, int last, string ja, string en)
    {
        for (int step = first; step <= last; step++)
        {
            AssertNotSaidAlone(step, InLocale(ja, en));
        }
    }

    /// <summary>
    /// Writes the lines of NVDA's log that belong to the sample, and its watchdog's, to the kept log (ci.yml uploads NvdaLogs when
    /// the gate fails), and fails with the message and the speech by step.
    /// </summary>
    /// <param name="message">What went wrong.</param>
    [DoesNotReturn]
    public void Fail(string message)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_kept)!);
        File.WriteAllText(_kept, _lines.ToString());
        Assert.Fail($"{message}\n{this}");
    }

    /// <summary>
    /// Returns the sample's speech by step, with the count of utterances of other windows left out, and the path of the kept log.
    /// </summary>
    /// <returns>The speech.</returns>
    public override string ToString()
    {
        var text = new StringBuilder();
        _ = text.Append(CultureInfo.InvariantCulture, $"NVDA's speech in {_locale} (the sample's lines of its log: {_kept}):\n");
        for (int i = 0; i < _speech.Length; i++)
        {
            int others = _speech[i].Count - _shown[i].Count;
            _ = text.Append(CultureInfo.InvariantCulture, $"[{i} {StepName(i)}]");
            if (_froze[i] > 0)
            {
                _ = text.Append(CultureInfo.InvariantCulture, $" (NVDA froze {_froze[i]:0.0} s)");
            }

            if (i > 0 && _sent[i] && !_received[i] && !_steps[i - 1].Contains(':', StringComparison.Ordinal))
            {
                _ = text.Append(" (NVDA did not receive the key)");
            }

            foreach ((int step, string element, double ms, bool dropped) in _checks)
            {
                if (step == i && (dropped || ms > SlowCheckMs))
                {
                    string mark = dropped
                        ? $" (NVDA dropped the focus event of \"{element}\": its check of the focus answered no after {ms:0} ms)"
                        : $" (NVDA's check of the focus of \"{element}\" took {ms:0} ms)";
                    _ = text.Append(mark);
                }
            }

            if (_unsettled.TryGetValue(i, out string? waiting))
            {
                _ = text.Append(
                    CultureInfo.InvariantCulture,
                    $" (the step did not finish in {StepWatch.Limit.TotalSeconds:0} s: it waited for {waiting})"
                );
            }

            if (others > 0)
            {
                _ = text.Append(CultureInfo.InvariantCulture, $" ({others} of other windows)");
            }

            _ = text.Append('\n');
            foreach (string said in _shown[i])
            {
                _ = text.Append(CultureInfo.InvariantCulture, $"  {said}\n");
            }
        }

        return text.ToString();
    }

    /// <summary>
    /// Reads the speech entries of NVDA's log and gives each to the step whose mark came last before it.
    /// </summary>
    /// <param name="sample">The sample's name.</param>
    /// <param name="locale">The run's locale, <c>ja</c> or <c>en</c>.</param>
    /// <param name="steps">The steps.</param>
    /// <param name="log">NVDA's log.</param>
    /// <param name="kept">Where <see cref="Fail"/> writes the lines of the log that belong to the sample.</param>
    /// <param name="marks">
    /// The time each step was sent; a mark of -1 starts a time whose lines are not the sample's (the end, or a step in which another
    /// window took the foreground), and those lines are dropped.
    /// </param>
    /// <param name="process">The sample's process id.</param>
    /// <param name="reader">NVDA's process id: its own windows' events say nothing of whose the speech after them is.</param>
    /// <param name="unsettled">The steps that did not finish in <see cref="StepWatch.Limit"/>, with what each waited for.</param>
    /// <returns>The speech, by step.</returns>
    public static SpeechLog Read(
        string sample,
        string locale,
        string[] steps,
        string log,
        string kept,
        List<(DateTime Time, int Step)> marks,
        int process,
        int reader,
        Dictionary<int, string>? unsettled = null
    )
    {
        var read = new SpeechLog(sample, locale, steps, kept, process, reader, unsettled ?? []);
        foreach ((_, int step) in marks)
        {
            if (step > 0)
            {
                read._sent[step] = true;
            }
        }

        if (marks.Count == 0 || !File.Exists(log))
        {
            return read;
        }

        DateTime day = marks[0].Time.Date;
        string? header = null;
        string? source = null;
        string? thread = null;
        string? entry = null;
        DateTime time = default;
        foreach (string line in NvdaRun.ReadShared(log).Split('\n'))
        {
            Match match = Header().Match(line);
            if (match.Success)
            {
                read.Add(header, source, thread, entry, time, marks);
                header = line.TrimEnd('\r');
                source = match.Groups["source"].Value;
                thread = match.Groups["thread"].Value;
                entry = string.Empty;
                time = day + TimeSpan.Parse(match.Groups["time"].Value, CultureInfo.InvariantCulture);
            }
            else if (entry is not null)
            {
                entry += line.TrimEnd('\r') + "\n";
            }
        }

        read.Add(header, source, thread, entry, time, marks);
        return read;
    }

    // An entry logged before the first mark or in a time that a mark of -1 starts is dropped whole. Of the others, an entry after
    // another process's event keeps its speech, for the assertions alone, and none of its lines.
    private void Add(string? header, string? source, string? thread, string? entry, DateTime time, List<(DateTime Time, int Step)> marks)
    {
        if (header is null || entry is null)
        {
            return;
        }

        if (source == "IAccessibleHandler.winEventToNVDAEvent" && WinEvent().Match(entry) is { Success: true } winEvent)
        {
            // On 2026-12-20 NVDA's own windows' events at its start dropped the start's reading of the sample's window.
            int owner = int.Parse(winEvent.Groups[1].Value, CultureInfo.InvariantCulture);
            if (owner != _reader)
            {
                _sampleEvent = owner == _process;
            }
        }
        else if (source?.StartsWith("UIAHandler.UIAHandler.IUIAutomation", StringComparison.Ordinal) == true)
        {
            // Win32 is the framework of a window's host element, the sample's too, and an element can have none: those leave the
            // last event's owner as it was. On 2026-12-20 the sample's window read as Win32 at the start, and every test failed.
            Match framework = UiaEvent().Match(entry);
            if (framework.Success && framework.Groups[1].Value is not ("Win32" or "[None]"))
            {
                _sampleEvent = framework.Groups[1].Value == "XylemUI";
            }
        }

        bool sample = _sampleEvent != false;
        int step = StepAt(marks, time);

        if (step < 0)
        {
            return;
        }

        if (source == FocusHandler && thread is not null)
        {
            Check(thread, entry, time, step);
        }

        // NVDA's watchdog logs a stall of its core of more than 0.5 s, and the stacks of its threads when it starts to recover (its
        // watchdog.py): fixed words, numbers, and NVDA's own code, never a window's text. The kept log has them whoever's event came
        // last, and the transcript marks the step the stall began in: on 2026-12-20 the core stood still for 3.4 and 3.7 s after a
        // Tab (run 50609726486), NVDA spoke none of the sample's events of that time, and the log did not say why.
        if (source?.StartsWith("watchdog.", StringComparison.Ordinal) == true)
        {
            _ = _lines.Append(header).Append('\n').Append(entry);
            if (Recovered().Match(entry) is { Success: true } recovered)
            {
                double seconds = double.Parse(recovered.Groups[1].Value, CultureInfo.InvariantCulture);
                int from = StepAt(marks, time - TimeSpan.FromSeconds(seconds));
                if (from >= 0)
                {
                    _froze[from] += seconds;
                }
            }

            return;
        }

        // NVDA logs each key its keyboard hook takes, whoever's event came last. On 2026-12-22 a Space and the three keys after it
        // reached the sample, whose focus moved, but not NVDA's hook: no "Input:" entry, no speech for 5 s, and the speech of the
        // Space and the last focus came together after it (run 51062747341, #1556).
        bool isInput = entry.StartsWith("Input: ", StringComparison.Ordinal);
        if (isInput)
        {
            _received[step] = true;
        }

        if (entry.StartsWith("SpeechManager- Cancel\n", StringComparison.Ordinal))
        {
            _stopped[step].Add(_speech[step].Count);
        }

        // Of the rest, the kept log has the sample's events, the keys sent, and the speech: NVDA's other entries name other processes
        // and their windows (on 2026-12-19, a kept Status log named seven), whichever event came last.
        bool isSpeech = entry.StartsWith("Speaking [", StringComparison.Ordinal);
        if (sample && ((_sampleEvent == true && IsEvent(source)) || isSpeech || isInput))
        {
            _ = _lines.Append(header).Append('\n').Append(entry);
        }

        if (!isSpeech)
        {
            return;
        }

        string body = Command().Replace(entry.Trim()["Speaking ".Length..], string.Empty);
        var parts = new List<string>();
        foreach (Match match in Quoted().Matches(body))
        {
            string value = Regex.Unescape(match.Groups[1].Success ? match.Groups[1].Value : match.Groups[2].Value);
            if (value.Trim().Length > 0)
            {
                parts.Add(value.Trim());
            }
        }

        if (parts.Count > 0)
        {
            string said = string.Join(' ', parts);
            _speech[step].Add(said);
            if (sample)
            {
                _shown[step].Add(said);
            }
        }
    }

    /// <summary>
    /// Adds the run's line to the summary of the CI job (<c>GITHUB_STEP_SUMMARY</c>): its count of NVDA's checks of the focus, the
    /// longest, and the steps whose check took more than <see cref="SlowCheckMs"/> or whose focus event NVDA dropped.
    /// </summary>
    /// <param name="test">The test's name.</param>
    /// <param name="summary">The summary's file; nothing is written when it is null or empty, outside CI.</param>
    public void WriteSummary(string test, string? summary)
    {
        if (string.IsNullOrEmpty(summary))
        {
            return;
        }

        var text = new StringBuilder();
        if (!File.Exists(summary) || !File.ReadAllText(summary).Contains(SummaryTitle, StringComparison.Ordinal))
        {
            _ = text.Append(
                CultureInfo.InvariantCulture,
                $"\n{SummaryTitle}\n\nThe time from NVDA's question whether the focused element has the focus to the sample's answer (Issue #1585); a step over {SlowCheckMs:0} ms, or whose focus event NVDA dropped, is listed.\n\n| Test | Locale | Checks | Longest | Marked steps |\n| --- | --- | ---: | ---: | --- |\n"
            );
        }

        double longest = 0;
        var marked = new List<string>();
        foreach ((int step, string element, double ms, bool dropped) in _checks)
        {
            longest = Math.Max(longest, ms);
            if (dropped || ms > SlowCheckMs)
            {
                marked.Add(string.Create(CultureInfo.InvariantCulture, $"{step} ({element}, {ms:0} ms{(dropped ? ", dropped" : string.Empty)})"));
            }
        }

        _ = text.Append(
            CultureInfo.InvariantCulture,
            $"| {test} | {_locale} | {_checks.Count} | {longest:0} ms | {(marked.Count == 0 ? "-" : string.Join("; ", marked))} |\n"
        );
        File.AppendAllText(summary, text.ToString());
    }

    // NVDA's focus handler: "called with element" opens it, "Created object" comes just before its question whether the element has
    // the focus (currentHasKeyboardFocus), and the queuing of gainFocus or "chose to ignore event" is the answer; its other returns
    // end it before the question.
    private void Check(string thread, string entry, DateTime time, int step)
    {
        Match called = FocusCalled().Match(entry);
        if (called.Success)
        {
            _checking[thread] = (called.Groups[1].Value, step, called.Groups[2].Value == "XylemUI", null);
        }
        else if (!_checking.TryGetValue(thread, out var open))
        {
            return;
        }
        else if (entry.StartsWith("Created object ", StringComparison.Ordinal))
        {
            _checking[thread] = open with { Asked = time };
        }
        else
        {
            bool queued = entry.StartsWith("handleFocusChangedEvent: Queuing NVDA gainFocus event", StringComparison.Ordinal);
            bool dropped = entry.StartsWith("HandleFocusChangedEvent: NVDAObject chose to ignore event", StringComparison.Ordinal);
            if ((queued || dropped) && open is { Sample: true, Asked: { } asked })
            {
                _checks.Add((open.Step, open.Element, (time - asked).TotalMilliseconds, dropped));
            }

            if (queued || StepWatch.EndsFocusHandler(entry))
            {
                _ = _checking.Remove(thread);
            }
        }
    }

    // The reason a lost utterance of the steps may have: a focus event of the sample that NVDA took and dropped.
    private string DroppedIn(int first, int last)
    {
        var text = new StringBuilder();
        foreach ((int step, string element, double ms, bool dropped) in _checks)
        {
            if (dropped && step >= first && step <= last)
            {
                _ = text.Append(
                    CultureInfo.InvariantCulture,
                    $" NVDA took the focus event of \"{element}\" after step {step} and dropped it: its check whether the element had the focus answered no after {ms:0} ms."
                );
            }
        }

        return text.ToString();
    }

    // The step whose mark came last at the time; -1 before the first mark and in a time that a mark of -1 starts.
    private static int StepAt(List<(DateTime Time, int Step)> marks, DateTime time)
    {
        int step = -1;
        foreach ((DateTime at, int number) in marks)
        {
            if (at <= time)
            {
                step = number;
            }
        }

        return step;
    }

    private static bool IsEvent(string? source) =>
        source == "IAccessibleHandler.winEventToNVDAEvent"
        || source?.StartsWith("UIAHandler.UIAHandler.IUIAutomation", StringComparison.Ordinal) == true;

    private string StepName(int step) => step == 0 ? "start" : _steps[step - 1];

    // "IO - speech.speech.speak (20:14:28.564) - MainThread (88892):"
    [GeneratedRegex(@"^[A-Z][A-Z ]*? - (?<source>\S+) \((?<time>\d\d:\d\d:\d\d\.\d+)\) - (?:.*\((?<thread>\d+)\):)?")]
    private static partial Regex Header();

    // "handleFocusChangedEvent called with element Paste button with automationID [None], className [None] and frameworkID XylemUI".
    [GeneratedRegex(@"^handleFocusChangedEvent called with element (.*?) with automationID .*\band frameworkID (\S+)\s*$", RegexOptions.Singleline)]
    private static partial Regex FocusCalled();

    // "Creating NVDA event from winEvent: winEvent: ..., window ..., process 1234 (Buttons.exe)" ([debugLog] MSAA).
    [GeneratedRegex(@"Creating NVDA event from winEvent: .*?, process (\d+) \(")]
    private static partial Regex WinEvent();

    // "handlePropertyChangeEvent called with property ..., value 1 for element ... and frameworkID XylemUI" ([debugLog] UIA).
    [GeneratedRegex(@"\band frameworkID (\S+)\s*$")]
    private static partial Regex UiaEvent();

    // "Recovered from freeze after 3.71 seconds." and "Recovered from potential freeze after 0.62 seconds." (watchdog.py).
    [GeneratedRegex(@"^Recovered from (?:potential )?freeze after (\d+(?:\.\d+)?) seconds\.")]
    private static partial Regex Recovered();

    // LangChangeCommand ('ja'), CancellableSpeech (still valid), and the other commands NVDA puts between the strings.
    [GeneratedRegex(@"\b[A-Za-z]+(Command|Speech)\s*\((?:[^()]|\([^()]*\))*\)")]
    private static partial Regex Command();

    [GeneratedRegex(@"'((?:[^'\\]|\\.)*)'|""((?:[^""\\]|\\.)*)""")]
    private static partial Regex Quoted();
}
