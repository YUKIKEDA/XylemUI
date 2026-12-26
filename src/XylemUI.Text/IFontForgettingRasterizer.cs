namespace XylemUI.Text;

/// <summary>
/// A rasterizer that keeps an object of its own for each font it drew from, which it lets go before the font is closed (design
/// §4.5, "退いたフォント"): DirectWrite's face, which reads the font's file.
/// </summary>
internal interface IFontForgettingRasterizer
{
    /// <summary>
    /// Lets go of what the rasterizer keeps for fonts that are about to be closed.
    /// </summary>
    /// <param name="fonts">The fonts.</param>
    void Forget(IReadOnlyCollection<Font> fonts);
}
