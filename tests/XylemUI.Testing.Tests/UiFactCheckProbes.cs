using XylemUI.Testing.XUnit;

namespace XylemUI.Testing.Tests;

/// <summary>
/// Tests that fail on purpose, so that <see cref="UiFactCheckTests"/> can see how xUnit itself reports them: they run only in the
/// child process that <see cref="UiFactCheckTests"/> starts, with <see cref="ProbeVariable"/> set, and are skipped otherwise.
/// </summary>
public sealed class UiFactCheckProbes
{
    /// <summary>
    /// The environment variable that turns the probes on.
    /// </summary>
    public const string ProbeVariable = "XYLEMUI_UIFACT_PROBE";

    private const string Skipped = "Fails on purpose; run only by UiFactCheckTests in a child process.";

    /// <summary>
    /// Gets a value indicating whether the probes run: only in the child process.
    /// </summary>
    public static bool Requested => Environment.GetEnvironmentVariable(ProbeVariable) == "1";

    /// <summary>
    /// Leaves a report it does not take.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The child process of <see cref="UiFactCheckTests"/>.
    ///
    /// Steps:
    /// - Make an effect that throws "left behind", and end.
    ///
    /// Expected:
    /// - xUnit fails the test with the check's <see cref="AggregateException"/>.
    /// </remarks>
    [UiFact(Skip = Skipped, SkipUnless = nameof(Requested))]
    public void Fact_LeavesAReport()
    {
        using Effect effect = Effect.Create(() => throw new FormatException("left behind"));
    }

    /// <summary>
    /// Leaves a report it does not take, and then throws.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The child process of <see cref="UiFactCheckTests"/>.
    ///
    /// Steps:
    /// - Make an effect that throws "left behind", then throw "the body's own failure".
    ///
    /// Expected:
    /// - xUnit fails the test with the body's exception only.
    /// </remarks>
    [UiFact(Skip = Skipped, SkipUnless = nameof(Requested))]
    public void Fact_LeavesAReportAndThrows()
    {
        using Effect effect = Effect.Create(() => throw new FormatException("left behind"));
        throw new InvalidOperationException("the body's own failure");
    }

    /// <summary>
    /// A row that leaves a report it does not take.
    /// </summary>
    /// <param name="row">The row's number.</param>
    /// <remarks>
    /// Preconditions:
    /// - The child process of <see cref="UiFactCheckTests"/>.
    ///
    /// Steps:
    /// - Make an effect that throws "left behind" with the row's number, and end.
    ///
    /// Expected:
    /// - xUnit fails the row with the check's <see cref="AggregateException"/>.
    /// </remarks>
    [UiTheory(Skip = Skipped, SkipUnless = nameof(Requested))]
    [InlineData(1)]
    public void Theory_LeavesAReport(int row)
    {
        using Effect effect = Effect.Create(() => throw new FormatException($"left behind {row}"));
    }
}
