using System.ComponentModel;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Security.Principal;
using Microsoft.Win32.SafeHandles;

namespace XylemUI;

/// <summary>
/// Opens the tools' pipe on Windows for the user of the app only (design §12.6). .NET's <see cref="PipeOptions.CurrentUserOnly"/> lets in
/// the owner that Windows gives to what the app makes: in an app run as administrator that is the group Administrators, so another
/// administrator could connect. This pipe names the user, and carries the app's integrity level, so a program of the same user that does
/// not run as administrator cannot drive an app that does.
/// </summary>
[SupportedOSPlatform("windows")]
internal static partial class WindowsPipe
{
    // winbase.h: PIPE_ACCESS_DUPLEX, FILE_FLAG_OVERLAPPED, FILE_FLAG_FIRST_PIPE_INSTANCE, PIPE_UNLIMITED_INSTANCES.
    private const uint Duplex = 0x3;
    private const uint Overlapped = 0x40000000;
    private const uint FirstInstance = 0x80000;
    private const uint UnlimitedInstances = 255;

    // sddl.h: SDDL_REVISION_1; winnt.h: TokenIntegrityLevel; winerror.h: ERROR_ACCESS_DENIED.
    private const uint SddlRevision = 1;
    private const int TokenIntegrityLevel = 25;
    private const int ErrorAccessDenied = 5;

    // winerror.h: ERROR_PIPE_CONNECTED, ERROR_IO_PENDING.
    private const int ErrorPipeConnected = 535;
    private const int ErrorIOPending = 997;

    /// <summary>
    /// Opens an instance of a pipe.
    /// </summary>
    /// <param name="name">The pipe's name.</param>
    /// <param name="first">Whether it is the first: fails when a program has a pipe of this name.</param>
    /// <returns>The instance, waiting for no one yet.</returns>
    /// <exception cref="IOException">The pipe cannot be opened.</exception>
    /// <exception cref="UnauthorizedAccessException">Another program has a pipe of this name.</exception>
    public static unsafe SafePipeHandle Open(string name, bool first)
    {
        string rights;
        using (WindowsIdentity user = WindowsIdentity.GetCurrent())
        {
            // The owner and the only one let in is the user. The label refuses writing and reading from a lower integrity level.
            rights = $"O:{user.User}D:P(A;;FA;;;{user.User})S:(ML;;NWNR;;;{IntegrityLevelOf(user.AccessToken)})";
        }

        if (!ConvertStringSecurityDescriptorToSecurityDescriptor(rights, SddlRevision, out nint descriptor, 0))
        {
            throw Failure(name);
        }

        try
        {
            // The descriptor lives until the call returns: the OS copies it into the pipe.
            var attributes = new SecurityAttributes { Length = (uint)sizeof(SecurityAttributes), Descriptor = descriptor };
            SafePipeHandle handle = CreateNamedPipe(
                @"\\.\pipe\" + name,
                Duplex | Overlapped | (first ? FirstInstance : 0),
                0,
                UnlimitedInstances,
                0,
                0,
                0,
                &attributes
            );
            if (handle.IsInvalid)
            {
                Exception failure = Failure(name);
                handle.Dispose();
                throw failure;
            }

            return handle;
        }
        finally
        {
            _ = LocalFree(descriptor);
        }
    }

    /// <summary>
    /// Waits on the calling thread until a program connects to an instance.
    /// </summary>
    /// <param name="pipe">The instance, which no stream has yet.</param>
    /// <param name="stop">Ends the wait.</param>
    /// <returns>Whether one is connected; <see langword="false"/> when it left again before.</returns>
    /// <exception cref="OperationCanceledException"><paramref name="stop"/> ended the wait.</exception>
    public static unsafe bool WaitForConnection(SafePipeHandle pipe, CancellationToken stop)
    {
        using var connected = new ManualResetEvent(false);

        // The OS writes to it until the wait is over, so nothing below leaves before that; the event lives as long.
        var wait = new NativeOverlapped { EventHandle = connected.SafeWaitHandle.DangerousGetHandle() };
        if (ConnectNamedPipe(pipe, &wait))
        {
            return true;
        }

        int error = Marshal.GetLastPInvokeError();
        if (error != ErrorIOPending)
        {
            return error == ErrorPipeConnected;
        }

        bool stopped = WaitHandle.WaitAny([connected, stop.WaitHandle]) == 1;
        if (stopped)
        {
            _ = CancelIoEx(pipe, &wait);
        }

        bool isConnected = GetOverlappedResult(pipe, &wait, out _, wait: true);
        stop.ThrowIfCancellationRequested();
        return isConnected;
    }

    /// <summary>
    /// Returns the integrity level of a token.
    /// </summary>
    /// <param name="token">The token.</param>
    /// <returns>The level's identifier, such as S-1-16-12288 for a program run as administrator.</returns>
    /// <exception cref="IOException">Windows does not tell it.</exception>
    internal static unsafe SecurityIdentifier IntegrityLevelOf(SafeAccessTokenHandle token)
    {
        // TOKEN_MANDATORY_LABEL: a pointer to the identifier, its attributes, and the identifier itself, at most 68 bytes. The pointer
        // points into this buffer, which outlives the reading.
        const int size = 128;
        nint* label = stackalloc nint[size / sizeof(nint)];
        return GetTokenInformation(token, TokenIntegrityLevel, label, size, out _)
            ? new SecurityIdentifier(*label)
            : throw Failure("the token's integrity level");
    }

    // As .NET's own pipes fail.
    private static Exception Failure(string what)
    {
        int error = Marshal.GetLastPInvokeError();
        string message = $"{what}: {new Win32Exception(error).Message}";
        return error == ErrorAccessDenied ? new UnauthorizedAccessException(message) : new IOException(message, unchecked((int)0x80070000) | error);
    }

    [LibraryImport(
        "advapi32.dll",
        EntryPoint = "ConvertStringSecurityDescriptorToSecurityDescriptorW",
        SetLastError = true,
        StringMarshalling = StringMarshalling.Utf16
    )]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool ConvertStringSecurityDescriptorToSecurityDescriptor(string text, uint revision, out nint descriptor, nint size);

    [LibraryImport("advapi32.dll", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static unsafe partial bool GetTokenInformation(SafeAccessTokenHandle token, int kind, void* information, int length, out int needed);

    [LibraryImport("kernel32.dll", EntryPoint = "CreateNamedPipeW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static unsafe partial SafePipeHandle CreateNamedPipe(
        string name,
        uint openMode,
        uint pipeMode,
        uint maxInstances,
        uint outBufferSize,
        uint inBufferSize,
        uint defaultTimeout,
        SecurityAttributes* attributes
    );

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static unsafe partial bool ConnectNamedPipe(SafePipeHandle pipe, NativeOverlapped* wait);

    [LibraryImport("kernel32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static unsafe partial bool CancelIoEx(SafePipeHandle file, NativeOverlapped* wait);

    [LibraryImport("kernel32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static unsafe partial bool GetOverlappedResult(
        SafePipeHandle file,
        NativeOverlapped* overlapped,
        out uint bytes,
        [MarshalAs(UnmanagedType.Bool)] bool wait
    );

    [LibraryImport("kernel32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static partial nint LocalFree(nint memory);

    // minwinbase.h: SECURITY_ATTRIBUTES.
    [StructLayout(LayoutKind.Sequential)]
    private struct SecurityAttributes
    {
        public uint Length;
        public nint Descriptor;
        public int InheritHandle;
    }
}
