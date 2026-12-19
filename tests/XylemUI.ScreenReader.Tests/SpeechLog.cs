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
internal sealed partial class SpeechLog
{
    private readonly string _sample;
    private readonly string[] _steps;
    private readonly List<string>[] _speech;
    private readonly string _kept;
    private readonly StringBuilder _lines = new();

    private SpeechLog(string sample, string[] steps, string kept)
    {
        _sample = sample;
        _steps = steps;
        _kept = kept;
        _speech = new List<string>[steps.Length + 1];
        for (int i = 0; i < _speech.Length; i++)
        {
            _speech[i] = [];
        }
    }

    /// <summary>
    /// Gets the utterances after a step, in the order NVDA spoke them.
    /// </summary>
    /// <param name="step">The step's number, from 1; 0 for the start.</param>
    public IReadOnlyList<string> this[int step] => _speech[step];

    /// <summary>
    /// Fails unless NVDA spoke the utterance, whole, after the step.
    /// </summary>
    /// <param name="step">The step's number, from 1; 0 for the start.</param>
    /// <param name="utterance">The utterance.</param>
    public void AssertSaid(int step, string utterance)
    {
        if (!_speech[step].Contains(utterance))
        {
            Fail($"After step {step} ({StepName(step)}) of {_sample}, NVDA did not say \"{utterance}\".");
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

        Fail($"After steps {first} to {last} of {_sample}, NVDA did not say \"{utterance}\".");
    }

    /// <summary>
    /// Fails unless an utterance after the step ends with the text: for an utterance whose start another Issue changes.
    /// </summary>
    /// <param name="step">The step's number, from 1; 0 for the start.</param>
    /// <param name="end">The end of the utterance.</param>
    public void AssertSaidEnd(int step, string end)
    {
        if (!_speech[step].Exists(said => said.EndsWith(end, StringComparison.Ordinal)))
        {
            Fail($"After step {step} ({StepName(step)}) of {_sample}, NVDA said nothing that ends with \"{end}\".");
        }
    }

    /// <summary>
    /// Fails unless an utterance after the step starts with the text: for an utterance whose end is the sample's own changing text.
    /// </summary>
    /// <param name="step">The step's number, from 1; 0 for the start.</param>
    /// <param name="start">The start of the utterance.</param>
    public void AssertSaidStart(int step, string start)
    {
        if (!_speech[step].Exists(said => said.StartsWith(start, StringComparison.Ordinal)))
        {
            Fail($"After step {step} ({StepName(step)}) of {_sample}, NVDA said nothing that starts with \"{start}\".");
        }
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
    /// Writes the lines of NVDA's log that belong to the sample to the kept log (ci.yml uploads NvdaLogs when the gate fails), and
    /// fails with the message and the speech by step.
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
    /// Returns the speech by step, and the path of the kept log.
    /// </summary>
    /// <returns>The speech.</returns>
    public override string ToString()
    {
        var text = new StringBuilder();
        _ = text.Append(CultureInfo.InvariantCulture, $"NVDA's speech (the sample's lines of its log: {_kept}):\n");
        for (int i = 0; i < _speech.Length; i++)
        {
            _ = text.Append(CultureInfo.InvariantCulture, $"[{i} {StepName(i)}]\n");
            foreach (string said in _speech[i])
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
    /// <param name="steps">The steps.</param>
    /// <param name="log">NVDA's log.</param>
    /// <param name="kept">Where <see cref="Fail"/> writes the lines of the log that belong to the sample.</param>
    /// <param name="marks">
    /// The time each step was sent; a mark of -1 starts a time whose lines are not the sample's (the end, or a step in which another
    /// window took the foreground), and those lines are dropped.
    /// </param>
    /// <returns>The speech, by step.</returns>
    public static SpeechLog Read(string sample, string[] steps, string log, string kept, List<(DateTime Time, int Step)> marks)
    {
        var read = new SpeechLog(sample, steps, kept);
        if (marks.Count == 0 || !File.Exists(log))
        {
            return read;
        }

        DateTime day = marks[0].Time.Date;
        string? header = null;
        string? entry = null;
        DateTime time = default;
        foreach (string line in NvdaRun.ReadShared(log).Split('\n'))
        {
            Match match = Header().Match(line);
            if (match.Success)
            {
                read.Add(header, entry, time, marks);
                header = line.TrimEnd('\r');
                entry = string.Empty;
                time = day + TimeSpan.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture);
            }
            else if (entry is not null)
            {
                entry += line.TrimEnd('\r') + "\n";
            }
        }

        read.Add(header, entry, time, marks);
        return read;
    }

    // An entry logged before the first mark or in a time that a mark of -1 starts is dropped whole, its speech and its lines.
    private void Add(string? header, string? entry, DateTime time, List<(DateTime Time, int Step)> marks)
    {
        if (header is null || entry is null)
        {
            return;
        }

        int step = -1;
        foreach ((DateTime at, int number) in marks)
        {
            if (at <= time)
            {
                step = number;
            }
        }

        if (step < 0)
        {
            return;
        }

        _ = _lines.Append(header).Append('\n').Append(entry);
        if (!entry.StartsWith("Speaking [", StringComparison.Ordinal))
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
            _speech[step].Add(string.Join(' ', parts));
        }
    }

    private string StepName(int step) => step == 0 ? "start" : _steps[step - 1];

    // "IO - speech.speech.speak (20:14:28.564) - MainThread (88892):"
    [GeneratedRegex(@"^[A-Z][A-Z ]*? - \S+ \((\d\d:\d\d:\d\d\.\d+)\) - ")]
    private static partial Regex Header();

    // LangChangeCommand ('ja'), CancellableSpeech (still valid), and the other commands NVDA puts between the strings.
    [GeneratedRegex(@"\b[A-Za-z]+(Command|Speech)\s*\((?:[^()]|\([^()]*\))*\)")]
    private static partial Regex Command();

    [GeneratedRegex(@"'((?:[^'\\]|\\.)*)'|""((?:[^""\\]|\\.)*)""")]
    private static partial Regex Quoted();
}
