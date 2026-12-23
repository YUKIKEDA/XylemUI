using System.Diagnostics;

namespace XylemUI.Desktop.Tests;

// The groups of the parts in processes of their own (design §7, "使わない部品の動作を exe に入れない", Issue #1604). The probe makes
// each part in a headless app, which shapes text with HarfBuzz; the Linux and macOS runs have no HarfBuzz (testing.mdc), so the test
// is here, with the tests that run on Windows only.
public sealed class PartGroupsProbeTests
{
    /// <summary>
    /// Each part, made first in a process of its own, brings its group: before it, no action of the group can be made and no row
    /// names one; after it, every action can be made and the rows that name them are the rows from before the groups. An app's
    /// node that takes <c>text::Copy</c>, a type derived from the base that registers the group, brings the text group.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The probe <c>XylemUI.Fixtures.PartGroups</c>, built, with its table of the 36 parts and the app's node, each with the
    ///   prefix of its group's action names, and <c>DefaultKeyRows.txt</c>.
    ///
    /// Steps:
    /// - Run the probe with no argument under the dotnet host: it runs itself once for each entry, which makes the part in a
    ///   headless app with no window and checks it.
    ///
    /// Expected:
    /// - The exit code is 0, and the output ends with "failed: 0".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [Fact]
    public async Task EveryPart_MadeFirstInItsProcess_BringsItsRowsAndActions()
    {
#if DEBUG
        const string Configuration = "Debug";
#else
        const string Configuration = "Release";
#endif
        string probe = Path.Combine(
            RepositoryRoot(),
            "tests",
            "Fixtures",
            "XylemUI.Fixtures.PartGroups",
            "bin",
            Configuration,
            "net10.0",
            "XylemUI.Fixtures.PartGroups.dll"
        );
        var start = new ProcessStartInfo("dotnet") { RedirectStandardOutput = true, RedirectStandardError = true };
        start.ArgumentList.Add("exec");
        start.ArgumentList.Add(probe);
        CancellationToken cancel = TestContext.Current.CancellationToken;
        using Process process = Process.Start(start)!;
        Task<string> error = process.StandardError.ReadToEndAsync(cancel);
        string output = await process.StandardOutput.ReadToEndAsync(cancel);
        await process.WaitForExitAsync(cancel);

        Assert.True(process.ExitCode == 0, output + await error);
        Assert.EndsWith("failed: 0", output.TrimEnd(), StringComparison.Ordinal);
    }

    private static string RepositoryRoot()
    {
        for (DirectoryInfo? at = new(AppContext.BaseDirectory); at is not null; at = at.Parent)
        {
            if (File.Exists(Path.Combine(at.FullName, "XylemUI.slnx")))
            {
                return at.FullName;
            }
        }

        throw new InvalidOperationException("The tests run outside the repository.");
    }
}
