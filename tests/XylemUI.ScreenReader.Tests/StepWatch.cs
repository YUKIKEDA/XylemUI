using System.Text.RegularExpressions;

namespace XylemUI.ScreenReader.Tests;

/// <summary>
/// Tells from the entries that NVDA's log gains after a key when NVDA has finished the step, so that the next key goes as soon as
/// it has (Issue #1585), and in the same way when NVDA has read the sample's window at its start (Issue #2022).
/// </summary>
/// <remarks>
/// A step is finished when NVDA has logged the key as its input, every focus event it took has come to its end (spoken, or dropped
/// with the reason NVDA logs), a key of NVDA's own (one with the NVDA key) has been spoken, every utterance that the step
/// waits for has been spoken (<see cref="KeySteps.AddUntilSaid"/>), and its log has then stayed still for <see cref="Quiet"/>. A step that is silent on purpose is one
/// whose key NVDA logged and after which nothing came: it ends <see cref="Quiet"/> after its last entry, not at <see cref="Limit"/>.
/// <para>
/// The quiet time comes from the logs that CI kept of the failed NVDA tests from 2026-12-20 to 2026-12-22 (38 logs, 670 steps whose
/// next key came within 0.7 s): the last entry of a step came at most 100 ms after its key, and two entries in a step were at most
/// 44 ms apart, outside the time a focus check was open. The 200 ms of <see cref="Quiet"/> is twice the first and 4.5 times the
/// second.
/// </para>
/// <para>
/// A focus event is open from NVDA's "handleFocusChangedEvent called with element" to the entry that ends NVDA's handler: one of
/// its returns, each of which NVDA logs with <c>[debugLog] UIA</c> on (<c>UIAHandler/__init__.py</c>,
/// <c>IUIAutomationFocusChangedEventHandler_HandleFocusChangedEvent</c>), or the queuing of its <c>gainFocus</c>, after which the
/// step waits for the speech: of the 619 queued focus events in those logs, every one was spoken before the next key. On 2026-12-22
/// NVDA's check of the focus waited 1.33 s for its answer, and the key sent 0.6 s after the last went before it: the focus had moved,
/// and NVDA dropped the event (run 51083101811).
/// </para>
/// <para>
/// A key of NVDA's own, such as the object navigation of <c>nvda+shift+right</c>, <c>nvda+tab</c>, or <c>nvda+period</c>, moves no
/// focus: NVDA speaks from its command. Its input is <c>kb(laptop):NVDA+shift+rightArrow</c> (NVDA 546abb2e,
/// <c>inputCore.py</c> 619 logs <c>gesture.identifiers[0]</c>, which <c>keyboardHandler.py</c> 674 and 774 build with
/// <c>NVDA</c>), and the step waits for the speech after it. On 2027-01-01 NVDA spoke nothing for 0.67 s after such a key, and the
/// two next keys went before its speech (Issue #2318, job 164595297033). Each key of NVDA's own that the tests send speaks; one that
/// does not ends at <see cref="Limit"/> and is marked in the transcript.
/// </para>
/// </remarks>
internal sealed partial class StepWatch
{
    /// <summary>
    /// The time NVDA's log stays still before a step that has come to its end is finished.
    /// </summary>
    public static readonly TimeSpan Quiet = TimeSpan.FromMilliseconds(200);

    /// <summary>
    /// The longest a step waits; a step that reaches it is marked in the transcript. NVDA's watchdog logged its core standing
    /// still for 3.7 s after a key (run 50609726486), its keyboard hook took no key for 5 s (run 51062747341), and its core stood still
    /// for 7.7 s after Escape, whose speech came after the 6 s that a step waited then (job 165019018368). The limit is about twice the
    /// longest of these.
    /// </summary>
    public static readonly TimeSpan Limit = TimeSpan.FromSeconds(15);

    // The entries that end NVDA's focus handler without queuing an event.
    private static readonly string[] Dropped =
    [
        "HandleFocusChangedEvent: event received while not fully initialized",
        "HandleFocusChangedEvent: dropping event; sender's application is not responding",
        "Ignoring for non native element",
        "HandleFocusChangedEvent: Ignoring duplicate focus event",
        "HandleFocusChangedEvent: Ignoring for shouldAcceptEvent=False",
        "handleFocusChangedEvent: Could not create an NVDAObject",
        "HandleFocusChangedEvent: NVDAObject chose to ignore event",
    ];

    // The threads whose focus handler is open.
    private readonly HashSet<string> _open = new(StringComparer.Ordinal);

    // The utterances that the step waits for and NVDA has not spoken yet.
    private readonly List<string> _awaited = [];
    private TimeSpan _start;
    private TimeSpan _last;
    private bool _received;

    // What NVDA speaks of the window, while the watch waits for its reading at the start; null in a step.
    private string? _window;
    private bool _speechPending;
    private bool _commandPending;
    private string? _thread;
    private string _partial = string.Empty;

    /// <summary>
    /// Starts a step: its key was sent at the time.
    /// </summary>
    /// <param name="now">The time.</param>
    /// <param name="isKey">Whether the step is a key, which NVDA logs as its input; a drag of the pointer is none.</param>
    /// <param name="awaited">The utterances that the step waits for, each whole; null for none.</param>
    public void Start(TimeSpan now, bool isKey = true, IReadOnlyList<string>? awaited = null)
    {
        Start(null, now, isKey);
        _awaited.AddRange(awaited ?? []);
    }

    /// <summary>
    /// Starts the wait for NVDA's reading of the sample's window, which comes when NVDA starts with no key: it is done as a step is,
    /// with the window's title spoken in place of the key's input.
    /// </summary>
    /// <param name="title">The window's title.</param>
    /// <param name="now">The time.</param>
    public void StartWindow(string title, TimeSpan now) => Start($"'{title}'", now, isKey: true);

    private void Start(string? window, TimeSpan now, bool isKey)
    {
        _window = window;
        _start = now;
        _last = now;
        _received = !isKey;
        _speechPending = false;
        _commandPending = false;
        _awaited.Clear();
        _open.Clear();
    }

    /// <summary>
    /// Reads text that NVDA's log gained, read at the time; a line without its end waits for the rest.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="now">The time it was read.</param>
    public void Feed(string text, TimeSpan now)
    {
        string all = _partial + text;
        int end = all.LastIndexOf('\n');
        if (end < 0)
        {
            _partial = all;
            return;
        }

        _partial = all[(end + 1)..];
        foreach (string raw in all[..end].Split('\n'))
        {
            string line = raw.TrimEnd('\r');
            Match header = Header().Match(line);
            if (header.Success)
            {
                _thread = header.Groups["thread"].Value;
                _last = now;
                continue;
            }

            Read(line, now);
        }
    }

    /// <summary>
    /// Gets whether the entry of NVDA's focus handler ends it without queuing a <c>gainFocus</c> event.
    /// </summary>
    /// <param name="entry">The entry, without its header.</param>
    /// <returns>Whether the handler returned.</returns>
    public static bool EndsFocusHandler(string entry) => Array.Exists(Dropped, dropped => entry.StartsWith(dropped, StringComparison.Ordinal));

    /// <summary>
    /// Gets whether the step is finished at the time.
    /// </summary>
    /// <param name="now">The time.</param>
    /// <returns>Whether the next key can go.</returns>
    public bool IsDone(TimeSpan now) =>
        _received && _open.Count == 0 && !_speechPending && !_commandPending && _awaited.Count == 0 && now - _last >= Quiet;

    /// <summary>
    /// Gets whether the step has waited for <see cref="Limit"/>.
    /// </summary>
    /// <param name="now">The time.</param>
    /// <returns>Whether the step waits no longer.</returns>
    public bool IsOver(TimeSpan now) => now - _start >= Limit;

    /// <summary>
    /// Gets what the step still waits for, for the transcript of a step that reached <see cref="Limit"/>.
    /// </summary>
    public string Waiting =>
        !_received ? (_window is null ? "NVDA's input of the key" : "NVDA's reading of the window")
        : _open.Count > 0 ? "the end of a focus event NVDA took"
        : _speechPending ? "the speech of a focus event NVDA queued"
        : _commandPending ? "the speech of NVDA's command"
        : _awaited.Count > 0 ? $"the speech \"{string.Join("\" and \"", _awaited)}\""
        : "a still log";

    private void Read(string line, TimeSpan now)
    {
        if (line.Length == 0 || _thread is null)
        {
            return;
        }

        _last = now;
        if (line.StartsWith("Input: ", StringComparison.Ordinal))
        {
            _received |= _window is null;
            _commandPending |= _window is null && line.Contains(":NVDA+", StringComparison.Ordinal);
        }
        else if (line.StartsWith("Speaking [", StringComparison.Ordinal))
        {
            _speechPending = false;
            _commandPending = false;
            _ = _awaited.Remove(SpeechLog.Utterance(line));
            _received |= _window is not null && line.Contains(_window, StringComparison.Ordinal);
        }
        else if (line.StartsWith("handleFocusChangedEvent called with element", StringComparison.Ordinal))
        {
            _ = _open.Add(_thread);
        }
        else if (line.StartsWith("handleFocusChangedEvent: Queuing NVDA gainFocus event", StringComparison.Ordinal))
        {
            _ = _open.Remove(_thread);
            _speechPending = true;
        }
        else if (EndsFocusHandler(line))
        {
            _ = _open.Remove(_thread);
        }
    }

    // "DEBUG - UIAHandler.UIAHandler.IUIAutomationFocusChangedEventHandler_HandleFocusChangedEvent (15:05:29.422) - Dummy-7 (9508):"
    [GeneratedRegex(@"^[A-Z][A-Z ]*? - \S+ \(\d\d:\d\d:\d\d\.\d+\) - .*\((?<thread>\d+)\):\s*$")]
    private static partial Regex Header();
}
