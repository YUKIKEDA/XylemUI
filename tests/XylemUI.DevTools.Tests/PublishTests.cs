using System.Diagnostics;
using System.Reflection;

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

    /// <summary>
    /// The lines that made the parts, with the full paths of the source files, are asked of the compiler in a development build only.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The project of the Counter sample, which imports what an app gets from the package.
    ///
    /// Steps:
    /// - Ask MSBuild for the features it passes to the compiler: in Debug, in Release, in Debug as <c>dotnet publish</c> evaluates it,
    ///   and in both configurations with <c>XylemUICreationPlaces</c> set.
    ///
    /// Expected:
    /// - <c>XylemUICreationPlaces</c> is among them in Debug and where the property says true, and in no other.
    /// </remarks>
    /// <param name="configuration">The configuration.</param>
    /// <param name="property">One more property, or an empty string.</param>
    /// <param name="expected">Whether the compiler is told to write the lines.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [Theory]
    [InlineData("Debug", "", true)]
    [InlineData("Release", "", false)]
    [InlineData("Debug", "-p:_IsPublishing=true", false)]
    [InlineData("Debug", "-p:XylemUICreationPlaces=false", false)]
    [InlineData("Release", "-p:XylemUICreationPlaces=true", true)]
    public async Task ABuild_HasTheLinesOfThePartsOnlyInDevelopment(string configuration, string property, bool expected)
    {
        string root = typeof(PublishTests)
            .Assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
            .Single(static a => a.Key == "XylemUI.DevToolsTests.RepositoryRoot")
            .Value!;
        var start = new ProcessStartInfo("dotnet") { RedirectStandardOutput = true, RedirectStandardError = true };
        start.ArgumentList.Add("msbuild");
        start.ArgumentList.Add(Path.Combine(root, "samples", "Counter", "Counter.csproj"));
        start.ArgumentList.Add("-getProperty:Features");
        start.ArgumentList.Add("-p:Configuration=" + configuration);
        if (property.Length > 0)
        {
            start.ArgumentList.Add(property);
        }

        using Process process = Process.Start(start)!;
        CancellationToken cancel = TestContext.Current.CancellationToken;
        Task<string> error = process.StandardError.ReadToEndAsync(cancel);
        string output = await process.StandardOutput.ReadToEndAsync(cancel);
        await process.WaitForExitAsync(cancel);

        Assert.Equal(string.Empty, await error);
        Assert.Equal(0, process.ExitCode);
        Assert.Contains("strict", output, StringComparison.Ordinal);
        Assert.Equal(expected, output.Contains("XylemUICreationPlaces", StringComparison.Ordinal));
    }
}
