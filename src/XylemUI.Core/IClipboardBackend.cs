namespace XylemUI;

/// <summary>
/// The OS's clipboard: plain text, HTML, and images (design §6.0, §4.9 "The clipboard", §13.1 "書式のある文字を編集する欄"). Synchronous: the clipboard of Windows opens on the
/// calling thread, and a call that cannot open it fails at once rather than waiting to try again on the UI thread.
/// </summary>
public interface IClipboardBackend
{
    /// <summary>
    /// Returns the clipboard's text.
    /// </summary>
    /// <returns>The text; <see langword="null"/> when the clipboard holds none or cannot be opened.</returns>
    string? GetText();

    /// <summary>
    /// Returns the clipboard's HTML.
    /// </summary>
    /// <returns>
    /// The whole document that was copied, with the <c>&lt;!--StartFragment--&gt;</c> and <c>&lt;!--EndFragment--&gt;</c> comments the
    /// program that copied it put around what was selected; <see langword="null"/> when the clipboard holds none, holds one that
    /// cannot be read, or cannot be opened. It comes from another program: do not trust it.
    /// </returns>
    string? GetHtml();

    /// <summary>
    /// Returns the clipboard's image.
    /// </summary>
    /// <returns>The image; <see langword="null"/> when the clipboard holds none or cannot be opened.</returns>
    ClipboardImage? GetImage();

    /// <summary>
    /// Returns whether the clipboard holds an image, without reading it: a context menu enables its paste with it when it opens.
    /// </summary>
    /// <returns>Whether the clipboard holds an image. <see cref="GetImage"/> may still give none, for one that cannot be read.</returns>
    bool HasImage();

    /// <summary>
    /// Puts text on the clipboard, in place of what it held.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <returns>Whether the text is on the clipboard: <see langword="false"/> when the clipboard cannot be opened.</returns>
    bool SetText(string text);

    /// <summary>
    /// Puts text and the same content as HTML on the clipboard at once, in place of what it held: a program that pastes takes the one it
    /// can use.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="html">The HTML of what was selected, with no <c>html</c> or <c>body</c> around it; <see langword="null"/> for text only.</param>
    /// <returns>Whether both are on the clipboard. When only one could be put, the clipboard is left empty.</returns>
    bool SetText(string text, string? html);

    /// <summary>
    /// Returns whether the clipboard holds text, without reading it: a context menu enables its paste with it when it opens (design
    /// §4.9, "The context menu").
    /// </summary>
    /// <returns>Whether the clipboard holds text.</returns>
    bool HasText();
}
