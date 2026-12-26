namespace XylemUI.ScreenReader.Tests;

/// <summary>
/// Row AX5's probe (Issue #1768), not to be merged: it asserts nothing, and writes what NVDA said after each button.
/// </summary>
[Collection(NvdaGroup.Name)]
public sealed class AnnounceProbeTests
{
    /// <summary>
    /// Presses each button of a probe and writes NVDA's speech.
    /// </summary>
    /// <param name="sample">The probe.</param>
    /// <param name="buttons">How many buttons it has.</param>
    /// <param name="tabFirst">Whether the first button takes a Tab to reach.</param>
    /// <remarks>
    /// Preconditions:
    /// - The probe.
    ///
    /// Steps:
    /// - For each button: Tab, Space, and a wait of 2.5 seconds.
    ///
    /// Expected:
    /// - None: the speech is written to the job's log.
    /// </remarks>
    [Theory]
    [InlineData("WpfProbe", 7, false)]
    [InlineData("AnnounceProbe", 20, true)]
    public void Probe(string sample, int buttons, bool tabFirst)
    {
        var keys = new KeySteps();
        for (int i = 0; i < buttons; i++)
        {
            if (i > 0 || tabFirst)
            {
                _ = keys.Add("tab");
            }

            _ = keys.Add("wait:700");
            _ = keys.Add("space");
            _ = keys.Add("wait:2500");
        }

        SpeechLog log = NvdaRun.Run(sample, "en", keys.Text, "Probe" + sample);
        string[] steps = keys.Text.Split(',');
        for (int i = 0; i <= steps.Length; i++)
        {
            Console.WriteLine($"SAID {sample} {i} {(i == 0 ? "start" : steps[i - 1])}: {string.Join(" | ", log[i])}");
        }
    }
}
