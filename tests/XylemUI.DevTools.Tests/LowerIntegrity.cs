using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Security.Principal;
using Microsoft.Win32.SafeHandles;

namespace XylemUI.DevToolsTests;

// Runs code as a program of the same user one integrity level below this one: from high, which an administrator's program has, to medium;
// from medium to low.
[SupportedOSPlatform("windows")]
internal static partial class LowerIntegrity
{
    // winnt.h: TokenIntegrityLevel, SE_GROUP_INTEGRITY, MAXIMUM_ALLOWED, SecurityImpersonation, TokenImpersonation.
    private const int TokenIntegrityLevel = 25;
    private const uint GroupIntegrity = 0x20;
    private const uint MaximumAllowed = 0x02000000;
    private const int Impersonation = 2;

    private const string High = "S-1-16-12288";
    private const string Medium = "S-1-16-8192";
    private const string Low = "S-1-16-4096";

    public static unsafe void Run(Action action)
    {
        using WindowsIdentity user = WindowsIdentity.GetCurrent(TokenAccessLevels.Duplicate | TokenAccessLevels.Query);
        if (!DuplicateTokenEx(user.AccessToken, MaximumAllowed, 0, Impersonation, Impersonation, out SafeAccessTokenHandle token))
        {
            throw new Win32Exception(Marshal.GetLastPInvokeError());
        }

        using (token)
        {
            var level = new SecurityIdentifier(WindowsPipe.IntegrityLevelOf(user.AccessToken).Value == High ? Medium : Low);
            byte[] bytes = new byte[level.BinaryLength];
            level.GetBinaryForm(bytes, 0);
            fixed (byte* sid = bytes)
            {
                // The identifier stays pinned for the call, which copies it.
                var label = new Label { Sid = sid, Attributes = GroupIntegrity };
                if (!SetTokenInformation(token, TokenIntegrityLevel, &label, sizeof(Label)))
                {
                    throw new Win32Exception(Marshal.GetLastPInvokeError());
                }
            }

            WindowsIdentity.RunImpersonated(token, action);
        }
    }

    [LibraryImport("advapi32.dll", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool DuplicateTokenEx(
        SafeAccessTokenHandle token,
        uint access,
        nint attributes,
        int impersonationLevel,
        int type,
        out SafeAccessTokenHandle copy
    );

    [LibraryImport("advapi32.dll", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static unsafe partial bool SetTokenInformation(SafeAccessTokenHandle token, int kind, void* information, int length);

    // TOKEN_MANDATORY_LABEL.
    [StructLayout(LayoutKind.Sequential)]
    private unsafe struct Label
    {
        public byte* Sid;
        public uint Attributes;
    }
}
