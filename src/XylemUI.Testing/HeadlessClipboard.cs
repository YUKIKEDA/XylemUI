namespace XylemUI.Testing;

/// <summary>
/// The clipboard of a <see cref="HeadlessApp"/>: plain text, HTML, and an image in memory, which a test reads and sets (design §4.9, "The clipboard";
/// §12.4).
/// </summary>
public sealed class HeadlessClipboard : IClipboard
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

    /// <summary>
    /// Gets or sets the privacy of the last write (design §6.0, "履歴に残さない書き方（行 PL5）"): a test checks that a password was
    /// copied as <see cref="ClipboardPrivacy.Secret"/>. <see cref="ClipboardPrivacy.Normal"/> at the start, and after a write that
    /// gives none. A write that fails (<see cref="Fails"/>) leaves it as it was.
    /// </summary>
    public ClipboardPrivacy Privacy { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the clipboard fails as one that another program holds open does (design §6.0,
    /// "アプリから使うクリップボード"): what reads it gives <see langword="null"/>, and what writes gives <see langword="false"/> and leaves it as
    /// it was. <see langword="false"/> at the start. <see cref="HasText"/> and <see cref="HasImage"/> answer as before, as the OS's do.
    /// </summary>
    public bool Fails { get; set; }

    /// <inheritdoc/>
    [UiThreadOnly]
    public string? GetText() => Opens() ? Text : null;

    /// <inheritdoc/>
    [UiThreadOnly]
    public string? GetHtml() => Opens() ? Html : null;

    /// <inheritdoc/>
    [UiThreadOnly]
    public ClipboardImage? GetImage() => Opens() ? Image : null;

    /// <inheritdoc/>
    [UiThreadOnly]
    public bool HasImage()
    {
        UiThread.VerifyAccess();
        return Image is not null;
    }

    /// <inheritdoc/>
    /// <remarks>
    /// An empty text is no text, as a paste of it changes nothing.
    /// </remarks>
    [UiThreadOnly]
    public bool HasText()
    {
        UiThread.VerifyAccess();
        return !string.IsNullOrEmpty(Text);
    }

    /// <inheritdoc/>
    [UiThreadOnly]
    public bool SetText(string text) => SetText(text, null, ClipboardPrivacy.Normal);

    /// <inheritdoc/>
    [UiThreadOnly]
    public bool SetText(string text, string? html) => SetText(text, html, ClipboardPrivacy.Normal);

    /// <inheritdoc/>
    [UiThreadOnly]
    public bool SetText(string text, ClipboardPrivacy privacy) => SetText(text, null, privacy);

    /// <inheritdoc/>
    [UiThreadOnly]
    public bool SetText(string text, string? html, ClipboardPrivacy privacy)
    {
        ArgumentNullException.ThrowIfNull(text);
        Clipboard.VerifyPrivacy(privacy);
        if (!Opens())
        {
            return false;
        }

        Text = text;
        Html = html;
        Image = null;
        Privacy = privacy;
        return true;
    }

    /// <inheritdoc/>
    [UiThreadOnly]
    public bool SetImage(ClipboardImage image, string? text = null, string? html = null, ClipboardPrivacy privacy = ClipboardPrivacy.Normal)
    {
        ArgumentNullException.ThrowIfNull(image);
        Clipboard.VerifyPrivacy(privacy);
        if (!Opens() || image.ToWritable() is not { } writable)
        {
            return false;
        }

        Text = string.IsNullOrEmpty(text) ? null : text;
        Html = html;
        Image = writable;
        Privacy = privacy;
        return true;
    }

    private bool Opens()
    {
        UiThread.VerifyAccess();
        return !Fails;
    }
}
