using System.Diagnostics;

namespace XylemUI.DevToolsTests;

// What a publish does to the tools (design §12.6, "普通の発行から外す"), on a program published by this project's build: with no window.
public sealed class PublishTests
{
    /// <summary>
    /// A program whose Main enables the tools opens the pipe when its publish asked for them, and does not when it did not.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - <c>XylemUI.Fixtures.DevToolsPublish</c>, published for the JIT without a property (<c>default</c>) and with
    ///   <c>XylemUIDevToolsSupport=true</c> (<c>kept</c>): it enables the tools, starts them, and tries to connect to its own pipe.
    ///
    /// Steps:
    /// - Run each.
    ///
    /// Expected:
    /// - "closed" from the first, "open" from the second; both end with 0.
    /// </remarks>
    /// <param name="publish">The folder of the publish.</param>
    /// <param name="expected">What the program prints.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [Theory]
    [InlineData("default", "closed")]
    [InlineData("kept", "open")]
    public async Task APublishedApp_OpensThePipeOnlyWhenAsked(string publish, string expected)
    {
        string program = Path.Combine(AppContext.BaseDirectory, "published", publish, "XylemUI.Fixtures.DevToolsPublish.dll");
        var start = new ProcessStartInfo("dotnet") { RedirectStandardOutput = true, RedirectStandardError = true };
        start.ArgumentList.Add(program);
        using Process process = Process.Start(start)!;
        CancellationToken cancel = TestContext.Current.CancellationToken;
        Task<string> error = process.StandardError.ReadToEndAsync(cancel);
        string output = await process.StandardOutput.ReadToEndAsync(cancel);
        await process.WaitForExitAsync(cancel);

        Assert.Equal(string.Empty, await error);
        Assert.Equal(expected, output.Trim());
        Assert.Equal(0, process.ExitCode);
    }
}
