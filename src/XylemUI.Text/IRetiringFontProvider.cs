namespace XylemUI.Text;

/// <summary>
/// A font provider that keeps the fonts it opened before a change of the OS's fonts until the windows no longer draw them
/// (design §4.5, "退いたフォント"): the fonts a resolve after the change chose again come back, and the others are closed by
/// <see cref="CloseRetired"/>, which Core calls once every window that draws has drawn a frame after the change. It also closes the
/// contents of the fonts it opened that were not used for a while (<see cref="CloseUnused"/>).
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

    /// <summary>
    /// Closes the contents of up to <paramref name="most"/> fonts whose contents were not read for <see cref="FontCloser.Unused"/>
    /// (design §4.5, "使っていないフォントを閉じる"); the fonts stay, and their next read opens them again.
    /// </summary>
    /// <param name="closed">The list the closed fonts are added to.</param>
    /// <param name="most">The most fonts to close.</param>
    /// <returns>Whether a font that can be closed is still open.</returns>
    bool CloseUnused(List<Font> closed, int most);
}
