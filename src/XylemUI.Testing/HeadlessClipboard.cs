using System.Diagnostics.CodeAnalysis;

namespace XylemUI.Testing;

/// <summary>
/// The clipboard of a <see cref="HeadlessApp"/>: plain text, HTML, and an image in memory, which a test reads and sets (design §4.9, "The clipboard";
/// §12.4).
/// </summary>
public sealed class HeadlessClipboard : IClipboard, ClipboardClear.IOwner
{
    private readonly TimeProvider _time;
    private readonly SynchronizationContext? _queue;
    private string? _text;
    private string? _html;
    private ClipboardImage? _image;

    // Counts the changes of the content, as Windows' sequence number does: a test that sets the content is another program's write.
    private ulong _changes;

    // The count after the last successful write; null after a write that failed, or before any.
    private ulong? _written;

    [SuppressMessage(
        "Performance",
        "CA1859:Use concrete types when possible for improved performance",
        Justification = "The interface keeps the request's code out of an app that never calls ClearAfter (design §6.0, \"使わないアプリ\")."
    )]
    private IClipboardClear? _clear;

    /// <summary>
    /// Initializes a new instance of the <see cref="HeadlessClipboard"/> class, whose <see cref="ClearAfter"/> waits on the system's
    /// clock and clears on the synchronization context of the thread at its first call.
    /// </summary>
    public HeadlessClipboard()
        : this(TimeProvider.System, null) { }

    /// <summary>
    /// Initializes a new instance of the <see cref="HeadlessClipboard"/> class with the clock and the queue of <see cref="ClearAfter"/>:
    /// a <see cref="HeadlessApp"/> gives its <see cref="HeadlessApp.Time"/> and its UI queue, which <see cref="HeadlessApp.Pump"/> runs.
    /// </summary>
    /// <param name="time">The clock.</param>
    /// <param name="queue">The UI queue; <see langword="null"/> for the synchronization context at the first call.</param>
    internal HeadlessClipboard(TimeProvider time, SynchronizationContext? queue)
    {
        _time = time;
        _queue = queue;
    }

    /// <summary>
    /// Gets or sets the clipboard's text; <see langword="null"/> for an empty clipboard. A test that sets it, or <see cref="Html"/> or
    /// <see cref="Image"/>, writes as another program does: what <see cref="ClearAfter"/> asked to clear stays.
    /// </summary>
    public string? Text
    {
        get => _text;
        set => Change(ref _text, value);
    }

    /// <summary>
    /// Gets or sets the clipboard's HTML; <see langword="null"/> for none.
    /// </summary>
    public string? Html
    {
        get => _html;
        set => Change(ref _html, value);
    }

    /// <summary>
    /// Gets or sets the clipboard's image; <see langword="null"/> for none.
    /// </summary>
    public ClipboardImage? Image
    {
        get => _image;
        set => Change(ref _image, value);
    }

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
    /// The clear that <see cref="ClearAfter"/> asked for tries again every 100 milliseconds while it is set.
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
            _written = null;
            return false;
        }

        _text = text;
        _html = html;
        _image = null;
        Written(privacy);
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
            _written = null;
            return false;
        }

        _text = string.IsNullOrEmpty(text) ? null : text;
        _html = html;
        _image = writable;
        Written(privacy);
        return true;
    }

    /// <inheritdoc/>
    [UiThreadOnly]
    public bool ClearAfter(TimeSpan delay)
    {
        ClipboardClear.VerifyDelay(delay);
        UiThread.VerifyAccess();

        // Nothing written yet, or a write that failed: nothing new to ask for, and what was asked before stays, as what it clears may
        // still be on the clipboard (design §6.0, "後の書き込みが失敗した時").
        if (_written is not { } written)
        {
            return false;
        }

        _clear ??= new ClipboardClear(
            _time,
            _queue ?? SynchronizationContext.Current ?? throw new InvalidOperationException("The UI thread has no queue to clear in."),
            this
        );
        return _clear.Request(delay, written);
    }

    /// <summary>
    /// Clears what <see cref="ClearAfter"/> asked for, as the app ends (design §6.0, "アプリを終える時"): a <see cref="HeadlessApp"/>
    /// calls it when it is disposed. While <see cref="Fails"/> is set, it tries 11 times with no wait.
    /// </summary>
    [UiThreadOnly]
    internal void End()
    {
        UiThread.VerifyAccess();
        _clear?.End();
    }

    bool ClipboardClear.IOwner.Holds(ulong mark) => _changes == mark;

    // No wait: the clock of a test does not go on while the app ends.
    void ClipboardClear.IOwner.Wait(TimeSpan interval) { }

    ClipboardClear.Outcome ClipboardClear.IOwner.TryClear(ulong mark)
    {
        if (_changes != mark)
        {
            return ClipboardClear.Outcome.NotOurs;
        }

        if (Fails)
        {
            return ClipboardClear.Outcome.Busy;
        }

        _text = null;
        _html = null;
        _image = null;
        _changes++;
        return ClipboardClear.Outcome.Cleared;
    }

    private void Change<T>(ref T field, T value)
    {
        field = value;
        _changes++;
    }

    // A write of this clipboard drops the clear asked for before (design §6.0, "何を消すか").
    private void Written(ClipboardPrivacy privacy)
    {
        Privacy = privacy;
        _changes++;
        _written = _changes;
        _clear?.Cancel();
    }

    private bool Opens()
    {
        UiThread.VerifyAccess();
        return !Fails;
    }
}
