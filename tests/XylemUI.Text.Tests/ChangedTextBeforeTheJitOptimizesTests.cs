using System.Diagnostics;
using System.Text;

namespace XylemUI.Text.Tests;

// Runs ChangedTextAllocationTests in a child process whose JIT does not optimize: tiered compilation on, with no call counting, so
// every method stays at its first tier, as the methods of an app under the JIT are in its first frames and in a scene that ends
// before they are optimized. A search of the runtime's that allocated only in such code went unseen by the tests run with tiered
// compilation off (Issue #2489).
public sealed class ChangedTextBeforeTheJitOptimizesTests
{
    /// <summary>
    /// Laying out a text leaf whose text changed allocates nothing also in code the JIT has not optimized.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - This test assembly, and the environment variables <c>DOTNET_TieredCompilation=1</c> and <c>DOTNET_TC_CallCounting=0</c>.
    ///
    /// Steps:
    /// - Run the assembly in a child process with the variables, for the class <c>ChangedTextAllocationTests</c> alone; read its
    ///   output.
    ///
    /// Expected:
    /// - The child exits with 0, having run its two rows and failed none. Before Issue #2489 was fixed, each layout allocated
    ///   288 bytes there.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [Fact]
    public async Task LayoutOfChangedText_BeforeTheJitOptimizes_AllocatesNothing()
    {
        (int exit, string output) = await RunUnoptimized();

        Assert.True(exit == 0, output);
        Assert.Contains("Total: 2, Errors: 0, Failed: 0", output, StringComparison.Ordinal);
    }

    // Runs this assembly again, as the executable xUnit v3 builds or through the dotnet host that runs this one (as
    // UiFactCheckTests in XylemUI.Testing.Tests does).
    private static async Task<(int Exit, string Output)> RunUnoptimized()
    {
        string assembly = typeof(ChangedTextAllocationTests).Assembly.Location;
        string host = Environment.ProcessPath!;
        var start = new ProcessStartInfo(host)
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
            UseShellExecute = false,
        };

        if (string.Equals(Path.GetFileNameWithoutExtension(host), "dotnet", StringComparison.OrdinalIgnoreCase))
        {
            start.ArgumentList.Add("exec");
            start.ArgumentList.Add(assembly);
        }

        start.ArgumentList.Add("-class");
        start.ArgumentList.Add(typeof(ChangedTextAllocationTests).FullName!);
        start.ArgumentList.Add("-parallel");
        start.ArgumentList.Add("none");
        start.Environment["DOTNET_TieredCompilation"] = "1";
        start.Environment["DOTNET_TC_CallCounting"] = "0";
        using Process process = Process.Start(start)!;
        using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(2));
        Task<string> error = process.StandardError.ReadToEndAsync(timeout.Token);
        string output = await process.StandardOutput.ReadToEndAsync(timeout.Token);
        await process.WaitForExitAsync(timeout.Token);
        return (process.ExitCode, output + await error);
    }
}
