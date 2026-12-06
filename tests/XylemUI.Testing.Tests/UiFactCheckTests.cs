using System.Diagnostics;
using System.Text;

namespace XylemUI.Testing.Tests;

// The check that xUnit runs at the end of a [UiFact] test and a [UiTheory] row (design §2.2.2, question 7; PR #1078's review, O2):
// the probes of UiFactCheckProbes run in a child process of this test assembly, so that xUnit itself calls the attributes' After
// and reports what it does.
public sealed class UiFactCheckTests
{
    /// <summary>
    /// xUnit fails a [UiFact] test and a [UiTheory] row that leave a report they did not take, with the check's exception; a test
    /// whose body throws fails with the body's exception alone, and its report is dropped.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The probes of <see cref="UiFactCheckProbes"/>, which run only with <see cref="UiFactCheckProbes.ProbeVariable"/> set.
    ///
    /// Steps:
    /// - Run this test assembly in a child process with the variable set, for the class of the probes only; read its output.
    ///
    /// Expected:
    /// - Three tests fail. The fact and the theory's row that leave a report fail with <see cref="AggregateException"/> that names
    ///   the report ("left behind"). The fact whose body throws fails with "the body's own failure", and its output names neither
    ///   the check's exception nor the report.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [Fact]
    public async Task Probes_XunitRunsTheCheck_TheBodysFailureWins()
    {
        (int exit, string output) = await RunProbes();

        Assert.True(exit != 0, output);
        Assert.Contains("Failed: 3", output, StringComparison.Ordinal);
        string fact = FailureOf(output, "Fact_LeavesAReport [FAIL]");
        Assert.Contains("System.AggregateException : The test left 1 error reports", fact, StringComparison.Ordinal);
        Assert.Contains("left behind", fact, StringComparison.Ordinal);
        string row = FailureOf(output, "Theory_LeavesAReport(row: 1) [FAIL]");
        Assert.Contains("System.AggregateException : The test left 1 error reports", row, StringComparison.Ordinal);
        Assert.Contains("left behind 1", row, StringComparison.Ordinal);
        string thrown = FailureOf(output, "Fact_LeavesAReportAndThrows [FAIL]");
        Assert.Contains("System.InvalidOperationException : the body's own failure", thrown, StringComparison.Ordinal);
        Assert.DoesNotContain("AggregateException", thrown, StringComparison.Ordinal);
        Assert.DoesNotContain("left behind", thrown, StringComparison.Ordinal);
    }

    // The lines of one failed test: from its [FAIL] line up to the next test's line or the end of the run.
    private static string FailureOf(string output, string header)
    {
        string[] lines = output.Split('\n');
        int start = Array.FindIndex(lines, line => line.Contains(header, StringComparison.Ordinal));
        Assert.True(start >= 0, $"No line '{header}' in:\n{output}");
        var failure = new StringBuilder();
        for (int i = start + 1; i < lines.Length && !lines[i].Contains("[FAIL]", StringComparison.Ordinal); i++)
        {
            if (lines[i].Contains("Finished:", StringComparison.Ordinal))
            {
                break;
            }

            _ = failure.AppendLine(lines[i]);
        }

        return failure.ToString();
    }

    // Runs this assembly again, as the executable xUnit v3 builds or through the dotnet host that runs this one.
    private static async Task<(int Exit, string Output)> RunProbes()
    {
        string assembly = typeof(UiFactCheckTests).Assembly.Location;
        string host = Environment.ProcessPath!;
        var start = new ProcessStartInfo(host)
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
            UseShellExecute = false,
        };

        // Only the dotnet host takes "exec". The test's own executable has no extension on Linux and macOS, so a name taken
        // without the extension would lose ".Tests" and not match the assembly.
        if (string.Equals(Path.GetFileNameWithoutExtension(host), "dotnet", StringComparison.OrdinalIgnoreCase))
        {
            start.ArgumentList.Add("exec");
            start.ArgumentList.Add(assembly);
        }

        start.ArgumentList.Add("-class");
        start.ArgumentList.Add(typeof(UiFactCheckProbes).FullName!);
        start.ArgumentList.Add("-parallel");
        start.ArgumentList.Add("none");
        start.Environment[UiFactCheckProbes.ProbeVariable] = "1";
        using Process process = Process.Start(start)!;
        using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(2));
        Task<string> error = process.StandardError.ReadToEndAsync(timeout.Token);
        string output = await process.StandardOutput.ReadToEndAsync(timeout.Token);
        await process.WaitForExitAsync(timeout.Token);
        return (process.ExitCode, output + await error);
    }
}
