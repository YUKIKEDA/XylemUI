using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Text;

namespace XylemUI;

/// <summary>
/// Finds the running programs of Windows and starts one. <c>System.Diagnostics.Process</c> does both, but adds about 286 KB to a
/// NativeAOT binary that keeps the tools (.cursor/rules/aot.mdc).
/// </summary>
[SupportedOSPlatform("windows")]
internal static partial class WindowsPrograms
{
    // tlhelp32.h: TH32CS_SNAPPROCESS; winnt.h: PROCESS_QUERY_LIMITED_INFORMATION; handleapi.h: INVALID_HANDLE_VALUE.
    private const uint SnapProcess = 0x2;
    private const uint QueryLimitedInformation = 0x1000;
    private const nint InvalidHandle = -1;

    // The longest path a program can have (UNICODE_STRING's length in characters).
    private const int LongestPath = 32_767;

    /// <summary>
    /// Returns the full paths of the running programs that have a name.
    /// </summary>
    /// <param name="name">The name, without its folder and its extension.</param>
    /// <returns>The paths; a program the app may not ask about is left out.</returns>
    public static unsafe IReadOnlyList<string> Running(string name)
    {
        var paths = new List<string>();
        nint snapshot = CreateToolhelp32Snapshot(SnapProcess, 0);
        if (snapshot == InvalidHandle)
        {
            return paths;
        }

        try
        {
            var entry = new ProcessEntry { Size = (uint)sizeof(ProcessEntry) };
            for (bool more = Process32First(snapshot, &entry); more; more = Process32Next(snapshot, &entry))
            {
                ReadOnlySpan<char> file = MemoryMarshal.CreateReadOnlySpanFromNullTerminated(entry.File);
                if (Path.GetFileNameWithoutExtension(file).Equals(name, StringComparison.OrdinalIgnoreCase) && PathOf(entry.Id) is { } path)
                {
                    paths.Add(path);
                }
            }
        }
        finally
        {
            _ = CloseHandle(snapshot);
        }

        return paths;
    }

    /// <summary>
    /// Starts a program, found as Windows finds one when it is no full path.
    /// </summary>
    /// <param name="program">The program.</param>
    /// <param name="arguments">The arguments.</param>
    /// <returns>Whether it started.</returns>
    public static unsafe bool Start(string program, IReadOnlyList<string> arguments)
    {
        if (CommandLineOf(program, arguments) is not { } line)
        {
            return false;
        }

        // Windows writes into the line while it reads it.
        char[] text = [.. line, '\0'];
        var startup = new StartupInfo { Size = (uint)sizeof(StartupInfo) };
        ProcessInformation started;
        fixed (char* first = text)
        {
            if (!CreateProcess(null, first, 0, 0, false, 0, 0, null, &startup, &started))
            {
                return false;
            }
        }

        _ = CloseHandle(started.Thread);
        _ = CloseHandle(started.Process);
        return true;
    }

    /// <summary>
    /// Writes a program and its arguments as one line, each in quotation marks, so that a program reads back the arguments given.
    /// </summary>
    /// <param name="program">The program.</param>
    /// <param name="arguments">The arguments.</param>
    /// <returns>The line; <see langword="null"/> when a part has a quotation mark, which no path has, or ends in a backslash, which
    /// would take its closing mark along.</returns>
    internal static string? CommandLineOf(string program, IReadOnlyList<string> arguments)
    {
        var line = new StringBuilder();
        foreach (string part in arguments.Prepend(program))
        {
            if (part.Contains('"', StringComparison.Ordinal) || part.Contains('\0', StringComparison.Ordinal) || part.EndsWith('\\'))
            {
                return null;
            }

            _ = line.Append(line.Length == 0 ? "\"" : " \"").Append(part).Append('"');
        }

        return line.ToString();
    }

    private static unsafe string? PathOf(uint id)
    {
        nint process = OpenProcess(QueryLimitedInformation, false, id);
        if (process == 0)
        {
            return null;
        }

        try
        {
            char[] path = new char[LongestPath];
            uint length = (uint)path.Length;
            fixed (char* first = path)
            {
                return QueryFullProcessImageName(process, 0, first, &length) ? new string(path, 0, (int)length) : null;
            }
        }
        finally
        {
            _ = CloseHandle(process);
        }
    }

    [LibraryImport("kernel32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static partial nint CreateToolhelp32Snapshot(uint flags, uint process);

    [LibraryImport("kernel32.dll", EntryPoint = "Process32FirstW")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static unsafe partial bool Process32First(nint snapshot, ProcessEntry* entry);

    [LibraryImport("kernel32.dll", EntryPoint = "Process32NextW")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static unsafe partial bool Process32Next(nint snapshot, ProcessEntry* entry);

    [LibraryImport("kernel32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static partial nint OpenProcess(uint access, [MarshalAs(UnmanagedType.Bool)] bool inherit, uint process);

    [LibraryImport("kernel32.dll", EntryPoint = "QueryFullProcessImageNameW")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static unsafe partial bool QueryFullProcessImageName(nint process, uint flags, char* name, uint* length);

    [LibraryImport("kernel32.dll", EntryPoint = "CreateProcessW")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static unsafe partial bool CreateProcess(
        char* application,
        char* line,
        nint processAttributes,
        nint threadAttributes,
        [MarshalAs(UnmanagedType.Bool)] bool inherit,
        uint flags,
        nint environment,
        char* directory,
        StartupInfo* startup,
        ProcessInformation* started
    );

    [LibraryImport("kernel32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool CloseHandle(nint handle);

    // tlhelp32.h: PROCESSENTRY32W.
    [StructLayout(LayoutKind.Sequential)]
    private unsafe struct ProcessEntry
    {
        public uint Size;
        public uint Usage;
        public uint Id;
        public nuint Heap;
        public uint Module;
        public uint Threads;
        public uint Parent;
        public int Priority;
        public uint Flags;
        public fixed char File[260];
    }

    // processthreadsapi.h: STARTUPINFOW.
    [StructLayout(LayoutKind.Sequential)]
    private struct StartupInfo
    {
        public uint Size;
        public nint Reserved;
        public nint Desktop;
        public nint Title;
        public uint X;
        public uint Y;
        public uint Width;
        public uint Height;
        public uint Columns;
        public uint Rows;
        public uint Fill;
        public uint Flags;
        public ushort Show;
        public ushort ReservedSize;
        public nint ReservedData;
        public nint Input;
        public nint Output;
        public nint Error;
    }

    // processthreadsapi.h: PROCESS_INFORMATION.
    [StructLayout(LayoutKind.Sequential)]
    private struct ProcessInformation
    {
        public nint Process;
        public nint Thread;
        public uint ProcessId;
        public uint ThreadId;
    }
}
