using System.IO.Pipes;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace XylemUI;

/// <summary>
/// Tells whether the program at the other end of a pipe runs on this machine (design §12.6): a named pipe of Windows can be opened from
/// another machine, and the pipe's own check is of the user only.
/// </summary>
internal static partial class PipePeer
{
    // winerror.h: the pipe's client is on this machine, so there is no computer name to give.
    private const int ErrorPipeLocal = 229;

    // The longest name with its end: 15 characters of a NetBIOS name would do, a DNS name has up to 255.
    private const int NameLength = 256;

    /// <summary>
    /// Returns whether the client of a connected pipe runs on this machine. When the OS does not say, it is taken for another one.
    /// </summary>
    /// <param name="pipe">The pipe, connected.</param>
    /// <returns><see langword="true"/> when it does.</returns>
    public static unsafe bool IsLocal(NamedPipeServerStream pipe)
    {
        // On the other systems the pipe is a Unix domain socket, which no other machine reaches.
        if (!OperatingSystem.IsWindows())
        {
            return true;
        }

        char* name = stackalloc char[NameLength];
        return !GetNamedPipeClientComputerName(pipe.SafePipeHandle, name, NameLength * sizeof(char))
            && Marshal.GetLastPInvokeError() == ErrorPipeLocal;
    }

    [LibraryImport("kernel32.dll", EntryPoint = "GetNamedPipeClientComputerNameW", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static unsafe partial bool GetNamedPipeClientComputerName(SafePipeHandle pipe, char* name, uint length);
}
