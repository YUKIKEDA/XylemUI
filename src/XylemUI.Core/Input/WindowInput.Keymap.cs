using System.Text;

namespace XylemUI;

/// <content>
/// The keymap's part of a key's delivery (design §7, "Shortcuts and actions"): a key that goes down is looked up in the keymap
/// before the key handlers get it, and keys pressed one after another are kept until they are a binding or stop being one.
/// </content>
internal sealed partial class WindowInput
{
    /// <summary>
    /// How long the keys of an unfinished binding are kept before they are delivered as plain keys (GPUI's one second).
    /// </summary>
    internal static readonly TimeSpan PendingKeysDelay = TimeSpan.FromSeconds(1);

    // The keys of a binding that is not finished yet, in the order they went down.
    private KeyInput[] _pendingKeys = new KeyInput[4];
    private int _pendingCount;
    private ITimer? _pendingTimer;
    private SynchronizationContext? _pendingUi;

    // The node the kept keys were routed from. Keys kept for one node are not delivered to another: when the focus moved or the
    // window stopped being active, they are dropped (GPUI drops its pending input when the focus changes).
    private NodeHandle _pendingTarget;

    // Whether the key being delivered is a native view's (HandleNativeViewKey), and whether the keys kept are.
    private bool _fromNativeView;
    private bool _pendingFromNativeView;

    // Counts the matchings, so that a dispatch sees that a handler pressed a key or changed the rows under it.
    private int _matchGeneration;

    // The contexts of the nodes from the root to the key's target, and the rows that match the keys, best first. Kept and used
    // again, so that a key allocates nothing.
    private KeyContext[] _contexts = new KeyContext[8];
    private int _contextCount;
    private KeyBinding[] _matches = new KeyBinding[4];
    private int[] _matchDepths = new int[4];

    // The rows whose keys go on after the ones pressed, from the last Match: whether keys are kept is read from them.
    private KeyBinding[] _longer = new KeyBinding[4];
    private int _longerCount;
    private int _matchCount;

    /// <summary>
    /// Gets the number of keys kept for a binding that is not finished yet.
    /// </summary>
    internal int PendingKeyCount => _pendingCount;

    // Looks a key that went down up in the keymap. Returns whether the keymap took it: an action handled it, or it is kept as
    // the start of a longer binding.
    private bool TryKeymap(in KeyInput input)
    {
        if (input.Kind != KeyEventKind.Down || IsModifierKey(input.Key))
        {
            return false;
        }

        if (_pendingCount > 0 && _window.Focus.KeyTarget != _pendingTarget)
        {
            ClearPendingKeys();
        }

        if (_pendingCount == 0 && (_window.Keymap.Rows.Length == 0 || TextTakesKey(input) || (_fromNativeView && PrefersText(input))))
        {
            return false;
        }

        Match(_pendingKeys.AsSpan(0, _pendingCount), input, out bool longer);
        if (longer)
        {
            Keep(input);
            return true;
        }

        if (_pendingCount > 0)
        {
            if (_matchCount == 0)
            {
                // The keys kept are no binding with this one: they are delivered as they would have been, and this key starts
                // again.
                FlushPendingKeys();
                return TakeCaptured(input) || TryKeymap(input);
            }

            ClearPendingKeys();
        }

        return DispatchMatches();
    }

    // Dispatches the actions of the rows that match, best first, until one is handled. A row with no action ends it: the keys
    // have no binding there. A row that waits for its part's action is passed over, as a row whose action nobody handles is.
    private bool DispatchMatches()
    {
        NodeHandle target = _window.Focus.KeyTarget;

        // A handler may change the keymap or press keys, which fills the rows again: the rest of these rows is not tried then.
        int count = _matchCount;
        int generation = _matchGeneration;
        for (int i = 0; i < count; i++)
        {
            if (_matches[i].Action is not { } action)
            {
                if (_matches[i].Waited)
                {
                    continue;
                }

                return false;
            }

            // A view's keys are not the window's input until one of them acts here: the rings of the window stay as they are.
            if (_fromNativeView)
            {
                _window.Focus.SetLastInputWasKeyboard(true);
            }

            if (_window.Actions.Dispatch(target, action))
            {
                return true;
            }

            if (_matchGeneration != generation)
            {
                return false;
            }
        }

        return false;
    }

    // Fills _matches with the rows whose keys are `before` followed by `input` and whose condition holds at the key's target,
    // best first (deeper condition, then added later). `longer` is whether a row has those keys and more after them.
    private void Match(ReadOnlySpan<KeyInput> before, in KeyInput input, out bool longer)
    {
        longer = false;
        _matchCount = 0;
        _longerCount = 0;
        _matchGeneration++;
        KeyBinding[] rows = _window.Keymap.Rows;
        if (rows.Length == 0)
        {
            return;
        }

        // The contexts are collected when the first row has the keys: a key no row has, as most are with the default rows
        // alone, does not walk the route.
        bool collected = false;
        ReadOnlySpan<KeyContext> contexts = default;
        foreach (KeyBinding row in rows)
        {
            Keystroke[] steps = row.Steps;
            if (steps.Length <= before.Length || !steps[before.Length].Matches(input.Key, input.BindingChar, input.Modifiers))
            {
                continue;
            }

            // After the keys, which most rows do not have: no row without them is asked about the view.
            if (_fromNativeView && row.IsLeftToNativeView)
            {
                continue;
            }

            bool same = true;
            for (int i = 0; i < before.Length && same; i++)
            {
                same = steps[i].Matches(before[i].Key, before[i].BindingChar, before[i].Modifiers);
            }

            if (!same)
            {
                continue;
            }

            if (!collected)
            {
                collected = true;
                CollectContexts(_window.Focus.KeyTarget);
                contexts = _contexts.AsSpan(0, _contextCount);
            }

            // A row with no condition counts as the deepest context there is (GPUI), so that among such rows and the rows
            // whose condition holds at the target itself, the one added later wins.
            int depth = contexts.Length;
            if (row.Predicate is { } predicate)
            {
                depth = predicate.Depth(contexts);
                if (depth == 0)
                {
                    continue;
                }
            }

            if (steps.Length > before.Length + 1)
            {
                AddLonger(row);
                continue;
            }

            AddMatch(row, depth);
        }

        longer = HasLongerBinding();
    }

    private void AddLonger(KeyBinding row)
    {
        if (_longerCount == _longer.Length)
        {
            Array.Resize(ref _longer, _longerCount * 2);
        }

        _longer[_longerCount++] = row;
    }

    // Whether a longer row is still a binding: of the rows with the same keys, the one added last decides, and one with no action
    // takes the keys away, so that a key that starts only such rows is not kept (GPUI's keymap.rs lines 255 to 267, zed v1.25.3).
    private bool HasLongerBinding()
    {
        for (int i = 0; i < _longerCount; i++)
        {
            KeyBinding row = _longer[i];
            if (row.Action is null)
            {
                continue;
            }

            bool takenAway = false;
            for (int j = 0; j < _longerCount && !takenAway; j++)
            {
                KeyBinding other = _longer[j];
                takenAway = other.Action is null && other.Order > row.Order && other.Steps.AsSpan().SequenceEqual(row.Steps);
            }

            if (!takenAway)
            {
                return true;
            }
        }

        return false;
    }

    private void AddMatch(KeyBinding row, int depth)
    {
        if (_matchCount == _matches.Length)
        {
            Array.Resize(ref _matches, _matchCount * 2);
            Array.Resize(ref _matchDepths, _matchCount * 2);
        }

        int at = _matchCount;
        while (at > 0 && (_matchDepths[at - 1] < depth || (_matchDepths[at - 1] == depth && _matches[at - 1].Order < row.Order)))
        {
            _matches[at] = _matches[at - 1];
            _matchDepths[at] = _matchDepths[at - 1];
            at--;
        }

        _matches[at] = row;
        _matchDepths[at] = depth;
        _matchCount++;
    }

    private void CollectContexts(NodeHandle target) => _contextCount = KeymapLookup.CollectContexts(_tree, target, ref _contexts);

    // A key that types a character goes to a field that takes text before the keymap, and so does every key while the input
    // method composes (design §7, "The order of keys and text input"): the keymap is not tried for it.
    private bool TextTakesKey(in KeyInput input)
    {
        FocusManager focus = _window.Focus;
        if (!focus.IsWindowActive || _tree.TextInputClientOf(focus.Focused) is not { ReadOnly: false } client)
        {
            return false;
        }

        if (client.Composition is not null)
        {
            return true;
        }

        return PrefersText(input);
    }

    private static bool PrefersText(in KeyInput input) => input.PrefersCharacter || TypesCharacter(input);

    private static bool TypesCharacter(in KeyInput input) =>
        input.KeyChar.Value != 0 && (input.Modifiers & (KeyModifiers.Control | KeyModifiers.Alt | KeyModifiers.Meta)) == 0;

    private static bool IsModifierKey(Key key) =>
        key is Key.LeftShift or Key.RightShift or Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt or Key.LWin or Key.RWin;

    // Keeps a key as the next of an unfinished binding, and starts the wait again.
    private void Keep(in KeyInput input)
    {
        if (_pendingCount == _pendingKeys.Length)
        {
            Array.Resize(ref _pendingKeys, _pendingCount * 2);
        }

        _pendingKeys[_pendingCount++] = input;
        _pendingTarget = _window.Focus.KeyTarget;
        _pendingFromNativeView = _fromNativeView;
        _pendingUi = SynchronizationContext.Current;
        if (_pendingTimer is null)
        {
            _pendingTimer = _window.Time.CreateTimer(
                static state => ((WindowInput)state!).PendingKeysTick(),
                this,
                PendingKeysDelay,
                Timeout.InfiniteTimeSpan
            );
        }
        else
        {
            _ = _pendingTimer.Change(PendingKeysDelay, Timeout.InfiniteTimeSpan);
        }
    }

    private void ClearPendingKeys()
    {
        _pendingCount = 0;
        _ = _pendingTimer?.Change(Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
    }

    // The timer may fire on another thread: its work runs on the UI thread.
    private void PendingKeysTick()
    {
        if (_pendingUi is { } ui && SynchronizationContext.Current != ui)
        {
            ui.Post(static state => ((WindowInput)state!).PendingKeysElapsed(), this);
            return;
        }

        PendingKeysElapsed();
    }

    private void PendingKeysElapsed()
    {
        if (_pendingCount == 0)
        {
            return;
        }

        if (_window.Focus.KeyTarget != _pendingTarget)
        {
            ClearPendingKeys();
            _window.Focus.GiveKeyboardBack();
            return;
        }

        ReactiveRuntime.EnterBatch();
        try
        {
            FlushPendingKeys();
        }
        finally
        {
            _window.Focus.GiveKeyboardBack();
            ReactiveRuntime.ExitBatch();
        }
    }

    // Delivers the keys kept as they would have been with no longer binding: the longest run of them that is a binding asks for
    // its action, and a key that is in none goes to the key handlers and, when it types a character, to the text input.
    private void FlushPendingKeys()
    {
        int count = _pendingCount;
        if (count == 0)
        {
            return;
        }

        // A key a native view did not get goes to no handler of the window, as it does not when it is not kept.
        bool fromView = _pendingFromNativeView;
        bool before = _fromNativeView;
        _fromNativeView = fromView;
        try
        {
            DeliverKept(count, fromView);
        }
        finally
        {
            _fromNativeView = before;
        }
    }

    private void DeliverKept(int count, bool fromView)
    {
        // Copied out: delivering a key may keep keys again.
        KeyInput[] keys = _pendingKeys.AsSpan(0, count).ToArray();
        ClearPendingKeys();
        int at = 0;

        // A key capture that one of the keys begins drops the rest, as one that begins while they are kept does.
        while (at < count && _window.Focus.KeyCapture is not { Active: true })
        {
            int taken = 0;
            for (int length = count - at; length > 0 && taken == 0; length--)
            {
                Match(keys.AsSpan(at, length - 1), keys[at + length - 1], out _);
                if (_matchCount > 0 && DispatchMatches())
                {
                    taken = length;
                }
            }

            if (taken > 0)
            {
                at += taken;
                continue;
            }

            KeyInput key = keys[at++];
            if (!fromView && !DeliverKey(key, altUpAlone: false) && TypesCharacter(key))
            {
                _ = RouteText(_window.Focus.KeyTarget, new TextInput(key.KeyChar.ToString(), key.Timestamp));
            }
        }
    }
}
