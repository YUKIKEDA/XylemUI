using System.Diagnostics;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;

namespace XylemUI.HotReloadTests;

// A hot reload under the real dotnet watch (design §2.13, "ホットリロード", row H1b's end condition): the app is a headless window,
// built and run by dotnet watch in a folder of its own, and the test rewrites its source as a developer does.
public sealed class WatchTests
{
    // The first build of the watched app, with the repository's projects already built, and dotnet watch's start.
    private static readonly TimeSpan StartLimit = TimeSpan.FromMinutes(4);

    // An edit until the root printed again.
    private static readonly TimeSpan UpdateLimit = TimeSpan.FromMinutes(2);

    /// <summary>
    /// Under dotnet watch, one edit of the four kinds of the row's end condition is applied without a restart: a changed lambda, a
    /// changed child function, a signal added before the others, and a signal whose type changed. The root runs again, the signals
    /// keep their values, and only the one whose type changed starts from its first value.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The watched app (<c>WatchedApp/Program.cs</c>) in a new folder outside the repository, with a project that references
    ///   XylemUI.Testing and XylemUI's generator of this build. Its root makes the signals <c>count</c>, <c>child</c> (in a child
    ///   function) and <c>typed</c>, and prints their values, a lambda's text, and a child function's number. The app sets them to
    ///   5, 6 and 8 after the first frame.
    ///
    /// Steps:
    /// - Start <c>dotnet watch run --non-interactive</c> there; wait for the app's ready line.
    /// - Rewrite the source: the lambda's text, the child functions, a signal made before the others with 7, and <c>typed</c> made as
    ///   a string signal of "first". Wait for the root's next line.
    ///
    /// Expected:
    /// - The line has the new lambda's text and number, <c>count=5</c>, <c>child=6</c>, <c>added=7</c>, and <c>typed=first</c>; the
    ///   app was not started again, and it reported no exception. The process tree is ended in any case.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [Fact]
    public async Task DotnetWatch_AppliesTheEdits_AndKeepsTheSignals()
    {
        string folder = Path.Combine(Path.GetTempPath(), "xylemui-watch-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            string source = Path.Combine(folder, "Program.cs");
            File.Copy(Path.Combine(AppContext.BaseDirectory, "WatchedApp", "Program.cs"), source);
            File.WriteAllText(Path.Combine(folder, "WatchedApp.csproj"), Project());
            File.Copy(Path.Combine(Metadata("RepositoryRoot"), "global.json"), Path.Combine(folder, "global.json"));

            using var watch = new Watch(folder);
            CancellationToken cancel = TestContext.Current.CancellationToken;
            string first = await watch.WaitForAsync("watched: root ", StartLimit, cancel);
            _ = await watch.WaitForAsync("watched: ready", StartLimit, cancel);
            Assert.Contains("label=first count=0 child=0 added=none typed=1 mark=1", first, StringComparison.Ordinal);

            string text = File.ReadAllText(source).ReplaceLineEndings("\n");
            text = Replace(text, "added", "        int added = Signal.Create(7).Peek();");
            text = Replace(text, "typed", "        var typed = Signal.Create(\"first\");");
            text = Replace(text, "label", "        Func<string> label = () => \"second\";");
            text = Replace(text, "child", "        _ = Mark();");
            text = Replace(text, "mark", "    private static int Mark() => 2;");
            File.WriteAllText(source, text);

            string next = await watch.WaitForAsync("watched: root ", UpdateLimit, cancel);
            Assert.True(
                next.Contains("label=second count=5 child=6 added=7 typed=first mark=2", StringComparison.Ordinal),
                "The root's line after the edit was not the expected one:\n" + watch.Output
            );
            Assert.True(watch.ReadyCount == 1, "The app was started again:\n" + watch.Output);
            Assert.DoesNotContain("watched: reported", watch.Output, StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    // Puts the line between "// name: begin" and "// name: end" in place of what is there.
    private static string Replace(string text, string name, string line)
    {
        Regex marker = Marker(name);
        Assert.Matches(marker, text);
        return marker.Replace(text, m => m.Groups["begin"].Value + line + "\n" + m.Groups["end"].Value, 1);
    }

    private static Regex Marker(string name) =>
        new($"(?<begin>[ ]*// {name}: begin\\n)(?:.*\\n)??(?<end>[ ]*// {name}: end)", RegexOptions.CultureInvariant);

    // The watched app's project: XylemUI.Testing and the generator as this build left them, not built again, and XylemUI.Core's
    // targets, as the package gives them to an app.
    private static string Project()
    {
        string root = Metadata("RepositoryRoot");
        string configuration = Metadata("Configuration");
        string testing = Path.Combine(root, "src", "XylemUI.Testing", "XylemUI.Testing.csproj");
        string generator = Path.Combine(root, "src", "XylemUI.Generators", "bin", configuration, "netstandard2.0", "XylemUI.Generators.dll");
        string targets = Path.Combine(root, "src", "XylemUI.Core", "XylemUI.Core.targets");
        return $"""
            <Project Sdk="Microsoft.NET.Sdk">
              <PropertyGroup>
                <OutputType>Exe</OutputType>
                <TargetFramework>net10.0</TargetFramework>
                <ImplicitUsings>enable</ImplicitUsings>
                <Nullable>enable</Nullable>
                <BuildProjectReferences>false</BuildProjectReferences>
                <UseSharedCompilation>false</UseSharedCompilation>
              </PropertyGroup>
              <!--
                Every reference, also the ones the SDK adds from XylemUI.Testing's, is read from the configuration this test was built
                in: the app's own build is Debug, for the hot reload, and builds none of them (BuildProjectReferences).
              -->
              <ItemDefinitionGroup>
                <ProjectReference>
                  <SetConfiguration>Configuration={configuration}</SetConfiguration>
                </ProjectReference>
              </ItemDefinitionGroup>
              <ItemGroup>
                <ProjectReference Include="{testing}" />
                <Analyzer Include="{generator}" />
              </ItemGroup>
              <Import Project="{targets}" />
            </Project>
            """;
    }

    private static string Metadata(string key) =>
        typeof(WatchTests).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>().Single(a => a.Key == "XylemUI.HotReloadTests." + key).Value
        ?? throw new InvalidOperationException("The metadata " + key + " has no value.");

    // dotnet watch in the folder, whose output the test reads line by line; disposing it ends the process tree.
    private sealed class Watch : IDisposable
    {
        private readonly Process _process;
        private readonly Lock _gate = new();
        private readonly StringBuilder _output = new();
        private readonly List<string> _lines = [];
        private readonly SemaphoreSlim _arrived = new(0);
        private int _read;

        public Watch(string folder)
        {
            var start = new ProcessStartInfo(Environment.GetEnvironmentVariable("DOTNET_HOST_PATH") ?? "dotnet")
            {
                WorkingDirectory = folder,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
            };
            foreach (string argument in new[] { "watch", "run", "--non-interactive" })
            {
                start.ArgumentList.Add(argument);
            }

            // The test host's MSBuild variables would point the child's build at the host's MSBuild; the build servers would outlive
            // the process tree.
            foreach (string name in start.Environment.Keys.Where(k => k.StartsWith("MSBuild", StringComparison.OrdinalIgnoreCase)).ToList())
            {
                _ = start.Environment.Remove(name);
            }

            start.Environment["MSBUILDDISABLENODEREUSE"] = "1";
            start.Environment["DOTNET_CLI_TELEMETRY_OPTOUT"] = "1";
            start.Environment["DOTNET_NOLOGO"] = "1";
            start.Environment["DOTNET_WATCH_SUPPRESS_EMOJIS"] = "1";
            start.Environment["DOTNET_WATCH_SUPPRESS_LAUNCH_BROWSER"] = "1";
            _process = new Process { StartInfo = start };
            _process.OutputDataReceived += (_, e) => Add(e.Data);
            _process.ErrorDataReceived += (_, e) => Add(e.Data);
            _ = _process.Start();
            _process.BeginOutputReadLine();
            _process.BeginErrorReadLine();
        }

        public string Output
        {
            get
            {
                lock (_gate)
                {
                    return _output.ToString();
                }
            }
        }

        public int ReadyCount
        {
            get
            {
                lock (_gate)
                {
                    return _lines.Count(l => l.StartsWith("watched: ready", StringComparison.Ordinal));
                }
            }
        }

        // The next line, after those read before, that starts with the prefix; fails with dotnet watch's output when the time is up,
        // the process ended, or a build failed.
        public async Task<string> WaitForAsync(string prefix, TimeSpan limit, CancellationToken cancel)
        {
            long start = Stopwatch.GetTimestamp();
            while (true)
            {
                lock (_gate)
                {
                    while (_read < _lines.Count)
                    {
                        string line = _lines[_read++];
                        if (line.StartsWith(prefix, StringComparison.Ordinal))
                        {
                            return line;
                        }

                        // A build that failed waits for an edit that fixes it: the test ends at once, with what dotnet watch wrote.
                        if (
                            line.Contains("Build FAILED", StringComparison.Ordinal)
                            || line.Contains("Fix the error to continue", StringComparison.Ordinal)
                        )
                        {
                            Assert.Fail($"dotnet watch's build failed while the test waited for \"{prefix}\". dotnet watch wrote:\n{Output}");
                        }
                    }
                }

                TimeSpan left = limit - Stopwatch.GetElapsedTime(start);
                if (left <= TimeSpan.Zero || _process.HasExited)
                {
                    Assert.Fail($"No line starting with \"{prefix}\" within {limit} (exited: {_process.HasExited}). dotnet watch wrote:\n{Output}");
                }

                _ = await _arrived.WaitAsync(left < TimeSpan.FromSeconds(1) ? left : TimeSpan.FromSeconds(1), cancel);
            }
        }

        public void Dispose()
        {
            if (!_process.HasExited)
            {
                _process.Kill(entireProcessTree: true);
                _ = _process.WaitForExit(TimeSpan.FromSeconds(30));
            }

            _process.Dispose();
            _arrived.Dispose();
        }

        private void Add(string? line)
        {
            if (line is null)
            {
                return;
            }

            lock (_gate)
            {
                _ = _output.AppendLine(line);
                _lines.Add(line);
            }

            _ = _arrived.Release();
        }
    }
}
