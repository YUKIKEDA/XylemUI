namespace XylemUI;

/// <summary>
/// One write that led to a change: of a signal, or of a node directly.
/// </summary>
/// <param name="place">The app's code that made it, or <see langword="null"/> for none.</param>
/// <param name="source">What of XylemUI made it, without a place.</param>
/// <param name="entry">What the OS brought when it was made, without either; <see cref="WorkKind.None"/> in a frame.</param>
internal sealed class ChangeCause(ChangePlace? place, ChangeSource source, WorkKind entry)
{
    /// <summary>
    /// Gets the app's code that made it, or <see langword="null"/> when only XylemUI's did.
    /// </summary>
    public ChangePlace? Place { get; } = place;

    /// <summary>
    /// Gets what of XylemUI made it.
    /// </summary>
    public ChangeSource Source { get; } = source;

    /// <summary>
    /// Gets what the OS brought when it was made.
    /// </summary>
    public WorkKind Entry { get; } = entry;
}
