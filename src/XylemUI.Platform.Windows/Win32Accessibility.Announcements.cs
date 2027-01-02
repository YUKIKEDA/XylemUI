namespace XylemUI.Platform.Windows;

// The messages an app has read out that the screen does not show (IAnnouncer, design §4.4.1, "命令で読ませる口"): each is a node of
// its own, a live region with no place on the screen, which AccessKit raises LiveRegionChanged for when it comes and which leaves
// the tree again after a while. NVDA 2026.3.2 got no UIA notification event raised from the window's host provider or from a
// provider of our own, and AccessKit gives no way to raise one from its nodes; it read each node added this way, also one with the
// words of the one before (Issue #1768, the CI's runs 51920289091 and 51923265736).
internal sealed unsafe partial class Win32Accessibility
{
    /// <summary>
    /// How long a message stays in the tree. A client asks for the words after it gets the event, and one that is busy asks late:
    /// a message gone by then is not read.
    /// </summary>
    internal static readonly TimeSpan MessageStays = TimeSpan.FromSeconds(5);

    // The id of the node that holds the messages, a child of the window's node from the first update on, so that an update of the
    // messages names no node of the app's tree, whose changes may not have been handed yet.
    private const ulong MessagesId = ulong.MaxValue - 2;

    // The ids of the messages count up from here, far above the tree's nodes, which count up from 1, and below the ids above.
    private const ulong FirstMessageId = 1UL << 63;

    private readonly List<Message> _messages = [];
    private ulong _nextMessage = FirstMessageId;
    private bool _handsMessages;
    private ITimer? _messageTimer;
    private SynchronizationContext? _ui;

    /// <summary>
    /// Gets a value indicating whether assistive technology has asked the window for its tree, so that <see cref="Announce"/> reads.
    /// </summary>
    public bool HearsAnnouncements => HasTaker && _uiWindow.HasAccessibilityTree && ReferenceEquals(_uiWindow.Accessibility.Bridge, this);

    /// <summary>
    /// Has assistive technology read a message. It does nothing, and allocates nothing, when none has asked the window for its tree.
    /// </summary>
    /// <remarks>
    /// Each message goes in an update of its own: AccessKit raised the events of two messages of one update in the reverse order.
    /// </remarks>
    /// <param name="text">The message, not empty.</param>
    /// <param name="priority">How much it matters.</param>
    public void Announce(string text, AnnouncePriority priority)
    {
        if (!HearsAnnouncements)
        {
            return;
        }

        _messages.Add(new Message(_nextMessage++, text, priority, Now + MessageStays));
        PushMessages();
        if (_messages.Count == 1)
        {
            WaitForFirstMessage(MessageStays);
        }
    }

    private TimeSpan Now => _uiWindow.Time.GetElapsedTime(0);

    private void PushMessages()
    {
        nint events;
        _handsMessages = true;
        try
        {
            events = HandUpdate();
        }
        finally
        {
            _handsMessages = false;
        }

        Raise(events);
    }

    // The node that holds the messages and the messages, with the focus AccessKit has: the app's tree may have moved it to a node
    // that was not handed yet.
    private nint MakeMessagesUpdate()
    {
        nint update = AccessKit.TreeUpdateWithCapacityAndFocus((nuint)(_messages.Count + 1), _focus);
        PushMessageNodes(update);
        return update;
    }

    private void PushMessageNodes(nint update)
    {
        // A generic container is left out of what clients see: the messages are the window's children there.
        nint holder = AccessKit.NodeNew(AccessKit.RoleGenericContainer);
        if (_messages.Count > 0)
        {
            GrowChildren(_messages.Count);
            for (int i = 0; i < _messages.Count; i++)
            {
                _children[i] = _messages[i].Id;
            }

            fixed (ulong* ids = _children)
            {
                AccessKit.NodeSetChildren(holder, (nuint)_messages.Count, ids);
            }
        }

        AccessKit.TreeUpdatePushNode(update, MessagesId, holder);
        foreach (Message message in _messages)
        {
            // AccessKit names a Label by its value.
            nint made = AccessKit.NodeNew(AccessKit.RoleLabel);
            SetText(made, message.Text, TextProperty.Value);
            AccessKit.NodeSetLive(made, message.Priority == AnnouncePriority.Important ? AccessKit.LiveAssertive : AccessKit.LivePolite);
            AccessKit.TreeUpdatePushNode(update, message.Id, made);
        }
    }

    private void WaitForFirstMessage(TimeSpan delay)
    {
        if (_messageTimer is null)
        {
            _ui = SynchronizationContext.Current;
            _messageTimer = _uiWindow.Time.CreateTimer(
                static state => ((Win32Accessibility)state!).MessageTick(),
                this,
                delay,
                Timeout.InfiniteTimeSpan
            );
        }
        else
        {
            _ = _messageTimer.Change(delay, Timeout.InfiniteTimeSpan);
        }
    }

    // The timer may fire on another thread: its work runs on the UI thread.
    private void MessageTick()
    {
        if (_ui is { } ui && SynchronizationContext.Current != ui)
        {
            ui.Post(static state => ((Win32Accessibility)state!).DropOldMessages(), this);
            return;
        }

        DropOldMessages();
    }

    private void DropOldMessages()
    {
        if (_disposed)
        {
            return;
        }

        int old = 0;
        while (old < _messages.Count && TimerWait.Left(_messages[old].DueAt, Now) is null)
        {
            old++;
        }

        if (old > 0)
        {
            _messages.RemoveRange(0, old);
            PushMessages();
        }

        if (_messages.Count > 0)
        {
            WaitForFirstMessage(TimerWait.Left(_messages[0].DueAt, Now) ?? TimeSpan.Zero);
        }
    }

    private readonly struct Message(ulong id, string text, AnnouncePriority priority, TimeSpan dueAt)
    {
        public ulong Id => id;

        public string Text => text;

        public AnnouncePriority Priority => priority;

        public TimeSpan DueAt => dueAt;
    }
}
