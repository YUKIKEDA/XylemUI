namespace XylemUI.Primitives;

/// <summary>
/// A page stack as a back button sees it (design §13.1, "The page stack", "Back button"): whether it can go back, and going back.
/// </summary>
internal abstract class PageStackHandle
{
    /// <summary>
    /// Gets whether the stack has a page below its last one, read in the current computation.
    /// </summary>
    /// <returns><see langword="true"/> while the stack has two pages or more.</returns>
    public abstract bool CanGoBack();

    /// <summary>
    /// Takes the last page off, unless a guard of it stops that; a guard that stops it is told.
    /// </summary>
    /// <returns><see langword="false"/> when there is no page below the last; else <see langword="true"/>, stopped or not.</returns>
    public abstract bool GoBack();
}
