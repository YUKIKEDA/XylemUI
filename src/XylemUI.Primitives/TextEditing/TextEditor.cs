using XylemUI.RecordTextSwitches.Primitives;
using XylemUI.Text.Unicode;

namespace XylemUI.Primitives;

/// <summary>
/// The text of a text field and its selection, with the edits that change them and their undo (design §4.9), the formatters each edit
/// passes, and the atomic ranges each edit moves (design §13.1, "文字の入力の組", "編集の通り道"). It knows nothing of the lines on the
/// screen: a move by line is the field's, which sets the caret here.
/// </summary>
/// <param name="multiline">Whether the field holds more than one line: a single-line field keeps a pasted text's first line.</param>
internal sealed class TextEditor(bool multiline)
{
    // Edits less than this apart join one group of undo (zed's text.rs lines 225 to 230).
    private static readonly TimeSpan GroupInterval = TimeSpan.FromMilliseconds(300);

    private readonly List<UndoGroup> _undo = [];
    private readonly List<UndoGroup> _redo = [];

    // Whether the next edit may join the last group: an edit of typing or deletion, with no move or other edit between.
    private bool _groupOpen;

    // Whether the formatters are running, and whether one of them asked to forget the undo when the edit ends.
    private bool _formatting;
    private bool _forget;
    private TimeSpan _lastEdit;
    private int? _maxLength;
    private TextFormatter? _limit;

    // The text the kept runs of the rules looking back were found on, and the runs (Issue #1772).
    private string? _runsText;
    private Graphemes.Runs _runs;

    /// <summary>
    /// Gets the text.
    /// </summary>
    public string Text { get; private set; } = string.Empty;

    /// <summary>
    /// Gets the selection.
    /// </summary>
    public TextSelection Selection { get; private set; }

    /// <summary>
    /// Gets or sets the most grapheme clusters the text holds; <see langword="null"/> for no limit. Each edit but undo passes
    /// <see cref="TextFormatters.MaxLength(int)"/> after <see cref="Formatters"/>; a text set from outside does not.
    /// </summary>
    public int? MaxLength
    {
        get => _maxLength;
        set => SetMaxLength(value);
    }

    /// <summary>
    /// Gets or sets the formatters each edit but undo passes, in order, before the text is written; <see langword="null"/> for none.
    /// </summary>
    public IReadOnlyList<TextFormatter>? Formatters { get; set; }

    /// <summary>
    /// Gets or sets what runs when <see cref="MaxLength"/> dropped a part of the text an edit put in, before the edit is written.
    /// </summary>
    public Action? OverLimit { get; set; }

    /// <summary>
    /// Gets or sets the atomic ranges the edits move, in order of their starts, none overlapping; <see langword="null"/> for a field
    /// that has none (no <see cref="TextEditing"/>).
    /// </summary>
    public List<AtomicRange>? Ranges { get; set; }

    /// <summary>
    /// Gets or sets what runs after the ranges changed.
    /// </summary>
    public Action? RangesChanged { get; set; }

    /// <summary>
    /// Gets a value indicating whether the formatters changed the last edit: its text or its selection is not what the edit made.
    /// </summary>
    public bool Reshaped { get; private set; }

    /// <summary>
    /// Gets or sets a value indicating whether the text is hidden: a move or a deletion by word goes to the text's end, as in
    /// Flutter's <c>obscureText</c>, so that the words do not show.
    /// </summary>
    public bool Password { get; set; }

    /// <summary>
    /// Gets a value indicating whether there is an edit to undo.
    /// </summary>
    public bool CanUndo => _undo.Count > 0;

    /// <summary>
    /// Gets a value indicating whether there is an edit to redo.
    /// </summary>
    public bool CanRedo => _redo.Count > 0;

    /// <summary>
    /// Gets the selected text.
    /// </summary>
    public string SelectedText => Text.Substring(Selection.Start, Selection.Length);

    /// <summary>
    /// Replaces the text from outside the field (the app wrote the signal): the caret goes to the end, the undo is forgotten
    /// (Avalonia's <c>TextBox</c>, lines 652 to 679), and the atomic ranges are taken away (design §13.1, "アプリが文字を書いた時").
    /// </summary>
    /// <param name="text">The text.</param>
    public void Reset(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        Text = text;
        Selection = TextSelection.Collapsed(text.Length);
        _undo.Clear();
        _redo.Clear();
        _groupOpen = false;
        if (Ranges is { Count: > 0 } ranges)
        {
            ranges.Clear();
            RangesChanged?.Invoke();
        }
    }

    /// <summary>
    /// Sets the selection, its ends clamped to the text, moved to the boundaries of grapheme clusters, and moved out of the atomic
    /// ranges to the nearer end; a move ends the group of undo.
    /// </summary>
    /// <param name="selection">The selection.</param>
    public void Select(TextSelection selection) => Select(selection, 0, 0);

    /// <summary>
    /// Sets the selection, each end moved out of the atomic ranges toward a side: before (negative), after (positive), or the nearer
    /// end (0).
    /// </summary>
    /// <param name="selection">The selection.</param>
    /// <param name="anchorSide">The side the anchor moves to.</param>
    /// <param name="caretSide">The side the caret moves to.</param>
    public void Select(TextSelection selection, int anchorSide, int caretSide)
    {
        var next = new TextSelection(Snap(selection.Anchor, anchorSide), Snap(selection.Caret, caretSide));
        if (next != Selection)
        {
            Selection = next;
            _groupOpen = false;
        }
    }

    /// <summary>
    /// Moves the caret to a position, or extends the selection to it.
    /// </summary>
    /// <param name="offset">The position.</param>
    /// <param name="extend">Whether the anchor stays.</param>
    /// <param name="side">The side the caret leaves an atomic range by: before (negative), after (positive), or the nearer end (0).</param>
    public void MoveTo(int offset, bool extend, int side = 0)
    {
        TextSelection selection = Selection;
        Select(new TextSelection(extend ? selection.Anchor : offset, offset), extend ? 0 : side, side);
    }

    /// <summary>
    /// Selects the whole text.
    /// </summary>
    public void SelectAll() => Select(new TextSelection(0, Text.Length));

    /// <summary>
    /// Returns a selection widened to hold each atomic range it overlaps.
    /// </summary>
    /// <param name="selection">The selection, from its start to its end.</param>
    /// <returns>The selection widened.</returns>
    public TextSelection Widen(TextSelection selection)
    {
        (int start, int end) = Cover(selection.Start, selection.End);
        return selection.Anchor <= selection.Caret ? new TextSelection(start, end) : new TextSelection(end, start);
    }

    /// <summary>
    /// Returns the position one grapheme cluster before or after a position.
    /// </summary>
    /// <param name="offset">The position.</param>
    /// <param name="forward">Whether to go forward.</param>
    /// <returns>The position; the text's end when there is none further.</returns>
    public int Character(int offset, bool forward) =>
        forward ? (offset >= Text.Length ? Text.Length : Graphemes.NextBoundary(Text, offset))
        : offset <= 0 ? 0
        : PreviousCluster(offset);

    /// <summary>
    /// Returns the position one word before or after a position: the next boundary of UAX #29 whose word is not spaces and
    /// punctuation alone, as Flutter's <c>moveByWordBoundary</c> (<c>text_painter.dart</c> lines 228 to 268), and the text's end for a
    /// hidden text.
    /// </summary>
    /// <param name="offset">The position.</param>
    /// <param name="forward">Whether to go forward.</param>
    /// <returns>Where the move by word ends.</returns>
    public int Word(int offset, bool forward)
    {
        if (Password)
        {
            return forward ? Text.Length : 0;
        }

        if (forward)
        {
            // From the boundary at or before the offset: NextBoundary starts at a boundary, and the words before it end before the
            // offset, so a held Control+Right reads each word about once (Issue #2061).
            for (int start = Words.AtOrBefore(Text, offset); start < Text.Length; )
            {
                int end = Words.NextBoundary(Text, start);
                if (end > offset && !IsSpaceOrPunctuation(start, end))
                {
                    return end;
                }

                start = end;
            }

            return Text.Length;
        }

        for (int end = offset; end > 0; )
        {
            int start = Words.PreviousBoundary(Text, end);
            if (!IsSpaceOrPunctuation(start, end))
            {
                return start;
            }

            end = start;
        }

        return 0;
    }

    /// <summary>
    /// Returns the word around a position, for a double click: the boundaries of UAX #29 on either side, widened to hold the atomic
    /// ranges the word overlaps.
    /// </summary>
    /// <param name="offset">The position.</param>
    /// <returns>The word as a selection from its start to its end.</returns>
    public TextSelection WordAt(int offset) => Widen(TextUnits.WordAt(Text, offset));

    /// <summary>
    /// Types text at the selection, which it replaces. Typing less than 300 ms after the last edit joins its group of undo.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="now">The time of the input.</param>
    /// <returns>Whether the text or the selection changed.</returns>
    public bool Type(string text, TimeSpan now) => Replace(Selection.Start, Selection.End, text, now, joins: true);

    /// <summary>
    /// Pastes text at the selection, in a group of its own. A single-line field keeps the text before its first line break, as
    /// Avalonia's <c>TextBox</c> does (lines 1257 to 1279). The atomic ranges of the text a field copied last come back when the
    /// text pasted is that text and the formatters left it as it was (design §13.1, "コピーと貼り付け").
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="now">The time of the input.</param>
    /// <returns>Whether the text or the selection changed.</returns>
    public bool Paste(string text, TimeSpan now)
    {
        ArgumentNullException.ThrowIfNull(text);
        string pasted = multiline ? text : FirstLine(text);
        TextSelection selection = Selection;
        AtomicRange[]? carried = Ranges is not null ? AtomicClipboard.RangesOf(pasted, selection.Start) : null;
        _groupOpen = false;
        bool changed = Apply(selection.Start, selection.End, pasted, now, joins: false, format: true, carried);
        _groupOpen = false;
        return changed;
    }

    /// <summary>
    /// Replaces the whole text as assistive technology's SetValue asks, as a user's edit in a group of its own: the formatters run,
    /// the caret goes to the end, and a single-line field keeps the first line (design §13.1, "編集の通り道").
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="now">The time of the request.</param>
    /// <returns>Whether the text or the selection changed.</returns>
    public bool SetValue(string text, TimeSpan now)
    {
        ArgumentNullException.ThrowIfNull(text);
        _groupOpen = false;
        bool changed = Apply(0, Text.Length, multiline ? text : FirstLine(text), now, joins: false, format: true, added: null);
        _groupOpen = false;
        return changed;
    }

    /// <summary>
    /// Replaces a range with text and makes the text an atomic range, as the app's <see cref="TextEditing.InsertAtomic"/> asks: one
    /// group of undo, passing no formatter (design §13.1, "取り消しとやり直し").
    /// </summary>
    /// <param name="start">The start of the range replaced.</param>
    /// <param name="end">Its end.</param>
    /// <param name="text">The text, not empty.</param>
    /// <param name="after">Plain text put after the range in the same edit; empty for none.</param>
    /// <param name="tag">The range's tag.</param>
    /// <param name="now">The time of the request.</param>
    public void InsertAtomic(int start, int end, string text, string after, object? tag, TimeSpan now)
    {
        _groupOpen = false;
        string put = after.Length == 0 ? text : string.Concat(text, after);
        _ = Apply(start, end, put, now, joins: false, format: false, [new AtomicRange(start, text.Length, tag)]);
        _groupOpen = false;
    }

    /// <summary>
    /// Deletes the selection, or with none the cluster or the word before or after the caret; a deletion that touches an atomic
    /// range takes all of it (design §13.1, "1 つの編集の順").
    /// </summary>
    /// <param name="forward">Whether to delete after the caret (Delete) rather than before it (Backspace).</param>
    /// <param name="word">Whether to delete to the word's boundary (with Control).</param>
    /// <param name="now">The time of the input.</param>
    /// <returns>Whether the text or the selection changed.</returns>
    public bool Delete(bool forward, bool word, TimeSpan now)
    {
        TextSelection selection = Selection;
        int start = selection.Start;
        int end = selection.End;
        if (selection.IsCollapsed)
        {
            int caret = selection.Caret;
            int to = word ? Word(caret, forward) : Character(caret, forward);
            if (to == caret)
            {
                return false;
            }

            (start, end) = (Math.Min(caret, to), Math.Max(caret, to));
        }

        (start, end) = Cover(start, end);
        return Replace(start, end, string.Empty, now, joins: true);
    }

    /// <summary>
    /// Deletes the selection, in a group of its own, and returns what it deleted: what a cut puts on the clipboard.
    /// </summary>
    /// <param name="now">The time of the input.</param>
    /// <returns>The text deleted; <see langword="null"/> when nothing was selected.</returns>
    public string? Cut(TimeSpan now)
    {
        if (Selection.IsCollapsed)
        {
            return null;
        }

        string cut = SelectedText;
        _groupOpen = false;
        _ = Replace(Selection.Start, Selection.End, string.Empty, now, joins: false);
        _groupOpen = false;
        return cut;
    }

    /// <summary>
    /// Replaces a range with committed text from an input method, as typing: the range is the one given, not the selection, grown
    /// where it would leave half of a character (<see cref="KeepPairs"/>).
    /// </summary>
    /// <param name="start">The start of the range.</param>
    /// <param name="end">The end of the range.</param>
    /// <param name="text">The text.</param>
    /// <param name="now">The time of the input.</param>
    /// <returns>Whether the text or the selection changed.</returns>
    public bool ReplaceRange(int start, int end, string text, TimeSpan now)
    {
        start = Math.Clamp(start, 0, Text.Length);
        end = Math.Clamp(end, start, Text.Length);
        KeepPairs(Text, ref start, ref end, text);
        return Replace(start, end, text, now, joins: true);
    }

    /// <summary>
    /// Grows a range an input method gave where replacing it would leave one unit of a surrogate pair, half of a character. It does
    /// not grow to graphemes: an input method may write from inside one, and its copy of the text would then differ from the
    /// field's (design §4.7, the owner's decision). An empty range inside a pair moves to the pair's start, so that nothing it
    /// did not name goes away.
    /// </summary>
    /// <param name="text">The text before the edit.</param>
    /// <param name="start">The start of the range, in the text.</param>
    /// <param name="end">The end of the range, at or after the start.</param>
    /// <param name="inserted">The text that takes the range's place: one that brings the missing unit leaves no half.</param>
    public static void KeepPairs(string text, ref int start, ref int end, ReadOnlySpan<char> inserted)
    {
        bool cutsStart = InPair(text, start) && !(inserted.Length > 0 && char.IsLowSurrogate(inserted[0]));
        bool cutsEnd = InPair(text, end) && !(inserted.Length > 0 && char.IsHighSurrogate(inserted[^1]));
        if (start == end)
        {
            // With no text there is no edit, and with text both ends of the empty range are the same place.
            if (cutsStart && cutsEnd)
            {
                start--;
                end--;
                return;
            }
        }

        start -= cutsStart ? 1 : 0;
        end += cutsEnd ? 1 : 0;
    }

    private static bool InPair(string text, int position) =>
        position > 0 && position < text.Length && char.IsSurrogatePair(text[position - 1], text[position]);

    /// <summary>
    /// Replaces a range with text an input method is composing, and puts the selection, with no undo, no formatter, and no move of
    /// the atomic ranges: what a composition writes passes them once, when it ends (<see cref="EndComposition"/>, design §4.7, "The
    /// maximum length and undo"). The range grows as <see cref="ReplaceRange"/>'s, and the caret moves with its start.
    /// </summary>
    /// <param name="start">The start of the range.</param>
    /// <param name="end">The end of the range.</param>
    /// <param name="text">The text.</param>
    /// <param name="caret">Where the caret goes.</param>
    public void Compose(int start, int end, string text, int caret)
    {
        start = Math.Clamp(start, 0, Text.Length);
        end = Math.Clamp(end, start, Text.Length);
        int given = start;
        KeepPairs(Text, ref start, ref end, text);
        caret -= given - start;
        Text = string.Concat(Text.AsSpan(0, start), text, Text.AsSpan(end));
        Selection = TextSelection.Collapsed(Math.Clamp(caret, 0, Text.Length));
        _groupOpen = false;
    }

    /// <summary>
    /// Ends a composition that started from a text: what it changed passes the formatters (the maximum length among them) and moves
    /// the atomic ranges as one edit, one group of undo of its own (design §4.7, "The maximum length and undo"; design §13.1,
    /// "formatter"). The edit is the part the input method composed, as typing there would be: a text put before an atomic range that
    /// starts with the same character moves the range. A composition that changed nothing records nothing.
    /// </summary>
    /// <param name="before">The text when the composition started.</param>
    /// <param name="selectionBefore">The selection when it started.</param>
    /// <param name="start">Where the composition starts in the text now.</param>
    /// <param name="end">Where it ends in the text now.</param>
    /// <param name="now">The time of the commit.</param>
    /// <returns>Whether the formatters changed what the input method committed.</returns>
    public bool EndComposition(string before, TextSelection selectionBefore, int start, int end, TimeSpan now)
    {
        ArgumentNullException.ThrowIfNull(before);
        string composed = Text;
        TextSelection selection = Selection;
        Text = before;
        Selection = selectionBefore;
        _groupOpen = false;
        if (string.Equals(before, composed, StringComparison.Ordinal))
        {
            Selection = selection;
            return false;
        }

        // A composition may take text that was there (a reconversion): what it left as it was at its ends is no part of the edit, so an
        // atomic range there stays.
        EditSpan taken = EditSpan.Of(before, composed, start, composed.Length - end);
        EditSpan part = EditSpan.Of(before[taken.Start..taken.BeforeEnd], composed[taken.Start..taken.AfterEnd], int.MaxValue, int.MaxValue);
        _ = Apply(
            new TextEdit(composed, selection),
            taken.Start + part.Start,
            taken.Start + part.BeforeEnd,
            now,
            joins: false,
            format: true,
            added: null
        );
        _groupOpen = false;
        return Reshaped;
    }

    /// <summary>
    /// Forgets the edits to undo and to redo. Asked by a formatter, it forgets them when the edit it formats has been recorded, so
    /// that the edit is forgotten too: a token field's separator that made a chip (design §13.1, "区切りの字").
    /// </summary>
    public void ForgetUndo()
    {
        if (_formatting)
        {
            _forget = true;
            return;
        }

        _undo.Clear();
        _redo.Clear();
        _groupOpen = false;
    }

    /// <summary>
    /// Undoes the last group of edits, its atomic ranges with it (design §13.1, "取り消しとやり直し").
    /// </summary>
    /// <returns>Whether there was one.</returns>
    public bool Undo() => Step(_undo, _redo, back: true);

    /// <summary>
    /// Redoes the last group of edits undone.
    /// </summary>
    /// <returns>Whether there was one.</returns>
    public bool Redo() => Step(_redo, _undo, back: false);

    /// <summary>
    /// Returns the atomic ranges wholly inside a part of the text, from the part's start: what a copy of the part carries.
    /// </summary>
    /// <param name="start">The part's start.</param>
    /// <param name="end">Its end.</param>
    /// <returns>The ranges; <see langword="null"/> for none.</returns>
    public AtomicRange[]? RangesIn(int start, int end)
    {
        if (Ranges is not { Count: > 0 } ranges)
        {
            return null;
        }

        List<AtomicRange>? inside = null;
        foreach (AtomicRange range in ranges)
        {
            if (range.Start >= start && range.Start + range.Length <= end)
            {
                (inside ??= []).Add(range with { Start = range.Start - start });
            }
        }

        return inside?.ToArray();
    }

    /// <summary>
    /// Returns the text before its first hard line break (UAX #14's BK, CR, LF, and NL).
    /// </summary>
    /// <param name="text">The text.</param>
    /// <returns>The first line.</returns>
    internal static string FirstLine(string text)
    {
        int line = LineBreakIn(text);
        return line < 0 ? text : text[..line];
    }

    // The offset of the first hard line break, or -1.
    private static int LineBreakIn(ReadOnlySpan<char> text)
    {
        for (int i = 0; i < text.Length; i++)
        {
            if (
                UnicodeData.LineBreak(UnicodeData.Properties(text[i]))
                is LineBreakClass.BK
                    or LineBreakClass.CR
                    or LineBreakClass.LF
                    or LineBreakClass.NL
            )
            {
                return i;
            }
        }

        return -1;
    }

    // The boundary before a position, with the runs the last call on the same text found: a walk back (Left held down, Backspace
    // repeated) over a long run of flags reads the run once, not once a step (Issue #1772).
    private int PreviousCluster(int offset) => Graphemes.PreviousBoundary(Text, offset, ref RunsOfText());

    // Whether a position is a boundary of clusters, with the same runs: Snap asks it at each caret a walk puts, back or forward.
    private bool IsCluster(int offset) => Graphemes.IsBoundary(Text, offset, ref RunsOfText());

    // The runs the calls on the text found. Every edit path (typing, Backspace and Delete by cluster or by word, a paste, the input
    // method's composition, undo, the app's write) makes a new text, and leaves the text before its start as it was: the runs are
    // cut at the first change, so a held Backspace over flags reads the run once (Issue #1772). The comparison is vectorized and
    // reads no more than the edit's copy of the text.
    private ref Graphemes.Runs RunsOfText()
    {
        if (!ReferenceEquals(_runsText, Text))
        {
            int same = _runsText is null ? 0 : _runsText.AsSpan().CommonPrefixLength(Text);
            _runs.Cut(Text, same);
            _runsText = Text;
        }

        return ref _runs;
    }

    private void SetMaxLength(int? value)
    {
        _maxLength = value;
        _limit = value is { } max ? TextFormatters.MaxLength(max) : null;
    }

    // A position at a boundary of a grapheme cluster (the start of the cluster it falls in), out of the atomic ranges toward a side.
    private int Snap(int offset, int side)
    {
        offset = Math.Clamp(offset, 0, Text.Length);
        if (offset != 0 && offset != Text.Length && !IsCluster(offset))
        {
            offset = PreviousCluster(offset);
        }

        if (Ranges is not { Count: > 0 } ranges)
        {
            return offset;
        }

        foreach (AtomicRange range in ranges)
        {
            int end = range.Start + range.Length;
            if (offset > range.Start && offset < end)
            {
                return side > 0 || (side == 0 && end - offset < offset - range.Start) ? end : range.Start;
            }
        }

        return offset;
    }

    // A part of the text widened to hold each atomic range it overlaps.
    private (int Start, int End) Cover(int start, int end)
    {
        if (Ranges is { Count: > 0 } ranges)
        {
            foreach (AtomicRange range in ranges)
            {
                int rangeEnd = range.Start + range.Length;
                if (range.Start < end && rangeEnd > start)
                {
                    start = Math.Min(start, range.Start);
                    end = Math.Max(end, rangeEnd);
                }
            }
        }

        return (start, end);
    }

    // Whether a part of the text is spaces and punctuation alone (Flutter's \p{Space_Separator}\p{Punctuation}).
    private bool IsSpaceOrPunctuation(int start, int end) => Words.IsSpaceOrPunctuation(Text.AsSpan(start, end - start));

    // Replaces a part with text and puts the caret after it, as one edit through the formatters.
    private bool Replace(int start, int end, string text, TimeSpan now, bool joins) => Apply(start, end, text, now, joins, format: true, added: null);

    private bool Apply(int start, int end, string text, TimeSpan now, bool joins, bool format, AtomicRange[]? added)
    {
        var after = new TextEdit(string.Concat(Text.AsSpan(0, start), text, Text.AsSpan(end)), TextSelection.Collapsed(start + text.Length));
        return Apply(after, start, end, now, joins, format, added, text);
    }

    // One edit (design §13.1, "1 つの編集の順"): the formatters, then the ranges moved by the difference, then the text written and
    // recorded for undo. The edit was the part from `start` to `end` of the text; the difference is anchored there.
    private bool Apply(TextEdit raw, int start, int end, TimeSpan now, bool joins, bool format, AtomicRange[]? added, string? text = null)
    {
        var before = new TextEdit(Text, Selection);
        _forget = false;
        TextEdit after = format ? Format(in before, multiline ? raw : InOneLine(in before, raw, start, end)) : raw;
        bool changed = Record(raw, after, start, end, now, joins, added, text);
        if (_forget)
        {
            _forget = false;
            ForgetUndo();
        }

        return changed;
    }

    // A single-line field's edit with the text before the first line break of what it puts in, as a paste keeps: typing and an input
    // method can carry one too (Issue #1191). An edit whose text starts with a break is refused, and keeps what it would replace. A
    // break the app wrote, around the edit, stays.
    private static TextEdit InOneLine(in TextEdit before, TextEdit raw, int start, int end)
    {
        int length = raw.Text.Length - (before.Text.Length - (end - start));
        int line = LineBreakIn(raw.Text.AsSpan(start, length));
        if (line < 0)
        {
            return raw;
        }

        if (line == 0)
        {
            return before;
        }

        int cut = start + line;
        string text = string.Concat(raw.Text.AsSpan(0, cut), raw.Text.AsSpan(start + length));
        return new TextEdit(text, new TextSelection(Math.Min(raw.Selection.Anchor, cut), Math.Min(raw.Selection.Caret, cut)));
    }

    // Writes an edit the formatters made and records it for undo; an edit they refused moves at most the selection.
    private bool Record(TextEdit raw, TextEdit after, int start, int end, TimeSpan now, bool joins, AtomicRange[]? added, string? text)
    {
        TextSelection selectionBefore = Selection;
        Reshaped = (!ReferenceEquals(after.Text, raw.Text) && after.Text != raw.Text) || after.Selection != raw.Selection;

        // The ranges pasted or inserted come only with the text that carried them, as it was; their part is the edit's own, even
        // when the text put in is the text it replaced.
        if (added is not null && (Reshaped || Ranges is null))
        {
            added = null;
        }

        // An edit the formatters left as it was differs from the text in its own part alone, which the diff anchored there would
        // find by comparing all the text around it: the part is taken as it is. One they changed back to the text it started from
        // is refused, even over a selection, where the diff anchored at the selection's ends would find the selection replaced by
        // itself; the comparison runs only for an edit the formatters changed, so that typing pays none.
        EditSpan part =
            added is not null || !Reshaped ? new EditSpan(start, end, after.Text.Length - (Text.Length - end))
            : string.Equals(after.Text, Text, StringComparison.Ordinal) ? new EditSpan(start, start, start)
            : EditSpan.Of(Text, after.Text, start, Text.Length - end);
        if (part.Start == part.BeforeEnd && part.Start == part.AfterEnd)
        {
            // The formatters refused the edit: at most the selection moves.
            TextSelection old = Selection;
            Text = after.Text;
            Select(after.Selection);
            return Selection != old;
        }

        // The text put in is the edit's own when the formatters left it: typing records no copy.
        string removed = Text.Substring(part.Start, part.BeforeEnd - part.Start);
        string inserted = text is not null && !Reshaped ? text : after.Text.Substring(part.Start, part.AfterEnd - part.Start);
        AtomicRange[]? dropped = Move(part);
        Text = after.Text;
        AddRanges(added, 0);
        Selection = new TextSelection(Snap(after.Selection.Anchor, 0), Snap(after.Selection.Caret, 0));
        if (dropped is not null || added is not null)
        {
            RangesChanged?.Invoke();
        }

        var edit = new Edit(part.Start, new UndoText(removed, dropped), new UndoText(inserted, added), selectionBefore, Selection);
        if (joins && _groupOpen && _undo.Count > 0 && now - _lastEdit < GroupInterval)
        {
            _undo[^1].Edits.Add(edit);
        }
        else
        {
            _undo.Add(new UndoGroup([edit]));
        }

        _redo.Clear();
        _groupOpen = joins;
        _lastEdit = now;
        return true;
    }

    // Runs the formatters in order, then the maximum length, each on the value the one before returned, its selection clamped to
    // its text. The list is walked by index: a foreach over the interface boxes its enumerator (design §13.1, "測ること" 1).
    private TextEdit Format(in TextEdit before, TextEdit after)
    {
        if (Formatters is { } formatters)
        {
            _formatting = true;
            try
            {
                for (int i = 0; i < formatters.Count; i++)
                {
                    after = Checked(formatters[i](in before, in after));
                }
            }
            finally
            {
                _formatting = false;
            }
        }

        if (_limit is { } limit)
        {
            int length = after.Text.Length;
            after = Checked(limit(in before, in after));
            if (after.Text.Length < length)
            {
                OverLimit?.Invoke();
            }
        }

        return after;
    }

    private static TextEdit Checked(TextEdit value)
    {
        if (value.Text is null)
        {
            ThrowNoText();
        }

        int length = value.Text.Length;
        TextSelection selection = value.Selection;
        return selection.Anchor is >= 0 && selection.Anchor <= length && selection.Caret >= 0 && selection.Caret <= length
            ? value
            : value with
            {
                Selection = new TextSelection(Math.Clamp(selection.Anchor, 0, length), Math.Clamp(selection.Caret, 0, length)),
            };
    }

    [System.Diagnostics.CodeAnalysis.DoesNotReturn]
    private static void ThrowNoText() => throw new InvalidOperationException("A text formatter returns a value whose text is not null.");

    // Moves the atomic ranges by an edit's difference (design §13.1, "不可分の範囲の API"): a range before the part stays, one after it
    // moves by the change of length, and one the part overlaps (its first character removed, or part of it replaced) is taken away.
    // Returns the ranges taken away, in the coordinates before the edit; null for none, which allocates nothing.
    private AtomicRange[]? Move(EditSpan part)
    {
        if (Ranges is not { Count: > 0 } ranges)
        {
            return null;
        }

        List<AtomicRange>? dropped = null;
        bool moved = false;
        int write = 0;
        for (int i = 0; i < ranges.Count; i++)
        {
            AtomicRange range = ranges[i];
            int end = range.Start + range.Length;
            if (end <= part.Start)
            {
                ranges[write++] = range;
            }
            else if (range.Start >= part.BeforeEnd)
            {
                ranges[write++] = range with { Start = range.Start + part.Delta };
                moved |= part.Delta != 0;
            }
            else
            {
                (dropped ??= []).Add(range);
            }
        }

        ranges.RemoveRange(write, ranges.Count - write);
        if (moved && dropped is null)
        {
            RangesChanged?.Invoke();
        }

        return dropped?.ToArray();
    }

    // Adds ranges, moved by an offset, in order of their starts; a range that overlaps one held is not added.
    private void AddRanges(AtomicRange[]? added, int offset)
    {
        if (added is null || Ranges is not { } ranges)
        {
            return;
        }

        foreach (AtomicRange range in added)
        {
            int start = range.Start + offset;
            int end = start + range.Length;
            int at = 0;
            while (at < ranges.Count && ranges[at].Start < start)
            {
                at++;
            }

            bool overlaps = (at > 0 && ranges[at - 1].Start + ranges[at - 1].Length > start) || (at < ranges.Count && ranges[at].Start < end);
            if (!overlaps && start >= 0 && end <= Text.Length)
            {
                ranges.Insert(at, range with { Start = start });
            }
        }
    }

    // Moves the last group from one list to the other, applying its edits back or again, with their ranges.
    private bool Step(List<UndoGroup> from, List<UndoGroup> to, bool back)
    {
        if (from.Count == 0)
        {
            return false;
        }

        UndoGroup group = from[^1];
        from.RemoveAt(from.Count - 1);
        bool ranges = false;
        if (back)
        {
            for (int i = group.Edits.Count - 1; i >= 0; i--)
            {
                Edit edit = group.Edits[i];
                string removed = edit.Removed.Text;
                string inserted = edit.Inserted.Text;
                _ = Move(new EditSpan(edit.Start, edit.Start + inserted.Length, edit.Start + removed.Length));
                Text = string.Concat(Text.AsSpan(0, edit.Start), removed, Text.AsSpan(edit.Start + inserted.Length));
                AddRanges(edit.Removed.Ranges, 0);
                ranges |= edit.Removed.Ranges is not null || edit.Inserted.Ranges is not null;
                Selection = edit.Before;
            }
        }
        else
        {
            foreach (Edit edit in group.Edits)
            {
                string removed = edit.Removed.Text;
                string inserted = edit.Inserted.Text;
                _ = Move(new EditSpan(edit.Start, edit.Start + removed.Length, edit.Start + inserted.Length));
                Text = string.Concat(Text.AsSpan(0, edit.Start), inserted, Text.AsSpan(edit.Start + removed.Length));
                AddRanges(edit.Inserted.Ranges, 0);
                ranges |= edit.Removed.Ranges is not null || edit.Inserted.Ranges is not null;
                Selection = edit.After;
            }
        }

        if (ranges)
        {
            RangesChanged?.Invoke();
        }

        to.Add(group);
        _groupOpen = false;
        return true;
    }

    // One edit: what it replaced where, and the selection before and after it. The atomic ranges it took away go with the text it
    // removed, the ones it added with the text it put in.
    private readonly record struct Edit(int Start, UndoText Removed, UndoText Inserted, TextSelection Before, TextSelection After)
    {
        /// <inheritdoc/>
        public override string ToString()
        {
            if (!RecordText.IsEnabled)
            {
                return "Edit";
            }

            var text = RecordText.Begin("Edit");
            return RecordText.End(text, PrintMembers(text));
        }
    }

    // A text an edit removed or put in, with the atomic ranges that went with it. It holds the string alone when there are none, so
    // that an edit is as large as one without ranges: each keystroke records an edit (design §13.1, "測ること" 1 and 7).
    private readonly struct UndoText
    {
        private readonly object _value;

        public UndoText(string text, AtomicRange[]? ranges) => _value = ranges is null ? text : new Ranged(text, ranges);

        // An empty text for the default value, which no edit records.
        public string Text => _value as string ?? (_value as Ranged)?.Text ?? string.Empty;

        public AtomicRange[]? Ranges => (_value as Ranged)?.Ranges;

        /// <inheritdoc/>
        public override string ToString() => Text;
    }

    // A text with its atomic ranges, in an edit's record.
    private sealed record Ranged(string Text, AtomicRange[] Ranges)
    {
        /// <inheritdoc/>
        public override string ToString()
        {
            if (!RecordText.IsEnabled)
            {
                return "Ranged";
            }

            var text = RecordText.Begin("Ranged");
            return RecordText.End(text, PrintMembers(text));
        }
    }

    // The edits one undo takes back.
    private sealed record UndoGroup(List<Edit> Edits)
    {
        /// <inheritdoc/>
        public override string ToString()
        {
            if (!RecordText.IsEnabled)
            {
                return "UndoGroup";
            }

            var text = RecordText.Begin("UndoGroup");
            return RecordText.End(text, PrintMembers(text));
        }
    }
}
