namespace XylemUI.Text;

/// <summary>
/// A font provider that keeps the fonts it opened before a change of the OS's fonts until the windows no longer draw them
/// (design §4.5, "退いたフォント"): the fonts a resolve after the change chose again come back, and the others are closed by
/// <see cref="CloseRetired"/>, which Core calls once every window that draws has drawn a frame after the change.
/// </summary>
internal interface IRetiringFontProvider
{
    /// <summary>
    /// Gets the fonts that left with the last change and were not chosen again since; empty when there are none.
    /// </summary>
    IReadOnlyCollection<Font> Retired { get; }

    /// <summary>
    /// Closes the fonts of <see cref="Retired"/> and forgets them.
    /// </summary>
    void CloseRetired();
}
