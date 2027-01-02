using XylemUI.Text;

namespace XylemUI.Primitives;

/// <summary>
/// The states a <see cref="LineTokenizer"/> ends the lines of a text in, which each line is read from (design §13.1,
/// "文書とコードの表示", "色分け"). After an edit the lines are read again from the edited one to the first that ends as it did before. The
/// lines on the screen are read in the frame, up to a budget; the rest on a thread of the pool, over a snapshot of the text, in parts
/// that are thrown away when the text changed meanwhile.
/// </summary>
/// <param name="buffer">The text.</param>
/// <param name="tokenizer">The tokenizer.</param>
/// <param name="limit">The largest text it reads.</param>
/// <param name="read">What runs on the UI thread after a part read on the pool was taken, or the tokenizer threw there.</param>
internal sealed class CodeTokens(TextBuffer buffer, LineTokenizer tokenizer, TokenizeLimit limit, Action read)
{
    /// <summary>
    /// The longest line that is read; a longer one has no tokens and passes on the state it was given (VS Code's
    /// <c>editor.maxTokenizationLineLength</c>, 20,000).
    /// </summary>
    public const int LongestLine = 20_000;

    /// <summary>
    /// The characters read in a frame, at most, before the lines the frame shows.
    /// </summary>
    public const int FrameBudget = 20_000;

    // A part read on the pool ends at the first of the two.
    private const int PartLines = 2_000;
    private const int PartCharacters = 256 * 1024;

    private readonly TokenList _tokens = new();
    private readonly TokenList _probe = new();

    // The states the lines end in. The first _done are known. When _done < _former, those from _dirty to _former are what they were
    // before the edits, and hold if the line before them ends as _ends has it.
    private object?[] _ends = [];
    private int _done;
    private int _dirty;
    private int _former;

    private char[] _text = new char[256];
    private char[] _typed = new char[256];
    private int _version;
    private bool _reading;
    private bool _failed;
    private bool _stopped;

    /// <summary>
    /// Gets or sets what runs work on another thread; tests run it themselves.
    /// </summary>
    public Action<Action> Worker { get; set; } =
        static work => ThreadPool.UnsafeQueueUserWorkItem(static state => ((Action)state!)(), work, preferLocal: false);

    /// <summary>
    /// Gets a value indicating whether the text is read: it is within the limit, and the tokenizer did not throw.
    /// </summary>
    public bool Active => !_failed && buffer.Length <= limit.Characters && buffer.LineCount <= limit.Lines;

    /// <summary>
    /// Gets the number of lines whose end state is known, from the first.
    /// </summary>
    public int Done => _done;

    /// <summary>
    /// Follows a change of the text.
    /// </summary>
    /// <param name="change">The lines it touched.</param>
    public void Changed(in LineChange change)
    {
        _version++;
        if (!Active)
        {
            // Past the limit nothing is kept, so that a text that comes back under it is read from the start.
            if (_former > 0)
            {
                (_done, _dirty, _former) = (0, 0, 0);
                Array.Clear(_ends);
            }

            return;
        }

        if (change.First >= _former)
        {
            return;
        }

        bool pending = _done < _former;
        if (change.OldLast >= _former)
        {
            _former = change.First;
            _dirty = pending ? Math.Min(_dirty, change.First) : change.First;
            _done = Math.Min(_done, change.First);
            return;
        }

        // The last line touched keeps the state the last one had before, which the lines after it were read from.
        int kept = _former - change.OldLast;
        Fit(change.Last + kept);
        Array.Copy(_ends, change.OldLast, _ends, change.Last, kept);
        int former = change.Last + kept;
        if (former < _former)
        {
            Array.Clear(_ends, former, _former - former);
        }

        int moved = _dirty > change.OldLast ? _dirty + change.Added : 0;
        _dirty = pending ? Math.Max(moved, change.Last + 1) : change.Last + 1;
        _former = former;
        _done = Math.Min(_done, change.First);
    }

    /// <summary>
    /// Returns whether the state a line is read from is known, and the state.
    /// </summary>
    /// <param name="line">The line.</param>
    /// <param name="state">The state the line before ended in; <see langword="null"/> for the first line.</param>
    /// <returns>Whether it is known.</returns>
    public bool TryStateBefore(int line, out object? state)
    {
        bool known = line <= _done;
        state = known && line > 0 ? _ends[line - 1] : null;
        return known;
    }

    /// <summary>
    /// Reads the lines before one whose state is not known, up to the frame's budget.
    /// </summary>
    /// <param name="line">The line.</param>
    public void Advance(int line)
    {
        for (int left = FrameBudget; left > 0 && _done < line && Active; )
        {
            int at = _done;
            left -= Math.Min(Read(at).Length + 16, left);
        }
    }

    /// <summary>
    /// Reads a line whose state before it is known.
    /// </summary>
    /// <param name="line">The line.</param>
    /// <returns>The line's tokens, which the next read writes again; none when the tokenizer threw, which stops the coloring.</returns>
    public ReadOnlySpan<Token> Tokenize(int line)
    {
        _ = Read(line);
        return _failed ? default : _tokens.Items;
    }

    /// <summary>
    /// Returns the kinds of text a character typed at a position would be in (design §13.1, "本格的なコードエディタ", <c>NotIn</c>): that of
    /// the character before the position, and that of the character typed, as VS Code's <c>shouldAutoClose</c> and
    /// <c>getTokenTypeIfInsertingCharacter</c> read them. The lines before are read up to the frame's budget first.
    /// </summary>
    /// <param name="offset">The position.</param>
    /// <param name="typed">The character typed.</param>
    /// <returns>The kinds; none where the text is not read or the line has no tokens; <see langword="null"/> where the state the line
    /// is read from is not known yet.</returns>
    public TokenPlaces? PlacesIfTyped(int offset, char typed)
    {
        int line = buffer.LineAt(offset);
        Advance(line);
        if (!Active)
        {
            return TokenPlaces.None;
        }

        if (!TryStateBefore(line, out object? before))
        {
            return null;
        }

        int column = offset - buffer.LineStart(line);
        ReadOnlySpan<char> text = LineOf(buffer.Snapshot(), line, ref _text);
        if (text.Length >= LongestLine)
        {
            return TokenPlaces.None;
        }

        try
        {
            _ = ReadLine(tokenizer, text, before, _probe);
            if (_probe.Items.IsEmpty)
            {
                return TokenPlaces.None;
            }

            TokenPlaces places = column > 0 ? PlacesAt(_probe.Items, column - 1) : TokenPlaces.None;
            if (_typed.Length < text.Length + 1)
            {
                _typed = new char[Math.Max(text.Length + 1, _typed.Length * 2)];
            }

            text[..column].CopyTo(_typed);
            _typed[column] = typed;
            text[column..].CopyTo(_typed.AsSpan(column + 1));
            _ = ReadLine(tokenizer, _typed.AsSpan(0, text.Length + 1), before, _probe);
            return places | PlacesAt(_probe.Items, column);
        }
        catch (Exception exception)
        {
            Fail(exception);
            return TokenPlaces.None;
        }
    }

    /// <summary>
    /// Reads the lines still to be read on the pool, one part at a time, where there is a context to give them back to the UI thread.
    /// </summary>
    public void Continue()
    {
        if (_reading || _stopped || !Active || _done >= buffer.LineCount || SynchronizationContext.Current is not { } ui)
        {
            return;
        }

        _reading = true;
        ReadPart(ui);
    }

    /// <summary>
    /// Takes no more parts read on the pool.
    /// </summary>
    public void Stop() => _stopped = true;

    // Apart from Continue, which each frame calls: what the work holds is allocated where the method starts.
    private void ReadPart(SynchronizationContext ui)
    {
        var part = new Part(buffer.Snapshot(), tokenizer, _version, _done, _done > 0 ? _ends[_done - 1] : null);
        Worker(() =>
        {
            part.Read();
            ui.Post(_ => Take(part), null);
        });
    }

    // Reads one line and takes the state it ends in. Returns the line.
    private ReadOnlySpan<char> Read(int line)
    {
        object? before = line > 0 ? _ends[line - 1] : null;
        ReadOnlySpan<char> text = LineOf(buffer.Snapshot(), line, ref _text);
        object? end;
        try
        {
            end = ReadLine(tokenizer, text, before, _tokens);
        }
        catch (Exception exception)
        {
            Fail(exception);
            return text;
        }

        if (line == _done)
        {
            Apply(end);
        }

        return text;
    }

    // Takes the state of the first line not known. A line past the edited ones that ends as it did makes the rest known.
    private void Apply(object? end)
    {
        int line = _done;
        bool same = line >= _dirty - 1 && line < _former && Equals(_ends[line], end);
        Fit(line + 1);
        _ends[line] = end;
        _done = same ? _former : line + 1;
        if (!same && line >= _dirty - 1)
        {
            // The line after was read from the state this one had before, which is gone: its own is the next to compare.
            _dirty = line + 2;
        }

        if (_done >= _former)
        {
            _former = _done;
            _dirty = _done;
        }
    }

    private void Take(Part part)
    {
        _reading = false;
        if (_stopped)
        {
            return;
        }

        if (part.Version == _version && Active)
        {
            if (part.Failure is { } failure)
            {
                Fail(failure);
            }
            else
            {
                // The frames meanwhile may have read some of the lines, or found the rest as it was.
                while (_done >= part.First && _done - part.First < part.Ends.Count)
                {
                    Apply(part.Ends[_done - part.First]);
                }
            }

            read();
        }

        Continue();
    }

    // The coloring stops for good (design §13.1, "投げる tokenizer").
    private void Fail(Exception exception)
    {
        _failed = true;
        ErrorReporting.Report(exception, ExceptionSource.Paint, tokenizer.GetType().Name);
    }

    private void Fit(int count)
    {
        if (_ends.Length < count)
        {
            Array.Resize(ref _ends, Math.Max(Math.Max(count, buffer.LineCount), _ends.Length * 2));
        }
    }

    // A line without its line break, in a buffer that grows; a line too long to be read comes back cut there, one character over.
    private static ReadOnlySpan<char> LineOf(TextBufferSnapshot text, int line, ref char[] into)
    {
        int start = text.LineStart(line);
        int end = line + 1 < text.LineCount ? text.LineStart(line + 1) : text.Length;

        // The longest line that is read, its line break, and one more.
        int length = Math.Min(end - start, LongestLine + 3);
        if (into.Length < length)
        {
            into = new char[Math.Max(length, into.Length * 2)];
        }

        text.CopyTo(start, into.AsSpan(0, length));
        ReadOnlySpan<char> read = into.AsSpan(0, length);
        if (length == end - start && line + 1 < text.LineCount)
        {
            read = read[..^(length > 1 && read[^1] == '\n' && read[^2] == '\r' ? 2 : 1)];
        }

        return read.Length > LongestLine ? read[..(LongestLine + 1)] : read;
    }

    // The kinds of text the token over a character of a line is: none where no token is.
    private static TokenPlaces PlacesAt(ReadOnlySpan<Token> tokens, int at)
    {
        foreach (Token token in tokens)
        {
            if (token.Start <= at && at < token.End)
            {
                return token.Kind switch
                {
                    TokenKind.String or TokenKind.Escape => TokenPlaces.String,
                    TokenKind.Comment => TokenPlaces.Comment,
                    _ => TokenPlaces.None,
                };
            }
        }

        return TokenPlaces.None;
    }

    private static object? ReadLine(LineTokenizer tokenizer, ReadOnlySpan<char> line, object? before, TokenList tokens)
    {
        if (line.Length > LongestLine)
        {
            tokens.Clear();
            return before;
        }

        var writer = new TokenWriter(tokens, line.Length);
        return tokenizer.Tokenize(line, before, ref writer);
    }

    // Some lines read on another thread, from a snapshot.
    private sealed class Part(TextBufferSnapshot text, LineTokenizer tokenizer, int version, int first, object? before)
    {
        public int Version { get; } = version;

        public int First { get; } = first;

        public List<object?> Ends { get; } = [];

        public Exception? Failure { get; private set; }

        public void Read()
        {
            var tokens = new TokenList();
            char[] into = new char[256];
            object? state = before;
            int count = Math.Min(text.LineCount - First, PartLines);
            int characters = 0;
            try
            {
                for (int i = 0; i < count && characters < PartCharacters; i++)
                {
                    ReadOnlySpan<char> line = LineOf(text, First + i, ref into);
                    state = ReadLine(tokenizer, line, state, tokens);
                    Ends.Add(state);
                    characters += line.Length;
                }
            }
            catch (Exception exception)
            {
                // It crosses to the UI thread, which reports it.
                Failure = exception;
            }
        }
    }
}
