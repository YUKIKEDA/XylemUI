using TerraFX.Interop.Windows;

namespace XylemUI.Rendering.D3D11;

/// <summary>
/// The kinds of device object that <see cref="CreationFaults"/> can make fail.
/// </summary>
internal enum FaultedObject
{
    /// <summary>A buffer: the instances, the state stream, the constants, or a row buffer.</summary>
    Buffer,

    /// <summary>An input layout of a vertex shader.</summary>
    InputLayout,

    /// <summary>A query of the GPU frame timer.</summary>
    Query,
}

/// <summary>
/// The test hook that makes a device object of the renderer fail to be made (Issue #1157): a test lets a number of objects of a
/// kind be made and fails the next one, as a device lost or out of memory does, and sees the renderer throw, keep no object it
/// released, and leak none it made. The count belongs to the thread that makes the objects, so a test on another thread does not
/// see it.
/// </summary>
internal static class CreationFaults
{
    [ThreadStatic]
    private static int _left;

    [ThreadStatic]
    private static FaultedObject? _kind;

    /// <summary>
    /// Makes the object of <paramref name="kind"/> made on this thread after <paramref name="after"/> others of it fail.
    /// </summary>
    /// <param name="kind">The kind of object.</param>
    /// <param name="after">How many objects of the kind are made first.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="after"/> is negative.</exception>
    public static void Fail(FaultedObject kind, int after)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(after);
        (_kind, _left) = (kind, after);
    }

    /// <summary>
    /// Asks for no more failures on this thread.
    /// </summary>
    public static void Clear() => (_kind, _left) = (null, 0);

    /// <summary>
    /// Throws when this object is the one asked to fail, and counts the objects of its kind.
    /// </summary>
    /// <param name="kind">The kind of the object about to be made.</param>
    /// <exception cref="InvalidOperationException">The failure was asked for; <see cref="Exception.HResult"/> is <c>E_OUTOFMEMORY</c>.</exception>
    public static void ThrowIfAsked(FaultedObject kind) => HResults.ThrowIfFailed(Result(kind), "Device object creation (test fault)");

    /// <summary>
    /// Returns the result the device gives this object when it is the one asked to fail, and counts the objects of its kind: for a
    /// caller that handles the device's result itself.
    /// </summary>
    /// <param name="kind">The kind of the object about to be made.</param>
    /// <returns><c>E_OUTOFMEMORY</c> when the failure was asked for, else <c>S_OK</c>.</returns>
    public static HRESULT Result(FaultedObject kind)
    {
        if (_kind != kind)
        {
            return S.S_OK;
        }

        if (_left > 0)
        {
            _left--;
            return S.S_OK;
        }

        _kind = null;
        return E.E_OUTOFMEMORY;
    }
}
