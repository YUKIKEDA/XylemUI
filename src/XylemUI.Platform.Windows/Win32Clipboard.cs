using System.Buffers;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.InteropServices;
using TerraFX.Interop.Windows;
using static TerraFX.Interop.Windows.Windows;

namespace XylemUI.Platform.Windows;

/// <summary>
/// The clipboard of Windows: plain text as <c>CF_UNICODETEXT</c>, HTML as <c>HTML Format</c>, and images as <c>PNG</c> and
/// a bitmap (design §4.9, "The clipboard"; §6.0, "アプリから使うクリップボード"; §13.1, "書式のある文字を編集する欄"), with the marks of a
/// <see cref="ClipboardPrivacy"/> beside them (§6.0, "履歴に残さない書き方（行 PL5）"). It opens the clipboard once for
/// each call and does not try again: a clipboard another program holds open fails the call (GPUI's <c>clipboard.rs</c> lines 346 to
/// 355), where waiting to try again would stop the UI thread. The clear that <see cref="ClearAfter"/> asks for tries again on the
/// UI thread's queue instead (§6.0, "時間で消す（行 PL6）").
/// </summary>
/// <remarks>
/// What it puts on the clipboard is owned by a message-only window of its own (<see cref="Owner"/>): Microsoft's "OpenClipboard
/// function" page says that after <c>OpenClipboard(NULL)</c>, <c>EmptyClipboard</c> sets the owner to <c>NULL</c> and
/// <c>SetClipboardData</c> then fails. The code follows that documented contract even where one machine lets the sequence succeed
/// (<c>docs/design-decisions.md</c>, "Interop / Platform").
/// The window is the host's, not an app window's: the clipboard is the OS's one and belongs to the app tier, and it reads and
/// writes with no app window open (design §6.0). The loop's wake window is not used, so that <c>Win32MessageLoop.Wake</c> still
/// does nothing before the loop starts (Issue #928).
/// </remarks>
internal sealed unsafe class Win32Clipboard : IClipboard, ClipboardClear.IOwner
{
    private const uint UnicodeText = CF.CF_UNICODETEXT;
    private const string OwnerClassName = "XylemUI.Clipboard";

    // Registered by name, once for the process; Windows gives every program the same number (RegisterClipboardFormatW's page).
    private static readonly uint HtmlFormat = Register("HTML Format");
    private static readonly uint PngFormat = Register("PNG");

    // The marks of ClipboardPrivacy.Private and Secret, from Microsoft's "Clipboard Formats", "Cloud Clipboard and Clipboard History
    // Formats": a DWORD of 0 in the first keeps the content out of the history, in the second out of the sync, and the third, with
    // any value, out of both. Firefox puts the three (widget/windows/nsClipboard.cpp lines 526 to 541).
    private static readonly uint[] PrivacyFormats =
    [
        Register("CanIncludeInClipboardHistory"),
        Register("CanUploadToCloudClipboard"),
        Register("ExcludeClipboardContentFromMonitorProcessing"),
    ];

    private static nint _sharedOwner;

    private readonly Func<HWND> _owner;
    private readonly uint[] _privacyFormats;
    private readonly TimeProvider _time;
    private readonly SynchronizationContext? _queue;

    // The clipboard's sequence number after the last successful write, read before the clipboard was closed, so that it is not
    // another program's; null after a write that failed, before any, or when the window station gives none (0).
    private uint? _written;

    // Made at the first ClearAfter: an app that never calls it has no timer.
    [SuppressMessage(
        "Performance",
        "CA1859:Use concrete types when possible for improved performance",
        Justification = "The interface keeps the request's code out of an app that never calls ClearAfter (design §6.0, \"使わないアプリ\")."
    )]
    private IClipboardClear? _clear;

    /// <summary>
    /// Initializes a new instance of the <see cref="Win32Clipboard"/> class, whose owner window is the process's (<see cref="Owner"/>).
    /// </summary>
    public Win32Clipboard()
        : this(static () => Owner, PrivacyFormats, TimeProvider.System, null) { }

    /// <summary>
    /// Initializes a new instance of the <see cref="Win32Clipboard"/> class, whose owner window is the one <paramref name="owner"/>
    /// gives at each call: the tests give one with no window.
    /// </summary>
    /// <param name="owner">Gives the owner window, or <see cref="HWND.NULL"/> for none.</param>
    internal Win32Clipboard(Func<HWND> owner)
        : this(owner, PrivacyFormats) { }

    /// <summary>
    /// Initializes a new instance of the <see cref="Win32Clipboard"/> class with the formats of its privacy marks: the tests give one of
    /// 0, a format that cannot be put, to make a mark fail after the content was put.
    /// </summary>
    /// <param name="owner">Gives the owner window, or <see cref="HWND.NULL"/> for none.</param>
    /// <param name="privacyFormats">The formats that a <see cref="ClipboardPrivacy.Private"/> or a <see cref="ClipboardPrivacy.Secret"/>
    /// copy puts a DWORD of 0 in.</param>
    internal Win32Clipboard(Func<HWND> owner, uint[] privacyFormats)
        : this(owner, privacyFormats, TimeProvider.System, null) { }

    /// <summary>
    /// Initializes a new instance of the <see cref="Win32Clipboard"/> class with the clock and the queue of <see cref="ClearAfter"/>:
    /// the tests give a clock of their own and a queue they run.
    /// </summary>
    /// <param name="owner">Gives the owner window, or <see cref="HWND.NULL"/> for none.</param>
    /// <param name="privacyFormats">The formats of the privacy marks.</param>
    /// <param name="time">The clock of the clear's time.</param>
    /// <param name="queue">The UI thread's queue, where the clear runs; <see langword="null"/> for the synchronization context of the
    /// thread at the first <see cref="ClearAfter"/>, which is the loop's.</param>
    internal Win32Clipboard(Func<HWND> owner, uint[] privacyFormats, TimeProvider time, SynchronizationContext? queue)
    {
        ArgumentNullException.ThrowIfNull(owner);
        ArgumentNullException.ThrowIfNull(privacyFormats);
        ArgumentNullException.ThrowIfNull(time);
        _owner = owner;
        _privacyFormats = privacyFormats;
        _time = time;
        _queue = queue;
    }

    /// <summary>
    /// Gets the formats that a <see cref="ClipboardPrivacy.Private"/> or a <see cref="ClipboardPrivacy.Secret"/> copy puts a DWORD of 0
    /// in, as registered for this process: the tests read them on the clipboard.
    /// </summary>
    internal static ReadOnlySpan<uint> PrivacyFormatsOf => PrivacyFormats;

    /// <summary>
    /// Gets the message-only window that owns what the clipboard puts on it, or <see cref="HWND.NULL"/> when there is none: the
    /// window is made on the UI thread only, at the first call that opens the clipboard there, and kept for the process, as the
    /// loop's wake window is (design §6.0; Issue #928). A call off the UI thread before then, or a call whose window could not be
    /// made, gets none, and a later call on the UI thread tries again (<see cref="OwnerIn"/>).
    /// </summary>
    internal static HWND Owner => OwnerIn(ref _sharedOwner, static () => MessageWindow.Create(OwnerClassName, out _));

    /// <summary>
    /// Returns the owner window kept in <paramref name="slot"/>, making it with <paramref name="create"/> first when the slot holds
    /// none and the calling thread is the UI thread. A window that could not be made leaves the slot empty, so the next call on the
    /// UI thread tries again. <see cref="Owner"/> calls it with the process's slot; the tests call it with a slot of their own.
    /// </summary>
    /// <param name="slot">The window kept, as a handle's value; 0 for none.</param>
    /// <param name="create">Makes the window; returns <see cref="HWND.NULL"/> when it could not be made.</param>
    /// <returns>The window; <see cref="HWND.NULL"/> when there is none.</returns>
    internal static HWND OwnerIn(ref nint slot, Func<HWND> create)
    {
        // Made on the UI thread only: a window belongs to the thread that made it and goes when that thread ends, which would leave
        // the clipboard with an owner that no longer exists.
        nint owner = Volatile.Read(ref slot);
        if (owner == 0 && UiThread.CheckAccess())
        {
            owner = (nint)create();
            Volatile.Write(ref slot, owner);
        }

        return (HWND)owner;
    }

    /// <inheritdoc/>
    /// <remarks>
    /// With no owner window (<see cref="Owner"/>), it opens the clipboard with none: reading needs no owner.
    /// </remarks>
    [UiThreadOnly]
    public string? GetText() =>
        Read(static () =>
        {
            HANDLE data = GetClipboardData(UnicodeText);
            return data == HANDLE.NULL ? null : ReadText((HGLOBAL)data.Value);
        });

    /// <inheritdoc/>
    [UiThreadOnly]
    public string? GetHtml() => Read(static () => BytesOf(HtmlFormat) is { } bytes ? ClipboardFormats.ToHtml(bytes) : null);

    /// <inheritdoc/>
    /// <remarks>
    /// A <c>PNG</c> comes first, as it is a whole file already; Windows gives a <c>CF_DIB</c> for any other bitmap ("Synthesized
    /// Clipboard Formats").
    /// </remarks>
    [UiThreadOnly]
    public ClipboardImage? GetImage() =>
        Read(static () =>
            BytesOf(PngFormat) is { Length: > 0 } png ? new ClipboardImage(png, "image/png")
            : BytesOf(CF.CF_DIB) is { } dib && ClipboardFormats.ToBitmapFile(dib) is { } file ? new ClipboardImage(file, "image/bmp")
            : null
        );

    /// <inheritdoc/>
    [UiThreadOnly]
    public bool HasImage()
    {
        UiThread.VerifyAccess();
        return (PngFormat != 0 && IsClipboardFormatAvailable(PngFormat) != BOOL.FALSE) || IsClipboardFormatAvailable(CF.CF_DIB) != BOOL.FALSE;
    }

    /// <summary>
    /// Reads the text of a <c>CF_UNICODETEXT</c> block that another process may have written: to its first null, and never past the
    /// block's end.
    /// </summary>
    /// <param name="memory">The block.</param>
    /// <returns>The text, or <see langword="null"/> when the block cannot be locked.</returns>
    internal static string? ReadText(HGLOBAL memory)
    {
        var text = (char*)GlobalLock(memory);
        if (text is null)
        {
            return null;
        }

        try
        {
            var units = new ReadOnlySpan<char>(text, (int)Math.Min(GlobalSize(memory) / sizeof(char), int.MaxValue));
            int end = units.IndexOf('\0');
            return new string(end < 0 ? units : units[..end]);
        }
        finally
        {
            _ = GlobalUnlock(memory);
        }
    }

    /// <inheritdoc/>
    /// <remarks>
    /// It asks with <c>IsClipboardFormatAvailable</c>, which needs no open clipboard; Microsoft's documentation gives it for a menu
    /// that enables its paste.
    /// </remarks>
    [UiThreadOnly]
    public bool HasText()
    {
        UiThread.VerifyAccess();
        return IsClipboardFormatAvailable(UnicodeText) != BOOL.FALSE;
    }

    /// <inheritdoc/>
    /// <remarks>
    /// With no owner window (<see cref="Owner"/>), it returns <see langword="false"/> and leaves the clipboard as it was: the
    /// documentation says <c>SetClipboardData</c> fails on a clipboard with no owner (see the class's remarks).
    /// </remarks>
    [UiThreadOnly]
    public bool SetText(string text) => SetText(text, null, ClipboardPrivacy.Normal);

    /// <inheritdoc/>
    /// <remarks>
    /// With no owner window it does what <see cref="SetText(string)"/> does.
    /// </remarks>
    [UiThreadOnly]
    public bool SetText(string text, string? html) => SetText(text, html, ClipboardPrivacy.Normal);

    /// <inheritdoc/>
    /// <remarks>
    /// With no owner window it does what <see cref="SetText(string)"/> does.
    /// </remarks>
    [UiThreadOnly]
    public bool SetText(string text, ClipboardPrivacy privacy) => SetText(text, null, privacy);

    /// <inheritdoc/>
    /// <remarks>
    /// The marks go after the content, in the same opening of the clipboard: a mark that cannot be put empties it, so that no content
    /// is left to go into the history without them. With no owner window it does what <see cref="SetText(string)"/> does.
    /// </remarks>
    [UiThreadOnly]
    public bool SetText(string text, string? html, ClipboardPrivacy privacy)
    {
        ArgumentNullException.ThrowIfNull(text);
        Clipboard.VerifyPrivacy(privacy);
        UiThread.VerifyAccess();
        return Write(null, text, html, privacy);
    }

    /// <inheritdoc/>
    /// <remarks>
    /// The image goes first, as the most of what was copied: <c>PNG</c>, which keeps what is transparent, then <c>CF_DIBV5</c>, from
    /// which Windows makes <c>CF_DIB</c> and <c>CF_BITMAP</c> ("Synthesized Clipboard Formats"). Chromium writes them in the same
    /// order. The privacy marks go last, as in <see cref="SetText(string, string?, ClipboardPrivacy)"/>. With no owner window it does
    /// what <see cref="SetText(string)"/> does.
    /// </remarks>
    [UiThreadOnly]
    public bool SetImage(ClipboardImage image, string? text = null, string? html = null, ClipboardPrivacy privacy = ClipboardPrivacy.Normal)
    {
        ArgumentNullException.ThrowIfNull(image);
        Clipboard.VerifyPrivacy(privacy);
        UiThread.VerifyAccess();

        // Read before the clipboard is emptied: an image that cannot be read leaves what it held, and fails as every write does,
        // with nothing to clear (design §6.0, "後の書き込みが失敗した時").
        if (image.ToWritable() is not { } writable)
        {
            _written = null;
            return false;
        }

        return Write(writable, string.IsNullOrEmpty(text) ? null : text, html, privacy);
    }

    // Puts what is given in place of what the clipboard held, or leaves it empty when a part of it cannot be put.
    private bool Write(ClipboardImage? image, string? text, string? html, ClipboardPrivacy privacy)
    {
        // A write that fails leaves nothing to clear (ClearAfter); what a request held stays asked for, as the clipboard is as it was.
        HWND owner = _owner();
        if (owner == HWND.NULL || OpenClipboard(owner) == BOOL.FALSE)
        {
            _written = null;
            return false;
        }

        try
        {
            if (EmptyClipboard() == BOOL.FALSE)
            {
                _written = null;
                return false;
            }

            // HTML goes before the text beside an image, the fuller format first; a copy of text puts the text first.
            bool put = image is null
                ? PutText(text) && PutHtml(html)
                : Put(PngFormat, image.Data.Span)
                    && Put(CF.CF_DIBV5, ClipboardFormats.BitmapBytes(image), image, ClipboardFormats.WriteBitmap)
                    && PutHtml(html)
                    && PutText(text);
            put = put && (privacy == ClipboardPrivacy.Normal || PutPrivacyMarks());
            if (!put)
            {
                _ = EmptyClipboard();
                _written = null;
                return false;
            }
        }
        finally
        {
            _ = CloseClipboard();
        }

        // Read after closing, which raises the number again as Windows adds the formats it converts to; kept only while the
        // window still owns the clipboard, so that a write of another program right after the close is never taken as ours
        // (design §6.0, "まだ自分の中身か").
        uint written = GetClipboardSequenceNumber();
        _written = written != 0 && GetClipboardOwner() == owner ? written : null;
        _clear?.Cancel();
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
    /// Clears what <see cref="ClearAfter"/> asked for, as the app ends (design §6.0, "アプリを終える時"): when the loop has ended and
    /// the host is disposed, and when the session ends.
    /// </summary>
    [UiThreadOnly]
    internal void End()
    {
        UiThread.VerifyAccess();
        _clear?.End();
    }

    /// <summary>Checks the time of what <see cref="ClearAfter"/> asked for again: the PC woke from sleep (<c>PBT_APMRESUMEAUTOMATIC</c>).</summary>
    [UiThreadOnly]
    internal void Resumed()
    {
        UiThread.VerifyAccess();
        _clear?.Resumed();
    }

    bool ClipboardClear.IOwner.Holds(ulong mark) => GetClipboardSequenceNumber() == mark;

    // The one wait of the UI thread, at the app's end and for 1 second at most (design §6.0, "アプリを終える時", 作り手の選択).
#pragma warning disable RS0030
    void ClipboardClear.IOwner.Wait(TimeSpan interval) => Thread.Sleep(interval);
#pragma warning restore RS0030

    // The check and the clear in one opening of the clipboard, so that what another program writes after the check stays.
    ClipboardClear.Outcome ClipboardClear.IOwner.TryClear(ulong mark)
    {
        if (GetClipboardSequenceNumber() != mark)
        {
            return ClipboardClear.Outcome.NotOurs;
        }

        if (OpenClipboard(_owner()) == BOOL.FALSE)
        {
            return GetClipboardSequenceNumber() == mark ? ClipboardClear.Outcome.Busy : ClipboardClear.Outcome.NotOurs;
        }

        try
        {
            // An EmptyClipboard that fails ends the request too: trying it again would not end.
            return GetClipboardSequenceNumber() == mark && EmptyClipboard() != BOOL.FALSE
                ? ClipboardClear.Outcome.Cleared
                : ClipboardClear.Outcome.NotOurs;
        }
        finally
        {
            _ = CloseClipboard();
        }
    }

    // A NUL inside the text would end it for every reader: it becomes a space, as GPUI writes it (clipboard.rs lines 181 to 188).
    private static bool PutText(string? text) => text is null || Put(UnicodeText, MemoryMarshal.AsBytes((text.Replace('\0', ' ') + '\0').AsSpan()));

    private static bool PutHtml(string? html) => html is null || Put(HtmlFormat, ClipboardFormats.FromHtml(html));

    // A DWORD of 0 in each privacy format; Windows has no mark of a secret, so Private and Secret put the same (Chromium's
    // ui/base/clipboard/clipboard_win.cc, line 1059).
    private bool PutPrivacyMarks()
    {
        ReadOnlySpan<byte> zero = [0, 0, 0, 0];
        foreach (uint format in _privacyFormats)
        {
            if (!Put(format, zero))
            {
                return false;
            }
        }

        return true;
    }

    private static uint Register(string name)
    {
        fixed (char* format = name)
        {
            return RegisterClipboardFormatW(format);
        }
    }

    // A copy of the bytes the open clipboard holds in a format; null for none, and for a format that could not be registered (0).
    private static byte[]? BytesOf(uint format)
    {
        HANDLE data = format == 0 ? HANDLE.NULL : GetClipboardData(format);
        if (data == HANDLE.NULL)
        {
            return null;
        }

        var memory = (HGLOBAL)data.Value;
        void* bytes = GlobalLock(memory);
        if (bytes is null)
        {
            return null;
        }

        try
        {
            nuint size = GlobalSize(memory);
            return size > (nuint)Array.MaxLength ? null : new ReadOnlySpan<byte>(bytes, (int)size).ToArray();
        }
        finally
        {
            _ = GlobalUnlock(memory);
        }
    }

    // Puts a copy of the bytes on the open clipboard.
    private static bool Put(uint format, ReadOnlySpan<byte> bytes) =>
        Put(format, bytes.Length, bytes, static (target, source) => source.CopyTo(target));

    // Puts a block of `length` bytes that `write` fills on the open clipboard.
    private static bool Put<T>(uint format, int length, T source, SpanAction<byte, T> write)
        where T : allows ref struct
    {
        HGLOBAL memory = format == 0 ? HGLOBAL.NULL : GlobalAlloc(GMEM.GMEM_MOVEABLE, (nuint)length);
        if (memory == HGLOBAL.NULL)
        {
            return false;
        }

        void* target = GlobalLock(memory);
        if (target is null)
        {
            _ = GlobalFree(memory);
            return false;
        }

        write(new Span<byte>(target, length), source);
        _ = GlobalUnlock(memory);

        // The system owns the memory once SetClipboardData succeeds (its documentation); before, it is ours to free.
        if (SetClipboardData(format, (HANDLE)memory.Value) == HANDLE.NULL)
        {
            _ = GlobalFree(memory);
            return false;
        }

        return true;
    }

    // Reads the clipboard while it is open; null when it cannot be opened.
    private T? Read<T>(Func<T?> read)
        where T : class
    {
        UiThread.VerifyAccess();
        if (OpenClipboard(_owner()) == BOOL.FALSE)
        {
            return null;
        }

        try
        {
            return read();
        }
        finally
        {
            _ = CloseClipboard();
        }
    }
}
