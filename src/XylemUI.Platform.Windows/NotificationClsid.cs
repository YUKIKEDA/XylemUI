using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;

namespace XylemUI.Platform.Windows;

/// <summary>
/// The CLSID of the app's notification activator (design §6.0.3, "通知", "HKCU に書く物"): a UUID of version 5 (RFC 9562, section
/// 5.5) named by the app's <c>AppId</c>, so that every start of the app finds the same class in the registry.
/// </summary>
internal static class NotificationClsid
{
    /// <summary>The namespace of the names: the IDs that apps give XylemUI's notifications.</summary>
    public static readonly Guid AppIds = new("84f60966-f421-428c-8f2b-bb909e3ccc94");

    /// <summary>Returns the CLSID of an app's activator.</summary>
    /// <param name="appId">The app's ID, as <c>AppOptions.AppId</c> gives it.</param>
    /// <returns>The CLSID.</returns>
    public static Guid Of(string appId) => NameBased(AppIds, appId);

    /// <summary>Returns the UUID of version 5 of a name in a namespace: the SHA-1 of the namespace's bytes and the name's UTF-8.</summary>
    /// <param name="space">The namespace.</param>
    /// <param name="name">The name.</param>
    /// <returns>The UUID.</returns>
    [System.Diagnostics.CodeAnalysis.SuppressMessage(
        "Security",
        "CA5350:Do Not Use Weak Cryptographic Algorithms",
        Justification = "RFC 9562 defines version 5 by SHA-1; the hash only names a COM class and keeps nothing secret."
    )]
    public static Guid NameBased(Guid space, string name)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);
        byte[] input = new byte[16 + Encoding.UTF8.GetByteCount(name)];
        _ = space.TryWriteBytes(input, bigEndian: true, out _);
        _ = Encoding.UTF8.GetBytes(name, input.AsSpan(16));
        Span<byte> hash = stackalloc byte[20];
        _ = SHA1.HashData(input, hash);
        hash[6] = (byte)((hash[6] & 0x0F) | 0x50);
        hash[8] = (byte)((hash[8] & 0x3F) | 0x80);
        return new Guid(hash[..16], bigEndian: true);
    }
}
