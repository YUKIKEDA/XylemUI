using System.Text.Unicode;
using TerraFX.Interop.Windows;
using static TerraFX.Interop.Windows.Windows;

namespace XylemUI.Platform.Windows;

/// <summary>
/// Writes the reports of <see cref="ErrorReporting.DefaultHandler"/> to the process's standard error without
/// <c>System.Console</c> (design §2.2.2, question E13): to a console with <c>WriteConsoleW</c>, and to a redirected handle (a
/// file or a pipe) in UTF-8 with <c>WriteFile</c>. <see cref="Win32PlatformApp"/> sets it as
/// <see cref="ErrorReporting.StandardError"/>.
/// </summary>
/// <remarks>
/// The handle is read at each write, so that a handle the process changes later (<c>SetStdHandle</c>) is the one written to. A
/// process with no standard error, such as a WinExe app started from Explorer, has no handle, and nothing is written. A failed
/// write is dropped: the report still goes to <see cref="System.Diagnostics.Trace"/>.
/// </remarks>
internal static unsafe class Win32StandardError
{
    private static readonly Lock Gate = new();

    /// <summary>
    /// Writes a text to the standard error as it is, with no line break added. Any thread may call it; the writes of two threads
    /// do not interleave.
    /// </summary>
    /// <param name="text">The text.</param>
    public static void Write(string text)
    {
        lock (Gate)
        {
            HANDLE handle = GetStdHandle(STD.STD_ERROR_HANDLE);
            if (handle == HANDLE.NULL || handle == HANDLE.INVALID_VALUE)
            {
                return;
            }

            uint mode;
            if (GetConsoleMode(handle, &mode))
            {
                WriteConsole(handle, text);
            }
            else
            {
                WriteRedirected(handle, text);
            }
        }
    }

    private static void WriteConsole(HANDLE handle, string text)
    {
        // The string is pinned for the call, and each write reads at most the characters left after the offset.
        fixed (char* chars = text)
        {
            int offset = 0;
            while (offset < text.Length)
            {
                uint written;
                if (!WriteConsoleW(handle, chars + offset, (uint)(text.Length - offset), &written, null) || written == 0)
                {
                    return;
                }

                offset += (int)written;
            }
        }
    }

    private static void WriteRedirected(HANDLE handle, string text)
    {
        // The static converter, not Encoding.UTF8: a call through Encoding is virtual, and it keeps in the binary the GetBytes of
        // every encoding the app has, such as System.Console's. A UTF-16 unit is at most three UTF-8 bytes; a lone surrogate
        // becomes U+FFFD.
        byte[] bytes = new byte[text.Length * 3];
        _ = Utf8.FromUtf16(text, bytes, out _, out int length);

        // The array is pinned for the call, and each write reads at most the bytes left of the length converted.
        fixed (byte* start = bytes)
        {
            int offset = 0;
            while (offset < length)
            {
                uint written;
                if (!WriteFile(handle, start + offset, (uint)(length - offset), &written, null) || written == 0)
                {
                    return;
                }

                offset += (int)written;
            }
        }
    }
}
