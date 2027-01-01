namespace XylemUI.ScreenReader.Tests;

/// <summary>
/// The key steps of one run, in order, each given its number as it is added, so that a test names the step whose speech it checks.
/// </summary>
internal sealed class KeySteps
{
    private readonly List<string> _steps = [];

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
