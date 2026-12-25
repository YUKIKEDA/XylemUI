using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Principal;

namespace XylemUI.DevToolsTests;

// The rights of a pipe of Windows as the OS holds them, written as one line.
[SupportedOSPlatform("windows")]
internal static partial class PipeRights
{
    // accctrl.h: SE_KERNEL_OBJECT; winnt.h: LABEL_SECURITY_INFORMATION, SYSTEM_MANDATORY_LABEL_NO_WRITE_UP | NO_READ_UP.
    private const int KernelObject = 6;
    private const uint LabelInformation = 0x10;
    private const uint NoWriteUpNoReadUp = 3;

    public static string OfTheUserOnly()
    {
        using WindowsIdentity user = WindowsIdentity.GetCurrent();
        return Text(user.User!.Value, "Allow " + user.User.Value, NoWriteUpNoReadUp, WindowsPipe.IntegrityLevelOf(user.AccessToken));
    }

    public static string Of(NamedPipeServerStream pipe)
    {
        PipeSecurity rights = pipe.GetAccessControl();
        IEnumerable<string> rules = rights
            .GetAccessRules(true, true, typeof(SecurityIdentifier))
            .Cast<PipeAccessRule>()
            .Select(static rule => rule.AccessControlType + " " + rule.IdentityReference.Value);
        (uint mask, SecurityIdentifier level) = LabelOf(pipe);
        return Text(rights.GetOwner(typeof(SecurityIdentifier))!.Value, string.Join(", ", rules), mask, level);
    }

    private static string Text(string owner, string rules, uint mask, SecurityIdentifier level) =>
        $"owner {owner}; {rules}; label {mask} {level.Value}";

    private static unsafe (uint Mask, SecurityIdentifier Level) LabelOf(NamedPipeServerStream pipe)
    {
        int error = GetSecurityInfo(pipe.SafePipeHandle, KernelObject, LabelInformation, 0, 0, 0, out nint list, out nint descriptor);
        Assert.Equal(0, error);
        try
        {
            // The list points into the descriptor, which is freed below; the binary form of a list says its own length.
            Assert.NotEqual(0, list);
            int length = ((ushort*)list)[1];
            var acl = new RawAcl(new ReadOnlySpan<byte>((void*)list, length).ToArray(), 0);
            var label = (CustomAce)Assert.Single(acl.Cast<GenericAce>());

            // SYSTEM_MANDATORY_LABEL_ACE after its header: the mask, then the identifier of the level.
            byte[] body = label.GetOpaque()!;
            return (BitConverter.ToUInt32(body, 0), new SecurityIdentifier(body, 4));
        }
        finally
        {
            _ = LocalFree(descriptor);
        }
    }

    [LibraryImport("advapi32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static partial int GetSecurityInfo(
        SafeHandle handle,
        int type,
        uint information,
        nint owner,
        nint group,
        nint accessList,
        out nint systemList,
        out nint descriptor
    );

    [LibraryImport("kernel32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static partial nint LocalFree(nint memory);
}
