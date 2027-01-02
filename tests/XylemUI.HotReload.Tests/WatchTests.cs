using System.Diagnostics;
using System.Globalization;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace XylemUI.HotReloadTests;

// A hot reload under the real dotnet watch (design §2.13, "ホットリロード", row H1b's end condition): the app is a headless window,
// built and run by dotnet watch in a folder of its own, and the test rewrites its source as a developer does.
public sealed class WatchTests
{
    // The usings that the SDK gives an app with ImplicitUsings, as the watched app's project has.
    private const string ImplicitUsings = """
        global using System;
        global using System.Collections.Generic;
        global using System.IO;
        global using System.Linq;
        global using System.Net.Http;
        global using System.Threading;
        global using System.Threading.Tasks;
        """;

    // The name under which XylemUI.Core and XylemUI.Testing show the watched app the line of its box.
    private const string WatchedAssembly = "XylemUI.HotReload.WatchedApp";

    // The first build of the watched app, with the repository's projects already built, and dotnet watch's start.
    private static readonly TimeSpan StartLimit = TimeSpan.FromMinutes(4);

    // An edit until the root printed again.
    private static readonly TimeSpan UpdateLimit = TimeSpan.FromMinutes(2);

    // The edits, in the order they are made, of the lines between the markers: a signal added before the others, a signal whose type
    // changed, a changed lambda, and the child functions.
    private static readonly (string Name, string Line)[] Edits =
    [
        ("added", "        int added = Signal.Create(7).Get();"),
        ("typed", "        var typed = Signal.Create(\"first\");"),
        ("label", "        Func<string> label = () => \"second\";"),
        ("child", "        _ = Mark();"),
        ("mark", "    private static int Mark() => 2;"),
    ];

    private static readonly CSharpParseOptions Parse = new(LanguageVersion.Latest);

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
    ///   5, 6 and 8 after the first frame. The root's box is made by a function that no edit touches, at the end of the file; the app
    ///   prints the line that made it.
    ///
    /// Steps:
    /// - Start <c>dotnet watch --verbose run --non-interactive</c> there; wait for the app's ready line and for dotnet watch's line
    ///   that it waits for changes.
    /// - Rewrite the source: the lambda's text, the child functions, a signal made before the others with 7, and <c>typed</c> made as
    ///   a string signal of "first". Wait for the root's next line.
    ///
    /// Expected:
    /// - The line has the new lambda's text and number, <c>count=5</c>, <c>child=6</c>, <c>added=7</c>, and <c>typed=first</c>; the
    ///   app was not started again, and it reported no exception. The process tree is ended in any case.
    /// - The line that made the box is the one the source has before the edit, and after it the one a line further down.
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
            string made = await watch.WaitForAsync("watched: made ", StartLimit, cancel);
            _ = await watch.WaitForAsync("watched: ready", StartLimit, cancel);

            // dotnet watch starts to watch the files after it launched the app, and the app can be ready first (on Linux): an edit
            // before that is not seen.
            await watch.WaitForWatchingAsync(StartLimit, cancel);
            Assert.Contains("label=first count=0 child=0 added=none typed=1 mark=1", first, StringComparison.Ordinal);

            List<string> versions = Versions(File.ReadAllText(source));
            Assert.Equal(MadeAt(versions[0]), made);
            Assert.NotEqual(MadeAt(versions[0]), MadeAt(versions[^1]));
            File.WriteAllText(source, versions[^1]);

            string next = await watch.WaitForAsync("watched: root ", UpdateLimit, cancel);
            Assert.True(
                next.Contains("label=second count=5 child=6 added=7 typed=first mark=2", StringComparison.Ordinal),
                "The root's line after the edit was not the expected one:\n" + watch.Output
            );
            Assert.Equal(MadeAt(versions[^1]), await watch.WaitForAsync("watched: made ", UpdateLimit, cancel));
            TestContext.Current.TestOutputHelper?.WriteLine(watch.Written);
            Assert.True(watch.ReadyCount == 1, "The app was started again:\n" + watch.Output);
            Assert.DoesNotContain("watched: reported", watch.Output, StringComparison.Ordinal);
        }
        finally
        {
            Remove(folder);
        }
    }

    // What the app prints of its box: the line of the source that has the call.
    private static string MadeAt(string source)
    {
        int line = 1 + source.Split('\n').Index().Single(l => l.Item.Contains("Element Part() => Box();", StringComparison.Ordinal)).Index;
        return $"watched: made Program.cs:{line} XylemUI.WatchedApp.Program.Part";
    }

    // The file the watched app writes its lines to.
    private static string LogOf(string folder) => folder + ".log";

    // The folder and the app's file, once the ended processes let go of them; what is still held is left in the temporary folder, so
    // that the test's own failure is the one reported.
    private static void Remove(string folder)
    {
        for (int attempt = 0; attempt < 20; attempt++)
        {
            try
            {
                File.Delete(LogOf(folder));
                Directory.Delete(folder, recursive: true);
                return;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                Thread.Sleep(500);
            }
        }
    }

    /// <summary>
    /// The watched app's source compiles as it is and after each edit the dotnet watch test makes, against the libraries of this
    /// build: a wrong edit fails here at once, with the compiler's messages, and not in dotnet watch's build.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The watched app's source, and the assemblies of XylemUI.Testing's output of this build with the runtime's.
    ///
    /// Steps:
    /// - Compile the source, and the source after the first edit, the first two, and so on to all of them.
    ///
    /// Expected:
    /// - Each of the six texts compiles with no error.
    /// </remarks>
    [Fact]
    public void WatchedApp_Compiles_AfterEachEdit()
    {
        string source = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "WatchedApp", "Program.cs"));
        List<string> versions = Versions(source);
        Assert.Equal(Edits.Length + 1, versions.Count);
        MetadataReference[] references = References();
        CancellationToken cancel = TestContext.Current.CancellationToken;
        for (int i = 0; i < versions.Count; i++)
        {
            var compilation = CSharpCompilation.Create(
                WatchedAssembly,
                [
                    CSharpSyntaxTree.ParseText(versions[i], Parse, cancellationToken: cancel),
                    CSharpSyntaxTree.ParseText(ImplicitUsings, Parse, cancellationToken: cancel),
                ],
                references,
                new CSharpCompilationOptions(OutputKind.ConsoleApplication, nullableContextOptions: NullableContextOptions.Enable)
            );
            Diagnostic[] errors = [.. compilation.GetDiagnostics(cancel).Where(d => d.Severity == DiagnosticSeverity.Error)];
            string after = i == 0 ? "as it is" : "after the edits up to \"" + Edits[i - 1].Name + "\"";
            Assert.True(errors.Length == 0, $"The watched app does not compile {after}:\n{string.Join("\n", errors.Select(e => e.ToString()))}");
        }
    }

    // The source as it is, then after each edit in turn: the last is what the dotnet watch test writes.
    private static List<string> Versions(string source)
    {
        string text = source.ReplaceLineEndings("\n");
        List<string> versions = [text];
        foreach ((string name, string line) in Edits)
        {
            text = Replace(text, name, line);
            versions.Add(text);
        }

        return versions;
    }

    // The assemblies the watched app compiles against: the runtime's, and XylemUI.Testing's output with the libraries it references.
    private static MetadataReference[] References()
    {
        string testing = Path.Combine(Metadata("RepositoryRoot"), "src", "XylemUI.Testing", "bin", Metadata("Configuration"), "net10.0");
        string[] runtime = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator);
        IEnumerable<string> xylem = Directory.GetFiles(testing, "XylemUI.*.dll");
        return [.. runtime.Concat(xylem).Select(path => MetadataReference.CreateFromFile(path))];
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
                <AssemblyName>{WatchedAssembly}</AssemblyName>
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
        private readonly string _log;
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

            // Verbose: what dotnet watch did after the build, when the app's lines do not come.
            foreach (string argument in new[] { "watch", "--verbose", "run", "--non-interactive" })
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

            // Beside the folder, not in it: a new file in the folder makes dotnet watch load the projects again.
            _log = LogOf(folder);
            start.Environment["XYLEMUI_WATCHED_LOG"] = _log;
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

        // dotnet watch's output, then what the app wrote to its own file: no file means the app's Main did not run.
        public string Written =>
            $"dotnet watch wrote:\n{Output}\n"
            + (File.Exists(_log) ? $"The app wrote to {_log}:\n{ReadShared(_log)}" : $"The app did not start: {_log} does not exist.");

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

        // Until dotnet watch wrote that it waits for changes, before or after the lines read so far; fails as WaitForAsync does.
        public async Task WaitForWatchingAsync(TimeSpan limit, CancellationToken cancel)
        {
            long start = Stopwatch.GetTimestamp();
            while (true)
            {
                lock (_gate)
                {
                    if (_lines.Any(l => l.StartsWith("dotnet watch : Waiting for changes", StringComparison.Ordinal)))
                    {
                        return;
                    }
                }

                TimeSpan left = limit - Stopwatch.GetElapsedTime(start);
                if (left <= TimeSpan.Zero || _process.HasExited)
                {
                    Assert.Fail($"dotnet watch did not wait for changes within {limit} (exited: {_process.HasExited}). {Written}");
                }

                _ = await _arrived.WaitAsync(left < TimeSpan.FromSeconds(1) ? left : TimeSpan.FromSeconds(1), cancel);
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
                            Assert.Fail($"dotnet watch's build failed while the test waited for \"{prefix}\". {Written}");
                        }
                    }
                }

                TimeSpan left = limit - Stopwatch.GetElapsedTime(start);
                if (left <= TimeSpan.Zero || _process.HasExited)
                {
                    Assert.Fail($"No line starting with \"{prefix}\" within {limit} (exited: {_process.HasExited}). {Written}");
                }

                _ = await _arrived.WaitAsync(left < TimeSpan.FromSeconds(1) ? left : TimeSpan.FromSeconds(1), cancel);
            }
        }

        public void Dispose()
        {
            if (!_process.HasExited)
            {
                EndTree(_process);
                _ = _process.WaitForExit(TimeSpan.FromSeconds(30));
            }

            _process.Dispose();
            _arrived.Dispose();
        }

        // The app may be writing its next line: to refuse it the file would stop the read, or the app.
        private static string ReadShared(string path)
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var reader = new StreamReader(stream);
            return reader.ReadToEnd();
        }

        // Ends the process and those below it. On macOS, Process.Kill(entireProcessTree: true) of .NET 10 stops each process before it
        // ends it; dotnet/runtime#131944 reports that the system can then send SIGHUP to the whole process group, and that GitHub's
        // runner, which is in that group, ends too. CI lost its runner in this test (Issue #2001). So there the processes are listed
        // first, and each is ended without being stopped.
        private static void EndTree(Process process)
        {
            if (!OperatingSystem.IsMacOS())
            {
                process.Kill(entireProcessTree: true);
                return;
            }

            List<int> below = Below(process.Id);
            process.Kill();
            foreach (int id in below)
            {
                try
                {
                    using var child = Process.GetProcessById(id);
                    child.Kill();
                }
                catch (ArgumentException)
                {
                    // It ended by itself after the list was made.
                }
            }
        }

        // The ids of the processes below the given one, each parent before its children.
        private static List<int> Below(int root)
        {
            using Process list = Process.Start(new ProcessStartInfo("ps", ["-Ao", "pid=,ppid="]) { RedirectStandardOutput = true })!;
            string text = list.StandardOutput.ReadToEnd();
            list.WaitForExit();
            var children = new List<(int Id, int Parent)>();
            foreach (string line in text.Split('\n', StringSplitOptions.RemoveEmptyEntries))
            {
                string[] ids = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                children.Add((int.Parse(ids[0], CultureInfo.InvariantCulture), int.Parse(ids[1], CultureInfo.InvariantCulture)));
            }

            List<int> below = [root];
            for (int i = 0; i < below.Count; i++)
            {
                below.AddRange(children.Where(c => c.Parent == below[i]).Select(c => c.Id));
            }

            below.RemoveAt(0);
            return below;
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
