using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.Diagnostics.NETCore.Client;
using Microsoft.Win32.SafeHandles;
using Xunit.Sdk;
using Xunit.v3;

[assembly: TestPipelineStartup(typeof(XylemUI.TestSupport.ExitWatch))]

namespace XylemUI.TestSupport;

/// <summary>
/// Says what holds the process when it has not ended a few seconds after its tests (Issue #2341): the threads left, and a full dump
/// beside those of a hang. Every test project links this file.
/// </summary>
/// <remarks>
/// xUnit ends such a process with "Foreground threads were left running", which it writes after a time alone: it names no thread, and
/// the process may as well stand in its own end, after the last foreground thread. The output reaches the log of a run that fails.
/// </remarks>
public sealed class ExitWatch : ITestPipelineStartup
{
    private const uint QueryInformation = 0x0040;
    private const int Win32StartAddress = 9;

    // MiniDumpWithFullMemory, WithHandleData, WithUnloadedModules, WithFullMemoryInfo, and WithThreadInfo.
    private const int FullDump = 0x0002 | 0x0004 | 0x0020 | 0x0800 | 0x1000;

    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(5);
    private static volatile bool _ending;

    /// <inheritdoc/>
    public ValueTask StartAsync(IMessageSink diagnosticMessageSink)
    {
        // Before the tests: a handler added by one of them, which may be the one that does not return, runs after this.
        AppDomain.CurrentDomain.ProcessExit += static (_, _) => _ending = true;
        return default;
    }

    /// <inheritdoc/>
    public ValueTask StopAsync()
    {
        new Thread(Watch) { IsBackground = true, Name = "XylemUI exit watch" }.Start();
        return default;
    }

    private static void Watch()
    {
        Thread.Sleep(Limit);
        Console.WriteLine(
            $"The process still runs {Limit.TotalSeconds:F0} s after its tests: "
                + (_ending ? "no foreground thread is left, and its end is running." : "a foreground thread is left, or the run is still reporting.")
        );
        if (OperatingSystem.IsWindows())
        {
            Try("No list of the threads", WriteThreads);
        }

        string[] args = Environment.GetCommandLineArgs();
        int at = Array.IndexOf(args, "--results-directory");
        if (at < 0 || at + 1 >= args.Length)
        {
            return;
        }

        string path = Path.Combine(args[at + 1], $"{AppDomain.CurrentDomain.FriendlyName}_{Environment.ProcessId}_exit.dmp");
        Try("No dump", () =>
        {
            _ = Directory.CreateDirectory(args[at + 1]);
            WriteDump(path);
            Console.WriteLine($"Dump: {path}");
        });
    }

    // Every exception is caught: one that left the thread would end a process that is only slow, and fail a run whose tests all passed.
    private static void Try(string failure, Action step)
    {
        try
        {
            step();
        }
        catch (Exception exception)
        {
            Console.WriteLine($"{failure}: {exception.GetType().Name}: {exception.Message}");
        }
    }

    // On Windows from this process: the runtime's diagnostics port no longer answers once the process's end has begun ("Pipe is broken"),
    // and its tool, a process of its own, can start too late for xUnit's 10 seconds. Here the other threads stand still from the start
    // of the dump to its end, and with them xUnit's.
    private static void WriteDump(string path)
    {
        if (!OperatingSystem.IsWindows())
        {
            new DiagnosticsClient(Environment.ProcessId).WriteDump(DumpType.Full, path);
            return;
        }

        using FileStream file = File.Create(path);
        if (MiniDumpWriteDump(-1, (uint)Environment.ProcessId, file.SafeFileHandle, FullDump, 0, 0, 0) == 0)
        {
            throw new Win32Exception();
        }
    }

    // A thread for a line: its number, its name (.NET gives the OS the name of a managed thread), what it waits for, and the module its
    // start is in, which is coreclr.dll for each thread that managed code started.
    private static void WriteThreads()
    {
        using var process = Process.GetCurrentProcess();
        ProcessModule[] modules = [.. process.Modules.Cast<ProcessModule>()];
        foreach (ProcessThread thread in process.Threads)
        {
            nint handle = OpenThread(QueryInformation, 0, (uint)thread.Id);
            string name = "?";
            string module = "?";
            if (handle != 0)
            {
                if (GetThreadDescription(handle, out nint text) >= 0)
                {
                    name = Marshal.PtrToStringUni(text) ?? name;
                    _ = LocalFree(text);
                }

                if (NtQueryInformationThread(handle, Win32StartAddress, out nint start, nint.Size, 0) >= 0)
                {
                    module = Array.Find(modules, m => start >= m.BaseAddress && start < m.BaseAddress + m.ModuleMemorySize)?.ModuleName ?? module;
                }

                _ = CloseHandle(handle);
            }

            string state;
            try
            {
                state = thread.ThreadState == System.Diagnostics.ThreadState.Wait ? "waits: " + thread.WaitReason : thread.ThreadState.ToString();
            }
            catch (InvalidOperationException)
            {
                continue;
            }

            Console.WriteLine($"  thread {thread.Id}: \"{name}\", started in {module}, {state}");
        }
    }

    [DllImport("kernel32.dll")]
    private static extern nint OpenThread(uint access, int inherit, uint id);

    [DllImport("kernel32.dll")]
    private static extern int GetThreadDescription(nint thread, out nint description);

    [DllImport("kernel32.dll")]
    private static extern nint LocalFree(nint memory);

    [DllImport("kernel32.dll")]
    private static extern int CloseHandle(nint handle);

    [DllImport("dbghelp.dll", SetLastError = true)]
    private static extern int MiniDumpWriteDump(nint process, uint id, SafeFileHandle file, int kind, nint exception, nint streams, nint callback);

    [DllImport("ntdll.dll")]
    private static extern int NtQueryInformationThread(nint thread, int kind, out nint value, int size, nint written);
}
