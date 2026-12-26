namespace XylemUI;

/// <summary>
/// What an <see cref="ExternalImageHandle"/> holds.
/// </summary>
internal enum ExternalImageHandleKind
{
    /// <summary>
    /// Nothing: the default value.
    /// </summary>
    None,

    /// <summary>
    /// An NT handle.
    /// </summary>
    Nt,

    /// <summary>
    /// A handle of <c>IDXGIResource::GetSharedHandle</c>.
    /// </summary>
    Shared,
}
