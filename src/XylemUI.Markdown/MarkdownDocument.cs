using System.Runtime.ExceptionServices;
using System.Text;
using XylemUI.Primitives;

namespace XylemUI.Markdown;

/// <summary>
/// Markdown text and the <see cref="Primitives.Document"/> it reads as, which <c>DocumentView</c> shows (design §13.1, "Markdown"). It
/// reads CommonMark 0.31.2 with tables, strikethrough, bare links, and task lists, and the common HTML tags; any other tag shows as
/// text, and no script runs.
/// </summary>
/// <remarks>
/// The constructor reads a text of up to <see cref="ReadAtOnceLength"/> characters at once, so the first frame shows it; a longer
/// one is read on a background thread, and the document is empty until the reading ends. After that, <see cref="Text"/> and
/// <see cref="Append"/> read the text again on a background thread, and the document keeps what it showed until the reading ends;
/// text added meanwhile is read once, after it. Each reading changes only the blocks at the top that changed: the others keep their
/// instances and identities, and with them the positions in them.
/// </remarks>
public sealed class MarkdownDocument
{
    /// <summary>
    /// The longest text that the constructor reads at once, in UTF-16 units: about 0.65 ms on the PC of the design's measurement
    /// (design §13.1, "読み取り").
    /// </summary>
    internal const int ReadAtOnceLength = 10_000;

    private readonly SynchronizationContext _ui;
    private readonly bool _softBreaksAsLineBreaks;
    private readonly StringBuilder _builder = new();
    private string? _text;
    private int _edits;
    private bool _reading;
    private TaskCompletionSource? _read;
    private Block[] _shown;

    /// <summary>
    /// Initializes a new instance of the <see cref="MarkdownDocument"/> class.
    /// </summary>
    /// <param name="text">The Markdown.</param>
    /// <param name="softBreaksAsLineBreaks">Whether a line break inside a paragraph shows as a line break, as in a chat; by default
    /// it shows as a space, as CommonMark's HTML does in a browser.</param>
    /// <exception cref="InvalidOperationException">The calling thread is not the UI thread.</exception>
    [UiThreadOnly]
    public MarkdownDocument(string text = "", bool softBreaksAsLineBreaks = false)
    {
        ArgumentNullException.ThrowIfNull(text);
        _ui = SynchronizationContext.Current ?? throw new InvalidOperationException("A Markdown document is made on the UI thread.");
        _softBreaksAsLineBreaks = softBreaksAsLineBreaks;
        _ = _builder.Append(text);
        _text = text;
        _shown = text.Length <= ReadAtOnceLength ? MarkdownReader.Read(text, softBreaksAsLineBreaks) : [];
        Document = new Document(_shown);
        if (text.Length > ReadAtOnceLength)
        {
            Edited();
        }
    }

    /// <summary>
    /// Gets the document that the text reads as.
    /// </summary>
    public Document Document { get; }

    /// <summary>
    /// Gets or sets the Markdown. A new value is read on a background thread; the document changes when the reading ends.
    /// </summary>
    /// <exception cref="ArgumentNullException">The value is <see langword="null"/>.</exception>
    [UiThreadOnly]
    public string Text
    {
        get => _text ??= _builder.ToString();
        set => SetText(value);
    }

    /// <summary>
    /// Adds text that streams in, a model's answer as it comes. The whole text is read again on a background thread, since a
    /// definition of a link added later can change how the blocks before it read (design §13.1, "Markdown").
    /// </summary>
    /// <param name="text">The text to add.</param>
    [UiThreadOnly]
    public void Append(ReadOnlySpan<char> text)
    {
        if (text.IsEmpty)
        {
            return;
        }

        _ = _builder.Append(text);
        _text = null;
        Edited();
    }

    /// <summary>
    /// Writes the part of the document between two positions as Markdown, for "Markdown としてコピー" (design §13.1, "選択とコピー").
    /// It is written from the document as it shows now, so a mark that the range cuts is closed at its edge: of "**very
    /// important**", the part "important" is "**important**".
    /// </summary>
    /// <param name="start">The one position.</param>
    /// <param name="end">The other position; it may come before <paramref name="start"/>.</param>
    /// <returns>The Markdown of the part between them.</returns>
    /// <exception cref="ArgumentException">A position names a block that is not in the document or holds no text, or an offset
    /// outside the block's text.</exception>
    [UiThreadOnly]
    public string SourceOf(DocumentPosition start, DocumentPosition end) => MarkdownWriter.Write(Document, start, end);

    /// <summary>
    /// Waits until no reading runs, for the tests.
    /// </summary>
    /// <returns>A task that completes, on the UI thread, when the document shows the whole text.</returns>
    internal Task WhenRead()
    {
        if (!_reading)
        {
            return Task.CompletedTask;
        }

        _read ??= new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        return _read.Task;
    }

    private void SetText(string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        if (string.Equals(Text, value, StringComparison.Ordinal))
        {
            return;
        }

        _ = _builder.Clear().Append(value);
        _text = value;
        Edited();
    }

    private void Edited()
    {
        _edits++;
        if (!_reading)
        {
            StartReading();
        }
    }

    private void StartReading()
    {
        _reading = true;
        _ = ThreadPool.UnsafeQueueUserWorkItem(new Reading(this, Text, _edits), preferLocal: false);
    }

    // Shows what a reading made and starts the next one when text came meanwhile. A reading that failed shows nothing: its
    // exception is thrown here, on the UI thread, where the dispatcher reports it to the app's handler (design §2.2.2).
    private void Done(Reading reading)
    {
        if (reading.Error is null)
        {
            Show(reading.Result);
        }

        if (reading.Edits != _edits)
        {
            StartReading();
        }
        else
        {
            _reading = false;
            TaskCompletionSource? read = _read;
            _read = null;
            read?.SetResult();
        }

        if (reading.Error is { } error)
        {
            ExceptionDispatchInfo.Throw(error);
        }
    }

    // Puts the blocks of a reading in the document: those at the start and at the end that show the same as before stay, those
    // between take the places of the old ones in order, keeping their identities, and the rest are added or taken out.
    private void Show(Block[] read)
    {
        Block[] old = _shown;
        int same = 0;
        while (same < old.Length && same < read.Length && SameBlocks.Same(old[same], read[same]))
        {
            same++;
        }

        int sameEnd = 0;
        while (sameEnd < old.Length - same && sameEnd < read.Length - same && SameBlocks.Same(old[^(sameEnd + 1)], read[^(sameEnd + 1)]))
        {
            sameEnd++;
        }

        int oldMiddle = old.Length - same - sameEnd;
        int readMiddle = read.Length - same - sameEnd;
        int replaced = Math.Min(oldMiddle, readMiddle);
        for (int i = 0; i < replaced; i++)
        {
            Document.Replace(same + i, read[same + i]);
        }

        if (readMiddle > oldMiddle)
        {
            Document.Insert(same + oldMiddle, read.AsSpan(same + oldMiddle, readMiddle - oldMiddle));
        }
        else if (oldMiddle > readMiddle)
        {
            Document.Remove(same + readMiddle, oldMiddle - readMiddle);
        }

        var shown = new Block[read.Length];
        for (int i = 0; i < read.Length; i++)
        {
            shown[i] =
                i < same ? old[i]
                : i >= read.Length - sameEnd ? old[i - read.Length + old.Length]
                : read[i];
        }

        _shown = shown;
    }

    private sealed class Reading(MarkdownDocument document, string source, int edits) : IThreadPoolWorkItem
    {
        public int Edits { get; } = edits;

        public Block[] Result { get; private set; } = [];

        public Exception? Error { get; private set; }

        public void Execute()
        {
            try
            {
                Result = MarkdownReader.Read(source, document._softBreaksAsLineBreaks);
            }
#pragma warning disable CA1031 // The reading's failure is thrown again on the UI thread, which reports it (design §2.2.2).
            catch (Exception error)
#pragma warning restore CA1031
            {
                Error = error;
            }

            document._ui.Post(static state => ((Reading)state!).Finish(), this);
        }

        private void Finish() => document.Done(this);
    }
}
