namespace XylemUI.ScreenReader.Tests;

/// <summary>
/// The key steps of one run, in order, each given its number as it is added, so that a test names the step whose speech it checks.
/// </summary>
/// <param name="locale">The run's locale, <c>ja</c> or <c>en</c>, in which <see cref="AddUntilSaid"/> takes its utterances; null for steps without it.</param>
internal sealed class KeySteps(string? locale = null)
{
    private readonly List<string> _steps = [];
    private readonly Dictionary<int, string[]> _awaited = [];

    /// <summary>
    /// Gets the utterances that a step waits for, by the step's number.
    /// </summary>
    public IReadOnlyDictionary<int, string[]> Awaited => _awaited;

    /// <summary>
    /// Gets the steps, comma-separated, as <see cref="NvdaRun.Run(string, string, string, string)"/> takes them.
    /// </summary>
    public string Text => string.Join(',', _steps);

    /// <summary>
    /// Adds a step: a key chord, one held down, a drag, a turn of either wheel, or a wait (<see cref="NvdaRun.Run(string, string, string, string)"/>).
    /// </summary>
    /// <param name="step">The step.</param>
    /// <returns>The step's number, from 1.</returns>
    public int Add(string step)
    {
        _steps.Add(step);
        return _steps.Count;
    }

    /// <summary>
    /// Adds a step that ends once NVDA has spoken the utterances of the run's locale, each whole and in any order, and not before: for
    /// a key that opens or closes a part or changes a value, whose event can come later than <see cref="StepWatch.Quiet"/> after the
    /// key. The run fails when one of them is not spoken in the step.
    /// </summary>
    /// <param name="step">The step, not a wait.</param>
    /// <param name="utterances">The utterances, each in a run in <c>ja</c> and in a run in <c>en</c>.</param>
    /// <returns>The step's number, from 1.</returns>
    public int AddUntilSaid(string step, params (string Ja, string En)[] utterances)
    {
        bool ja = locale switch
        {
            "ja" => true,
            "en" => false,
            _ => throw new InvalidOperationException("A step that waits for an utterance needs the run's locale: new KeySteps(locale)."),
        };
        int number = Add(step);
        _awaited[number] = [.. utterances.Select(said => ja ? said.Ja : said.En)];
        return number;
    }

    /// <summary>
    /// Adds the same step a number of times.
    /// </summary>
    /// <param name="step">The step.</param>
    /// <param name="count">How many times.</param>
    /// <returns>The number of the last one.</returns>
    public int Add(string step, int count)
    {
        for (int i = 0; i < count; i++)
        {
            _steps.Add(step);
        }

        return _steps.Count;
    }
}
