using TerraFX.Interop.Windows;

namespace XylemUI.Rendering.D3D11;

/// <summary>
/// The test hook that makes a buffer of a renderer fail to be made (Issue #1157): a test lets a number of buffers be made and fails
/// the next one, as a device lost or out of memory does while a buffer grows, and sees the renderer throw and keep no buffer it
/// released. The count belongs to the thread that makes the buffers, so a test on another thread does not see it.
/// </summary>
internal static class BufferCreationFaults
{
    [ThreadStatic]
    private static int _left;

    [ThreadStatic]
    private static bool _armed;

    /// <summary>
    /// Makes the buffer made on this thread after <paramref name="after"/> others fail.
    /// </summary>
    /// <param name="after">How many buffers are made first.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="after"/> is negative.</exception>
    public static void Fail(int after)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(after);
        (_left, _armed) = (after, true);
    }

    /// <summary>
    /// Asks for no more failures on this thread.
    /// </summary>
    public static void Clear() => (_left, _armed) = (0, false);

    /// <summary>
    /// Throws when this buffer is the one asked to fail, and counts the buffer.
    /// </summary>
    /// <exception cref="InvalidOperationException">The failure was asked for; <see cref="Exception.HResult"/> is <c>E_OUTOFMEMORY</c>.</exception>
    public static void ThrowIfAsked()
    {
        if (!_armed)
        {
            return;
        }

        if (_left > 0)
        {
            _left--;
            return;
        }

        _armed = false;
        HResults.ThrowIfFailed(E.E_OUTOFMEMORY, "ID3D11Device::CreateBuffer (test fault)");
    }
}
