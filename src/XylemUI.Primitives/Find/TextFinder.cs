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
        (TimeSpan limit, TimeProvider time) = (Limit, Time);
        Worker(() =>
        {
            Func<bool> stopped = () => _version != version;
            (FoundText matches, RegexOutcome outcome) = regex
                ? FindRegex(text, query, matchCase, wholeWord, limit, time, stopped)
                : (TextSearch.Find(text, query, matchCase, wholeWord, room, stopped), RegexOutcome.Found);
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
