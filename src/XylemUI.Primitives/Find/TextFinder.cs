using XylemUI.Text;

namespace XylemUI.Primitives;

/// <summary>
/// The search of a text (design §13.1, "文書とコードの表示", "検索の欄"): a thread of the pool reads a snapshot, one search at a time. Until it is
/// done the matches are those of the search before, moved with the edits.
/// </summary>
/// <param name="buffer">The text.</param>
/// <param name="found">What runs on the UI thread after the matches of a search were taken.</param>
internal sealed class TextFinder(TextBuffer buffer, Action found)
{
    // What is looked for. Each change of it or of the text is another version; the search that runs is for _running.
    private string _query = string.Empty;
    private bool _matchCase;
    private bool _wholeWord;
    private bool _regex;
    private volatile int _version;
    private bool _searching;

    /// <summary>
    /// Gets or sets what runs work on another thread; tests run it themselves.
    /// </summary>
    public Action<Action> Worker { get; set; } =
        static work => ThreadPool.UnsafeQueueUserWorkItem(static state => ((Action)state!)(), work, preferLocal: false);

    /// <summary>
    /// Gets the matches.
    /// </summary>
    public FindMatches Matches { get; } = new();

    /// <summary>
    /// Gets a value indicating whether the matches are not yet those of the query in the text now.
    /// </summary>
    public bool Searching => _searching;

    /// <summary>
    /// Gets why the last search by a regular expression found nothing it shows: <see cref="RegexOutcome.Invalid"/> or
    /// <see cref="RegexOutcome.TooLong"/>; <see cref="RegexOutcome.Found"/> otherwise (row CE1b).
    /// </summary>
    public RegexOutcome Problem { get; private set; }

    /// <summary>
    /// Gets or sets the longest time of a search by a regular expression (design §13.1, "本格的なコードエディタ", "時間の上限").
    /// </summary>
    public TimeSpan Limit { get; set; } = TimeSpan.FromSeconds(2);

    /// <summary>
    /// Gets or sets the clock the search by a regular expression is limited by; tests move it themselves.
    /// </summary>
    public TimeProvider Time { get; set; } = TimeProvider.System;

    /// <summary>
    /// Gets the range the search is kept in, which follows the edits of the text; <see langword="null"/> for the whole text (row CE1b,
    /// design §13.1, "選択の中だけを探す範囲").
    /// </summary>
    public (int Start, int End)? Scope { get; private set; }

    /// <summary>
    /// Returns the range a selection keeps the search in, as VS Code's find in selection takes it: none for a caret; one over lines
    /// grows to their whole lines, without the last when it ends at that line's start; one in a line keeps its characters.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="selection">The selection.</param>
    /// <returns>The range, without the break of its last line; <see langword="null"/> for a caret.</returns>
    public static (int Start, int End)? ScopeOf(TextBufferSnapshot text, TextSelection selection)
    {
        if (selection.IsCollapsed)
        {
            return null;
        }

        int first = text.LineAt(selection.Start);
        int last = text.LineAt(selection.End);
        if (first == last)
        {
            return (selection.Start, selection.End);
        }

        last -= selection.End == text.LineStart(last) ? 1 : 0;
        return (text.LineStart(first), ContentEnd(text, last));
    }

    /// <summary>
    /// Keeps the search in a range, or lets it look in the whole text again, and looks for the query again.
    /// </summary>
    /// <param name="scope">The range, from <see cref="ScopeOf"/>; <see langword="null"/> for the whole text.</param>
    public void SearchIn((int Start, int End)? scope)
    {
        Scope = scope;
        Start();
    }

    /// <summary>
    /// Looks for a query.
    /// </summary>
    /// <param name="query">The query; an empty one has no match.</param>
    /// <param name="matchCase">Whether an uppercase letter and its lowercase one differ.</param>
    /// <param name="wholeWord">Whether to find whole words alone.</param>
    /// <param name="regex">Whether the query is a regular expression (row CE1b).</param>
    public void Search(string query, bool matchCase, bool wholeWord, bool regex = false)
    {
        (_query, _matchCase, _wholeWord, _regex) = (query, matchCase, wholeWord, regex);
        Start();
    }

    /// <summary>
    /// Follows a change of the text, and looks for the query again.
    /// </summary>
    /// <param name="change">The change.</param>
    public void Changed(in TextBufferChange change)
    {
        Matches.Changed(change.Start, change.OldEnd, change.NewEnd);
        if (Scope is { } scope)
        {
            Scope = (Moved(scope.Start, change, end: false), Moved(scope.End, change, end: true));
        }

        if (_query.Length > 0)
        {
            Start();
        }
    }

    /// <summary>
    /// Ends the search that runs and lets go of the matches.
    /// </summary>
    public void Stop()
    {
        _query = string.Empty;
        _version++;
        Matches.Take(new FoundText([], 0, 0));
    }

    private void Start()
    {
        _version++;
        if (_query.Length == 0)
        {
            Matches.Take(new FoundText([], 0, 0));
            Problem = RegexOutcome.Found;
            found();
        }
        else if (!_searching && SynchronizationContext.Current is { } ui)
        {
            _searching = true;
            Run(ui);
        }
    }

    private void Run(SynchronizationContext ui)
    {
        (TextBufferSnapshot text, string query, bool matchCase, bool wholeWord, bool regex, int room, int version) = (
            buffer.Snapshot(),
            _query,
            _matchCase,
            _wholeWord,
            _regex,
            Matches.Count > 0 ? Matches.Count + 16 : 0,
            _version
        );
        (TimeSpan limit, TimeProvider time, (int Start, int End)? scope) = (Limit, Time, Scope);
        Worker(() =>
        {
            Func<bool> stopped = () => _version != version;

            // In a range the search reads the range's characters alone, as VS Code's does, so that a match across its edge is not found.
            TextBufferSnapshot searched = scope is { } range ? new TextBuffer(text.GetText(range.Start, range.End - range.Start)).Snapshot() : text;
            (FoundText matches, RegexOutcome outcome) = regex
                ? FindRegex(searched, query, matchCase, wholeWord, limit, time, stopped)
                : (TextSearch.Find(searched, query, matchCase, wholeWord, room, stopped), RegexOutcome.Found);
            if (scope is { Start: > 0 } moved)
            {
                for (int i = 0; i < matches.Count; i++)
                {
                    matches.Starts[i] += moved.Start;
                }
            }

            ui.Post(_ => Take(matches, outcome, version, ui), null);
        });
    }

    // A search by a regular expression: a pattern that is not one, or a search that ran out of time, finds nothing.
    private static (FoundText Matches, RegexOutcome Outcome) FindRegex(
        TextBufferSnapshot text,
        string query,
        bool matchCase,
        bool wholeWord,
        TimeSpan limit,
        TimeProvider time,
        Func<bool> stopped
    )
    {
        if (RegexSearch.Make(query, matchCase, limit) is not { } pattern)
        {
            return (new FoundText([], 0, 0), RegexOutcome.Invalid);
        }

        RegexFound found = RegexSearch.Find(text, pattern, stopped, time);
        FoundText matches = found.Found;
        return (wholeWord ? TextSearch.Whole(text, matches) : matches, found.Outcome);
    }

    // Where an edge of the range goes with a change. The range grows with text typed at its edges, as VS Code's find scope does
    // (findDecorations.ts: TrackedRangeStickiness.AlwaysGrowsWhenTypingAtEdges): its start stays before text put at it, and its end
    // goes after it. An edge in the text the change took out goes to the start of the change, or the end to the new text's end.
    private static int Moved(int offset, in TextBufferChange change, bool end) =>
        offset < change.Start || (!end && offset == change.Start) ? offset
        : offset >= change.OldEnd ? offset + change.NewEnd - change.OldEnd
        : end ? change.NewEnd
        : change.Start;

    // The end of a line's characters, before its line break.
    private static int ContentEnd(TextBufferSnapshot text, int line)
    {
        if (line + 1 >= text.LineCount)
        {
            return text.Length;
        }

        int next = text.LineStart(line + 1);
        return next - 2 >= text.LineStart(line) && text.GetText(next - 2, 2) == "\r\n" ? next - 2 : next - 1;
    }

    private void Take(FoundText matches, RegexOutcome outcome, int version, SynchronizationContext ui)
    {
        if (version != _version && _query.Length > 0)
        {
            Run(ui);
            return;
        }

        _searching = false;
        if (version == _version)
        {
            Matches.Take(matches);
            Problem = outcome is RegexOutcome.Invalid or RegexOutcome.TooLong ? outcome : RegexOutcome.Found;
            found();
        }
    }
}
