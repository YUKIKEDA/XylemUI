namespace XylemUI.Testing;

/// <summary>
/// The clipboard of a <see cref="HeadlessApp"/>: plain text, HTML, and an image in memory, which a test reads and sets (design §4.9, "The clipboard";
/// §12.4).
/// </summary>
public sealed class HeadlessClipboard : IClipboardBackend
{
    /// <summary>
    /// Gets or sets the clipboard's text; <see langword="null"/> for an empty clipboard.
    /// </summary>
    public string? Text { get; set; }

    /// <summary>
    /// Gets or sets the clipboard's HTML; <see langword="null"/> for none.
    /// </summary>
    public string? Html { get; set; }

    /// <summary>
    /// Gets or sets the clipboard's image; <see langword="null"/> for none.
    /// </summary>
    public ClipboardImage? Image { get; set; }

    /// <inheritdoc/>
    public string? GetText() => Text;

    /// <inheritdoc/>
    public string? GetHtml() => Html;

    /// <inheritdoc/>
    public ClipboardImage? GetImage() => Image;

    /// <inheritdoc/>
    public bool HasImage() => Image is not null;

    /// <inheritdoc/>
    /// <remarks>
    /// An empty text is no text, as a paste of it changes nothing.
    /// </remarks>
    public bool HasText() => !string.IsNullOrEmpty(Text);

    /// <inheritdoc/>
    public bool SetText(string text) => SetText(text, null);

    /// <inheritdoc/>
    public bool SetText(string text, string? html)
    {
        ArgumentNullException.ThrowIfNull(text);
        Text = text;
        Html = html;
        Image = null;
        return true;
    }
}
