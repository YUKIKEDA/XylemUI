using XylemUI.Text;

namespace XylemUI.Primitives;

/// <content>
/// What the editor does as a <see cref="CodeLanguage"/> is typed (design §13.1, "本格的なコードエディタ", row CE1a), as VS Code 1.151.1
/// does: <c>cursorTypeEditOperations.ts</c> (closing, typing over, surrounding), <c>cursorDeleteOperations.ts</c> (deleting a pair),
/// <c>onEnter.ts</c> (Enter), and <c>cursor.ts</c> (which closing texts were added).
/// </content>
internal sealed partial class CodeEditor
{
    // The closing texts this editor added and may still type over or delete with their pair: each from the start of its opening text to
    // the end of its closing text. One is forgotten when the selection leaves it, when it spans lines, and when a change touches its
    // closing text (VS Code's AutoClosedAction).
    private readonly List<AddedClose> _added = [];

    /// <summary>
    /// Gets how many closing texts the editor added and still follows.
    /// </summary>
    public int AddedCloses => _added.Count;

    // Types one character by the language: around a selection, over a closing text it added, or with the pair's closing text; false when
    // none of these applies.
    private bool TypeByLanguage(CodeLanguage language, string text, TimeSpan now)
    {
        if (text.Length != 1 || Composition is not null)
        {
            return false;
        }

        char typed = text[0];
        TextSelection selection = Selection;
        if (!selection.IsCollapsed)
        {
            return SurroundWith(language, typed, now);
        }

        int caret = selection.Caret;
        int line = _buffer.LineAt(caret);
        int lineStart = _buffer.LineStart(line);
        int lineEnd = LineEnd(line);
        if (TypesOver(language, typed, caret, lineStart, lineEnd))
        {
            return Replace(caret, caret + 1, text, now, joins: true);
        }

        if (PairOpenedBy(language, typed, caret, lineStart, lineEnd) is not { } pair)
        {
            return false;
        }

        string inserted = string.Concat(text, pair.Close);
        _ = Replace(caret, caret, inserted, TextSelection.Collapsed(caret + 1), now, joins: true);
        _added.Add(new AddedClose(caret + 1 - pair.Open.Length, caret + 1, caret + inserted.Length));
        return true;
    }

    // The pair whose opening text the character ends where the caret is, and whose closing text is added there; the longest of them.
    private AutoClosePair? PairOpenedBy(CodeLanguage language, char typed, int caret, int lineStart, int lineEnd)
    {
        AutoClosePair? found = null;
        foreach (AutoClosePair pair in language.AutoClose)
        {
            int before = pair.Open.Length - 1;
            if (
                pair.Open.Length == 0
                || pair.Close.Length == 0
                || pair.Open[^1] != typed
                || before > caret - lineStart
                || (found is { } longer && longer.Open.Length >= pair.Open.Length)
                || !Read(caret - before, caret).SequenceEqual(pair.Open.AsSpan(0, before))
            )
            {
                continue;
            }

            found = pair;
        }

        if (found is not { } opened)
        {
            return null;
        }

        // Only at the line's end, before a character of AutoCloseBefore, or before a closing text (VS Code's _isBeforeClosingBrace).
        if (
            caret < lineEnd
            && !language.AutoCloseBefore.Contains(Read(caret, caret + 1)[0], StringComparison.Ordinal)
            && !BeforeClose(language, caret, lineEnd)
        )
        {
            return null;
        }

        // No quote of one character after a word's character (VS Code's default word separators).
        if (opened.Open.Length == 1 && typed is '\'' or '"' && caret > lineStart && IsWordCharacter(Read(caret - 1, caret)[0]))
        {
            return null;
        }

        if (opened.NotIn == TokenPlaces.None || _places is null)
        {
            return opened;
        }

        // A place not yet known does not close, as in VS Code, which does not tokenize for it.
        return _places(caret, Neutral(opened)) is { } places && (places & opened.NotIn) == 0 ? opened : null;
    }

    // Whether the text after the caret starts with a closing text, and not with an opening text whose first character is the same.
    private bool BeforeClose(CodeLanguage language, int caret, int lineEnd)
    {
        bool close = false;
        foreach (AutoClosePair pair in language.AutoClose)
        {
            if (StartsWith(caret, lineEnd, pair.Open))
            {
                return false;
            }

            close |= StartsWith(caret, lineEnd, pair.Close);
        }

        return close;
    }

    // Whether the character is typed over the closing text of one character that the editor added at the caret. A quote after a
    // backslash is not.
    private bool TypesOver(CodeLanguage language, char typed, int caret, int lineStart, int lineEnd)
    {
        if (caret >= lineEnd || Read(caret, caret + 1)[0] != typed || AddedAt(caret) < 0)
        {
            return false;
        }

        if (typed is '\'' or '"' or '`' && caret > lineStart && Read(caret - 1, caret)[0] == '\\')
        {
            return false;
        }

        foreach (AutoClosePair pair in language.AutoClose)
        {
            if (pair.Close.Length == 1 && pair.Close[0] == typed)
            {
                return true;
            }
        }

        return false;
    }

    // Puts a pair around the selection, in a group of undo of its own, and keeps the selected text selected. Not around spaces and tabs
    // alone, nor a quote typed over a quote selected alone.
    private bool SurroundWith(CodeLanguage language, char typed, TimeSpan now)
    {
        BracketPair? found = null;
        foreach (BracketPair pair in language.Surround)
        {
            if (pair.Open.Length == 1 && pair.Open[0] == typed)
            {
                found = pair;
                break;
            }
        }

        if (found is not { } around)
        {
            return false;
        }

        TextSelection selection = Selection;
        string selected = _buffer.GetText(selection.Start, selection.Length);
        if (!selected.AsSpan().ContainsAnyExcept(" \t\r\n"))
        {
            return false;
        }

        if (typed is '\'' or '"' or '`' && selected is "'" or "\"" or "`")
        {
            return false;
        }

        int open = around.Open.Length;
        _history.EndGroup();
        _ = Replace(
            selection.Start,
            selection.End,
            string.Concat(around.Open, selected, around.Close),
            new TextSelection(selection.Anchor + open, selection.Caret + open),
            now,
            joins: false
        );
        _history.EndGroup();
        return true;
    }

    // Deletes the pair around the caret when Backspace is pressed right after an opening text of one character whose closing text the
    // editor added right after it.
    private bool DeletePair(CodeLanguage language, TimeSpan now)
    {
        int caret = Selection.Caret;
        int line = _buffer.LineAt(caret);
        if (caret <= _buffer.LineStart(line) || caret >= LineEnd(line) || AddedAt(caret) < 0)
        {
            return false;
        }

        ReadOnlySpan<char> two = Read(caret - 1, caret + 1);
        foreach (AutoClosePair pair in language.AutoClose)
        {
            if (pair.Open.Length == 1 && pair.Close.Length == 1 && pair.Open[0] == two[0] && pair.Close[0] == two[1])
            {
                return Replace(caret - 1, caret + 1, string.Empty, now, joins: true);
            }
        }

        return false;
    }

    // What Enter writes by the language: the first rule that matches, else between brackets the indented line and the closing bracket
    // on the next, else after an opening bracket the indented line (VS Code's onEnter.ts, lines 52 to 99).
    private bool NewlineByLanguage(CodeLanguage language, TimeSpan now)
    {
        TextSelection selection = Selection;
        int line = _buffer.LineAt(selection.Start);
        int start = _buffer.LineStart(line);
        int end = Math.Max(LineEnd(_buffer.LineAt(selection.End)), selection.End);
        string before = _buffer.GetText(start, selection.Start - start);
        string after = _buffer.GetText(selection.End, end - selection.End);
        string indent = before[..BlankLength(start, selection.Start)];
        string lineBreak = LineBreak(line);
        (EnterAction action, string append) = EnterActionOf(language, before, after);
        switch (action)
        {
            case EnterAction.Indent:
                return Type(string.Concat(lineBreak, Deeper(indent), append), now);
            case EnterAction.IndentOutdent:
                string inner = string.Concat(lineBreak, Deeper(indent), append);
                string text = string.Concat(inner, lineBreak, indent);
                return Replace(selection.Start, selection.End, text, TextSelection.Collapsed(selection.Start + inner.Length), now, joins: true);
            case EnterAction.Outdent:
                return Type(string.Concat(lineBreak, Shallower(indent), append), now);
            default:
                return Type(string.Concat(lineBreak, indent, append), now);
        }
    }

    // The action of the first rule that matches, with its text for the new line, else the action of the brackets.
    private static (EnterAction Action, string Append) EnterActionOf(CodeLanguage language, string before, string after)
    {
        foreach (EnterRule rule in language.EnterRules)
        {
            if (rule.Before.IsMatch(before) && (rule.After is null || rule.After.IsMatch(after)))
            {
                return (rule.Action, rule.AppendText);
            }
        }

        if (before.Length > 0 && after.Length > 0)
        {
            foreach (BracketPair pair in language.Brackets)
            {
                if (EndsWithOpen(before, pair.Open) && StartsWithClose(after, pair.Close))
                {
                    return (EnterAction.IndentOutdent, string.Empty);
                }
            }
        }

        if (before.Length > 0)
        {
            foreach (BracketPair pair in language.Brackets)
            {
                if (EndsWithOpen(before, pair.Open))
                {
                    return (EnterAction.Indent, string.Empty);
                }
            }
        }

        return (EnterAction.None, string.Empty);
    }

    // An indent to the next tab stop.
    private string Deeper(string indent) => string.Concat(indent, _spaces ? Blank(_tabSize - (Columns(indent) % _tabSize)) : "\t");

    // An indent back to the tab stop before.
    private string Shallower(string indent)
    {
        int stop = Math.Max(0, Columns(indent) - 1) / _tabSize * _tabSize;
        int kept = indent.Length;
        while (kept > 0 && Columns(indent.AsSpan(0, kept)) > stop)
        {
            kept--;
        }

        return indent[..kept];
    }

    // The index of the closing text added at a position; -1 when there is none.
    private int AddedAt(int position)
    {
        for (int i = 0; i < _added.Count; i++)
        {
            if (_added[i].Close == position)
            {
                return i;
            }
        }

        return -1;
    }

    // Moves the closing texts added by a change of this editor's; the app's change forgets them. One whose closing text the change
    // touches is forgotten: an insertion at a start goes before it, and one at an end stays after it.
    private void MoveAdded(TextBufferChange change)
    {
        if (!Writing)
        {
            _added.Clear();
            return;
        }

        int delta = change.NewLength - change.OldLength;
        for (int i = _added.Count - 1; i >= 0; i--)
        {
            AddedClose added = _added[i];
            if (change.Start < added.End && change.OldEnd > added.Close)
            {
                _added.RemoveAt(i);
                continue;
            }

            _added[i] = new AddedClose(MovedStart(added.Open), MovedStart(added.Close), MovedEnd(added.End));
        }

        int MovedStart(int offset) =>
            offset < change.Start ? offset
            : offset >= change.OldEnd ? offset + delta
            : change.NewEnd;

        int MovedEnd(int offset) =>
            offset <= change.Start ? offset
            : offset >= change.OldEnd ? offset + delta
            : change.NewEnd;
    }

    // Forgets the closing texts added that the selection is not strictly inside, and those whose pair now spans lines.
    private void KeepAdded()
    {
        for (int i = _added.Count - 1; i >= 0; i--)
        {
            AddedClose added = _added[i];
            if (added.Open >= Selection.Start || Selection.End >= added.End || _buffer.LineAt(added.Open) != _buffer.LineAt(added.Close))
            {
                _added.RemoveAt(i);
            }
        }
    }

    private bool StartsWith(int at, int lineEnd, string text) =>
        text.Length > 0 && text.Length <= lineEnd - at && Read(at, at + text.Length).SequenceEqual(text);

    // A character of a word: what VS Code's default word separators and spaces leave.
    private static bool IsWordCharacter(char c) => char.IsLetterOrDigit(c) || c == '_';

    // The text before the caret ends with the opening bracket and spaces; a bracket that starts with a word's character starts a word.
    private static bool EndsWithOpen(string before, string open)
    {
        ReadOnlySpan<char> text = before.AsSpan().TrimEnd();
        if (open.Length == 0 || !text.EndsWith(open, StringComparison.Ordinal))
        {
            return false;
        }

        int at = text.Length - open.Length;
        return !IsWordCharacter(open[0]) || at == 0 || !IsWordCharacter(text[at - 1]);
    }

    // The text after the caret starts with spaces and the closing bracket; a bracket that ends with a word's character ends a word.
    private static bool StartsWithClose(string after, string close)
    {
        ReadOnlySpan<char> text = after.AsSpan().TrimStart();
        if (close.Length == 0 || !text.StartsWith(close, StringComparison.Ordinal))
        {
            return false;
        }

        return !IsWordCharacter(close[^1]) || text.Length == close.Length || !IsWordCharacter(text[close.Length]);
    }

    // A character typed to ask what kind of text the caret is in: a digit or a letter that is in neither text of the pair (VS Code's
    // findNeutralCharacter).
    private static char Neutral(AutoClosePair pair)
    {
        const string Candidates = "0123456789abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ";
        foreach (char c in Candidates)
        {
            if (!pair.Open.Contains(c, StringComparison.Ordinal) && !pair.Close.Contains(c, StringComparison.Ordinal))
            {
                return c;
            }
        }

        return ' ';
    }

    // A closing text the editor added: from the start of its opening text, where the closing text starts, and where it ends.
    private readonly struct AddedClose(int open, int close, int end)
    {
        public int Open { get; } = open;

        public int Close { get; } = close;

        public int End { get; } = end;
    }
}
