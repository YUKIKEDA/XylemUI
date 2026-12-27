namespace XylemUI;

/// <summary>
/// The OS's handle of a texture an app shares with <see cref="ExternalSurface.Import"/>, with its kind (design §5.0.5). It does not
/// own the handle.
/// </summary>
public readonly struct ExternalImageHandle
{
    private ExternalImageHandle(ExternalImageHandleKind kind, nint value)
    {
        Kind = kind;
        Value = value;
    }

    /// <summary>
    /// Gets the kind; <see cref="ExternalImageHandleKind.None"/> for the default value.
    /// </summary>
    internal ExternalImageHandleKind Kind { get; }

    /// <summary>
    /// Gets the handle.
    /// </summary>
    internal nint Value { get; }

    /// <summary>
    /// Takes an NT handle, of <c>IDXGIResource1::CreateSharedHandle</c>. The app closes it when it likes, once
    /// <see cref="ExternalSurface.Import"/> returned.
    /// </summary>
    /// <param name="handle">The handle.</param>
    /// <returns>The handle with its kind.</returns>
    /// <exception cref="ArgumentException"><paramref name="handle"/> is 0.</exception>
    public static ExternalImageHandle FromNtHandle(nint handle) => new(ExternalImageHandleKind.Nt, Checked(handle));

    /// <summary>
    /// Takes a handle of <c>IDXGIResource::GetSharedHandle</c>, which is not closed.
    /// </summary>
    /// <param name="handle">The handle.</param>
    /// <returns>The handle with its kind.</returns>
    /// <exception cref="ArgumentException"><paramref name="handle"/> is 0.</exception>
    public static ExternalImageHandle FromSharedHandle(nint handle) => new(ExternalImageHandleKind.Shared, Checked(handle));

    private static nint Checked(nint handle) =>
        handle != 0 ? handle : throw new ArgumentException("The handle of a shared texture is not 0.", nameof(handle));
}
