using System.Text;
using XylemUI.Text;
using XylemUI.Text.Unicode;

namespace XylemUI.Primitives;

/// <summary>
/// The selection of a code field and the edits that change its <see cref="TextBuffer"/>, with their undo and the text being composed
/// (design §13.1, "文書とコードの表示", "コードの欄"). It reads the lines around the caret alone, so that an edit costs the same in a
/// text of any length. It knows nothing of the lines on the screen: a move by line up or down is the field's, which sets the caret here.
/// </summary>
internal sealed class CodeEditor
{
    // How far from a position the clusters and words of a very long line are read.
    private const int Reach = 2048;

    // The line copied last with nothing selected, from any code field, which a paste puts above the caret's line.
    [ThreadStatic]
    private static string? _lineCopied;

    private readonly TextBuffer _buffer;
    private readonly Action<TextBufferChange> _changed;
    private readonly UndoHistory<CodeEdit> _history = new();
    private readonly int _tabSize;
    private readonly bool _spaces;
    private char[] _text = new char[256];

    // The text and the selection a composition started from, and the part of the text it has written since; no text when the app
    // changed the text meanwhile, so that there is nothing the composition could be undone to.
    private TextBufferSnapshot? _composeBase;
    private TextSelection _composeBaseSelection;
    private int _composedStart;
    private int _composedEnd;

    /// <summary>
    /// Initializes a new instance of the <see cref="CodeEditor"/> class, which follows the text until <see cref="Stop"/>.
    /// </summary>
    /// <param name="buffer">The text.</param>
    /// <param name="tabSize">The columns from one tab stop to the next.</param>
    /// <param name="spaces">Whether to indent with spaces.</param>
    /// <param name="changed">What runs after each change of the text, this editor's and the app's, with the selection moved.</param>
    public CodeEditor(TextBuffer buffer, int tabSize, bool spaces, Action<TextBufferChange> changed)
    {
        (_buffer, _tabSize, _spaces, _changed) = (buffer, tabSize, spaces, changed);
        buffer.Changed += Changed;
    }

    /// <summary>
    /// Gets the selection.
    /// </summary>
    public TextSelection Selection { get; private set; }

    /// <summary>
    /// Gets the range of the text being composed; <see langword="null"/> when nothing is.
    /// </summary>
    public (int Start, int End)? Composition { get; private set; }

    /// <summary>
    /// Gets a value indicating whether a change of the text now is this editor's own, and not the app's.
    /// </summary>
    public bool Writing { get; private set; }

    /// <summary>
    /// Gets a value indicating whether there is an edit to undo.
    /// </summary>
    public bool CanUndo => _history.CanUndo;

    /// <summary>
    /// Gets a value indicating whether there is an edit to redo.
    /// </summary>
    public bool CanRedo => _history.CanRedo;

    /// <summary>
    /// Stops following the text.
    /// </summary>
    public void Stop() => _buffer.Changed -= Changed;

    /// <summary>
    /// Returns the end of a line, before its line break.
    /// </summary>
    /// <param name="line">The line.</param>
    /// <returns>The position.</returns>
    public int LineEnd(int line)
    {
        if (line + 1 >= _buffer.LineCount)
        {
            return _buffer.Length;
        }

        int end = _buffer.LineStart(line + 1);
        return end - BreakLength(line, end);
    }

    /// <summary>
    /// Returns a part of the text, in a buffer that the next call writes again.
    /// </summary>
    /// <param name="start">Where the part starts.</param>
    /// <param name="end">Where it ends.</param>
    /// <returns>The part.</returns>
    public ReadOnlySpan<char> Read(int start, int end)
    {
        int length = end - start;
        if (_text.Length < length)
        {
            _text = new char[Math.Max(length, _text.Length * 2)];
        }

        Span<char> into = _text.AsSpan(0, length);
        _buffer.CopyTo(start, into);
        return into;
    }

    /// <summary>
    /// Sets the selection, its ends clamped to the text and moved to the boundaries of grapheme clusters; a move ends the group of undo.
    /// </summary>
    /// <param name="selection">The selection.</param>
    public void Select(TextSelection selection)
    {
        var next = new TextSelection(Snap(selection.Anchor), Snap(selection.Caret));
        if (next != Selection)
        {
            Selection = next;
            _history.EndGroup();
        }
    }

    /// <summary>
    /// Moves the caret to a position, or extends the selection to it.
    /// </summary>
    /// <param name="offset">The position.</param>
    /// <param name="extend">Whether the anchor stays.</param>
    public void MoveTo(int offset, bool extend) => Select(new TextSelection(extend ? Selection.Anchor : offset, offset));

    /// <summary>
    /// Returns the position one grapheme cluster before or after a position; a line break is one.
    /// </summary>
    /// <param name="offset">The position.</param>
    /// <param name="forward">Whether to go forward.</param>
    /// <returns>The position; the text's end when there is none further.</returns>
    public int Character(int offset, bool forward)
    {
        int line = _buffer.LineAt(offset);
        if (forward && offset >= LineEnd(line))
        {
            return line + 1 < _buffer.LineCount ? _buffer.LineStart(line + 1) : _buffer.Length;
        }

        if (!forward && offset <= _buffer.LineStart(line))
        {
            return line > 0 ? LineEnd(line - 1) : 0;
        }

        ReadOnlySpan<char> around = Around(offset, out int from, out _);
        return from + (forward ? Graphemes.NextBoundary(around, offset - from) : Graphemes.PreviousBoundary(around, offset - from));
    }

    /// <summary>
    /// Returns the position one word before or after a position, by the rule of the text field (<see cref="TextUnits.NextWord"/>).
    /// </summary>
    /// <param name="offset">The position.</param>
    /// <param name="forward">Whether to go forward.</param>
    /// <returns>Where the move by word ends.</returns>
    public int Word(int offset, bool forward)
    {
        int line = _buffer.LineAt(offset);
        int at = offset;
        while (true)
        {
            ReadOnlySpan<char> around = Around(at, out int from, out bool whole);
            int to = forward ? TextUnits.NextWord(around, at - from) : TextUnits.PreviousWord(around, at - from);
            if (to >= 0)
            {
                return from + to;
            }

            // No word is left in the part read: the rest of a very long line, then the next line.
            int edge = forward ? from + around.Length : from;
            if (!whole && edge != at && edge != (forward ? LineEnd(line) : _buffer.LineStart(line)))
            {
                at = edge;
                continue;
            }

            line += forward ? 1 : -1;
            if (line < 0 || line >= _buffer.LineCount)
            {
                return forward ? _buffer.Length : 0;
            }

            at = forward ? _buffer.LineStart(line) : LineEnd(line);
        }
    }

    /// <summary>
    /// Returns the word around a position, for a double click.
    /// </summary>
    /// <param name="offset">The position.</param>
    /// <returns>The word, from its start to its end.</returns>
    public TextSelection WordAt(int offset)
    {
        ReadOnlySpan<char> around = Around(offset, out int from, out _);
        TextSelection word = TextUnits.WordAt(around, offset - from);
        return new TextSelection(from + word.Start, from + word.End);
    }

    /// <summary>
    /// Returns the line around a position without its line break, for a triple click.
    /// </summary>
    /// <param name="offset">The position.</param>
    /// <returns>The line, from its start to its end.</returns>
    public TextSelection LineAt(int offset)
    {
        int line = _buffer.LineAt(offset);
        return new TextSelection(_buffer.LineStart(line), LineEnd(line));
    }

    /// <summary>
    /// Returns where Home goes from a position: the line's first character that is no space or tab, or from there the line's start (the
    /// owner's decision, Issue #1893).
    /// </summary>
    /// <param name="offset">The position.</param>
    /// <returns>Where Home goes.</returns>
    public int Home(int offset)
    {
        int line = _buffer.LineAt(offset);
        int start = _buffer.LineStart(line);
        int end = LineEnd(line);
        int first = start + BlankLength(start, end);
        return first == offset || first == end ? start : first;
    }

    /// <summary>
    /// Types text at the selection, which it replaces.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="now">The time of the input.</param>
    /// <returns>Whether the text or the selection changed.</returns>
    public bool Type(string text, TimeSpan now) => Replace(Selection.Start, Selection.End, text, now, joins: true);

    /// <summary>
    /// Breaks the line at the selection, and starts the next with the spaces and tabs the line starts with, up to the caret.
    /// </summary>
    /// <param name="now">The time of the input.</param>
    /// <returns>Whether the text or the selection changed.</returns>
    public bool Newline(TimeSpan now)
    {
        int line = _buffer.LineAt(Selection.Start);
        int start = _buffer.LineStart(line);
        int blank = BlankLength(start, Selection.Start);
        return Type(string.Concat(LineBreak(line), _buffer.GetText(start, blank)), now);
    }

    /// <summary>
    /// Returns what a copy takes: the selection, or with nothing selected the caret's whole line with its line break (the owner's
    /// decision, Issue #1893).
    /// </summary>
    /// <returns>The text.</returns>
    public string Copied()
    {
        if (!Selection.IsCollapsed)
        {
            _lineCopied = null;
            return _buffer.GetText(Selection.Start, Selection.Length);
        }

        int line = _buffer.LineAt(Selection.Caret);
        int start = _buffer.LineStart(line);
        int end = LineEnd(line);
        return _lineCopied = string.Concat(_buffer.GetText(start, end - start), LineBreak(line));
    }

    /// <summary>
    /// Deletes what <see cref="Copied"/> returns, in a group of its own; of the last line, the line break before it goes too.
    /// </summary>
    /// <param name="now">The time of the input.</param>
    /// <returns>Whether the text changed.</returns>
    public bool Cut(TimeSpan now)
    {
        int start = Selection.Start;
        int end = Selection.End;
        if (Selection.IsCollapsed)
        {
            int line = _buffer.LineAt(start);
            bool last = line + 1 == _buffer.LineCount;
            start = last && line > 0 ? LineEnd(line - 1) : _buffer.LineStart(line);
            end = last ? _buffer.Length : _buffer.LineStart(line + 1);
        }

        return Alone(start, end, string.Empty, now);
    }

    /// <summary>
    /// Pastes text at the selection, in a group of its own, its line breaks written as the text's are. A whole line copied from a code
    /// field goes above the caret's line, and the caret stays where it is in its line.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="now">The time of the input.</param>
    /// <returns>Whether the text or the selection changed.</returns>
    public bool Paste(string text, TimeSpan now)
    {
        int line = _buffer.LineAt(Selection.Start);
        string pasted = WithBreaks(text, LineBreak(line));
        if (!Selection.IsCollapsed || _lineCopied is null || !string.Equals(text, _lineCopied, StringComparison.Ordinal))
        {
            return Alone(Selection.Start, Selection.End, pasted, now);
        }

        int start = _buffer.LineStart(line);
        _history.EndGroup();
        bool changed = Replace(start, start, pasted, TextSelection.Collapsed(Selection.Caret + pasted.Length), now, joins: false);
        _history.EndGroup();
        return changed;
    }

    /// <summary>
    /// Deletes the selection, or with none the cluster or the word before or after the caret. Backspace in the spaces a line starts with
    /// deletes back to the tab stop.
    /// </summary>
    /// <param name="forward">Whether to delete after the caret (Delete) rather than before it (Backspace).</param>
    /// <param name="word">Whether to delete to the word's boundary (with Control).</param>
    /// <param name="now">The time of the input.</param>
    /// <returns>Whether the text or the selection changed.</returns>
    public bool Delete(bool forward, bool word, TimeSpan now)
    {
        TextSelection selection = Selection;
        if (!selection.IsCollapsed)
        {
            return Replace(selection.Start, selection.End, string.Empty, now, joins: true);
        }

        int caret = selection.Caret;
        int to =
            word ? Word(caret, forward)
            : forward ? Character(caret, forward: true)
            : BackToStop(caret);
        return to != caret && Replace(Math.Min(caret, to), Math.Max(caret, to), string.Empty, now, joins: true);
    }

    /// <summary>
    /// Indents (design §13.1, "Tab"): the lines a selection of more than one line touches, each to its next tab stop, or in one line
    /// puts what Tab writes in place of the selection.
    /// </summary>
    /// <param name="now">The time of the input.</param>
    /// <returns>Whether the text or the selection changed.</returns>
    public bool Indent(TimeSpan now)
    {
        (int first, int last) = LinesSelected();
        if (first != last)
        {
            return Shift(first, last, back: false, now);
        }

        int start = _buffer.LineStart(first);
        int column = Columns(Read(start, Selection.Start));
        return Type(_spaces ? Blank(_tabSize - (column % _tabSize)) : "\t", now);
    }

    /// <summary>
    /// Takes an indent back from the lines the selection touches: each goes back to the tab stop before.
    /// </summary>
    /// <param name="now">The time of the input.</param>
    /// <returns>Whether the text changed.</returns>
    public bool Outdent(TimeSpan now)
    {
        (int first, int last) = LinesSelected();
        return Shift(first, last, back: true, now);
    }

    /// <summary>
    /// Undoes the last group of edits.
    /// </summary>
    /// <returns>Whether there was one.</returns>
    public bool Undo()
    {
        if (_history.Step(back: true) is not { } group)
        {
            return false;
        }

        for (int i = group.Count - 1; i >= 0; i--)
        {
            CodeEdit edit = group[i];
            Write(edit.Start, edit.Inserted.Length, edit.Removed, edit.Before);
        }

        return true;
    }

    /// <summary>
    /// Redoes the last group of edits undone.
    /// </summary>
    /// <returns>Whether there was one.</returns>
    public bool Redo()
    {
        if (_history.Step(back: false) is not { } group)
        {
            return false;
        }

        foreach (CodeEdit edit in group)
        {
            Write(edit.Start, edit.Removed.Length, edit.Inserted, edit.After);
        }

        return true;
    }

    /// <summary>
    /// Replaces one match of the search, in a group of undo of its own, and puts the caret after it (row CE1b). The line breaks of the
    /// replacement are written as the break of the line the match starts on, as Enter writes them.
    /// </summary>
    /// <param name="start">Where the match starts.</param>
    /// <param name="length">Its length.</param>
    /// <param name="text">The text that replaces it.</param>
    /// <param name="now">The time of the input.</param>
    /// <returns>Whether the text or the selection changed.</returns>
    public bool ReplaceMatch(int start, int length, string text, TimeSpan now) =>
        Alone(start, start + length, WithBreaks(text, LineBreak(_buffer.LineAt(start))), now);

    /// <summary>
    /// Replaces every match of the search as one edit, which one undo takes back (row CE1b, design §13.1, "全部の置き換えは、1 回の「元に戻す」
    /// にまとめる"). The line breaks of each replacement are written as the break of the line its match starts on. The caret goes after the
    /// last replacement.
    /// </summary>
    /// <param name="matches">The matches, in order and apart.</param>
    /// <param name="build">The text that replaces a match from its start and length; null leaves the match as it is.</param>
    /// <param name="now">The time of the input.</param>
    /// <returns>The number of matches replaced.</returns>
    public int ReplaceAll(FindMatches matches, Func<int, int, string?> build, TimeSpan now)
    {
        if (matches.Count == 0)
        {
            return 0;
        }

        // One edit from the first match to the end of the last: the text between matches is copied, so that the buffer changes once and
        // the search and the lines follow one change, as VS Code's pushEditOperations applies all of them at once.
        int first = matches[0].Start;
        int last = matches[matches.Count - 1].End;
        var text = new StringBuilder(last - first);
        int replaced = 0;
        int at = first;
        for (int i = 0; i < matches.Count; i++)
        {
            (int start, int end) = (matches[i].Start, matches[i].End);
            _ = text.Append(Read(at, start));
            if (build(start, end - start) is { } replacement)
            {
                _ = text.Append(WithBreaks(replacement, LineBreak(_buffer.LineAt(start))));
                replaced++;
            }
            else
            {
                _ = text.Append(Read(start, end));
            }

            at = end;
        }

        if (replaced > 0)
        {
            _ = Alone(first, last, text.ToString(), now);
        }

        return replaced;
    }

    /// <summary>
    /// Replaces a range with committed text from an input method: inside a composition the text is the composition's, and otherwise it
    /// is typing. The range grows where it would leave half of a character (<see cref="Grow"/>).
    /// </summary>
    /// <param name="start">The start of the range.</param>
    /// <param name="end">The end of the range.</param>
    /// <param name="text">The text.</param>
    /// <param name="now">The time of the input.</param>
    /// <returns>Whether the text or the selection changed.</returns>
    public bool ReplaceRange(int start, int end, string text, TimeSpan now)
    {
        Grow(ref start, ref end, text);
        if (Composition is not { } composing)
        {
            return Replace(start, end, text, now, joins: true);
        }

        int from = Math.Min(start, composing.Start);
        int to = Math.Max(end, composing.End) - (end - start) + text.Length;
        Compose(start, end, text, start + text.Length);
        Composition = (from, to);
        return true;
    }

    /// <summary>
    /// Replaces a range with text an input method is composing, and puts the caret. The text is in the buffer while it is composed, as in
    /// zed and VS Code, and its undo is recorded once, when the composition ends.
    /// </summary>
    /// <param name="start">The start of the range, in the text.</param>
    /// <param name="end">The end of the range.</param>
    /// <param name="text">The text.</param>
    /// <param name="caret">Where the caret goes.</param>
    public void Compose(int start, int end, string text, int caret)
    {
        if (Composition is null)
        {
            (_composeBase, _composeBaseSelection) = (_buffer.Snapshot(), Selection);
            (_composedStart, _composedEnd) = (start, end);
            _history.EndGroup();
        }

        _composedStart = Math.Min(_composedStart, start);
        _composedEnd = Math.Max(_composedEnd, end) - (end - start) + text.Length;
        Composition = (start, start + text.Length);
        Write(start, end - start, text, TextSelection.Collapsed(caret));
    }

    /// <summary>
    /// Ends the composition: what it wrote stays, as one group of undo of its own.
    /// </summary>
    /// <param name="now">The time of the commit.</param>
    public void EndComposition(TimeSpan now)
    {
        if (Composition is null)
        {
            return;
        }

        Composition = null;
        if (_composeBase is not { } before)
        {
            return;
        }

        _composeBase = null;
        int oldEnd = _composedEnd - (_buffer.Length - before.Length);
        string removed = before.GetText(_composedStart, oldEnd - _composedStart);
        string inserted = _buffer.GetText(_composedStart, _composedEnd - _composedStart);
        if (!string.Equals(removed, inserted, StringComparison.Ordinal))
        {
            _history.Record(new CodeEdit(_composedStart, removed, inserted, _composeBaseSelection, Selection), joins: false, now);
        }
    }

    /// <summary>
    /// Grows a range an input method gave where replacing it would leave half of a character (<see cref="TextEditor.KeepPairs(bool, bool, ref int, ref int, ReadOnlySpan{char})"/>).
    /// </summary>
    /// <param name="start">The start of the range, clamped to the text.</param>
    /// <param name="end">The end of the range, clamped to the text.</param>
    /// <param name="inserted">The text that takes the range's place.</param>
    public void Grow(ref int start, ref int end, ReadOnlySpan<char> inserted)
    {
        start = Math.Clamp(start, 0, _buffer.Length);
        end = Math.Clamp(end, start, _buffer.Length);
        TextEditor.KeepPairs(InPair(start), InPair(end), ref start, ref end, inserted);
    }

    // The column a position is at when the text before it in its line starts at column 0: a tab goes to the next stop, a wide character
    // takes two columns, and what joins the character before it takes none.
    private int Columns(ReadOnlySpan<char> text)
    {
        int column = 0;
        for (int i = 0; i < text.Length; )
        {
            column += CodeColumns.WidthAt(text, i, column, _tabSize, out int length);
            i += length;
        }

        return column;
    }

    private bool InPair(int position)
    {
        if (position <= 0 || position >= _buffer.Length)
        {
            return false;
        }

        ReadOnlySpan<char> two = Read(position - 1, position + 1);
        return char.IsSurrogatePair(two[0], two[1]);
    }

    // The part of a position's line that the clusters and words around it are read from: the whole line, or of a very long one what is
    // near, from after a space, where a cluster and a word start.
    private ReadOnlySpan<char> Around(int offset, out int from, out bool whole)
    {
        int line = _buffer.LineAt(offset);
        int start = _buffer.LineStart(line);
        int end = LineEnd(line);
        from = Math.Max(start, offset - Reach);
        int to = Math.Min(end, offset + Reach);
        whole = from == start && to == end;
        ReadOnlySpan<char> text = Read(from, Math.Max(from, to));
        if (from > start)
        {
            // Only a space in the far half: from after one next to the position, there would be nothing left before it to read.
            int space = text[..((offset - from) / 2)].IndexOf(' ');
            int skip =
                space >= 0 ? space + 1
                : char.IsLowSurrogate(text[0]) ? 1
                : 0;
            from += skip;
            text = text[skip..];
        }

        return text;
    }

    // A position at a boundary of a grapheme cluster, and before a line break rather than inside one.
    private int Snap(int offset)
    {
        offset = Math.Clamp(offset, 0, _buffer.Length);
        int line = _buffer.LineAt(offset);
        int end = LineEnd(line);
        if (offset >= end || offset == _buffer.LineStart(line))
        {
            return Math.Min(offset, end);
        }

        ReadOnlySpan<char> around = Around(offset, out int from, out _);
        int at = offset - from;
        return at == 0 || Graphemes.IsBoundary(around, at) ? offset : from + Graphemes.PreviousBoundary(around, at);
    }

    // The length of the line break before a line's end.
    private int BreakLength(int line, int end)
    {
        ReadOnlySpan<char> tail = Read(Math.Max(_buffer.LineStart(line), end - 2), end);
        return tail.Length == 2 && tail[0] == '\r' && tail[1] == '\n' ? 2 : 1;
    }

    // The line break the text writes at a line: the line's own, the one before the last line, or a line feed in a text with none.
    private string LineBreak(int line)
    {
        int at = line + 1 < _buffer.LineCount ? line : line - 1;
        if (at < 0)
        {
            return "\n";
        }

        int end = _buffer.LineStart(at + 1);
        return BreakLength(at, end) == 2 ? "\r\n"
            : Read(end - 1, end)[0] == '\r' ? "\r"
            : "\n";
    }

    // The number of spaces and tabs a part of the text starts with.
    private int BlankLength(int start, int end)
    {
        int length = Read(start, end).IndexOfAnyExcept(' ', '\t');
        return length < 0 ? end - start : length;
    }

    // Where Backspace deletes to: one cluster back, or in the spaces a line starts with, the tab stop before.
    private int BackToStop(int caret)
    {
        int start = _buffer.LineStart(_buffer.LineAt(caret));
        ReadOnlySpan<char> before = Read(start, caret);
        if (before.IsEmpty || before[^1] != ' ' || before.ContainsAnyExcept(' ', '\t'))
        {
            return Character(caret, forward: false);
        }

        int stop = (Columns(before) - 1) / _tabSize * _tabSize;
        int kept = before.Length - 1;
        while (kept > 0 && before[kept - 1] == ' ' && Columns(before[..kept]) > stop)
        {
            kept--;
        }

        return start + kept;
    }

    // The lines the selection touches; a line that it ends at the start of is not one, when there are lines before.
    private (int First, int Last) LinesSelected()
    {
        int first = _buffer.LineAt(Selection.Start);
        int last = _buffer.LineAt(Selection.End);
        return (first, last > first && Selection.End == _buffer.LineStart(last) ? last - 1 : last);
    }

    // Moves the text of whole lines to the next tab stop or the one before, as one edit. An empty line stays empty.
    private bool Shift(int first, int last, bool back, TimeSpan now)
    {
        int start = _buffer.LineStart(first);
        int end = LineEnd(last);
        var text = new StringBuilder(end - start + ((last - first + 1) * _tabSize));
        int anchor = Selection.Anchor;
        int caret = Selection.Caret;
        for (int line = first; line <= last; line++)
        {
            int lineStart = _buffer.LineStart(line);
            int next = line == last ? end : _buffer.LineStart(line + 1);
            ReadOnlySpan<char> whole = Read(lineStart, next);
            int blank = whole.IndexOfAnyExcept(' ', '\t');
            blank = blank < 0 ? whole.Length : blank;
            bool empty = blank == whole.Length || whole[blank] is '\r' or '\n';
            int column = Columns(whole[..blank]);
            int kept = blank;
            int added = 0;
            if (back)
            {
                int stop = (column - 1) / _tabSize * _tabSize;
                while (kept > 0 && Columns(whole[..kept]) > stop)
                {
                    kept--;
                }
            }
            else if (!empty || blank > 0)
            {
                added = _spaces ? _tabSize - (column % _tabSize) : 1;
            }

            _ = text.Append(whole[..kept]).Append(_spaces ? ' ' : '\t', added).Append(whole[blank..]);
            int delta = kept + added - blank;
            anchor = Shifted(Selection.Anchor, anchor);
            caret = Shifted(Selection.Caret, caret);

            // An end of the selection in this line or after it moves with the text; one at the line's start stays there.
            int Shifted(int old, int moved) =>
                old >= next && line < last ? moved + delta
                : old <= lineStart || old > next ? moved
                : old - lineStart >= blank ? moved + delta
                : moved - Math.Max(0, old - lineStart - kept);
        }

        string shifted = text.ToString();
        if (Read(start, end).SequenceEqual(shifted))
        {
            return false;
        }

        // An end after the last line (at the start of the next) moves by all of the change.
        int total = shifted.Length - (end - start);
        anchor = Selection.Anchor > end ? Selection.Anchor + total : anchor;
        caret = Selection.Caret > end ? Selection.Caret + total : caret;
        _history.EndGroup();
        bool changed = Replace(start, end, shifted, new TextSelection(anchor, caret), now, joins: false);
        _history.EndGroup();
        return changed;
    }

    private bool Alone(int start, int end, string text, TimeSpan now)
    {
        _history.EndGroup();
        bool changed = Replace(start, end, text, now, joins: false);
        _history.EndGroup();
        return changed;
    }

    private bool Replace(int start, int end, string text, TimeSpan now, bool joins) =>
        Replace(start, end, text, TextSelection.Collapsed(start + text.Length), now, joins);

    // One edit: recorded for undo, then written.
    private bool Replace(int start, int end, string text, TextSelection after, TimeSpan now, bool joins)
    {
        if (start == end && text.Length == 0)
        {
            return false;
        }

        _history.Record(new CodeEdit(start, _buffer.GetText(start, end - start), text, Selection, after), joins, now);
        Write(start, end - start, text, after);
        return true;
    }

    private void Write(int start, int length, string text, TextSelection after)
    {
        Selection = after;
        Writing = true;
        try
        {
            _buffer.Replace(start, length, text);
        }
        finally
        {
            Writing = false;
        }
    }

    // A change of the text. One the app made moves the selection and the composition, and forgets the undo, as a write of a text
    // field's signal does (design §4.9).
    private void Changed(TextBufferChange change)
    {
        if (!Writing)
        {
            _history.Clear();
            _composeBase = null;
            Selection = new TextSelection(Moved(Selection.Anchor), Moved(Selection.Caret));
            if (Composition is { } composing)
            {
                Composition = (Moved(composing.Start), Moved(composing.End));
            }
        }

        _changed(change);

        int Moved(int offset) =>
            offset <= change.Start ? offset
            : offset >= change.OldEnd ? offset + change.NewLength - change.OldLength
            : Math.Min(offset, change.NewEnd);
    }

    private static string Blank(int count) => new(' ', count);

    // A text with each of its line breaks written as another.
    private static string WithBreaks(string text, string lineBreak)
    {
        if (!text.AsSpan().ContainsAny('\r', '\n'))
        {
            return text;
        }

        var result = new StringBuilder(text.Length);
        for (int i = 0; i < text.Length; i++)
        {
            if (text[i] == '\r' || text[i] == '\n')
            {
                _ = result.Append(lineBreak);
                i += text[i] == '\r' && i + 1 < text.Length && text[i + 1] == '\n' ? 1 : 0;
            }
            else
            {
                _ = result.Append(text[i]);
            }
        }

        return result.ToString();
    }
}
