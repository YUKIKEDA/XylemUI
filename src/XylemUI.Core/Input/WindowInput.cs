using System.Numerics;
using System.Runtime.CompilerServices;

namespace XylemUI;

/// <summary>
/// Delivers the input of one window to the handlers of its tree (design §7, "Pointer input", "Touch and pen", and "Keys and the
/// focus"): tests the hit regions of the display list the window's frames built last, routes each event in the capture and the
/// bubble phase, captures each pointer while it presses, makes clicks, keeps the hovered and pressed nodes of each pointer, chooses
/// the cursor, routes the keys from the focused node, and hands the focus its changes (<see cref="UiWindow.Focus"/>).
/// </summary>
/// <remarks>
/// It belongs to the UI thread, as the tree does. The platform calls <c>Handle</c> and <see cref="SetActive"/> from its window
/// procedure; the frames call <see cref="Rehit"/> after a frame that built the display list. Each call runs as one batch, so effects
/// run once after it. The routes, the pointers' states, and the hovered nodes are arrays it reuses: the steady state allocates
/// nothing.
/// </remarks>
internal sealed partial class WindowInput
{
    // A touch's tap stays a click while it moves no more than this from its press, in logical pixels (Flutter's kTouchSlop,
    // gestures/constants.dart line 65; design §7, "Touch and pen").
    private const float TouchSlop = 18;

    // The most coalesced points a message's history gives (Avalonia's MaxPointerHistorySize, WindowImpl.cs line 113).
    private const int MaxHistory = 512;

    private readonly UiWindow _window;
    private readonly UiTree _tree;
    private readonly WindowFrames _frames;
    private readonly IPointerPlatform _platform;

    // The nodes of the routes being delivered, innermost first; a route delivered from a handler goes after the one around it.
    private NodeHandle[] _route = new NodeHandle[16];
    private int _routeCount;

    // The nodes a pointer's hover is being changed to, innermost first.
    private NodeHandle[] _nextHovered = new NodeHandle[16];

    // The state of each pointer, by its number: the mouse is 0, touches and pens take 1 and up from the platform (design §7, "Touch
    // and pen"). A slot is kept when its pointer leaves, and taken again by the next pointer of that number.
    private PointerState[] _pointers = [new PointerState()];

    // The pointers whose state is live: 1 while the mouse is the only one.
    private int _livePointers;

    // The serial of the pointer message being delivered, 0 when none; the intermediate points of its events are read only while
    // it lasts, as Win32 keeps the history of the thread's last pointer message only.
    private int _dispatch;
    private int _nextDispatch;
    private int _pointsDispatch;
    private int _pointsCount;
    private PointerHistoryPoint[] _history = new PointerHistoryPoint[16];
    private PointerPoint[] _points = new PointerPoint[16];
    private bool _stopped;

    // Whether Alt is down with no other key or press since it went down: its up then selects the menu bar (Avalonia's
    // _ignoreAltUp, AccessKeyHandler.cs lines 216 to 218 and 256 to 258).
    private bool _altAlone;

    // Whether enters and leaves are being sent, and whether a hover test came meanwhile and waits for them to end (PR #327's review).
    private bool _hovering;
    private bool _hoverPending;
    private CursorKind _cursor;

    // The cursor of the native view under the pointer, shown in the place of _cursor; 0 for none.
    private nint _nativeCursor;

    // The pointer whose position chooses the cursor: the mouse, or the pen that moved last.
    private int _cursorPointer;

    /// <summary>
    /// Initializes a new instance of the <see cref="WindowInput"/> class, and has <paramref name="frames"/> call
    /// <see cref="Rehit"/> after each frame that builds the display list.
    /// </summary>
    /// <param name="window">The window.</param>
    /// <param name="frames">The window's frames, whose last display list the hit tests read.</param>
    /// <param name="platform">The window, which captures the pointer and shows the cursor.</param>
    public WindowInput(UiWindow window, WindowFrames frames, IPointerPlatform platform)
    {
        ArgumentNullException.ThrowIfNull(window);
        ArgumentNullException.ThrowIfNull(frames);
        ArgumentNullException.ThrowIfNull(platform);
        _window = window;
        _tree = window.Tree;
        _frames = frames;
        _platform = platform;
        _appDrag = AppCore.Current?.Drag ?? new AppDrag(null);
        frames.Input = this;
        _window.Popups.ModalOpened = ReleaseCapturesBehind;
        _window.HoldsPointer = HoldsPointerIn;
        _window.NativeCursorChanged = UpdateCursor;
        _window.NativeViewKey = HandleNativeViewKey;
        _window.ForgetPress = ForgetPressIn;
        _window.LosePointer = LoseCapturesIn;
        _window.Actions.Fallback = RunCoreAction;
        _window.Focus.KeyCaptureChanged = ForgetKeys;
        _window.Actions.FallbackCan = CanRunCoreAction;
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="WindowInput"/> class for the only window of a tree: the tests and the benchmarks
    /// make a tree and not a window.
    /// </summary>
    /// <param name="tree">The window's tree.</param>
    /// <param name="frames">The window's frames, whose last display list the hit tests read.</param>
    /// <param name="platform">The window, which captures the pointer and shows the cursor.</param>
    public WindowInput(UiTree tree, WindowFrames frames, IPointerPlatform platform)
        : this(tree?.MainWindow!, frames, platform) { }

    /// <summary>
    /// Gets the window.
    /// </summary>
    internal UiWindow Window => _window;

    /// <summary>
    /// Gets the window's tree.
    /// </summary>
    internal UiTree Tree => _tree;

    /// <summary>
    /// Gets the frames whose display list the input hit-tests (a selection area finds its leaves' points in it, design §4.10).
    /// </summary>
    internal WindowFrames Frames => _frames;

    /// <summary>
    /// Gets the node that holds the capture of the mouse; none while no button is down.
    /// </summary>
    internal NodeHandle Capture => _pointers[0].Capture;

    /// <summary>
    /// Gets the cursor chosen last.
    /// </summary>
    internal CursorKind Cursor => _cursor;

    /// <summary>
    /// Gets what takes the pointers in the place of the app; <see langword="null"/> but while the developer tools pick a part.
    /// </summary>
    internal IPointerTaker? Taker { get; private set; }

    // Whether the developer tools pick a part of the window (design §12.6, "画面で選ぶ").
    private bool IsPicking => DevToolsSupport.IsSupported && Taker is { IsPicking: true };

    /// <summary>
    /// Sets what takes the pointers in the place of the app.
    /// </summary>
    /// <param name="taker">What takes them; <see langword="null"/> for the app itself.</param>
    internal void SetTaker(IPointerTaker? taker)
    {
        Taker = taker;
        UpdateCursor();

        // The app gets the pointers back where they are now: its hover stood still while they were taken.
        Rehit();
    }

    // Where a pointer that is taken goes, for the app's hover after it.
    private void NoteTaken(in PointerInput input)
    {
        if (input.PointerId >= _pointers.Length || !_pointers[input.PointerId].Live)
        {
            return;
        }

        PointerState pointer = _pointers[input.PointerId];
        if (input.Kind is PointerInputKind.Move or PointerInputKind.Down)
        {
            pointer.Inside = true;
            pointer.Last = input;
        }
        else if (input.Kind == PointerInputKind.Leave)
        {
            pointer.Inside = false;
            pointer.Hit = default;
        }
    }

    /// <summary>
    /// Delivers one input of a pointer.
    /// </summary>
    /// <param name="input">The input, in the window's physical pixels.</param>
    public void Handle(in PointerInput input)
    {
        if (IsPicking && DevToolsSupport.IsSupported)
        {
            NoteTaken(input);
        }

        if (Taker is not null && DevToolsSupport.IsSupported && Taker.Takes(input))
        {
            _altAlone &= input.Kind != PointerInputKind.Down;
            return;
        }

        ReactiveRuntime.EnterBatch();
        _dispatch = ++_nextDispatch;
        try
        {
            HandleInBatch(input);
        }
        finally
        {
            // A message pumped by a handler ends the delivery around it too: Win32 then holds that message's history.
            _dispatch = 0;
            ReactiveRuntime.ExitBatch();
        }

        // Out of the batch: the OS's drag pumps messages until it ends (design §7, "Drag and drop", "Out to the OS").
        if (_promotion is not null)
        {
            RunPromotion();
        }
    }

    /// <summary>
    /// Delivers one input of the keyboard (design §7, "Keys and the focus"): routes it from the focused node, or from the root when
    /// the window is not active or no node has the focus, in the capture and the bubble phase; then, for a down no handler stopped,
    /// moves the focus on Tab (no modifier) and Shift+Tab.
    /// </summary>
    /// <param name="input">The input.</param>
    /// <returns>Whether the key was handled: a handler stopped it, Tab moved the focus, or the developer tools took it. The platform passes the others to the OS.</returns>
    public bool Handle(in KeyInput input)
    {
        if (DevToolsSupport.IsSupported && DevToolsSupport.Host is { } tools && tools.TakesKey(_tree, input))
        {
            return true;
        }

        ReactiveRuntime.EnterBatch();
        try
        {
            return HandleKeyInBatch(input);
        }
        finally
        {
            ReactiveRuntime.ExitBatch();
        }
    }

    /// <summary>
    /// Delivers text typed into the window (design §4.9, "Text input on Windows"): routes it from the focused node, or from the root
    /// when the window is not active or no node has the focus, in the capture and the bubble phase, as a key.
    /// </summary>
    /// <param name="input">The input.</param>
    /// <returns>Whether a handler stopped the text.</returns>
    public bool Handle(in TextInput input)
    {
        ReactiveRuntime.EnterBatch();
        try
        {
            // Text that no key made (SendInput's) is dropped while a node captures the keys (design §7).
            // So is text while the window waits for the next key of a binding in a native view's place (HandleHeldKey).
            return _window.Focus.KeyCapture is { Active: true } || _window.Focus.HoldsKeyboard || RouteText(_window.Focus.KeyTarget, input);
        }
        finally
        {
            ReactiveRuntime.ExitBatch();
        }
    }

    /// <summary>
    /// Sets whether the window is active (design §7, "The window's activation"); the platform calls it from its activation message.
    /// </summary>
    /// <param name="active">Whether the window is active.</param>
    public void SetActive(bool active)
    {
        // A drag ends with the app's activation (design §7, "Drag and drop").
        if (!active)
        {
            DragWindowDeactivated();
        }

        // A popup that is not modal closes when the window stops being active (design §7.3, "Closing").
        if (!active && _window.Popups.Count > 0)
        {
            ReactiveRuntime.EnterBatch();
            try
            {
                _window.Popups.CloseNonModal();
            }
            finally
            {
                ReactiveRuntime.ExitBatch();
            }
        }

        _window.Focus.SetActive(active);
    }

    /// <summary>
    /// Tests each hovering pointer's last position again against the display list just built, when the pointer is in the window:
    /// the nodes under a pointer that did not move may have changed. Sends the enters and leaves and updates the hovered state and
    /// the cursor; sends no move.
    /// </summary>
    internal void Rehit()
    {
        if (IsPicking && DevToolsSupport.IsSupported)
        {
            return;
        }

        ReactiveRuntime.EnterBatch();
        try
        {
            for (int i = 0; i < _pointers.Length; i++)
            {
                PointerState pointer = _pointers[i];
                if (pointer.Live && pointer.Inside && pointer.Hovers)
                {
                    UpdateHover(pointer, pointer.Last);
                    CheckNativeView(pointer);
                }
            }
        }
        finally
        {
            ReactiveRuntime.ExitBatch();
        }
    }

    /// <summary>
    /// Routes the click a key makes on a node (design §7, "The button's keys"): a <see cref="PointerEventKind.Click"/> in the bubble
    /// phase from the node, which the pointer's click handlers take as theirs. It has a <see cref="PointerEvent.ClickCount"/> of 0,
    /// which tells it from the pointer's, no position (<see cref="float.NaN"/>), no button and no modifier, the mouse as its type,
    /// pointer 0, primary, and no intermediate point.
    /// </summary>
    /// <param name="node">The node.</param>
    /// <param name="timestamp">When the key's input was received.</param>
    internal void ClickFromKey(NodeHandle node, TimeSpan timestamp)
    {
        var input = new PointerInput(
            PointerInputKind.Up,
            0,
            0,
            PointerButton.None,
            PointerButtons.None,
            KeyModifiers.None,
            0,
            timestamp,
            PointerType.Mouse
        );

        // A batch, as for the pointer's and the keys' input: assistive technology's click comes in none, and a handler that removes the
        // node must not remove it before the handlers above it ran (Issue #1182).
        ReactiveRuntime.EnterBatch();
        try
        {
            Route(PointerEventKind.Click, node, input, bubbleOnly: true, fromKey: true);
        }
        finally
        {
            ReactiveRuntime.ExitBatch();
        }
    }

    /// <summary>
    /// Calls the click handler of a link of a text leaf as a click of the pointer on it calls it (design §4.8), with the input of
    /// <see cref="ClickFromKey"/>: assistive technology's click on a link's node (design §4.4.1).
    /// </summary>
    /// <param name="leaf">The text leaf.</param>
    /// <param name="link">The index of the link in the leaf's ranges.</param>
    /// <param name="timestamp">When the request was received.</param>
    internal void ClickLinkFromOutside(NodeHandle leaf, int link, TimeSpan timestamp)
    {
        if (RangesOf(leaf) is not { } ranges || (uint)link >= (uint)ranges.Links.Length)
        {
            return;
        }

        var input = new PointerInput(
            PointerInputKind.Up,
            0,
            0,
            PointerButton.None,
            PointerButtons.None,
            KeyModifiers.None,
            0,
            timestamp,
            PointerType.Mouse
        );
        ReactiveRuntime.EnterBatch();
        try
        {
            RunLinkClick(ranges.Links[link], leaf, input);
        }
        finally
        {
            ReactiveRuntime.ExitBatch();
        }
    }

    /// <summary>
    /// Stops the event being delivered (<see cref="PointerEvent.StopPropagation"/>).
    /// </summary>
    internal void StopPropagation() => _stopped = true;

    /// <summary>
    /// Returns the intermediate points of an event (design §7, "Touch and pen"): the points its message brought, oldest first, the
    /// last being the event's own. They are read from the platform the first time an event of the message asks, into an array this
    /// reuses. An event that no pointer message made (a key's click, a rehit's enter or leave) has none.
    /// </summary>
    /// <param name="e">The event.</param>
    /// <returns>The points, valid until the delivery ends.</returns>
    /// <exception cref="InvalidOperationException">The delivery of the event's message has ended.</exception>
    internal ReadOnlySpan<PointerPoint> IntermediatePoints(scoped in PointerEvent e)
    {
        if (e.Dispatch == 0)
        {
            return default;
        }

        if (e.Dispatch != _dispatch)
        {
            throw new InvalidOperationException("The intermediate points of a pointer event are read while the event is delivered, in its handler.");
        }

        if (_pointsDispatch != _dispatch)
        {
            _pointsDispatch = _dispatch;
            _pointsCount = ReadPoints(e);
        }

        return _points.AsSpan(0, _pointsCount);
    }

    private int ReadPoints(in PointerEvent e)
    {
        var own = new PointerPoint(e.Position, e.Pressure, e.TiltX, e.TiltY, e.Twist, e.Timestamp);
        int wanted = Math.Min(e.HistoryCount, MaxHistory);
        if (e.PointerType == PointerType.Mouse || wanted <= 1)
        {
            _points[0] = own;
            return 1;
        }

        if (_history.Length < wanted)
        {
            Array.Resize(ref _history, Math.Max(wanted, _history.Length * 2));
            Array.Resize(ref _points, _history.Length);
        }

        // Win32 gives the history newest first; the points go oldest first.
        int read = Math.Clamp(_platform.ReadHistory(e.PointerId, _history.AsSpan(0, wanted)), 0, wanted);
        if (read == 0)
        {
            _points[0] = own;
            return 1;
        }

        float scale = _frames.Scale;
        for (int i = 0; i < read; i++)
        {
            PointerHistoryPoint h = _history[read - 1 - i];
            _points[i] = new PointerPoint(new Vector2(h.X, h.Y) / scale, h.Pressure, h.TiltX, h.TiltY, h.Twist, h.Timestamp);
        }

        return read;
    }

    private bool HandleKeyInBatch(in KeyInput input)
    {
        FocusManager focus = _window.Focus;
        if (focus.HoldsKeyboard)
        {
            return HandleHeldKey(input);
        }

        // While a drag runs, Esc cancels it and a change of the modifiers chooses its effect again (design §7, "Drag and drop").
        if (DragKey(input))
        {
            return true;
        }

        if (input.Kind == KeyEventKind.Down)
        {
            focus.SetLastInputWasKeyboard(true);
        }

        if (TakeCaptured(input))
        {
            return true;
        }

        // Alt shows the access keys (design §13.1, "Access keys"), as Windows' menus do.
        if (input.Kind == KeyEventKind.Down && input.Key is Key.LeftAlt or Key.RightAlt)
        {
            _window.ShowAccessKeyCues();
        }

        bool altUpAlone = NoteAlt(input);

        // The keymap first (design §7, "Shortcuts and actions"): before the key handlers, the access keys, and the menu bar.
        if (TryKeymap(input))
        {
            return true;
        }

        return DeliverKey(input, altUpAlone);
    }

    // Follows whether Alt went down alone. Returns whether the key is its up with no other key or press between. Inlined, as what each key runs
    // in a window with no native view: a few tests and no call.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private bool NoteAlt(in KeyInput input)
    {
        bool isAlt = input.Key is Key.LeftAlt or Key.RightAlt;
        if (input.Kind == KeyEventKind.Down)
        {
            if (!isAlt)
            {
                _altAlone = false;
            }
            else if (!input.IsRepeat)
            {
                _altAlone = (input.Modifiers & ~KeyModifiers.Alt) == 0;
            }
        }
        else if (isAlt)
        {
            bool alone = _altAlone;
            _altAlone = false;
            return alone;
        }

        return false;
    }

    // Gives a key to the node that captures the keys, and to nothing else (design §7, "Taking the keys as they come"). Returns whether
    // a node does.
    private bool TakeCaptured(in KeyInput input)
    {
        if (_window.Focus.KeyCapture is not { Active: true } capture)
        {
            return false;
        }

        if (capture.Deliver(this, input))
        {
            _window.Focus.EndKeyCapture(KeyCaptureEnd.Escaped);
        }

        return true;
    }

    // Forgets the keys kept for a longer binding, and an Alt that went down alone, as a key capture begins or ends: a key of one side
    // does not act on the other.
    private void ForgetKeys()
    {
        ClearPendingKeys();
        _window.Focus.GiveKeyboardBack();
        _altAlone = false;
    }

    // The rest of a key's delivery, after the keymap: the key handlers, then the defaults no handler stopped. Tab, Esc, and the
    // scrolling keys are rows of the keymap (CoreKeyBindings), not defaults here.
    private bool DeliverKey(in KeyInput input, bool altUpAlone)
    {
        FocusManager focus = _window.Focus;
        if (RouteKey(focus.KeyTarget, input))
        {
            return true;
        }

        if (IsAccessKey(input))
        {
            return AccessKeyTakes(input);
        }

        return _window.MenuBarKeys is not null && MenuBarTakes(input, altUpAlone);
    }

    // Alt and a letter or a digit is the window's access key, after no handler stopped it (design §13.1, "The window's access keys");
    // Control and Alt together (AltGr) are not.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private bool IsAccessKey(in KeyInput input) =>
        input.Kind == KeyEventKind.Down
        && (input.Modifiers & (KeyModifiers.Alt | KeyModifiers.Control)) == KeyModifiers.Alt
        && _window.AccessKeys is not null
        && input.KeyChar.IsBmp
        && System.Text.Rune.IsLetterOrDigit(input.KeyChar);

    private bool AccessKeyTakes(in KeyInput input) => _window.AccessKeys!(this, (char)input.KeyChar.Value, input.Timestamp);

    // Alt alone and F10 select the menu bar or leave it, after no handler stopped them (design §13.1, "The menu bar"). A down of Alt that
    // leaves it does not select it again on its up (Avalonia's AccessKeyHandler.cs lines 203 to 214).
    private bool MenuBarTakes(in KeyInput input, bool altUpAlone)
    {
        if (_window.MenuBarKeys is { } menuBar)
        {
            if (input.Kind == KeyEventKind.Down && input.Key is Key.LeftAlt or Key.RightAlt)
            {
                if (!input.IsRepeat && menuBar(this, MenuBarKey.AltDown))
                {
                    _altAlone = false;
                    return true;
                }
            }
            else if (input.Kind == KeyEventKind.Down && input.Key == Key.F10 && input.Modifiers == KeyModifiers.None)
            {
                return menuBar(this, MenuBarKey.F10);
            }
            else if (altUpAlone)
            {
                return menuBar(this, MenuBarKey.AltUp);
            }
        }

        return false;
    }

    private void HandleInBatch(in PointerInput input)
    {
        PointerState pointer = PointerOf(input);
        switch (input.Kind)
        {
            case PointerInputKind.Move:
                _window.Focus.SetLastInputWasKeyboard(false);
                Move(pointer, input, released: false);
                break;
            case PointerInputKind.Down:
                Down(pointer, input);
                break;
            case PointerInputKind.Up:
                MoveToRelease(pointer, input);
                Up(pointer, input);
                break;
            case PointerInputKind.Leave:
                Leave(pointer, input);
                break;
            case PointerInputKind.CaptureLost:
                CaptureLost(pointer, input);
                break;
            case PointerInputKind.Wheel:
                // From the node under the pointer even while a button is captured (Flutter, GPUI; design §3.4.1).
                Point(pointer, input);
                Route(PointerEventKind.Wheel, pointer.Hit, input, bubbleOnly: false);
                break;
            case PointerInputKind.PanStart:
                PanStart(pointer, input);
                break;
            case PointerInputKind.PanUpdate:
                PanUpdate(pointer, input);
                break;
            case PointerInputKind.PanEnd:
                PanEnd(pointer, input);
                break;
            case PointerInputKind.PinchStart:
                TouchpadPinchStart(pointer, input);
                break;
            case PointerInputKind.PinchUpdate:
                TouchpadPinchUpdate(pointer, input);
                break;
            case PointerInputKind.PinchEnd:
                TouchpadPinchEnd(pointer, input);
                break;
            default:
                break;
        }

        CheckNativeView(pointer);
    }

    // The state of the input's pointer, made the first time its number comes; a number taken again starts with its slot cleared.
    private PointerState PointerOf(in PointerInput input)
    {
        int id = input.PointerId;
        if (id >= _pointers.Length)
        {
            int old = _pointers.Length;
            Array.Resize(ref _pointers, Math.Max(id + 1, old * 2));
            for (int i = old; i < _pointers.Length; i++)
            {
                _pointers[i] = new PointerState();
            }
        }

        PointerState pointer = _pointers[id];
        if (!pointer.Live)
        {
            pointer.Live = true;
            _livePointers++;
            pointer.Type = input.PointerType;
            pointer.Inside = false;
            pointer.Capture = default;

            // Nothing to release: only the mouse takes the window's capture, and its slot, number 0, never ends.
            pointer.OsCaptured = false;
            pointer.ClickOrigin = default;
            pointer.Hit = default;
            pointer.HoveredCount = 0;
            pointer.PressedCount = 0;
            pointer.Pressing = false;
            pointer.PastSlop = false;
            pointer.Canceled = false;
            pointer.Drag = null;
            pointer.InPinch = false;
            pointer.LinkLeaf = default;
            pointer.Link = -1;
            pointer.LinkLeave = null;
            pointer.PressedLinkLeaf = default;
            pointer.PressedLink = -1;
            pointer.View = null;
            pointer.ViewNode = default;
            pointer.ViewButtons = PointerButtons.None;
        }

        return pointer;
    }

    // A new position: the hit node, the hover, and the cursor.
    private void Point(PointerState pointer, in PointerInput input)
    {
        pointer.Inside = true;
        pointer.Last = input;
        if (pointer.Hovers)
        {
            _cursorPointer = input.PointerId;
        }

        UpdateHover(pointer, input);
    }

    private void Down(PointerState pointer, in PointerInput input)
    {
        if (_arm.Active && _arm.PointerId == input.PointerId)
        {
            Disarm();
        }

        _window.Focus.SetLastPress(input.PointerType);
        _window.HideAccessKeyCues();
        _altAlone = false;
        pointer.Canceled = false;
        Point(pointer, input);

        // A press outside a popup closes it, and goes on to the node under it unless the popup consumes it (design §7.3, "Closing").
        if (_window.Popups.Count > 0 && PressOutsidePopups(pointer, input))
        {
            return;
        }

        Track(pointer, input, reset: true);
        if (HoldScroll(pointer, input))
        {
            return;
        }

        NodeHandle target = Target(pointer);
        bool captured = !CapturedNode(pointer).IsNone;
        if (!captured && !target.IsNone)
        {
            pointer.Capture = target;
            TakeOsCapture(pointer);
        }

        if (IsNativeView(target))
        {
            if (input.Button == PointerButton.Left)
            {
                _window.Focus.FocusFromPress(target);
            }

            Route(PointerEventKind.Down, target, input, bubbleOnly: false);
            return;
        }

        if (input.Button == PointerButton.Left && !target.IsNone)
        {
            pointer.ClickOrigin = target;
            pointer.Pressing = true;
            pointer.PastSlop = false;
            pointer.DownAt = new Vector2(input.X, input.Y);
            pointer.PressedLinkLeaf = pointer.LinkLeaf;
            pointer.PressedLink = pointer.Link;
            SetPressed(pointer, target);

            // Before the route, from the node the press starts at (design §7, "Focus on a press", Avalonia's FocusManager). A tree
            // with a node that takes the focus while disabled starts from the node hit, which may be disabled (design §13.1).
            _window.Focus.FocusFromPress(
                _tree.FocusableWhenDisabledNodes > 0 && !captured ? PressStart(input, target) : target,
                pointer.PressedLinkLeaf,
                pointer.PressedLink
            );

            // A part that a key holds pressed, and kept the focus: the first press alone counts, so this one makes no click (design
            // §7, "The button's keys", Issue #1707).
            if (!_window.PressedByKey.IsNone && IsSelfOrDescendant(target, _window.PressedByKey))
            {
                pointer.ClickOrigin = default;
            }
        }

        Route(PointerEventKind.Down, target, input, bubbleOnly: false);
        ArmLongPress(pointer, input, target);
        PinchDown(pointer, input);
    }

    // A release away from the pointer's last place moves it there first, with the button still held, as when the OS had sent the move
    // (Flutter's pointer_data_packet_converter.cc makes the same move, lines 253 to 262): what follows a drag reads the moves alone,
    // and would end short of the release (Issue #2279). A press whose capture was lost has ended: its release moves nothing. A move has
    // no click count, and has the pressure of the contact, which the release no longer has.
    private void MoveToRelease(PointerState pointer, in PointerInput input)
    {
        PointerButtons held = pointer.Last.Buttons;
        if (pointer.Canceled || held == PointerButtons.None || (pointer.Last.X == input.X && pointer.Last.Y == input.Y))
        {
            return;
        }

        _window.Focus.SetLastInputWasKeyboard(false);
        PointerInput move = input with
        {
            Kind = PointerInputKind.Move,
            Button = PointerButton.None,
            Buttons = held,
            ClickCount = 0,
            Pressure = pointer.Last.Pressure,
            HistoryCount = 1,
        };
        Move(pointer, move, released: true);
    }

    private void Up(PointerState pointer, in PointerInput input)
    {
        Point(pointer, input);

        // The drop goes before the release's route, to the capture's source (design §7, "Drag and drop").
        DragUp(input);
        Route(PointerEventKind.Up, Target(pointer), input, bubbleOnly: false);
        LongPressUp(pointer, input);
        PinchLift(pointer, input);
        if (input.Button == PointerButton.Left)
        {
            ClearPressed(pointer);
            NodeHandle origin = pointer.ClickOrigin;
            bool tapped = !pointer.PastSlop;
            pointer.ClickOrigin = default;
            pointer.Pressing = false;

            // A click when the release is over the node pressed or one of its descendants (Avalonia's Button, GPUI's div), and, for
            // a touch, when it did not move past the slop (Flutter's tap). The node hit is the one the release's hover test found; a
            // handler of the up may have removed it since (PR #327's review).
            NodeHandle released = _tree.Nodes.IsAlive(pointer.Hit) ? pointer.Hit : default;
            bool linkClicked = pointer.PressedLink >= 0 && ClickLink(pointer, tapped, input);
            if (!linkClicked && tapped && _tree.Nodes.IsAlive(origin) && IsSelfOrDescendant(released, origin))
            {
                Route(PointerEventKind.Click, origin, input, bubbleOnly: true);
            }
        }

        if (pointer.Drag is not null && input.Button == PointerButton.Left)
        {
            EndDrag(pointer, input, fling: true);
        }

        // The capture ends when every button is up (design §7), also when its node gave it up before (`PointerEvent.Capture(null)`,
        // a control disabled mid-drag): the window's capture was taken at the press and is released here.
        if (input.Buttons == PointerButtons.None)
        {
            ReleaseOsCapture(pointer);
            if (!pointer.Capture.IsNone)
            {
                pointer.Capture = default;
                UiTree.NotePointerLetGo(_window);

                // The hover followed the capture until now.
                UpdateHover(pointer, input);
            }
        }
    }

    // The pointer left the window, or (a touch or a pen) ended: its hover ends. A touch or a pen gives its number back, which the
    // next pointer of that number takes with a cleared slot.
    private void Leave(PointerState pointer, in PointerInput input)
    {
        if (pointer.Type == PointerType.Mouse)
        {
            // While a button is down the window keeps the mouse's moves, which decide the hover outside it.
            if (CapturedNode(pointer).IsNone)
            {
                // Through UpdateHover, so that a leave that comes while enters and leaves are sent waits for them too (a handler that
                // pumps messages, Issue #329).
                pointer.Inside = false;
                pointer.Hit = default;
                UpdateHover(pointer, input);
            }

            return;
        }

        if (!pointer.Capture.IsNone || pointer.PressedCount > 0)
        {
            CaptureLost(pointer, input);
        }

        pointer.Inside = false;
        pointer.Hit = default;
        UpdateHover(pointer, input);
        pointer.Live = false;
        _livePointers--;
        if (_cursorPointer == input.PointerId)
        {
            _cursorPointer = 0;
            UpdateCursor();
        }
    }

    private void CaptureLost(PointerState pointer, in PointerInput input)
    {
        CancelDrag(input.PointerId);
        EndLongPress(input.PointerId);
        if (pointer.Drag is not null)
        {
            EndDrag(pointer, input, fling: false);
        }

        PinchLift(pointer, input);

        NodeHandle captured = CapturedNode(pointer);
        pointer.Capture = default;
        UiTree.NotePointerLetGo(_window);

        // The window no longer holds the capture: the OS took it, or the caller released it before.
        pointer.OsCaptured = false;
        pointer.ClickOrigin = default;
        pointer.Pressing = false;
        pointer.Canceled = true;
        pointer.PressedLink = -1;
        ClearPressed(pointer);
        if (!captured.IsNone)
        {
            Route(PointerEventKind.Cancel, captured, input, bubbleOnly: false);
        }

        if (pointer.Inside)
        {
            UpdateHover(pointer, pointer.Last);
        }

        CheckNativeView(pointer);
    }

    // Whether a pointer's capture or the drag's source is the node or in its subtree: a virtualized list keeps such a row outside its
    // range (design §3.4, "The rows that leave the range").
    private bool HoldsPointerIn(NodeHandle node)
    {
        foreach (PointerState pointer in _pointers)
        {
            if (!pointer.Capture.IsNone && _tree.Nodes.IsAlive(pointer.Capture) && _tree.IsInSubtree(pointer.Capture, node))
            {
                return true;
            }
        }

        return SourceDrag is { } drag && _tree.Nodes.IsAlive(drag.Source) && _tree.IsInSubtree(drag.Source, node);
    }

    // A press on the node or in its subtree shows no more and makes no click at its release; the pointer keeps its capture.
    private void ForgetPressIn(NodeHandle node)
    {
        foreach (PointerState pointer in _pointers)
        {
            if (!pointer.ClickOrigin.IsNone && _tree.Nodes.IsAlive(pointer.ClickOrigin) && _tree.IsInSubtree(pointer.ClickOrigin, node))
            {
                pointer.ClickOrigin = default;
                ClearPressed(pointer);
            }
        }
    }

    // The node a routed event starts from: the capture's while there is one, the node hit otherwise.
    private NodeHandle Target(PointerState pointer) => CapturedNode(pointer) is { IsNone: false } captured ? captured : LiveHit(pointer);

    // The node hit, or none; a handler may have removed it since the hit test (Issue #1169).
    private NodeHandle LiveHit(PointerState pointer)
    {
        if (!_tree.Nodes.IsAlive(pointer.Hit))
        {
            pointer.Hit = default;
        }

        return pointer.Hit;
    }

    // The capture's node, or none; a capture whose node was removed is released.
    private NodeHandle CapturedNode(PointerState pointer)
    {
        if (!pointer.Capture.IsNone && !_tree.Nodes.IsAlive(pointer.Capture))
        {
            pointer.Capture = default;
            ReleaseOsCapture(pointer);
        }

        return pointer.Capture;
    }

    // Takes the window's capture for the mouse, which a release gives back (ReleaseOsCapture). Win32 captures a touch and a pen in
    // contact to the window by itself; only the mouse asks. A press that comes while the window still holds the capture asks
    // nothing again: its node gave the capture up (PointerEvent.Capture(null)) with a button still down, and the window's capture
    // is taken once and released once.
    private void TakeOsCapture(PointerState pointer)
    {
        if (pointer.Type == PointerType.Mouse && !pointer.OsCaptured)
        {
            _platform.Capture();
            pointer.OsCaptured = true;
        }
    }

    // Releases the window's capture of the mouse when the pointer's press took it, once.
    private void ReleaseOsCapture(PointerState pointer)
    {
        if (pointer.OsCaptured)
        {
            pointer.OsCaptured = false;
            _platform.ReleaseCapture();
        }
    }

    // Tests the position, and changes the pointer's hover to the node hit and its ancestors; while captured, to the capture's node
    // and its ancestors when the node hit is it or a descendant, and to nothing otherwise (Avalonia's PointerOverPreProcessor). A
    // touch keeps no hover: only its node hit changes. A test that comes while enters and leaves are sent (a handler that runs a
    // frame synchronously, whose rehit lands here, or that pumps messages) waits until they end, and then runs at the pointer's
    // last position: the chains it would change are being read.
    private void UpdateHover(PointerState pointer, in PointerInput input)
    {
        if (!pointer.Hovers)
        {
            pointer.Hit = pointer.Inside ? HitAt(input) : default;
            _ = FindLink(pointer, input);
            return;
        }

        if (_hovering)
        {
            pointer.HoverPending = true;
            _hoverPending = true;
            return;
        }

        TestHover(pointer, input);
        if (_hoverPending)
        {
            TestPendingHovers();
        }
    }

    // The tests that waited while enters and leaves were sent; apart from UpdateHover, which every move and wheel calls.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private void TestPendingHovers()
    {
        // A handler that keeps changing the tree under the pointer is not followed past a few tests.
        for (int again = 0; _hoverPending && again < 4; again++)
        {
            _hoverPending = false;
            for (int i = 0; i < _pointers.Length; i++)
            {
                PointerState waiting = _pointers[i];
                if (waiting.HoverPending)
                {
                    waiting.HoverPending = false;
                    TestHover(waiting, waiting.Last);
                }
            }
        }

        _hoverPending = false;
        for (int i = 0; i < _pointers.Length; i++)
        {
            _pointers[i].HoverPending = false;
        }
    }

    // The pointer's hover at the position, or none when it left the window.
    private void TestHover(PointerState pointer, in PointerInput input)
    {
        if (!pointer.Inside)
        {
            pointer.Hit = default;
            _ = FindLink(pointer, input);
            SetHover(pointer, 0, input);
            return;
        }

        pointer.Hit = HitAt(input);
        bool enteredLink = FindLink(pointer, input);

        // The leave of the link before may have removed the node.
        NodeHandle hit = LiveHit(pointer);
        NodeHandle captured = CapturedNode(pointer);
        NodeHandle start =
            captured.IsNone ? hit
            : IsSelfOrDescendant(hit, captured) ? captured
            : default;
        int count = 0;
        for (NodeHandle node = start; !node.IsNone; node = _tree.Nodes.GetRef(node).Parent)
        {
            if (count == _nextHovered.Length)
            {
                Array.Resize(ref _nextHovered, count * 2);
            }

            _nextHovered[count++] = node;
        }

        SetHover(pointer, count, input);
        if (enteredLink)
        {
            EnterLink(pointer, input);
        }
    }

    // Changes the pointer's hover to the first count nodes of _nextHovered: a leave for each node that left, innermost first, then
    // an enter for each that entered, outermost first (Flutter's MouseTracker). Both chains end at the root, so the nodes they share
    // are their common tail.
    private void SetHover(PointerState pointer, int count, in PointerInput input)
    {
        int shared = 0;
        while (
            shared < pointer.HoveredCount && shared < count && pointer.Hovered[pointer.HoveredCount - 1 - shared] == _nextHovered[count - 1 - shared]
        )
        {
            shared++;
        }

        int left = pointer.HoveredCount - shared;
        int entered = count - shared;
        if (left > 0 || entered > 0)
        {
            _hovering = true;
            try
            {
                SendHoverChange(pointer, left, entered, count, input);
            }
            finally
            {
                _hovering = false;
            }
        }

        UpdateCursor();
    }

    // The leaves of the nodes left, then the enters of the nodes entered, with the chain changed between them. A node keeps the
    // hovered state while another pointer's hover holds it (design §7, "Touch and pen").
    private void SendHoverChange(PointerState pointer, int left, int entered, int count, in PointerInput input)
    {
        for (int i = 0; i < left; i++)
        {
            NodeHandle node = pointer.Hovered[i];
            if (_tree.Nodes.IsAlive(node))
            {
                if (!HeldByAnother(pointer, node, pressed: false))
                {
                    _tree.SetPseudoState(node, PseudoState.Hovered, on: false);
                }

                Direct(PointerEventKind.Leave, node, input);
            }
        }

        if (pointer.Hovered.Length < count)
        {
            Array.Resize(ref pointer.Hovered, _nextHovered.Length);
        }

        Array.Copy(_nextHovered, pointer.Hovered, count);
        pointer.HoveredCount = count;
        for (int i = entered - 1; i >= 0; i--)
        {
            NodeHandle node = pointer.Hovered[i];
            if (_tree.Nodes.IsAlive(node))
            {
                _tree.SetPseudoState(node, PseudoState.Hovered, on: true);
                Direct(PointerEventKind.Enter, node, input);
            }
        }
    }

    // Whether a pointer other than this one holds the node in its hover, or in its pressed chain.
    private bool HeldByAnother(PointerState pointer, NodeHandle node, bool pressed)
    {
        // The mouse alone, the usual case: no other pointer to look at.
        if (_livePointers <= 1)
        {
            return false;
        }

        for (int p = 0; p < _pointers.Length; p++)
        {
            PointerState other = _pointers[p];
            if (other == pointer || !other.Live)
            {
                continue;
            }

            NodeHandle[] chain = pressed ? other.Pressed : other.Hovered;
            int length = pressed ? other.PressedCount : other.HoveredCount;
            for (int i = 0; i < length; i++)
            {
                if (chain[i] == node)
                {
                    return true;
                }
            }
        }

        return false;
    }

    // The pressed state on the node and its ancestors, kept to clear them on the release.
    private void SetPressed(PointerState pointer, NodeHandle target)
    {
        ClearPressed(pointer);
        for (NodeHandle node = target; !node.IsNone; node = _tree.Nodes.GetRef(node).Parent)
        {
            if (pointer.PressedCount == pointer.Pressed.Length)
            {
                Array.Resize(ref pointer.Pressed, pointer.PressedCount * 2);
            }

            pointer.Pressed[pointer.PressedCount++] = node;
            _tree.SetPseudoState(node, PseudoState.Pressed, on: true);
        }
    }

    private void ClearPressed(PointerState pointer)
    {
        int count = pointer.PressedCount;
        pointer.PressedCount = 0;
        for (int i = 0; i < count; i++)
        {
            NodeHandle node = pointer.Pressed[i];
            if (_tree.Nodes.IsAlive(node) && node != _window.PressedByKey && !HeldByAnother(pointer, node, pressed: true))
            {
                _tree.SetPseudoState(node, PseudoState.Pressed, on: false);
            }
        }
    }

    // The cursor of the first node from the capture's node, or the node hit, of the pointer that chooses it (the mouse, or the pen
    // that moved last) up to the root that sets one; the arrow when none does. While that pointer drags a value that nothing takes where it
    // is, in whichever window of the app, the "not allowed" one (design §7, "Drag and drop").
    private void UpdateCursor()
    {
        PointerState pointer = _pointers[_cursorPointer < _pointers.Length && _pointers[_cursorPointer].Live ? _cursorPointer : 0];

        bool refused = SourceDrag is { TargetEntry: null } drag && _pointers[drag.PointerId] == pointer;

        // Over a link, the hand, before the cursors of its leaf and the leaf's ancestors (design §4.8, as Flutter's TextSpan).
        CursorKind cursor =
            refused ? CursorKind.NotAllowed
            : pointer.Link >= 0 ? CursorKind.Hand
            : CursorKind.Arrow;
        for (NodeHandle node = refused || pointer.Link >= 0 ? default : Target(pointer); !node.IsNone; node = _tree.Nodes.GetRef(node).Parent)
        {
            if (_tree.Nodes.GetRef(node).Input?.Cursor is { } set)
            {
                cursor = set;
                break;
            }

            // A text leaf a selection area selects counts as one with the I-beam (design §4.10, §7 "Cursor shape").
            if (_tree.Nodes.GetRef(node).Text is not null && _tree.IsSelectableText(node))
            {
                cursor = CursorKind.IBeam;
                break;
            }
        }

        if (IsPicking && DevToolsSupport.IsSupported)
        {
            cursor = CursorKind.Arrow;
        }

        nint native = refused || (IsPicking && DevToolsSupport.IsSupported) ? 0 : NativeCursorOf(Target(pointer));
        if (native != 0)
        {
            if (native != _nativeCursor)
            {
                _nativeCursor = native;
                _platform.SetNativeCursor(native);
            }

            return;
        }

        if (cursor != _cursor || _nativeCursor != 0)
        {
            _cursor = cursor;
            _nativeCursor = 0;
            _platform.SetCursor(cursor);
        }
    }

    // The popups a press outside them closes, before the press is routed. Returns whether the press stops there; when it goes on, the
    // node under it is found again without the popups closed, as their roots left the tree. A press that stops is not tracked: its up
    // goes to the node under the pointer as an up with no press, which makes no click, as the press set no click origin.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private bool PressOutsidePopups(PointerState pointer, in PointerInput input)
    {
        NodeHandle hit = LiveHit(pointer);
        PopupHandle? pressed = hit.IsNone ? null : _window.Popups.PopupContaining(hit);
        bool onBackdrop = pressed is not null && hit == pressed.Root;
        int open = _window.Popups.Count;
        if (_window.Popups.PressOutside(pressed, hit, onBackdrop))
        {
            return true;
        }

        if (_window.Popups.Count != open)
        {
            UpdateHover(pointer, input);
        }

        return false;
    }

    /// <summary>
    /// Cancels every press that goes on, as a capture the OS took does: a hot reload's rebuild makes the pressed nodes again, and the
    /// press cannot go on with them (design §2.13, "フォーカス、キャレット、スクロール").
    /// </summary>
    internal void CancelPresses()
    {
        ReactiveRuntime.EnterBatch();
        try
        {
            for (int i = 0; i < _pointers.Length; i++)
            {
                PointerState pointer = _pointers[i];
                if (pointer.Live && (pointer.Pressing || !CapturedNode(pointer).IsNone))
                {
                    ReleaseOsCapture(pointer);
                    CaptureLost(pointer, pointer.Last);
                }
            }
        }
        finally
        {
            ReactiveRuntime.ExitBatch();
        }
    }

    // A modal popup opened: a pointer captured by a node behind it loses the capture (design §7.3, "Closing"). A signal's effect opens
    // it, outside the batches of the input, so the cancels run in one of their own.
    private void ReleaseCapturesBehind(NodeHandle modalRoot)
    {
        ReactiveRuntime.EnterBatch();
        try
        {
            for (int i = 0; i < _pointers.Length; i++)
            {
                PointerState pointer = _pointers[i];
                NodeHandle captured = pointer.Live ? CapturedNode(pointer) : default;
                if (!captured.IsNone && _window.Popups.PopupContaining(captured)?.Root != modalRoot)
                {
                    ReleaseOsCapture(pointer);
                    CaptureLost(pointer, pointer.Last);
                }
            }
        }
        finally
        {
            ReactiveRuntime.ExitBatch();
        }
    }

    // A movable content is shown nowhere at the end of a frame (design §2.7, "移せる中身"): a pointer captured in it loses the capture.
    private void LoseCapturesIn(NodeHandle root)
    {
        ReactiveRuntime.EnterBatch();
        try
        {
            for (int i = 0; i < _pointers.Length; i++)
            {
                PointerState pointer = _pointers[i];
                NodeHandle captured = pointer.Live ? CapturedNode(pointer) : default;
                if (!captured.IsNone && _tree.IsInSubtree(captured, root))
                {
                    ReleaseOsCapture(pointer);
                    CaptureLost(pointer, pointer.Last);
                }
            }
        }
        finally
        {
            ReactiveRuntime.ExitBatch();
        }
    }

    // Delivers a routed event from target: the capture phase from the root down, then the bubble phase back up, until a handler
    // stops it. The route is made before the first handler runs.
    private void Route(PointerEventKind kind, NodeHandle target, in PointerInput input, bool bubbleOnly, bool fromKey = false)
    {
        if (target.IsNone || !_tree.Nodes.IsAlive(target))
        {
            return;
        }

        int start = _routeCount;
        bool stopped = _stopped;
        _stopped = false;
        try
        {
            for (NodeHandle node = target; !node.IsNone; node = _tree.Nodes.GetRef(node).Parent)
            {
                if (_routeCount == _route.Length)
                {
                    Array.Resize(ref _route, _routeCount * 2);
                }

                _route[_routeCount++] = node;
            }

            int end = _routeCount;
            PointerState? dragger =
                kind == PointerEventKind.Move ? DragCandidate(input)
                : kind == PointerEventKind.PanUpdate ? PanCandidate(input)
                : null;
            if (!bubbleOnly)
            {
                for (int i = end - 1; i >= start && !_stopped; i--)
                {
                    Invoke(kind, EventPhase.Capture, target, _route[i], input, fromKey);
                }

                if (_stopped)
                {
                    EndStoppedPress(kind, target, input);
                    return;
                }

                if (TellNativeView(kind, target, input))
                {
                    return;
                }
            }

            if (kind == PointerEventKind.Wheel)
            {
                BubbleWheel(target, start, end, input);
                return;
            }

            for (int i = start; i < end && !_stopped; i++)
            {
                Invoke(kind, EventPhase.Bubble, target, _route[i], input, fromKey);

                // A touch's or a pen's drag turns into a scroll the same way, after the container's handlers (row I1b), and so does a
                // touchpad's pan (row I1c).
                if (
                    dragger is not null
                    && !_stopped
                    && _tree.Nodes.IsAlive(_route[i])
                    && (kind == PointerEventKind.Move ? TryStartDrag(_route[i], dragger, input) : TryStartPan(_route[i], dragger, input))
                )
                {
                    _stopped = true;
                }
            }
        }
        finally
        {
            _routeCount = start;
            _stopped = stopped;
        }
    }

    // The bubble phase of a wheel (design §3.4.1, "軸ごとに渡す"): after a node's own handlers, which can stop the wheel before it
    // scrolls anything, a scroll container on the route uses the amount of each axis it moved along, and the wheel goes on outward
    // with the rest, which the handlers outside read as their WheelDelta; it stops once no amount is left. The input is a copy, so
    // that the route's other kinds do not copy theirs.
    private void BubbleWheel(NodeHandle target, int start, int end, PointerInput input)
    {
        for (int i = start; i < end && !_stopped; i++)
        {
            Invoke(PointerEventKind.Wheel, EventPhase.Bubble, target, _route[i], input);
            if (_stopped)
            {
                return;
            }

            // The wheel with Ctrl zooms a box that zooms, and goes no further (decision 6).
            if (WheelZoom(_route[i], input))
            {
                _stopped = true;
                return;
            }

            Vector2 left = Scroll(_route[i], input);
            if (left == input.Delta)
            {
                continue;
            }

            if (left == Vector2.Zero)
            {
                _stopped = true;
                return;
            }

            input = input with { Delta = left };
        }
    }

    // Delivers a key from target as Route delivers the pointer's events, on the same array of routes. Returns whether a handler
    // stopped it.
    private bool RouteKey(NodeHandle target, in KeyInput input)
    {
        if (target.IsNone || !_tree.Nodes.IsAlive(target))
        {
            return false;
        }

        int start = _routeCount;
        bool stopped = _stopped;
        _stopped = false;
        try
        {
            // A popup's keys go on to its anchor and the anchor's ancestors (design §7.3, "The route of events").
            for (NodeHandle node = target; !node.IsNone; node = _tree.KeyParent(node))
            {
                if (_routeCount == _route.Length)
                {
                    Array.Resize(ref _route, _routeCount * 2);
                }

                _route[_routeCount++] = node;
            }

            int end = _routeCount;
            for (int i = end - 1; i >= start && !_stopped; i--)
            {
                InvokeKey(EventPhase.Capture, target, _route[i], input);
            }

            for (int i = start; i < end && !_stopped; i++)
            {
                InvokeKey(EventPhase.Bubble, target, _route[i], input);
            }

            return _stopped;
        }
        finally
        {
            _routeCount = start;
            _stopped = stopped;
        }
    }

    // Delivers text from target as RouteKey delivers a key, on the same array of routes. Returns whether a handler stopped it.
    private bool RouteText(NodeHandle target, in TextInput input)
    {
        if (target.IsNone || !_tree.Nodes.IsAlive(target))
        {
            return false;
        }

        int start = _routeCount;
        bool stopped = _stopped;
        _stopped = false;
        try
        {
            for (NodeHandle node = target; !node.IsNone; node = _tree.KeyParent(node))
            {
                if (_routeCount == _route.Length)
                {
                    Array.Resize(ref _route, _routeCount * 2);
                }

                _route[_routeCount++] = node;
            }

            int end = _routeCount;
            for (int i = end - 1; i >= start && !_stopped; i--)
            {
                InvokeText(EventPhase.Capture, target, _route[i], input);
            }

            for (int i = start; i < end && !_stopped; i++)
            {
                InvokeText(EventPhase.Bubble, target, _route[i], input);
            }

            return _stopped;
        }
        finally
        {
            _routeCount = start;
            _stopped = stopped;
        }
    }

    // Calls the text input handlers of one node for the phase, as InvokeKey calls the key handlers.
    private void InvokeText(EventPhase phase, NodeHandle target, NodeHandle node, in TextInput input)
    {
        if (EnabledInput(node) is not { } nodeInput)
        {
            return;
        }

        foreach (TextHandlerEntry entry in nodeInput.TextHandlers)
        {
            if (entry.Phase != phase)
            {
                continue;
            }

            ScopeRef previous = default;
            if (!entry.Scope.IsNone && !Scope.TryEnter(entry.Scope, out previous))
            {
                continue;
            }

            var e = new TextInputEvent(this, target, node, input);
            try
            {
                entry.Handler(in e);
                ErrorReporting.Succeeded(ExceptionSource.Input, _tree, node, entry.Handler);
            }
            catch (Exception exception) when (exception is not InvariantViolationException)
            {
                ErrorReporting.Report(exception, ExceptionSource.Input, Scope.NameOf(entry.Scope), _tree, node, entry.Handler);
            }
            finally
            {
                if (!entry.Scope.IsNone)
                {
                    Scope.Exit(previous);
                }
            }

            if (_stopped)
            {
                return;
            }
        }
    }

    // Calls the key handlers of one node for the input's kind and the phase, as Invoke calls the pointer's.
    private void InvokeKey(EventPhase phase, NodeHandle target, NodeHandle node, in KeyInput input)
    {
        if (EnabledInput(node) is not { } nodeInput)
        {
            return;
        }

        foreach (KeyHandlerEntry entry in nodeInput.KeyHandlers)
        {
            if (entry.Kind != input.Kind || entry.Phase != phase)
            {
                continue;
            }

            ScopeRef previous = default;
            if (!entry.Scope.IsNone && !Scope.TryEnter(entry.Scope, out previous))
            {
                continue;
            }

            var e = new KeyEvent(this, target, node, input);
            try
            {
                entry.Handler(in e);
                ErrorReporting.Succeeded(ExceptionSource.Input, _tree, node, entry.Handler);
            }
            catch (Exception exception) when (exception is not InvariantViolationException)
            {
                ErrorReporting.Report(exception, ExceptionSource.Input, Scope.NameOf(entry.Scope), _tree, node, entry.Handler);
            }
            finally
            {
                if (!entry.Scope.IsNone)
                {
                    Scope.Exit(previous);
                }
            }

            if (_stopped)
            {
                return;
            }
        }
    }

    // Delivers an enter or a leave to the node's own handlers, of either phase.
    private void Direct(PointerEventKind kind, NodeHandle node, in PointerInput input)
    {
        bool stopped = _stopped;
        _stopped = false;
        try
        {
            Invoke(kind, null, node, node, input);
        }
        finally
        {
            _stopped = stopped;
        }
    }

    // Calls the handlers of one node for the kind and phase. A handler's exception goes to ErrorReporting,
    // and the next handler is called (design §7, as the effects of §2.2).
    private void Invoke(PointerEventKind kind, EventPhase? phase, NodeHandle target, NodeHandle node, in PointerInput input, bool fromKey = false)
    {
        if (EnabledInput(node) is not { } nodeInput)
        {
            return;
        }

        HandlerEntry[] handlers = nodeInput.Handlers;
        foreach (HandlerEntry entry in handlers)
        {
            if (entry.Kind != kind || (phase is { } p && entry.Phase != p))
            {
                continue;
            }

            float scale = _frames.Scale;
            var physical = new Vector2(input.X, input.Y);
            Vector2 local =
                fromKey ? new Vector2(float.NaN)
                : _frames.ListOf(nodeInput.HitBuild) is { } list ? list.PointInRegion(nodeInput.HitEntry, physical) / scale
                : new Vector2(float.NaN);
            var e = new PointerEvent(
                this,
                kind,
                target,
                node,
                fromKey ? new Vector2(float.NaN) : physical / scale,
                local,
                input,
                fromKey ? 0 : _dispatch
            );

            // In the scope the handler was added in, entered with no closure (design §2.13); a scope disposed since calls nothing.
            ScopeRef previous = default;
            if (!entry.Scope.IsNone && !Scope.TryEnter(entry.Scope, out previous))
            {
                continue;
            }

            try
            {
                entry.Handler(in e);

                ErrorReporting.Succeeded(ExceptionSource.Input, _tree, node, entry.Handler);
            }
            catch (Exception exception) when (exception is not InvariantViolationException)
            {
                ErrorReporting.Report(exception, ExceptionSource.Input, Scope.NameOf(entry.Scope), _tree, node, entry.Handler);
            }
            finally
            {
                if (!entry.Scope.IsNone)
                {
                    Scope.Exit(previous);
                }
            }

            if (_stopped)
            {
                return;
            }
        }
    }

    // A wheel's scrolling of a scroll container on the route (design §3.4.1): the axes whose overflow is Scroll take the amount, a
    // mouse's vertical wheel with Shift held going across (Flutter's and Avalonia's scrollers), and any vertical wheel on a snapping
    // container that asked for it (SnapPoints.WheelAcross); the position is kept in the range
    // the last layout gave. Returns the amount the container leaves: the input's, with the axes it moved along used up (row B4's
    // round 2, question 8). An axis at its end, or one the container does not scroll along, goes on to the scroll containers
    // outside (scroll chaining), as WinUI's ScrollPresenter chains each axis on its own. A container without a state gets one the
    // first time it scrolls.
    private Vector2 Scroll(NodeHandle node, in PointerInput input)
    {
        Vector2 delta = input.Delta;
        if (!_tree.Nodes.IsAlive(node))
        {
            return delta;
        }

        (bool horizontal, bool vertical) = _tree.ScrollAxesOf(node);
        if (!horizontal && !vertical)
        {
            return delta;
        }

        // A fling of the container stops first, as Flutter's pointerScroll goes idle (row I1b).
        StopFling(node);

        // A container that snaps and scrolls only across can take a vertical wheel across too, as WinUI's FlipView does (row B4's
        // implementation 10, question 66).
        SnapPoints? snap = _tree.SnapOf(node);
        bool across =
            delta.X == 0
            && (
                (input.PointerType == PointerType.Mouse && (input.Modifiers & KeyModifiers.Shift) != 0)
                || (snap is { WheelAcross: true } && horizontal && !vertical)
            );
        Vector2 asked = across ? new Vector2(delta.Y, 0) : delta;
        asked = new Vector2(horizontal ? asked.X : 0, vertical ? asked.Y : 0);
        if (snap is not null)
        {
            (bool usedX, bool usedY) = SnapWheel(node, snap, asked, input.Timestamp);
            return across ? new Vector2(delta.X, usedX ? 0 : delta.Y) : new Vector2(usedX ? 0 : delta.X, usedY ? 0 : delta.Y);
        }

        Vector2 moved = MoveBy(node, asked, ScrollSource.Wheel);

        // Across, the vertical amount is the one the horizontal move used.
        return across ? new Vector2(delta.X, moved.X != 0 ? 0 : delta.Y) : new Vector2(moved.X != 0 ? 0 : delta.X, moved.Y != 0 ? 0 : delta.Y);
    }

    // A wheel on a snapping container (design §3.4.1, "スナップ", questions 52 and 53): each axis with an amount goes to its next
    // border, or is held by the pause after a wheel the same way. Returns the axes the wheel used up.
    private (bool X, bool Y) SnapWheel(NodeHandle node, SnapPoints snap, Vector2 asked, TimeSpan time)
    {
        ScrollState? state = _tree.ScrollStateOf(node);
        Vector2 current = state?.OffsetValue ?? Vector2.Zero;
        Vector2 max = state?.MaxOffsetValue ?? _tree.ScrollRangeOf(node);
        Vector2 target = snap.Wheel(current, asked, max, _tree.ViewportOf(node), time, SnapPoints.SlackFor(_frames.Scale), out (bool X, bool Y) used);
        if (target != current)
        {
            _ = MoveBy(node, target - current, ScrollSource.Wheel);
        }

        return used;
    }

    /// <summary>
    /// Scrolls the nearest scroll container on the route from a node that a scrolling action moves (design §7, "Keyboard
    /// scrolling"): a container that does not scroll on the action's axis, or is at that end, leaves it to the containers outside,
    /// as the wheel does.
    /// </summary>
    /// <param name="target">The node the route starts from.</param>
    /// <param name="step">What the action moves a container by.</param>
    /// <returns>Whether a container's position changed.</returns>
    internal bool ScrollFrom(NodeHandle target, ScrollStep step)
    {
        // A popup's actions go on to its anchor and the anchor's ancestors (design §7.3, "The route of events").
        for (NodeHandle node = target; !node.IsNone && _tree.Nodes.IsAlive(node); node = _tree.KeyParent(node))
        {
            if (ScrollByStep(node, step))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Returns whether <see cref="ScrollFrom"/> would move a container.
    /// </summary>
    /// <param name="target">The node the route starts from.</param>
    /// <param name="step">What the action moves a container by.</param>
    /// <returns>Whether a container's position would change.</returns>
    internal bool CanScrollFrom(NodeHandle target, ScrollStep step)
    {
        for (NodeHandle node = target; !node.IsNone && _tree.Nodes.IsAlive(node); node = _tree.KeyParent(node))
        {
            if (CanScrollByStep(node, step))
            {
                return true;
            }
        }

        return false;
    }

    // Whether the tree's own handling of an action would change something now.
    private bool CanRunCoreAction(NodeHandle target, IAction action) => action is CoreAction core && core.CanRun(this, target);

    // The tree's own handling of an action no handler took (design §7, "The default keys and actions").
    private bool RunCoreAction(NodeHandle target, IAction action) => action is CoreAction core && core.Run(this, target);

    /// <summary>
    /// Moves one scroll container by a step (design §7, "Keyboard scrolling"): a line is 50 on the axes that scroll, a page is 0.8 of
    /// the viewport's height (its width for a page left or right), and the start and the end are the vertical ends, or the horizontal
    /// ones when only the width scrolls. No animation; a container that cannot move leaves the containers outside alone, as a request of
    /// assistive technology names the node it moves (design §4.4.1, "The shape of AX4").
    /// </summary>
    /// <param name="node">The container.</param>
    /// <param name="step">What to move it by.</param>
    /// <returns>Whether the position changed.</returns>
    internal bool ScrollByStep(NodeHandle node, ScrollStep step)
    {
        if (!StepOf(node, step, out Vector2 delta))
        {
            return false;
        }

        // A fling of the container stops first, as Flutter's pointerScroll goes idle (row I1b).
        StopFling(node);
        return delta != default && ScrollBy(node, SnapStep(node, step, delta), ScrollSource.Key);
    }

    // A line's or a page's step on a snapping container goes to the next border instead (design §3.4.1, "スナップ", question 56); the
    // start and the end are borders already.
    private Vector2 SnapStep(NodeHandle node, ScrollStep step, Vector2 delta)
    {
        if (step is ScrollStep.ToStart or ScrollStep.ToEnd || _tree.SnapOf(node) is not { } snap)
        {
            return delta;
        }

        ScrollState? state = _tree.ScrollStateOf(node);
        Vector2 current = state?.OffsetValue ?? Vector2.Zero;
        Vector2 max = state?.MaxOffsetValue ?? _tree.ScrollRangeOf(node);
        return snap.Step(current, delta, max, _tree.ViewportOf(node), SnapPoints.SlackFor(_frames.Scale)) - current;
    }

    // Whether ScrollByStep would move the container. A container with a state is read through the state's signals, so that a
    // computation that asks runs again when the position or the range changes; one without a state gets its state the first time
    // it scrolls, which the tree records as a change of what is available.
    private bool CanScrollByStep(NodeHandle node, ScrollStep step)
    {
        if (!StepOf(node, step, out Vector2 delta))
        {
            return false;
        }

        ScrollState? state = _tree.ScrollStateOf(node);
        Vector2 current = state?.Offset.Get() ?? Vector2.Zero;
        Vector2 max = state?.MaxOffset.Get() ?? _tree.ScrollRangeOf(node);
        return Vector2.Clamp(current + delta, Vector2.Zero, max) != current;
    }

    // What a scrolling action moves one container by; false for a node that is no enabled scroll container.
    private bool StepOf(NodeHandle node, ScrollStep step, out Vector2 delta)
    {
        const float Line = 50;
        const float Page = 0.8f;
        delta = default;
        if (!_tree.Nodes.IsAlive(node))
        {
            return false;
        }

        ref UiNode n = ref _tree.Nodes.GetRef(node);
        if ((n.Pseudo & PseudoState.Disabled) != 0)
        {
            return false;
        }

        (bool horizontal, bool vertical) = _tree.ScrollAxesOf(node);
        if (!horizontal && !vertical)
        {
            return false;
        }

        float end = float.PositiveInfinity;
        delta = step switch
        {
            ScrollStep.LineUp when vertical => new Vector2(0, -Line),
            ScrollStep.LineDown when vertical => new Vector2(0, Line),
            ScrollStep.LineLeft when horizontal => new Vector2(-Line, 0),
            ScrollStep.LineRight when horizontal => new Vector2(Line, 0),
            ScrollStep.PageUp when vertical => new Vector2(0, -Page * _tree.ViewportOf(node).Height),
            ScrollStep.PageDown when vertical => new Vector2(0, Page * _tree.ViewportOf(node).Height),
            ScrollStep.PageLeft when horizontal => new Vector2(-Page * _tree.ViewportOf(node).Width, 0),
            ScrollStep.PageRight when horizontal => new Vector2(Page * _tree.ViewportOf(node).Width, 0),
            ScrollStep.ToStart => vertical ? new Vector2(0, -end) : new Vector2(-end, 0),
            ScrollStep.ToEnd => vertical ? new Vector2(0, end) : new Vector2(end, 0),
            _ => default,
        };
        return true;
    }

    /// <summary>
    /// Moves one scroll container to a position (assistive technology's SetScrollOffset, design §4.4.1, "The shape of AX4"): on the
    /// axes that scroll, kept in the range the last layout gave, with no animation, as Flutter's <c>jumpTo</c>. A disabled node and a
    /// node that does not scroll are dropped; the caller drops a position with NaN.
    /// </summary>
    /// <param name="node">The container.</param>
    /// <param name="offset">The position, in logical pixels.</param>
    /// <returns>Whether the position changed.</returns>
    internal bool ScrollTo(NodeHandle node, Vector2 offset)
    {
        if (!StepOf(node, ScrollStep.ToStart, out _))
        {
            return false;
        }

        (bool horizontal, bool vertical) = _tree.ScrollAxesOf(node);
        Vector2 current = _tree.ScrollOffsetOf(node);
        Vector2 delta = new(horizontal ? offset.X - current.X : 0, vertical ? offset.Y - current.Y : 0);
        StopFling(node);
        return delta != default && ScrollBy(node, delta, ScrollSource.App);
    }

    // Moves a container's position by delta, kept in the range the last layout gave; a container without a state gets one the
    // first time it scrolls, and the state tells what moved it. Returns whether the position changed. The state is looked up once:
    // looking it up for the position, the range, and the write each made a wheel 0.02 µs longer than main's (PR for Issue #359).
    private bool ScrollBy(NodeHandle node, Vector2 delta, ScrollSource source) => MoveBy(node, delta, source) != Vector2.Zero;

    // Moves a container's position as ScrollBy does, and returns how far it moved on each axis.
    private Vector2 MoveBy(NodeHandle node, Vector2 delta, ScrollSource source)
    {
        // A handler of the event that moves it may have removed the container.
        if (!_tree.Nodes.IsAlive(node))
        {
            return Vector2.Zero;
        }

        ScrollState? state = _tree.ScrollStateOf(node);
        Vector2 current = state?.OffsetValue ?? Vector2.Zero;
        Vector2 max = state?.MaxOffsetValue ?? _tree.ScrollRangeOf(node);
        Vector2 next = Vector2.Clamp(current + delta, Vector2.Zero, max);
        if (next == current)
        {
            return Vector2.Zero;
        }

        // A pending reveal inside the container yields to the scroll that moves it (design §7, "Bring into view").
        _window.Focus.YieldReveal(node);
        return (state ?? _tree.ScrollStateFor(node)).SetOffset(next, source) ? next - current : Vector2.Zero;
    }

    // The node the last display list puts at the position, or its nearest ancestor that is not disabled: a disabled node still takes
    // the pointer from the nodes behind it, and its enabled ancestor gets the route, the hover, the press, and the cursor (design §7,
    // "Disabled", as Avalonia's hit test skips disabled elements). None when that node was removed since.
    private NodeHandle HitAt(in PointerInput input)
    {
        NodeHandle hit = _window.Popups.Count > 0 ? HitPopups(input) : default;
        if (hit.IsNone)
        {
            hit = _frames.List.HitTest(input.X, input.Y);
        }

        if (!_tree.Nodes.IsAlive(hit))
        {
            return default;
        }

        return (_tree.Nodes.GetRef(hit).Pseudo & PseudoState.Disabled) == 0 ? hit : EnabledAncestor(hit);
    }

    // The node a press's focus starts from in a tree with a node that takes the focus while disabled: the node hit, disabled or
    // not, when it is in the target's subtree; the target otherwise (design §13.1, "Focusable while disabled").
    [MethodImpl(MethodImplOptions.NoInlining)]
    private NodeHandle PressStart(in PointerInput input, NodeHandle target)
    {
        NodeHandle hit = _window.Popups.Count > 0 ? HitPopups(input) : default;
        if (hit.IsNone)
        {
            hit = _frames.List.HitTest(input.X, input.Y);
        }

        return _tree.Nodes.IsAlive(hit) && IsSelfOrDescendant(hit, target) ? hit : target;
    }

    /// <summary>
    /// Returns the front node that takes the pointer at a point, as the last frame drew the window and its popups, disabled or not:
    /// what a press there reaches, for the developer tools (design §12.6, <c>click</c>).
    /// </summary>
    /// <param name="x">The x, in the window's physical pixels.</param>
    /// <param name="y">The y.</param>
    /// <returns>The node; none where none takes the pointer.</returns>
    internal NodeHandle FrontNodeAt(int x, int y)
    {
        NodeHandle hit = default;
        if (_window.Popups.Count > 0)
        {
            _ = FrontPopupAt(x, y, out hit);
        }

        if (hit.IsNone)
        {
            hit = _frames.List.HitTest(x, y);
        }

        return _tree.Nodes.IsAlive(hit) ? hit : default;
    }

    // The front node of the popups' lists at the position (design §7.3, "Hit testing"); none when no popup's region holds it.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private NodeHandle HitPopups(in PointerInput input)
    {
        // A window control's input passes a modal popup's backdrop to the window's title bar (design §6.0.2, decided in PR #1012's
        // question 25 and PR #1066's review, finding O3).
        return FrontPopupAt(input.X, input.Y, out NodeHandle hit) is { } popup && _nonClient && PassesModalBackdrop(popup, hit, input.X, input.Y)
            ? default
            : hit;
    }

    // The popup whose list holds the point, the front popup first, and the front node of its list there; null and none when no
    // popup's region holds it. A popup that leaves takes no pointer, and one not yet drawn has no list: a modal one's root is hit
    // everywhere then, and another one nowhere. The pointer's hit test and
    // the OS's (HitTestWindowControl) share it, so that both find the same popup.
    private PopupHandle? FrontPopupAt(int x, int y, out NodeHandle hit)
    {
        IReadOnlyList<PopupHandle> open = _window.Popups.Opened;
        for (int i = open.Count - 1; i >= 0; i--)
        {
            PopupHandle popup = open[i];
            if (popup.Closing)
            {
                continue;
            }

            if (popup.List.Build == 0)
            {
                // A modal popup takes the pointer from the moment it opens (design §7.3, "Closing"): with no list yet to say where
                // its content is, its root takes every point.
                if (popup.Options.IsModal)
                {
                    hit = popup.Root;
                    return popup;
                }

                continue;
            }

            hit = popup.List.HitTest(x, y);
            if (!hit.IsNone)
            {
                return popup;
            }
        }

        hit = default;
        return null;
    }

    // The nearest ancestor of a disabled node that is not disabled, apart from HitAt, which every move calls.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private NodeHandle EnabledAncestor(NodeHandle node)
    {
        while (!node.IsNone && (_tree.Nodes.GetRef(node).Pseudo & PseudoState.Disabled) != 0)
        {
            node = _tree.Nodes.GetRef(node).Parent;
        }

        return node;
    }

    // Whether a node is alive and not disabled: a disabled node's handlers and its descendants' are not called (design §7).
    // The input part of a node that is alive and not disabled, with one read of the node; null otherwise, and for a node with none.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private NodeInput? EnabledInput(NodeHandle node)
    {
        if (!_tree.Nodes.IsAlive(node))
        {
            return null;
        }

        ref UiNode n = ref _tree.Nodes.GetRef(node);
        return (n.Pseudo & PseudoState.Disabled) == 0 ? n.Input : null;
    }

    // Whether node is ancestor itself or one of its descendants.
    private bool IsSelfOrDescendant(NodeHandle node, NodeHandle ancestor)
    {
        for (; !node.IsNone; node = _tree.Nodes.GetRef(node).Parent)
        {
            if (node == ancestor)
            {
                return true;
            }
        }

        return false;
    }

    // The input state of one pointer (design §7, "Touch and pen"): its capture, the node its press started at, its node hit, its
    // last input, its hover, and its pressed chain.
    private sealed class PointerState
    {
        public bool Live;
        public PointerType Type;
        public bool Inside;
        public NodeHandle Capture;

        // Whether the window holds the OS capture for this pointer (the mouse's press took it): it is released when every button is
        // up, whether or not a node still holds the capture, and never twice.
        public bool OsCaptured;
        public NodeHandle ClickOrigin;
        public NodeHandle Hit;
        public PointerInput Last;
        public NodeHandle[] Hovered = new NodeHandle[16];
        public int HoveredCount;
        public NodeHandle[] Pressed = new NodeHandle[16];
        public int PressedCount;
        public bool HoverPending;
        public bool Pressing;
        public bool PastSlop;

        // Whether the press lost its capture, until the next one: its release makes no move (Issue #2279).
        public bool Canceled;
        public Vector2 DownAt;

        // A touch's or a pen's positions since its press, for the velocity of a drag; made at its first press (row I1b).
        public VelocityTracker? Tracker;

        // The drag of a scroll container the pointer takes part in, or none (row I1b).
        public ScrollDrag? Drag;

        // A touchpad's pan since its start, in logical pixels (row I1c).
        public Vector2 PanTotal;

        // Whether the touch is one of those a pinch is counted from (row I2).
        public bool InPinch;

        // Whether a touchpad's pinch was left to the pan a scroll container took first, and where its last update was, in physical
        // pixels (row I2).
        public bool PinchScrolls;
        public Vector2 PinchAt;

        // The link the pointer is over (its leaf, and its index in the leaf's ranges or -1) and that link's leave; and the link the
        // left button was pressed over (row T12).
        public NodeHandle LinkLeaf;
        public int Link = -1;
        public PointerHandler? LinkLeave;
        public NodeHandle PressedLinkLeaf;
        public int PressedLink = -1;

        // The native view the pointer is over or pressed, with its node, what takes a point of the window into its box, and the buttons
        // whose downs it was told of (row NV1).
        public INativeView? View;
        public NodeHandle ViewNode;
        public Matrix3x2 ViewToBox;
        public PointerButtons ViewButtons;

        // Whether the pointer has a hover: the mouse and pens do; a touch and a touchpad's pan do not (design §7, "Touch and pen").
        public bool Hovers => Type is PointerType.Mouse or PointerType.Pen;
    }
}
