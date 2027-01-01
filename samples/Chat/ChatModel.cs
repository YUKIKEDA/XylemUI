using System.Globalization;
using XylemUI;

namespace Chat;

/// <summary>
/// A file attached to a message of the user's.
/// </summary>
/// <param name="Name">The file's name, which a picture is read by and which titles its dialog.</param>
/// <param name="IsPicture">Whether the file is a picture, shown in the bubble and opened large on a press.</param>
public sealed record Attachment(string Name, bool IsPicture);

/// <summary>
/// An item of the conversation's list: a date divider, a message of the user's, or an answer.
/// </summary>
public sealed class ChatItem
{
    private IReadOnlySignal<AccessibilityInfo>? _spoken;

    private ChatItem(long key, DateOnly day, ChatItemKind kind, string text, IReadOnlyList<Attachment> attachments)
    {
        Key = key;
        Day = day;
        Kind = kind;
        Text = Signal.Create(text);
        Attachments = Signal.Create(attachments);
    }

    /// <summary>
    /// Gets the item's key in the list.
    /// </summary>
    public long Key { get; }

    /// <summary>
    /// Gets the day of the item: the day a divider names, or the day a message was sent on.
    /// </summary>
    public DateOnly Day { get; }

    /// <summary>
    /// Gets what the item is.
    /// </summary>
    public ChatItemKind Kind { get; }

    /// <summary>
    /// Gets the text of a message or an answer; an answer's grows while it is written.
    /// </summary>
    public Signal<string> Text { get; }

    /// <summary>
    /// Gets the files attached to a message of the user's.
    /// </summary>
    public Signal<IReadOnlyList<Attachment>> Attachments { get; }

    /// <summary>
    /// Gets a value indicating whether an answer waits for its first letter: the moving line shows meanwhile.
    /// </summary>
    public Signal<bool> Waiting { get; } = Signal.Create(false);

    /// <summary>
    /// Gets a value indicating whether an answer is still being written.
    /// </summary>
    public Signal<bool> Writing { get; } = Signal.Create(false);

    /// <summary>
    /// Gets a value indicating whether the user marked an answer as good.
    /// </summary>
    public Signal<bool> Good { get; } = Signal.Create(false);

    /// <summary>
    /// Gets a value indicating whether the user marked an answer as bad.
    /// </summary>
    public Signal<bool> Bad { get; } = Signal.Create(false);

    /// <summary>
    /// Gets what a screen reader reads for the item, on its row and, while the list has not made its row, through
    /// <see cref="VirtualOptions.AccessibleItem"/>: the date of a divider, or <see cref="SpokenName"/>. It is made once and changes
    /// with the text and the attachments, so that the list reads it on the frame path without allocating.
    /// </summary>
    public IReadOnlySignal<AccessibilityInfo> Spoken => _spoken ??= Computed.Create(() => new AccessibilityInfo { Name = SpokenName() });

    /// <summary>
    /// Returns the name a screen reader reads for the item: the date of a divider; for a message or an answer, "You said: " or
    /// "Assistant said: " and the text, and the number of the attachments after it.
    /// </summary>
    /// <returns>The name.</returns>
    public string SpokenName()
    {
        if (Kind == ChatItemKind.Divider)
        {
            return DayText(Day);
        }

        string who = Kind == ChatItemKind.User ? "You said: " : "Assistant said: ";
        int files = Attachments.Get().Count;
        string after = files switch
        {
            0 => string.Empty,
            1 => ", 1 attachment",
            _ => $", {files.ToString(CultureInfo.InvariantCulture)} attachments",
        };
        return who + Text.Get() + after;
    }

    /// <summary>
    /// Returns the text of a day's divider, such as "January 4, 2027".
    /// </summary>
    /// <param name="day">The day.</param>
    /// <returns>The text.</returns>
    public static string DayText(DateOnly day) => day.ToString("MMMM d, yyyy", CultureInfo.InvariantCulture);

    internal static ChatItem Divider(long key, DateOnly day) => new(key, day, ChatItemKind.Divider, string.Empty, []);

    internal static ChatItem User(long key, DateOnly day, string text, IReadOnlyList<Attachment> attachments) =>
        new(key, day, ChatItemKind.User, text, attachments);

    internal static ChatItem Answer(long key, DateOnly day, string text) => new(key, day, ChatItemKind.Answer, text, []);
}

/// <summary>
/// What an item of the conversation is.
/// </summary>
public enum ChatItemKind
{
    /// <summary>
    /// The divider at the start of a day.
    /// </summary>
    Divider,

    /// <summary>
    /// A message of the user's, in a bubble.
    /// </summary>
    User,

    /// <summary>
    /// An answer, as wide as the list.
    /// </summary>
    Answer,
}

/// <summary>
/// The conversation of the chat sample and what changes it: sending, stopping, editing the last message, regenerating an answer, and
/// loading older messages (design §13.1, "チャットの見本と吹き出し"). The answers are canned texts that stream in word by word, driven by
/// <see cref="Advance"/> with the time of each frame; nothing goes over the network.
/// </summary>
public sealed class ChatModel
{
    /// <summary>
    /// The number of the pages of older messages; the first shows at the start.
    /// </summary>
    public const int Pages = 3;

    /// <summary>
    /// The name of the sample's file, which <see cref="Attach"/> attaches beside the picture.
    /// </summary>
    public const string PackingList = "packing-list.txt";

    /// <summary>
    /// The time between two words of an answer that streams in.
    /// </summary>
    public static readonly TimeSpan WordInterval = TimeSpan.FromMilliseconds(40);

    /// <summary>
    /// The time older messages take to load.
    /// </summary>
    public static readonly TimeSpan OlderDelay = TimeSpan.FromMilliseconds(500);

    private static readonly string[] Answers =
    [
        "Here is a short plan.\n\nFirst, list what the trip needs: tickets, a place to stay, and a day for each town. "
            + "Then put the days in order, so that the train rides are short.\n\nWould you like me to write the days out?",
        "A beach in the morning is quiet, and the light is soft. The sand is cool until about ten, and the sea is calm before the wind "
            + "comes up.\n\nTake water, a hat, and something to sit on.",
        "Sure. The town has a market on Saturdays, a museum by the river, and a long walk along the old wall. " + "Each takes about half a day.",
        "I would keep the evening free. After a day of walking, a slow dinner near the harbour is the best part of the trip.",
    ];

    private static readonly string[][] Older =
    [
        ["Can you help me plan a trip?", "Of course. Where would you like to go, and for how many days?"],
        ["Somewhere by the sea, for four days.", "Then a town on the coast with a train line would suit you. I can suggest a few."],
        ["What should I pack?", "Light clothes, a jacket for the evenings, and shoes for walking on stones."],
    ];

    private readonly DateOnly _today;
    private long _nextKey;
    private int _nextAnswer;
    private int _pagesLeft = Pages - 1;

    // The answer being written, its words, the words it has given, and the time of its next step; and whether older messages load, and
    // the time they come. A time is set on the first frame after the start.
    private ChatItem? _writing;
    private string[] _words = [];
    private int _given;
    private TimeSpan? _due;
    private bool _loadingOlder;
    private TimeSpan? _olderDue;

    /// <summary>
    /// Initializes a new instance of the <see cref="ChatModel"/> class with the last page of the older messages, two days before
    /// <paramref name="today"/>, and one exchange of the day before.
    /// </summary>
    /// <param name="today">The day the user's new messages are sent on.</param>
    [UiThreadOnly]
    public ChatModel(DateOnly today)
    {
        _today = today;
        List<ChatItem> first = [];
        AddPage(first, Pages - 1, today.AddDays(-2));
        first.Add(ChatItem.Divider(_nextKey++, today.AddDays(-1)));
        first.Add(ChatItem.User(_nextKey++, today.AddDays(-1), "Here is the beach from last summer.", [new("beach.png", true)]));
        first.Add(ChatItem.Answer(_nextKey++, today.AddDays(-1), Answers[1]));
        Items = Signal.CreateList<ChatItem, long>([.. first], static item => item.Key);
    }

    /// <summary>
    /// Gets the time an answer waits for its first letter, while the moving line shows; 600 ms unless a test waits longer.
    /// </summary>
    public TimeSpan FirstLetterDelay { get; init; } = TimeSpan.FromMilliseconds(600);

    /// <summary>
    /// Gets the conversation's items, in order: a divider before the first item of each day.
    /// </summary>
    public ListSignal<ChatItem, long> Items { get; }

    /// <summary>
    /// Gets the text of the message field.
    /// </summary>
    public Signal<string> Draft { get; } = Signal.Create(string.Empty);

    /// <summary>
    /// Gets the files the next message carries.
    /// </summary>
    public Signal<IReadOnlyList<Attachment>> Pending { get; } = Signal.Create<IReadOnlyList<Attachment>>([]);

    /// <summary>
    /// Gets a value indicating whether an answer is being written: the send button is the stop button meanwhile.
    /// </summary>
    public Signal<bool> Busy { get; } = Signal.Create(false);

    /// <summary>
    /// Gets the message of the user's being edited, or <see langword="null"/>.
    /// </summary>
    public Signal<ChatItem?> Editing { get; } = Signal.Create<ChatItem?>(null);

    /// <summary>
    /// Gets a value indicating whether older messages are loading: a ring shows over the list meanwhile.
    /// </summary>
    public Signal<bool> LoadingOlder { get; } = Signal.Create(false);

    /// <summary>
    /// Gets a value indicating whether there are older messages to load.
    /// </summary>
    public bool HasOlder => _pagesLeft > 0;

    /// <summary>
    /// Gets a value indicating whether <see cref="Advance"/> has something to do on the coming frames.
    /// </summary>
    public bool HasWork => _writing is not null || _loadingOlder;

    /// <summary>
    /// Gets the number of the older messages loaded so far, for the tests.
    /// </summary>
    public int PagesLoaded => Pages - _pagesLeft;

    /// <summary>
    /// Sends the draft with the pending files, or the edited message in place of the one edited, and starts the answer. An edited
    /// message takes away the items after it. It does nothing while an answer is written, or with no text and no file.
    /// </summary>
    /// <returns>The answer that starts, or <see langword="null"/> when nothing was sent.</returns>
    [UiThreadOnly]
    public ChatItem? Send()
    {
        string text = Draft.Get().Trim();
        IReadOnlyList<Attachment> files = Pending.Get();
        if (Busy.Get() || (text.Length == 0 && files.Count == 0))
        {
            return null;
        }

        // The answer is being written before the list gets it: a list that follows the end reads a new item once it is written, and
        // one it got before it was being written, it would read at once with no text (an app's send outside a key's frame).
        ChatItem answer = ChatItem.Answer(_nextKey++, _today, string.Empty);
        Start(answer);
        ChatItem? edited = Editing.Get();
        IReadOnlyList<ChatItem> items = Items.Get();
        if (edited is not null && Items.IndexOf(edited.Key) is >= 0 and int at)
        {
            edited.Text.Set(text);
            edited.Attachments.Set(files);
            Items.Splice(at + 1, items.Count - at - 1, [answer]);
        }
        else
        {
            List<ChatItem> added = [];
            if (items.Count == 0 || items[^1].Day != _today)
            {
                added.Add(ChatItem.Divider(_nextKey++, _today));
            }

            added.Add(ChatItem.User(_nextKey++, _today, text, files));
            added.Add(answer);
            Items.Splice(items.Count, 0, [.. added]);
        }

        Draft.Set(string.Empty);
        Pending.Set([]);
        Editing.Set(null);
        return answer;
    }

    /// <summary>
    /// Stops the answer being written: what it has so far stays.
    /// </summary>
    [UiThreadOnly]
    public void Stop()
    {
        if (_writing is { } answer)
        {
            Finish(answer);
        }
    }

    /// <summary>
    /// Writes an answer again with the next canned text. It does nothing while an answer is written.
    /// </summary>
    /// <param name="answer">The answer.</param>
    [UiThreadOnly]
    public void Regenerate(ChatItem answer)
    {
        ArgumentNullException.ThrowIfNull(answer);
        if (Busy.Get() || answer.Kind != ChatItemKind.Answer)
        {
            return;
        }

        answer.Text.Set(string.Empty);
        answer.Good.Set(false);
        answer.Bad.Set(false);
        Start(answer);
    }

    /// <summary>
    /// Puts the user's last message in the field to be edited: the next <see cref="Send"/> puts it in place and writes its answer again.
    /// </summary>
    /// <param name="message">The message, the user's last.</param>
    [UiThreadOnly]
    public void Edit(ChatItem message)
    {
        ArgumentNullException.ThrowIfNull(message);
        if (Busy.Get() || !ReferenceEquals(LastUserMessage(), message))
        {
            return;
        }

        Editing.Set(message);
        Draft.Set(message.Text.Get());
        Pending.Set(message.Attachments.Get());
    }

    /// <summary>
    /// Leaves the editing of a message: the field is emptied.
    /// </summary>
    [UiThreadOnly]
    public void CancelEdit()
    {
        Editing.Set(null);
        Draft.Set(string.Empty);
        Pending.Set([]);
    }

    /// <summary>
    /// Attaches the sample's picture and its file, a packing list, to the next message, once: a picture shows in the bubble and a
    /// file as a chip with its name.
    /// </summary>
    [UiThreadOnly]
    public void Attach()
    {
        IReadOnlyList<Attachment> files = Pending.Get();
        if (files.Count == 0)
        {
            Pending.Set([new Attachment("beach.png", true), new Attachment(PackingList, false)]);
        }
    }

    /// <summary>
    /// Starts loading the page of older messages before the first, unless one is loading or none is left.
    /// </summary>
    [UiThreadOnly]
    public void LoadOlder()
    {
        if (_pagesLeft == 0 || _loadingOlder)
        {
            return;
        }

        _loadingOlder = true;
        LoadingOlder.Set(true);
    }

    /// <summary>
    /// Returns the user's last message, or <see langword="null"/>.
    /// </summary>
    /// <returns>The message.</returns>
    public ChatItem? LastUserMessage()
    {
        IReadOnlyList<ChatItem> items = Items.Get();
        for (int i = items.Count - 1; i >= 0; i--)
        {
            if (items[i].Kind == ChatItemKind.User)
            {
                return items[i];
            }
        }

        return null;
    }

    /// <summary>
    /// Moves the answer and the older messages on to a frame's time: the answer's first letter comes after
    /// <see cref="FirstLetterDelay"/>, then a word each <see cref="WordInterval"/>; the older messages come after
    /// <see cref="OlderDelay"/>. A frame on which nothing is due allocates nothing.
    /// </summary>
    /// <param name="time">The frame's time.</param>
    [UiThreadOnly]
    public void Advance(TimeSpan time)
    {
        if (_writing is not null)
        {
            _due ??= time + FirstLetterDelay;
        }

        while (_writing is { } answer && _due is { } due && time >= due)
        {
            answer.Waiting.Set(false);
            _given++;
            answer.Text.Set(string.Join(' ', _words, 0, _given));
            if (_given == _words.Length)
            {
                Finish(answer);
            }
            else
            {
                _due = due + WordInterval;
            }
        }

        if (_loadingOlder)
        {
            _olderDue ??= time + OlderDelay;
        }

        if (_olderDue is { } older && time >= older)
        {
            _olderDue = null;
            _loadingOlder = false;
            _pagesLeft--;
            List<ChatItem> page = [];
            AddPage(page, _pagesLeft, Items.Get()[0].Day.AddDays(-1));
            Items.Splice(0, 0, [.. page]);
            LoadingOlder.Set(false);
        }
    }

    private void AddPage(List<ChatItem> to, int page, DateOnly day)
    {
        to.Add(ChatItem.Divider(_nextKey++, day));
        to.Add(ChatItem.User(_nextKey++, day, Older[page][0], []));
        to.Add(ChatItem.Answer(_nextKey++, day, Older[page][1]));
    }

    private void Start(ChatItem answer)
    {
        _writing = answer;
        _words = Answers[_nextAnswer++ % Answers.Length].Split(' ');
        _given = 0;
        _due = null;
        answer.Waiting.Set(true);
        answer.Writing.Set(true);
        Busy.Set(true);
    }

    private void Finish(ChatItem answer)
    {
        _writing = null;
        _due = null;
        answer.Waiting.Set(false);
        answer.Writing.Set(false);
        Busy.Set(false);
    }
}
