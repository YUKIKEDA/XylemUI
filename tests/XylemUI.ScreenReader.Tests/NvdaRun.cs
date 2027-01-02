using System.Diagnostics;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.RegularExpressions;
using TerraFX.Interop.Windows;
using static TerraFX.Interop.Windows.Windows;

namespace XylemUI.ScreenReader.Tests;

/// <summary>
/// Runs a sample under the portable NVDA that <c>get-nvda.ps1</c> makes, sends it key steps, and reads what NVDA spoke after each
/// step from NVDA's log (its <c>Speaking [...]</c> entries). The synthesizer is NVDA's silent one, so nothing is heard.
/// </summary>
/// <remarks>
/// The sample is started first and given the foreground, then NVDA: NVDA started first dropped the sample's foreground event
/// ("Foreground took too long to change") and went on reading the window before it. NVDA starts with <c>--no-sr-flag</c>, so the
/// system's screen reader flag stays as it was, and with its own copy of <c>nvda.ini</c> in a new folder, whose language is the run's
/// locale. A run needs the desktop to itself: a window that takes the foreground stops it (build.ps1 runs this project alone, and a
/// local run holds the exclusive gate). So the tests run only when asked (<c>XYLEM_NVDA_TESTS=1</c>, or the
/// locale for one language alone, which <c>build.ps1 -ScreenReader</c> sets), on an idle desktop, and keep only what NVDA logged while the sample held the foreground, after an event of
/// the sample's process (<see cref="SpeechLog"/>).
/// </remarks>
internal static partial class NvdaRun
{
    // The longest wait for NVDA to read the window at its start, and the wait before another attempt. The first key goes when NVDA has
    // read the window, and each next one when NVDA has finished the step (StepWatch).
    private const int StartupSettleMs = 2500;

    // How often a step reads what NVDA's log gained.
    private const int PollMs = 10;

    // The time between the key-downs of a held key: Windows' fastest repeat is about 30 a second.
    private const int RepeatMs = 33;

    // The runs a test makes when another window takes the foreground.
    private const int Attempts = 3;

    // The environment variable that lets the tests run; build.ps1 -ScreenReader sets it, and CI passes that switch.
    private const string OptIn = "XYLEM_NVDA_TESTS";

    // The time NVDA and a sample get to start, and to stop before they are killed.
    private static readonly TimeSpan StartLimit = TimeSpan.FromSeconds(60);
    private static readonly TimeSpan StopLimit = TimeSpan.FromSeconds(15);

    private static readonly Dictionary<string, ushort> Keys = new(StringComparer.Ordinal)
    {
        ["tab"] = 0x09,
        ["enter"] = 0x0D,
        ["space"] = 0x20,
        ["escape"] = 0x1B,
        ["backspace"] = 0x08,
        ["up"] = 0x26,
        ["down"] = 0x28,
        ["left"] = 0x25,
        ["right"] = 0x27,
        ["home"] = 0x24,
        ["end"] = 0x23,
        ["pageup"] = 0x21,
        ["pagedown"] = 0x22,
        ["delete"] = 0x2E,
        ["shift"] = 0x10,
        ["ctrl"] = 0x11,
        ["alt"] = 0x12,
        ["period"] = 0xBE,
        ["f2"] = 0x71,
        ["f10"] = 0x79,

        // NVDA's modifier: Insert, in the desktop and the laptop layouts.
        ["nvda"] = 0x2D,
    };

    /// <summary>
    /// Runs the sample, sends the steps, and returns what NVDA spoke at the start and after each step.
    /// </summary>
    /// <param name="sample">The sample's name: its folder under <c>samples/</c> and its executable.</param>
    /// <param name="locale">
    /// The run's locale, <c>ja</c> or <c>en</c>: the sample's (<c>--locale</c>), which sets the framework's words, and NVDA's
    /// language, which sets its own words (roles, states, positions).
    /// </param>
    /// <param name="steps">
    /// The steps, comma-separated: a key chord (<c>tab</c>, <c>shift+tab</c>, <c>alt+down</c>, <c>f6</c>, a letter, a digit, or
    /// <c>nvda+&lt;key&gt;</c> with NVDA's modifier: <c>nvda+tab</c> reads the focus, and <c>nvda+period</c> the review cursor's
    /// character in the laptop layout), <c>hold:&lt;downs&gt;:&lt;chord&gt;</c>, a chord held while its last key goes down that many times,
    /// <c>drag:&lt;x&gt;:&lt;y&gt;:&lt;x&gt;:&lt;y&gt;</c>, a drag with the left button from one point of the sample's client area to another in
    /// logical pixels, <c>wheel:&lt;x&gt;:&lt;y&gt;:&lt;notches&gt;</c>, a turn of the wheel down over a point, at most 273 notches,
    /// <c>hwheel:&lt;x&gt;:&lt;y&gt;:&lt;notches&gt;</c>, a turn of the sideways wheel to the right over a point, at most 273 notches,
    /// or <c>wait:&lt;ms&gt;</c>.
    /// </param>
    /// <param name="test">The test's name, which names the log in NvdaLogs with the locale.</param>
    /// <returns>The speech, by step.</returns>
    public static SpeechLog Run(string sample, string locale, string steps, [CallerMemberName] string test = "") =>
        Run(sample, locale, steps, [], test);

    /// <summary>
    /// Runs the sample, sends the steps, and returns what NVDA spoke at the start and after each step. Fails when a step of
    /// <see cref="KeySteps.AddUntilSaid"/> ended without an utterance that it waited for.
    /// </summary>
    /// <param name="sample">The sample's name: its folder under <c>samples/</c> and its executable.</param>
    /// <param name="locale">The run's locale, <c>ja</c> or <c>en</c> (<see cref="Run(string, string, string, string)"/>).</param>
    /// <param name="keys">The steps, made for the same locale.</param>
    /// <param name="test">The test's name, which names the log in NvdaLogs with the locale.</param>
    /// <returns>The speech, by step.</returns>
    public static SpeechLog Run(string sample, string locale, KeySteps keys, [CallerMemberName] string test = "") =>
        Run(sample, locale, keys, [], test);

    /// <summary>
    /// The same, with more arguments of the sample after its locale.
    /// </summary>
    /// <param name="sample">The sample's name: its folder under <c>samples/</c> and its executable.</param>
    /// <param name="locale">The run's locale, <c>ja</c> or <c>en</c> (<see cref="Run(string, string, string, string)"/>).</param>
    /// <param name="keys">The steps, made for the same locale.</param>
    /// <param name="arguments">The sample's arguments after <c>--locale</c>, such as <c>--wide</c>.</param>
    /// <param name="test">The test's name, which names the log in NvdaLogs with the locale.</param>
    /// <returns>The speech, by step.</returns>
    public static SpeechLog Run(string sample, string locale, KeySteps keys, IReadOnlyList<string> arguments, [CallerMemberName] string test = "")
    {
        SpeechLog log = Run(sample, locale, keys.Text, arguments, keys.Awaited, test);
        foreach ((int step, string[] utterances) in keys.Awaited)
        {
            foreach (string utterance in utterances)
            {
                log.AssertSaid(step, utterance);
            }
        }

        return log;
    }

    /// <summary>
    /// Runs the sample with more arguments after its locale, sends the steps, and returns what NVDA spoke at the start and after
    /// each step.
    /// </summary>
    /// <param name="sample">The sample's name: its folder under <c>samples/</c> and its executable.</param>
    /// <param name="locale">The run's locale, <c>ja</c> or <c>en</c> (<see cref="Run(string, string, string, string)"/>).</param>
    /// <param name="steps">The steps (<see cref="Run(string, string, string, string)"/>).</param>
    /// <param name="arguments">The sample's arguments after <c>--locale</c>, such as <c>--wide</c>.</param>
    /// <param name="test">The test's name, which names the log in NvdaLogs with the locale.</param>
    /// <returns>The speech, by step.</returns>
    public static SpeechLog Run(string sample, string locale, string steps, IReadOnlyList<string> arguments, [CallerMemberName] string test = "") =>
        Run(sample, locale, steps, arguments, new Dictionary<int, string[]>(), test);

    private static SpeechLog Run(
        string sample,
        string locale,
        string steps,
        IReadOnlyList<string> arguments,
        IReadOnlyDictionary<int, string[]> awaited,
        string test
    )
    {
        if (locale is not ("ja" or "en"))
        {
            throw new ArgumentException($"The locale '{locale}' is neither ja nor en.", nameof(locale));
        }

        // Opt-in: a run takes the keyboard and the foreground, and a person at the desktop stops it and is logged by NVDA.
        // A locale instead of 1 runs the cases of that language alone: CI runs the two languages in two jobs.
        string? asked = Environment.GetEnvironmentVariable(OptIn);
        if (asked != "1" && asked != locale)
        {
            Assert.Skip($"The NVDA tests run with {OptIn}=1, or {OptIn}={locale} for this language (build.ps1 -ScreenReader), on an idle desktop.");
        }

        string[] parsed = [.. steps.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)];
        foreach (string step in parsed)
        {
            if (step.StartsWith("drag:", StringComparison.Ordinal))
            {
                _ = ToDrag(step);
            }
            else if (step.StartsWith("wheel:", StringComparison.Ordinal) || step.StartsWith("hwheel:", StringComparison.Ordinal))
            {
                _ = ToWheel(step);
            }
            else if (!step.StartsWith("wait:", StringComparison.Ordinal))
            {
                _ = ToStep(step);
            }
        }

        // A window of a person at the machine can take the foreground; such a run reads nothing about the sample, and runs again.
        for (int attempt = 1; ; attempt++)
        {
            SpeechLog speech = RunOnce(sample, locale, arguments, parsed, awaited, test, out string? lost);
            if (lost is null)
            {
                return speech;
            }

            if (attempt == Attempts)
            {
                speech.Fail($"{lost} (attempt {attempt} of {Attempts})");
            }

            Thread.Sleep(StartupSettleMs);
        }
    }

    private static SpeechLog RunOnce(
        string sample,
        string locale,
        IReadOnlyList<string> arguments,
        string[] parsed,
        IReadOnlyDictionary<int, string[]> awaited,
        string test,
        out string? lost
    )
    {
        lost = null;
        string root = RepositoryRoot();
        string nvda = Path.Combine(PortableFolder(root), "nvda.exe");
        string exe = Path.Combine(root, "samples", sample, "bin", Configuration, "net10.0-windows10.0.22000.0", sample + ".exe");
        Assert.True(File.Exists(exe), $"{exe} is not built.");
        Assert.False(IsNvdaRunning(nvda), "An NVDA is running already; a run quits only the NVDA it starts.");

        // A failed test writes the lines of NVDA's log that belong to the sample here; NVDA's own log stays in the temporary folder,
        // which goes when the run ends, since it holds what NVDA read of other windows and the keys typed in them.
        string kept = Path.Combine(AppContext.BaseDirectory, "NvdaLogs", test + "." + locale + ".log");
        if (File.Exists(kept))
        {
            File.Delete(kept);
        }

        string config = Path.Combine(Path.GetTempPath(), "xylem-nvda-" + Guid.NewGuid().ToString("N"));
        string log = Path.Combine(config, "nvda.log");
        Directory.CreateDirectory(config);
        try
        {
            WriteSettings(config, locale);
            Exception? failed = Drive(
                sample,
                locale,
                arguments,
                parsed,
                awaited,
                exe,
                nvda,
                config,
                log,
                out List<(DateTime Time, int Step)> marks,
                out (int Sample, int Reader) process,
                out Dictionary<int, string> unsettled,
                out lost
            );
            SpeechLog speech = SpeechLog.Read(sample, locale, parsed, log, kept, marks, process.Sample, process.Reader, unsettled);
            speech.WriteSummary(test, Environment.GetEnvironmentVariable("GITHUB_STEP_SUMMARY"));
            if (failed is not null)
            {
                speech.Fail(failed.Message);
            }

            return speech;
        }
        finally
        {
            Directory.Delete(config, recursive: true);
        }
    }

    // Starts the sample and NVDA, sends the steps, and stops both. A step's mark turns to -1 when the sample did not hold the
    // foreground to its end: what NVDA logged then may be another window's.
    private static Exception? Drive(
        string sample,
        string locale,
        IReadOnlyList<string> arguments,
        string[] parsed,
        IReadOnlyDictionary<int, string[]> awaited,
        string exe,
        string nvda,
        string config,
        string log,
        out List<(DateTime Time, int Step)> marks,
        out (int Sample, int Reader) process,
        out Dictionary<int, string> unsettled,
        out string? lost
    )
    {
        lost = null;
        marks = [];
        unsettled = [];
        process = (0, 0);
        StreamReader? tail = null;
        Exception? failed = null;
        Process? app = null;
        Process? reader = null;
        try
        {
            // The sample takes its locale from the argument, not from the user's languages, which are English alone on a CI runner
            // (Windows has no Japanese UI language there without a 28-minute install).
            app = Process.Start(
                new ProcessStartInfo(exe, ["--locale", locale, .. arguments])
                {
                    UseShellExecute = false,
                    WorkingDirectory = Path.GetDirectoryName(exe),
                }
            )!;
            process.Sample = app.Id;
            HWND window = MainWindow(app);
            BringToFront(window, (uint)app.Id);

            // The pointer goes to the screen's corner: a toast pauses its time under the pointer, which a runner can leave anywhere.
            _ = SetCursorPos(0, 0);

            marks.Add((DateTime.Now, 0));
            var start = new ProcessStartInfo(nvda) { UseShellExecute = false };
            foreach (string argument in (string[])["-m", "--no-sr-flag", "--config-path=" + config, "--log-file=" + log, "--log-level=10"])
            {
                start.ArgumentList.Add(argument);
            }

            reader = Process.Start(start)!;
            process.Reader = reader.Id;
            WaitForLog(reader, log, "NVDA initialized");
            tail = new StreamReader(new FileStream(log, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete), Encoding.UTF8);
            var step = new StepWatch();
            var clock = Stopwatch.StartNew();
            app.Refresh();
            step.StartWindow(app.MainWindowTitle, clock.Elapsed);
            step.Feed(tail.ReadToEnd(), clock.Elapsed);
            while (!step.IsDone(clock.Elapsed) && clock.ElapsedMilliseconds < StartupSettleMs)
            {
                Thread.Sleep(PollMs);
                step.Feed(tail.ReadToEnd(), clock.Elapsed);
            }

            string waited = step.IsDone(clock.Elapsed) ? "it had read the window" : $"it still waited for {step.Waiting}";
            TestContext.Current.TestOutputHelper?.WriteLine(
                string.Create(CultureInfo.InvariantCulture, $"The first key went {clock.ElapsedMilliseconds} ms after NVDA started: {waited}.")
            );

            for (int i = 0; i < parsed.Length; i++)
            {
                if (ForegroundProcess() != (uint)app.Id)
                {
                    lost = $"{sample} lost the foreground before step {i + 1} ({parsed[i]}) to another window.";
                    break;
                }

                marks.Add((DateTime.Now, i + 1));
                if (parsed[i].StartsWith("wait:", StringComparison.Ordinal))
                {
                    Thread.Sleep(int.Parse(parsed[i].AsSpan(5), CultureInfo.InvariantCulture));
                    continue;
                }

                step.Feed(tail.ReadToEnd(), clock.Elapsed);
                TimeSpan sent = clock.Elapsed;
                string[]? until = awaited.GetValueOrDefault(i + 1);
                if (parsed[i].StartsWith("drag:", StringComparison.Ordinal))
                {
                    // NVDA logs no input for a drag: the step runs from the release.
                    SendDrag(window, ToDrag(parsed[i]));
                    step.Start(clock.Elapsed, isKey: false, until);
                }
                else if (parsed[i].StartsWith("wheel:", StringComparison.Ordinal))
                {
                    SendWheel(window, ToWheel(parsed[i]), across: false);
                    step.Start(clock.Elapsed, isKey: false, until);
                }
                else if (parsed[i].StartsWith("hwheel:", StringComparison.Ordinal))
                {
                    SendWheel(window, ToWheel(parsed[i]), across: true);
                    step.Start(clock.Elapsed, isKey: false, until);
                }
                else
                {
                    step.Start(sent, awaited: until);
                    (ushort[] chord, int downs) = ToStep(parsed[i]);
                    SendChord(chord, downs);
                }

                while (true)
                {
                    Thread.Sleep(PollMs);
                    step.Feed(tail.ReadToEnd(), clock.Elapsed);
                    if (step.IsDone(clock.Elapsed))
                    {
                        break;
                    }

                    if (step.IsOver(clock.Elapsed))
                    {
                        unsettled[i + 1] = step.Waiting;
                        break;
                    }
                }

                if (i == 0)
                {
                    string end = unsettled.ContainsKey(1) ? $"did not finish: it waited for {step.Waiting}" : "finished";
                    TestContext.Current.TestOutputHelper?.WriteLine(
                        string.Create(CultureInfo.InvariantCulture, $"The first key {end} ({(clock.Elapsed - sent).TotalMilliseconds:0} ms).")
                    );
                }
            }

            if (lost is null && ForegroundProcess() != (uint)app.Id)
            {
                lost = $"{sample} lost the foreground to another window after the last step.";
            }
        }
        catch (Exception exception)
        {
            // The speech up to the failure goes with it, as the speech of a failed assertion does.
            failed = exception;
        }
        finally
        {
            tail?.Dispose();
            if (marks.Count > 0)
            {
                if (lost is not null || app is null || ForegroundProcess() != (uint)app.Id)
                {
                    marks[^1] = (marks[^1].Time, -1);
                }

                marks.Add((DateTime.Now, -1));
            }

            if (app is not null)
            {
                Stop(app, () => app.CloseMainWindow());
                app.Dispose();
            }

            if (reader is not null)
            {
                Stop(reader, () => Quit(nvda));
                reader.Dispose();
            }
        }

        return failed;
    }

    // nvda.ini's settings, with [general]'s language set to the run's locale: NVDA speaks its own words in its language, not the
    // sample's or the system's.
    private static void WriteSettings(string config, string locale)
    {
        var text = new StringBuilder();
        foreach (string line in File.ReadLines(Path.Combine(AppContext.BaseDirectory, "nvda.ini")))
        {
            _ = text.Append(line).Append('\n');
            if (line.Trim() == "[general]")
            {
                _ = text.Append("\tlanguage = ").Append(locale).Append('\n');
            }
        }

        File.WriteAllText(Path.Combine(config, "nvda.ini"), text.ToString());
    }

    private static string Configuration =>
#if DEBUG
        "Debug";
#else
        "Release";
#endif

    private static string RepositoryRoot()
    {
        for (DirectoryInfo? at = new(AppContext.BaseDirectory); at is not null; at = at.Parent)
        {
            if (File.Exists(Path.Combine(at.FullName, "XylemUI.slnx")))
            {
                return at.FullName;
            }
        }

        throw new InvalidOperationException("No XylemUI.slnx above " + AppContext.BaseDirectory + ".");
    }

    // vendor/.cache/nvda-<version>, which get-nvda.ps1 makes from nvda.lock; a test fails without it, it does not skip.
    private static string PortableFolder(string root)
    {
        string script = Path.Combine(root, "tests", "XylemUI.ScreenReader.Tests", "get-nvda.ps1");
        string? version = null;
        foreach (string line in File.ReadLines(Path.Combine(root, "tests", "XylemUI.ScreenReader.Tests", "nvda.lock")))
        {
            if (line.StartsWith("version ", StringComparison.Ordinal))
            {
                version = line["version ".Length..].Trim();
            }
        }

        Assert.NotNull(version);
        string folder = Path.Combine(root, "vendor", ".cache", "nvda-" + version);
        Assert.True(File.Exists(Path.Combine(folder, "nvda.exe")), $"No NVDA in {folder}: run pwsh -File {script} (build.ps1 runs it).");
        return folder;
    }

    private static bool IsNvdaRunning(string nvda)
    {
        // nvda.exe -k exits with 0 while an NVDA runs.
        using Process check = Process.Start(new ProcessStartInfo(nvda, "-k") { UseShellExecute = false })!;
        Assert.True(check.WaitForExit(StopLimit), "nvda.exe -k did not end.");
        return check.ExitCode == 0;
    }

    private static HWND MainWindow(Process app)
    {
        var watch = Stopwatch.StartNew();
        while (true)
        {
            app.Refresh();
            if (app.MainWindowHandle != 0)
            {
                return (HWND)app.MainWindowHandle;
            }

            Assert.False(app.HasExited, $"The sample exited at start with code {(app.HasExited ? app.ExitCode : 0)}.");
            Assert.True(watch.Elapsed < StartLimit, "The sample showed no window.");
            Thread.Sleep(100);
        }
    }

    private static void WaitForLog(Process reader, string log, string text)
    {
        var watch = Stopwatch.StartNew();
        while (!(File.Exists(log) && ReadShared(log).Contains(text, StringComparison.Ordinal)))
        {
            Assert.False(reader.HasExited, $"NVDA exited at start with code {(reader.HasExited ? reader.ExitCode : 0)}.");
            Assert.True(watch.Elapsed < StartLimit, $"NVDA logged no \"{text}\".");
            Thread.Sleep(100);
        }
    }

    internal static string ReadShared(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var text = new StreamReader(stream, Encoding.UTF8);
        return text.ReadToEnd();
    }

    private static void Stop(Process process, Action ask)
    {
        if (!process.HasExited)
        {
            ask();
            if (!process.WaitForExit(StopLimit))
            {
                process.Kill(entireProcessTree: true);
                process.WaitForExit();
            }
        }
    }

    // nvda.exe -q asks the running NVDA to quit.
    private static void Quit(string nvda)
    {
        using Process? quit = Process.Start(new ProcessStartInfo(nvda, "-q") { UseShellExecute = false });
        _ = quit?.WaitForExit(StopLimit);
    }

    // A step's keys, and how many times the last goes down: a chord, or "hold:<downs>:<chord>" for a held one.
    private static (ushort[] Chord, int Downs) ToStep(string step)
    {
        string[] parts = step.Split(':');
        return parts is ["hold", { } downs, { } held]
            ? (ToChord(held), int.Parse(downs, NumberStyles.None, CultureInfo.InvariantCulture))
            : (ToChord(step), 1);
    }

    // The two points of a drag step, x and y each.
    private static int[] ToDrag(string step)
    {
        int[] points = [.. step.Split(':').Skip(1).Select(static part => int.Parse(part, CultureInfo.InvariantCulture))];
        return points.Length == 4 ? points : throw new ArgumentException($"The step '{step}' is not drag:<x>:<y>:<x>:<y>.", nameof(step));
    }

    // Presses the left button at the first point, moves to the second in steps, as a hand does, and releases it. The pointer then goes
    // back to the screen's corner.
    private static unsafe void SendDrag(HWND window, int[] points)
    {
        const int Moves = 8;
        const int MoveMs = 16;
        float scale = GetDpiForWindow(window) / 96f;
        for (int i = 0; i <= Moves; i++)
        {
            float part = i / (float)Moves;
            POINT at;
            at.x = (int)((points[0] + ((points[2] - points[0]) * part)) * scale);
            at.y = (int)((points[1] + ((points[3] - points[1]) * part)) * scale);
            _ = ClientToScreen(window, &at);
            _ = SetCursorPos(at.x, at.y);
            Thread.Sleep(MoveMs);
            if (i == 0)
            {
                Button(MOUSEEVENTF.MOUSEEVENTF_LEFTDOWN);
                Thread.Sleep(MoveMs);
            }
        }

        Button(MOUSEEVENTF.MOUSEEVENTF_LEFTUP);
        Thread.Sleep(MoveMs);
        _ = SetCursorPos(0, 0);

        static void Button(int flags)
        {
            INPUT input = default;
            input.type = INPUT.INPUT_MOUSE;
            input.mi.dwFlags = (uint)flags;
            if (SendInput(1, &input, sizeof(INPUT)) != 1)
            {
                throw new InvalidOperationException("The desktop refused the mouse's button.");
            }
        }
    }

    // The point of a wheel step, x and y, and the notches.
    private static int[] ToWheel(string step)
    {
        // The message holds 16 bits, 120 for a notch.
        const int Most = short.MaxValue / 120;
        int[] parts = [.. step.Split(':').Skip(1).Select(static part => int.Parse(part, CultureInfo.InvariantCulture))];
        return parts is [_, _, > 0 and <= Most]
            ? parts
            : throw new ArgumentException($"The step '{step}' is not wheel:<x>:<y>:<1 to {Most}> or hwheel:<x>:<y>:<1 to {Most}>.", nameof(step));
    }

    // Turns the wheel down, or the sideways wheel to the right, over the point, and puts the pointer back in the screen's corner when
    // the window has taken the turn.
    private static unsafe void SendWheel(HWND window, int[] turn, bool across)
    {
        const int TakeMs = 100;
        float scale = GetDpiForWindow(window) / 96f;
        POINT at;
        at.x = (int)(turn[0] * scale);
        at.y = (int)(turn[1] * scale);
        _ = ClientToScreen(window, &at);
        _ = SetCursorPos(at.x, at.y);
        INPUT input = default;
        input.type = INPUT.INPUT_MOUSE;

        // WM_MOUSEWHEEL counts a turn toward the user as negative, and WM_MOUSEHWHEEL a turn to the right as positive.
        input.mi.dwFlags = across ? (uint)MOUSEEVENTF.MOUSEEVENTF_HWHEEL : (uint)MOUSEEVENTF.MOUSEEVENTF_WHEEL;
        input.mi.mouseData = unchecked((uint)((across ? 120 : -120) * turn[2]));
        if (SendInput(1, &input, sizeof(INPUT)) != 1)
        {
            throw new InvalidOperationException("The desktop refused the mouse's wheel.");
        }

        Thread.Sleep(TakeMs);
        _ = SetCursorPos(0, 0);
    }

    private static ushort[] ToChord(string chord)
    {
        string[] parts = chord.ToLowerInvariant().Split('+');
        var codes = new ushort[parts.Length];
        for (int i = 0; i < parts.Length; i++)
        {
            string part = parts[i];
            if (Keys.TryGetValue(part, out ushort code))
            {
                codes[i] = code;
            }
            else if (FunctionKey().Match(part) is { Success: true } function)
            {
                codes[i] = (ushort)(0x6F + int.Parse(function.Groups[1].Value, CultureInfo.InvariantCulture));
            }
            else if (part.Length == 1 && char.IsAsciiLetterOrDigit(part[0]))
            {
                codes[i] = char.ToUpperInvariant(part[0]);
            }
            else
            {
                throw new ArgumentException($"Unknown key '{part}' in the step '{chord}'.", nameof(chord));
            }
        }

        return codes;
    }

    [GeneratedRegex("^f([1-9]|1[0-2])$")]
    private static partial Regex FunctionKey();

    // Arrows, Insert, Delete, Home, End, Page Up, and Page Down are extended keys.
    private static bool IsExtended(ushort key) => key is (>= 0x21 and <= 0x28) or 0x2D or 0x2E;

    // A held chord sends the last key's downs apart, as the keyboard repeats it; a chord pressed once goes in one call, so that no
    // other input comes between its keys.
    private static void SendChord(ushort[] keys, int downs)
    {
        INPUT[] down = [.. keys.Select(static key => Key(key, up: false))];
        INPUT[] up = [.. keys.Reverse().Select(static key => Key(key, up: true))];
        if (downs == 1)
        {
            Send([.. down, .. up]);
            return;
        }

        Send(down);
        for (int i = 1; i < downs; i++)
        {
            Thread.Sleep(RepeatMs);
            Send([down[^1]]);
        }

        Send(up);
    }

    private static unsafe void Send(INPUT[] inputs)
    {
        fixed (INPUT* first = inputs)
        {
            uint sent = SendInput((uint)inputs.Length, first, sizeof(INPUT));
            Assert.Equal((uint)inputs.Length, sent);
        }
    }

    private static INPUT Key(ushort key, bool up)
    {
        var input = new INPUT { type = INPUT.INPUT_KEYBOARD };
        input.ki.wVk = key;
        input.ki.wScan = (ushort)MapVirtualKeyW(key, MAPVK_VK_TO_VSC);
        input.ki.dwFlags = (up ? KEYEVENTF_KEYUP : 0u) | (IsExtended(key) ? KEYEVENTF_EXTENDEDKEY : 0u);
        return input;
    }

    private static unsafe uint ForegroundProcess()
    {
        uint process = 0;
        _ = GetWindowThreadProcessId(GetForegroundWindow(), &process);
        return process;
    }

    // SetForegroundWindow works for the thread that the foreground lock lets through: this one joins the input of the foreground
    // window's thread first.
    private static unsafe void BringToFront(HWND window, uint process)
    {
        for (int i = 0; i < 20 && ForegroundProcess() != process; i++)
        {
            uint foreground = GetWindowThreadProcessId(GetForegroundWindow(), null);
            uint self = GetCurrentThreadId();
            bool attached = foreground != 0 && foreground != self && AttachThreadInput(self, foreground, true);
            try
            {
                _ = ShowWindow(window, SW.SW_RESTORE);
                _ = BringWindowToTop(window);
                _ = SetForegroundWindow(window);
            }
            finally
            {
                if (attached)
                {
                    _ = AttachThreadInput(self, foreground, false);
                }
            }

            Thread.Sleep(250);
        }

        Assert.True(ForegroundProcess() == process, "The sample could not be brought to the foreground.");
    }
}
