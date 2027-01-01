namespace XylemUI;

/// <summary>
/// The OS's clipboard: plain text, HTML, and images (design §6.0, "アプリから使うクリップボード"; §4.9, "The clipboard"). The text fields
/// use it, and so do the app's own buttons and menus, as a "Copy link" button. A window provides it at its root under
/// <see cref="Clipboard.Current"/>; the OS has one, so every window provides the same.
/// </summary>
/// <remarks>
/// Every member is called on the UI thread, and throws <see cref="InvalidOperationException"/> on another. No member waits: when
/// another program holds the clipboard open, a member that reads gives <see langword="null"/>, one that writes gives
/// <see langword="false"/> and leaves the clipboard as it was, and neither tries again or throws. Only the clear that
/// <see cref="ClearAfter"/> asks for tries again, later and on the UI thread's queue.
/// </remarks>
public interface IClipboard
{
    /// <summary>
    /// Returns the clipboard's text.
    /// </summary>
    /// <returns>The text; <see langword="null"/> when the clipboard holds none or cannot be opened.</returns>
    [UiThreadOnly]
    string? GetText();

    /// <summary>
    /// Returns the clipboard's HTML.
    /// </summary>
    /// <returns>
    /// The whole document that was copied, with the <c>&lt;!--StartFragment--&gt;</c> and <c>&lt;!--EndFragment--&gt;</c> comments the
    /// program that copied it put around what was selected; <see langword="null"/> when the clipboard holds none, holds one that
    /// cannot be read, or cannot be opened. It comes from another program: do not trust it.
    /// </returns>
    [UiThreadOnly]
    string? GetHtml();

    /// <summary>
    /// Returns the clipboard's image.
    /// </summary>
    /// <returns>The image; <see langword="null"/> when the clipboard holds none or cannot be opened.</returns>
    [UiThreadOnly]
    ClipboardImage? GetImage();

    /// <summary>
    /// Returns whether the clipboard holds an image, without reading it: a context menu enables its paste with it when it opens.
    /// </summary>
    /// <returns>Whether the clipboard holds an image. <see cref="GetImage"/> may still give none, for one that cannot be read.</returns>
    [UiThreadOnly]
    bool HasImage();

    /// <summary>
    /// Puts text on the clipboard, in place of what it held.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <returns>Whether the text is on the clipboard: <see langword="false"/> when the clipboard cannot be opened.</returns>
    [UiThreadOnly]
    bool SetText(string text);

    /// <summary>
    /// Puts text and the same content as HTML on the clipboard at once, in place of what it held: a program that pastes takes the one it
    /// can use.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="html">The HTML of what was selected, with no <c>html</c> or <c>body</c> around it; <see langword="null"/> for text only.</param>
    /// <returns>Whether both are on the clipboard. When only one could be put, the clipboard is left empty.</returns>
    [UiThreadOnly]
    bool SetText(string text, string? html);

    /// <summary>
    /// Puts text on the clipboard, in place of what it held, with the marks of <paramref name="privacy"/>: a password is copied as
    /// <see cref="ClipboardPrivacy.Secret"/>.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="privacy">What the marks ask of the clipboard's history, its sync, and the programs that record it.</param>
    /// <returns>Whether the text and its marks are on the clipboard: <see langword="false"/> when the clipboard cannot be opened. When
    /// the text could be put and a mark could not, the clipboard is left empty.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="privacy"/> is not a value of
    /// <see cref="ClipboardPrivacy"/>.</exception>
    [UiThreadOnly]
    bool SetText(string text, ClipboardPrivacy privacy);

    /// <summary>
    /// Puts text and the same content as HTML on the clipboard at once, in place of what it held, with the marks of
    /// <paramref name="privacy"/>.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="html">The HTML, as in <see cref="SetText(string, string?)"/>; <see langword="null"/> for text only.</param>
    /// <param name="privacy">What the marks ask of the clipboard's history, its sync, and the programs that record it.</param>
    /// <returns>Whether both and the marks are on the clipboard. When only a part could be put, the clipboard is left empty.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="privacy"/> is not a value of
    /// <see cref="ClipboardPrivacy"/>.</exception>
    [UiThreadOnly]
    bool SetText(string text, string? html, ClipboardPrivacy privacy);

    /// <summary>
    /// Puts an image on the clipboard, and the same content as text and HTML with it when the app gives them, in place of what it held:
    /// a program that cannot paste an image takes the text.
    /// </summary>
    /// <remarks>
    /// An image of <see cref="ClipboardImage.FromPixels"/> is only copied here. One made from a file's bytes is read here, on the UI
    /// thread: any format the image element reads, told by the bytes and not by <see cref="ClipboardImage.MediaType"/>.
    /// </remarks>
    /// <param name="image">The image.</param>
    /// <param name="text">The text; <see langword="null"/> or an empty one for none.</param>
    /// <param name="html">The HTML, as in <see cref="SetText(string, string?)"/>; <see langword="null"/> for none.</param>
    /// <param name="privacy">What the marks ask of the clipboard's history, its sync, and the programs that record it;
    /// <see cref="ClipboardPrivacy.Normal"/>, no marks, when not given.</param>
    /// <returns>Whether everything, the marks with it, is on the clipboard. <see langword="false"/> with the clipboard as it was when it cannot be opened,
    /// or when the image cannot be read or has more than 67,108,864 pixels (8,192 × 8,192); when only a part could be put, the
    /// clipboard is left empty.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="image"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="privacy"/> is not a value of
    /// <see cref="ClipboardPrivacy"/>.</exception>
    [UiThreadOnly]
    bool SetImage(ClipboardImage image, string? text = null, string? html = null, ClipboardPrivacy privacy = ClipboardPrivacy.Normal);

    /// <summary>
    /// Returns whether the clipboard holds text, without reading it: a context menu enables its paste with it when it opens (design
    /// §4.9, "The context menu").
    /// </summary>
    /// <returns>Whether the clipboard holds text.</returns>
    [UiThreadOnly]
    bool HasText();

    /// <summary>
    /// Asks to clear what this clipboard wrote last (the last <c>SetText</c> or <c>SetImage</c> that returned <see langword="true"/>)
    /// after <paramref name="delay"/>, and only if the clipboard still holds it then: what the user or another program copied since
    /// stays (design §6.0, "時間で消す（行 PL6）"). A password manager copies a password with <see cref="ClipboardPrivacy.Secret"/> and
    /// asks for this.
    /// </summary>
    /// <remarks>
    /// <para>
    /// One request is held: a second call replaces the time of the first, and a later write of this clipboard drops it, so that
    /// what was written then stays unless asked for again. Nothing is cleared inside the call; with 0 it is cleared at the next item
    /// of the UI thread's queue. The time goes on while the PC sleeps, and what is due is cleared when it wakes. When another program
    /// holds the clipboard open at the time, the clear tries again every 100 milliseconds until it clears or the clipboard holds
    /// something else.
    /// </para>
    /// <para>
    /// When the app ends before the time, normally or because the user signs out or Windows shuts down, it clears then, trying for
    /// up to 1 second; a crash or a killed process cannot. Whether what was written is still on the clipboard is told by the OS's
    /// count of the clipboard's changes, not by its content: when the user copies the same text again, it is theirs and stays.
    /// </para>
    /// <para>
    /// Clearing empties the clipboard only: what was written with <see cref="ClipboardPrivacy.Normal"/> stays in Windows' clipboard
    /// history (Win+V) and in its sync to other devices. Write what must not stay there with <see cref="ClipboardPrivacy.Private"/>
    /// or <see cref="ClipboardPrivacy.Secret"/>.
    /// </para>
    /// </remarks>
    /// <param name="delay">The time, from 0 to 4,294,967,294 milliseconds, as for <c>Task.Delay</c>.</param>
    /// <returns>Whether the request is held: <see langword="false"/>, with none held, when this clipboard wrote nothing yet, its last
    /// write failed, or the clipboard holds something else now.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="delay"/> is negative, <see cref="Timeout.InfiniteTimeSpan"/>
    /// among them, or longer than 4,294,967,294 milliseconds; the request held does not change.</exception>
    [UiThreadOnly]
    bool ClearAfter(TimeSpan delay);
}

/// <summary>
/// The key under which a window provides the <see cref="IClipboard"/> (design §2.13, §6.0 "アプリから使うクリップボード").
/// </summary>
public static class Clipboard
{
    /// <summary>
    /// Gets the key of the clipboard: a window provides the OS's at its root, and a test may provide a fake one for a part of the
    /// tree, which the text fields in that part use too. The key has no default, so a lookup outside a window throws
    /// <see cref="InvalidOperationException"/>.
    /// </summary>
    /// <remarks>
    /// Read it before an <c>await</c>: a lookup needs the current scope, which a continuation does not have (design §2.13). The
    /// clipboard that was read can be called after it.
    /// </remarks>
    public static Context<IClipboard> Current { get; } = new();

    /// <summary>
    /// Throws when <paramref name="privacy"/> is not a value of <see cref="ClipboardPrivacy"/>.
    /// </summary>
    /// <param name="privacy">The privacy.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="privacy"/> is not a value of
    /// <see cref="ClipboardPrivacy"/>.</exception>
    internal static void VerifyPrivacy(ClipboardPrivacy privacy)
    {
        // A range check, as ElementExtensions makes: Enum.IsDefined allocates on its first calls after a blocking collection.
        if ((uint)privacy > (uint)ClipboardPrivacy.Secret)
        {
            throw new ArgumentOutOfRangeException(nameof(privacy), privacy, "The privacy is a value of ClipboardPrivacy.");
        }
    }
}
