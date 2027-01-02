using System.Numerics;
using static XylemUI.Elements;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.Primitives;

/// <content>
/// The scroll bar (design §13.1, "The scroll group").
/// </content>
public static partial class Primitive
{
    private static readonly ScrollBarOptions DefaultScrollBarOptions = new();

    /// <summary>
    /// Makes a scroll bar (design §13.1, "The scroll group") over what <paramref name="scrollable"/> scrolls: a track, a thumb that
    /// the bar draws at the share of the content the viewport shows and moves to the position with a transform, so that neither a
    /// scroll nor a change of the range runs a layout, and the arrows the options make. The thumb is laid out at its smallest length,
    /// which its children are placed in. Dragging the thumb keeps the point pressed in it and moves the position to the
    /// pointer's share of the track times the largest position of that moment. A press on the track moves the position a page, 0.8
    /// times the viewport, toward the pointer, and an arrow moves it 50 logical pixels; both repeat while held, first after the OS's
    /// key repeat delay and then every 50 ms, and the track stops when the thumb reaches the pointer. A press takes the pointer, keeps
    /// the focus where it was, and goes no further; the bar takes no focus and Tab passes over it. Assistive technology sees a scroll
    /// bar with its orientation, named "Vertical" or "Horizontal" in the window's locale, whose value, the position, it can read and
    /// not write. It is not shown, and not in the accessibility tree, while its axis cannot scroll or its visibility is
    /// <see cref="ScrollBarVisibility.Never"/>. A bar that hides shows thin when the position moves, expands when the pointer has
    /// been over it for 0.4 seconds, goes back to thin 0.5 seconds after the pointer leaves it, and hides after 2 seconds with
    /// neither, never while the pointer is over it or holds it (<see cref="ScrollBarState"/>). It has no look:
    /// <see cref="ScrollBarOptions.Track"/>, <see cref="ScrollBarOptions.Thumb"/>, and <see cref="ScrollBarOptions.Arrow"/> make it.
    /// <see cref="ScrollBars"/> puts the bars a scroll container needs over it.
    /// </summary>
    /// <param name="scrollable">What the bar reads and moves.</param>
    /// <param name="orientation">Which way the bar runs: <see cref="SemanticsOrientation.Vertical"/> for the position's y,
    /// <see cref="SemanticsOrientation.Horizontal"/> for its x.</param>
    /// <param name="options">When the bar shows, its sizes, and its look; the defaults when <see langword="null"/>.</param>
    /// <returns>The scroll bar, <see cref="ScrollBarOptions.Thickness"/> across its axis.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="orientation"/> is neither vertical nor horizontal.</exception>
    /// <exception cref="ArgumentException">An element the options made is no node, is of another tree, or has a parent.</exception>
    /// <exception cref="InvalidOperationException">No window's root function is running, or there is no current scope.</exception>
    public static Element ScrollBar(IScrollable scrollable, SemanticsOrientation orientation, ScrollBarOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(scrollable);
        if (orientation is not (SemanticsOrientation.Vertical or SemanticsOrientation.Horizontal))
        {
            throw new ArgumentOutOfRangeException(nameof(orientation), orientation, "The orientation of a scroll bar is vertical or horizontal.");
        }

        RequireScope(nameof(ScrollBar));
        return new ScrollBarDriver(scrollable, orientation == SemanticsOrientation.Vertical, options ?? DefaultScrollBarOptions).Element;
    }

    /// <summary>
    /// Puts scroll bars over a scroll container (design §13.1, "The scroll group"): a vertical bar at its right, or at its left where
    /// the locale's text runs right to left (<see cref="Localization.DirectionOf"/>), when its height's overflow is
    /// <see cref="Overflow.Scroll"/>, and a horizontal bar at its bottom when its width's is, each a
    /// <see cref="ScrollBar"/> of the container's scroll state (one is attached when it has none). The bars stay in place while the
    /// content scrolls, are hit over it, and a wheel over them scrolls the container. A bar that does not hide (<see
    /// cref="ScrollBarVisibility.Always"/>, or <see cref="ScrollBarVisibility.System"/> while the OS shows scroll bars) keeps its room
    /// in the container on each of those axes, whether or not the content overflows, at the side the bar is on: the bars own the
    /// container's <c>ScrollbarWidth</c> and the side of its room from then on, and write them whenever the visibility, the OS
    /// setting, or the locale changes. A
    /// bar that hides lies over the content, and
    /// shows thin also while a mouse or a pen moves over the container. Where both bars show, the vertical one ends above the
    /// horizontal one. Call it once, after the container's overflow is set.
    /// </summary>
    /// <param name="container">The scroll container.</param>
    /// <param name="options">The options of both bars; the defaults when <see langword="null"/>.</param>
    /// <returns>The same container, for the next call of the chain.</returns>
    /// <exception cref="ArgumentException">Neither of the container's overflows is <see cref="Overflow.Scroll"/>, or an element the
    /// options made is no node, is of another tree, or has a parent.</exception>
    /// <exception cref="InvalidOperationException">The container is no node, no window's root function is running, or there is no
    /// current scope.</exception>
    public static Element ScrollBars(this Element container, ScrollBarOptions? options = null)
    {
        UiTree tree = container.TreeOrThrow();
        RequireScope(nameof(ScrollBars));
        options ??= DefaultScrollBarOptions;
        LayoutStyle style = tree.WrittenStyleOf(container.Node);
        bool down = style.OverflowY == Overflow.Scroll;
        bool across = style.OverflowX == Overflow.Scroll;
        if (!down && !across)
        {
            throw new ArgumentException("The container scrolls on neither axis: neither of its overflows is Scroll.", nameof(container));
        }

        ScrollState state = tree.ScrollStateOf(container.Node) ?? new ScrollState();
        _ = container.ScrollState(state);
        ScrollBarDriver? vertical = down ? new ScrollBarDriver(state, vertical: true, options) : null;
        ScrollBarDriver? horizontal = across ? new ScrollBarDriver(state, vertical: false, options) : null;
        PlaceScrollBars(tree, container, options, vertical, horizontal);
        return container;
    }

    // Pins the bars in the container, keeps the corner for the other bar while it shows, keeps the room of the bars that do not hide
    // (zed's with_stable_track_along, scrollbar.rs lines 363 to 388 and 545), and shows the bars that hide when a mouse or a pen
    // moves over the container (WinUI's ScrollView.cpp lines 588 to 618).
    private static void PlaceScrollBars(
        UiTree tree,
        Element container,
        ScrollBarOptions options,
        ScrollBarDriver? vertical,
        ScrollBarDriver? horizontal
    )
    {
        foreach (ScrollBarDriver? bar in (ReadOnlySpan<ScrollBarDriver?>)[vertical, horizontal])
        {
            if (bar is not null)
            {
                bar.Pin();
                tree.AppendChild(container.Node, bar.Element.Node);
            }
        }

        if (vertical is not null && horizontal is not null)
        {
            _ = Effect.Create(() => vertical.EndAt(horizontal.Present.Get() ? options.Thickness : 0));
            _ = Effect.Create(() => horizontal.EndAt(vertical.Present.Get() ? options.Thickness : 0));
        }

        // The vertical bar's room is at the side its bar is pinned to: the left where the text runs right to left (question 18).
        NodeHandle node = container.Node;
        IReadOnlySignal<Locale>? locale = Localization.Locale.TryUse(out IReadOnlySignal<Locale>? found) ? found : null;
        IReadOnlySignal<Direction?> direction = tree.WatchDirection(node);
        _ = Effect.Create(() =>
        {
            bool atStart = vertical is not null && RunsRightToLeft(direction, locale);
            bool keeps = options.Visibility switch
            {
                ScrollBarVisibility.Always => true,
                ScrollBarVisibility.System => !tree.AutoHideScrollBars.Get(),
                _ => false,
            };
            float gutter = keeps ? options.Thickness : 0;
            if (!tree.Nodes.IsAlive(node))
            {
                return;
            }

            LayoutStyle style = tree.WrittenStyleOf(node);
            if (style.ScrollbarWidth != gutter || style.ScrollbarGutterAtStart != atStart)
            {
                tree.SetStyle(node, style with { ScrollbarWidth = gutter, ScrollbarGutterAtStart = atStart });
            }
        });

        _ = container.OnPassive(PointerEventKind.Move, EventPhase.Capture, (in PointerEvent e) =>
        {
            if (e.PointerType is PointerType.Mouse or PointerType.Pen)
            {
                vertical?.Activity();
                horizontal?.Activity();
            }
        });
    }

    // Whether a bar's container runs right to left: by the direction written on it or above it, else by the locale (design §3.5,
    // "途中の段"; row P03b9 leaves the direction alone).
    private static bool RunsRightToLeft(IReadOnlySignal<Direction?> direction, IReadOnlySignal<Locale>? locale) =>
        direction.Get() is { } given ? given == Direction.Rtl : locale is not null && Localization.DirectionOf(locale.Get()) == Direction.Rtl;

    // One scroll bar: its pieces, its state and the clock that moves it, and a press. An annotated bar is one with the parts of
    // AnnotatedScrollBar.cs besides.
    private sealed partial class ScrollBarDriver : Ticking, INodeWatcher, IAccessibilityRange
    {
        // An arrow moves as the arrow keys do, and a page is the keys' Page Down (design §7, "Scrolling with the keys").
        private const float ArrowStep = 50;
        private const float PageShare = 0.8f;

        // WinUI's times (CommonStyles/ScrollBar_themeresources.xaml lines 178, 188, and 189; the arrows' Interval, lines 681 to
        // 703).
        private static readonly TimeSpan HideDelay = TimeSpan.FromSeconds(2);
        private static readonly TimeSpan ExpandDelay = TimeSpan.FromMilliseconds(400);
        private static readonly TimeSpan ContractDelay = TimeSpan.FromMilliseconds(500);
        private static readonly TimeSpan RepeatInterval = TimeSpan.FromMilliseconds(50);
        private static readonly SendOrPostCallback Fire = static state => ((ScrollBarDriver)state!).TimerFired();

        private readonly IScrollable _scrollable;
        private readonly ScrollBarOptions _options;
        private readonly bool _vertical;
        private readonly UiTree _tree;
        private readonly NodeHandle _root;
        private readonly NodeHandle _area;
        private readonly NodeHandle _middle;
        private readonly NodeHandle _thumb;
        private readonly NodeHandle _start;
        private readonly NodeHandle _end;
        private readonly Signal<ScrollBarState> _state = Signal.Create(ScrollBarState.Hidden);
        private readonly Signal<bool> _present = Signal.Create(false);
        private readonly SynchronizationContext? _ui = SynchronizationContext.Current;
        private readonly Action<ScrollSource> _scrolled;

        // The clock of the states: what the timer waits for, and when the pointer came, left, and the bar last moved or was moved.
        private ITimer? _timer;
        private Waiting _waiting;
        private TimeSpan _dueAt;
        private TimeSpan _armedAt = TimeSpan.MaxValue;
        private bool _hides;
        private bool _over;
        private bool _held;
        private TimeSpan _enteredAt;
        private TimeSpan _leftAt;
        private TimeSpan _activeAt;

        // The pinned bar's end short of the corner, and whether the text it is made in runs right to left (Pin).
        private float _corner;
        private bool _rtl;

        // The thumb's length as a share of the track, the track's length it was drawn for, and the drawn length last written.
        private float _share = float.NaN;
        private float _track = float.NaN;
        private float _length = float.NaN;

        // A press: what it holds, its pointer, where the pointer is in the bar's box, where it holds the thumb from the thumb's start,
        // the way a press on the track moves, and the repeats on the window's frames.
        private Press _press;
        private int _pointerId;
        private WindowInput? _input;
        private Vector2 _at;
        private float _grab;
        private float _toward;
        private bool _ticking;
        private TimeSpan _due;
        private TimeSpan _last;

        public ScrollBarDriver(
            IScrollable scrollable,
            bool vertical,
            ScrollBarOptions options,
            AnnotatedScrollBarOptions? annotated = null,
            VirtualListState? list = null
        )
        {
            (_scrollable, _vertical, _options, _annotated, _list) = (scrollable, vertical, options, annotated, list);
            var look = new ScrollBarLook(vertical ? SemanticsOrientation.Vertical : SemanticsOrientation.Horizontal, _state);
            Element track = options.Track?.Invoke(look) ?? Box();
            Element thumb = options.Thumb?.Invoke(look) ?? Box();
            Element area = annotated is null ? Column(track, thumb) : AnnotatedArea(track, thumb, look);
            Element middle = annotated is null ? area : AnnotatedMiddle(area);
            Element root;
            if (options.Arrow is { } arrow)
            {
                Element start = arrow(ScrollBarArrow.Start, look);
                Element end = arrow(ScrollBarArrow.End, look);
                if (annotated is not null)
                {
                    // Each arrow in a cell as thick as the bar, at the bar's side (Annotate).
                    (start, end) = (Box(start), Box(end));
                }

                root = vertical ? Column(start, middle, end) : Row(start, middle, end);
                (_start, _end) = (start.Node, end.Node);
            }
            else
            {
                root = vertical ? Column(middle) : Row(middle);
            }

            (_tree, _root, _area, _middle, _thumb) = (root.Tree!, root.Node, area.Node, middle.Node, thumb.Node);
            Build(track.Node);
            _scrolled = Scrolled;
            scrollable.Scrolled += _scrolled;
            Scope.OnCleanup(() =>
            {
                _scrollable.Scrolled -= _scrolled;
                (_press, _ticking, _waiting) = (Press.None, false, Waiting.None);
                LeaveClock();
                _timer?.Dispose();
                _timer = null;
                _armedAt = TimeSpan.MaxValue;
            });

            Element = root.KeepsFocusOnPress()
                .On(PointerEventKind.Down, EventPhase.Bubble, Down)
                .On(PointerEventKind.Move, EventPhase.Bubble, Move)
                .On(PointerEventKind.Up, EventPhase.Bubble, Up)
                .On(PointerEventKind.Cancel, EventPhase.Bubble, Cancel)
                .On(PointerEventKind.Enter, EventPhase.Bubble, Enter)
                .On(PointerEventKind.Leave, EventPhase.Bubble, Leave);
            IReadOnlySignal<PrimitiveStrings> strings = PrimitiveStrings.Use();
            _ = Effect.Create(() => SetName(strings.Get()));
            _ = Effect.Create(Show);
            _ = Effect.Create(Follow);
            if (annotated is not null)
            {
                Annotate();
            }
        }

        // What the clock of the states waits for.
        private enum Waiting : byte
        {
            None,
            Expand,
            Contract,
            Hide,
        }

        // What a press holds.
        private enum Press : byte
        {
            None,
            Thumb,
            Track,
            Start,
            End,
        }

        public Element Element { get; }

        // Whether the bar shows: its axis can scroll and its visibility is not Never; the other bar of a container keeps the corner
        // for it.
        public Signal<bool> Present => _present;

        /// <inheritdoc/>
        public SemanticsRange? Range
        {
            get
            {
                float max = Along(_scrollable.MaxOffset.Get());
                float offset = Math.Clamp(Along(_scrollable.Offset.Get()), 0, max);
                return new SemanticsRange(0, max, offset, ArrowStep, PageShare * Along(_scrollable.Viewport.Get()));
            }
        }

        /// <inheritdoc/>
        public string? ValueText => null;

        /// <inheritdoc/>
        public string? Name => null;

        private TimeSpan Now => _tree.WindowOfPart(_root).Time.GetElapsedTime(0);

        // Pins the bar along the container's edge: a vertical bar at the right, or at the left where the text the bar is made in
        // runs right to left (Flutter's _resolvedOrientation, widgets/scrollbar.dart lines 492 to 498; design §13.1, "The parts
        // that take scroll bars", question 17), and a horizontal one at the bottom. The side follows the locale, or the direction written
        // on the container or above it, when it changes.
        public void Pin()
        {
            _ = Element.Pinned();
            IReadOnlySignal<Locale>? locale = Localization.Locale.TryUse(out IReadOnlySignal<Locale>? found) ? found : null;
            IReadOnlySignal<Direction?> direction = _tree.WatchDirection(_root);
            _ = Effect.Create(() =>
            {
                _rtl = RunsRightToLeft(direction, locale);
                WriteInset();
            });
        }

        // The distances of the pinned bar's sides from the container's inner border edge, its end short of the corner by a length.
        // Right to left, the corner of the two bars is at the bottom left, so a horizontal bar starts short of it there.
        private EdgeInsets<LengthPercentageAuto> Inset(float corner)
        {
            LengthPercentageAuto zero = LengthPercentageAuto.Px(0);
            LengthPercentageAuto auto = LengthPercentageAuto.Auto;
            LengthPercentageAuto end = LengthPercentageAuto.Px(corner);
            return (_vertical, _rtl) switch
            {
                (true, false) => new(auto, zero, zero, end),
                (true, true) => new(zero, zero, auto, end),
                (false, false) => new(zero, auto, end, zero),
                (false, true) => new(end, auto, zero, zero),
            };
        }

        // Ends the pinned bar short of the corner by a length: the other bar's thickness while that one shows.
        public void EndAt(float end)
        {
            _corner = end;
            WriteInset();
        }

        private void WriteInset()
        {
            if (!_tree.Nodes.IsAlive(_root))
            {
                return;
            }

            LayoutStyle style = _tree.WrittenStyleOf(_root);
            EdgeInsets<LengthPercentageAuto> inset = Inset(_corner);
            if (style.Inset != inset)
            {
                _tree.SetStyle(_root, style with { Inset = inset });
            }
        }

        // The position moved, or a mouse or a pen moved over the container: a bar that hides shows thin, and hides 2 seconds later.
        public void Activity()
        {
            if (!_hides)
            {
                return;
            }

            _activeAt = Now;
            if (_state.Peek() == ScrollBarState.Hidden)
            {
                SetState(ScrollBarState.Thin);
            }

            Schedule();
        }

        /// <inheritdoc/>
        public void AfterLayout()
        {
            // The track's length changed: the thumb's drawn length follows it before the thumb is placed by it.
            float track = TrackLength();
            if (track != _track)
            {
                _track = track;
                SizeThumb();
            }

            Place();
            if (_annotated is not null)
            {
                AnnotatedAfterLayout();
            }
        }

        /// <inheritdoc/>
        public void DisabledChanged()
        {
            // A press ends when the bar is disabled, as at the release.
            if (_press != Press.None && Disabled())
            {
                WindowInput? input = _input;
                int pointer = _pointerId;
                EndPress();
                input?.CapturePointer(pointer, default);
            }

            // An annotated bar shows no ghost and no detail label while it is disabled (WinUI's AnnotatedScrollBar.cpp lines 151 to
            // 171).
            if (_annotated is not null)
            {
                Hover();
            }
        }

        private bool Disabled() => _tree.Nodes.IsAlive(_root) && (_tree.Nodes.GetRef(_root).Pseudo & PseudoState.Disabled) != 0;

        // A frame while a press on the track or an arrow repeats: a step when one is due. A press that no longer repeats here (the
        // pointer left the piece, or the thumb reached it) stops until the pointer comes back.
        internal override bool Tick(TimeSpan now)
        {
            if (!_tree.Nodes.IsAlive(_root) || _press is Press.None or Press.Thumb || !Repeats())
            {
                _ticking = false;
                return false;
            }

            TimeSpan early = TimeSpan.FromTicks(Math.Min((now - _last).Ticks / 2, RepeatInterval.Ticks / 4));
            _last = now;
            if (now < _due - early)
            {
                return true;
            }

            _due = now + RepeatInterval;
            Step();
            _ticking = Repeats();
            return _ticking;
        }

        // The styles of the pieces: the track over the whole area, the thumb at its start with its smallest length, the area along
        // the rest of the bar, and the bar's thickness.
        private void Build(NodeHandle track)
        {
            LengthPercentageAuto zero = LengthPercentageAuto.Px(0);
            LayoutStyle style = _tree.WrittenStyleOf(track);
            _tree.SetStyle(track, style with { Position = Position.Absolute, Inset = new(zero, zero, zero, zero) });
            PlaceAtStart(_thumb);
            style = _tree.WrittenStyleOf(_middle);
            _tree.SetStyle(_middle, style with { FlexGrow = 1 });

            // The bar's thickness: an annotated bar's track has it, and the labels beside take their own.
            NodeHandle across = _annotated is null ? _root : _area;
            style = _tree.WrittenStyleOf(across);
            Length thickness = Length.Px(_options.Thickness);
            style = _vertical ? style with { Width = thickness } : style with { Height = thickness };
            _tree.SetStyle(across, _annotated is null ? style : style with { FlexShrink = 0 });
            _tree.SetNodeWatcher(_area, this);
            _tree.SetAccessibilityRange(_root, this);
        }

        // Puts the thumb, or an annotated bar's ghost, at the track's start, across the whole track, with the thumb's smallest length.
        private void PlaceAtStart(NodeHandle node)
        {
            LengthPercentageAuto zero = LengthPercentageAuto.Px(0);
            LengthPercentageAuto auto = LengthPercentageAuto.Auto;
            LayoutStyle style = _tree.WrittenStyleOf(node);
            Length min = Length.Px(_options.MinThumbLength);
            style = _vertical
                ? style with
                {
                    Position = Position.Absolute,
                    Inset = new(zero, zero, zero, auto),
                    MinHeight = min,
                }
                : style with
                {
                    Position = Position.Absolute,
                    Inset = new(zero, zero, auto, zero),
                    MinWidth = min,
                };
            _tree.SetStyle(node, style);
        }

        // The role, the orientation, and the name in the window's locale (WinUI's ScrollBarAutomationPeer_Partial.cpp lines 154 to
        // 183).
        private void SetName(PrimitiveStrings strings)
        {
            if (_tree.Nodes.IsAlive(_root))
            {
                _tree.SetPartAccessibility(
                    _root,
                    new AccessibilityInfo
                    {
                        Role = SemanticsRole.ScrollBar,
                        Name = _vertical ? strings.ScrollBarVerticalLabel : strings.ScrollBarHorizontalLabel,
                        Orientation = _vertical ? SemanticsOrientation.Vertical : SemanticsOrientation.Horizontal,
                    }
                );
            }
        }

        // Shows the bar while its axis can scroll, sizes the thumb when the range changes, and moves it when the position changes;
        // assistive technology reads the new value.
        private void Show()
        {
            float max = Along(_scrollable.MaxOffset.Get());
            float viewport = Along(_scrollable.Viewport.Get());
            _ = _scrollable.Offset.Get();
            if (!_tree.Nodes.IsAlive(_root))
            {
                return;
            }

            bool present = _options.Visibility != ScrollBarVisibility.Never && max > 0;
            _present.Set(present);
            _tree.SetVisibility(_root, present ? Visibility.Visible : Visibility.Hidden);
            float share = max + viewport > 0 ? viewport / (max + viewport) : 1;
            if (share != _share)
            {
                _share = share;
                SizeThumb();
            }

            Place();
            _tree.MarkAccessibilitySelf(_root);
        }

        // The drawn length of the thumb, and of an annotated bar's ghost: the share of the track, and at least the smallest length
        // (design §13.1, "The scroll group", row R14). It is written as the drawn size, which runs no layout; the thumb's layout
        // keeps the smallest length, and its children are laid out in that. Called only when the share or the track's length
        // changes: a frame that only moves the thumb computes nothing (Flutter computes it at each paint, _setThumbExtent in
        // widgets/scrollbar.dart lines 430 to 468).
        private void SizeThumb()
        {
            float length = Math.Max(_options.MinThumbLength, _share * TrackLength());
            if (float.IsNaN(length) || length == _length || !_tree.Nodes.IsAlive(_thumb))
            {
                return;
            }

            _length = length;
            (float width, float height) = _vertical ? (float.NaN, length) : (length, float.NaN);
            _tree.SetDrawnSize(_thumb, width, height);
            if (!_ghost.IsNone && _tree.Nodes.IsAlive(_ghost))
            {
                _tree.SetDrawnSize(_ghost, width, height);
            }
        }

        // The track's length: the area's, which the thumb lies over.
        private float TrackLength()
        {
            Rect area = _tree.Nodes.GetRef(_area).Layout.Rect;
            return _vertical ? area.Height : area.Width;
        }

        // Follows the visibility: a bar that hides starts hidden, or thin under the pointer; one that never shows is hidden; one that
        // always shows is expanded.
        private void Follow()
        {
            _hides = _options.Visibility switch
            {
                ScrollBarVisibility.AutoHide => true,
                ScrollBarVisibility.System => _tree.AutoHideScrollBars.Get(),
                _ => false,
            };
            ScrollBarState state =
                _options.Visibility == ScrollBarVisibility.Never ? ScrollBarState.Hidden
                : !_hides ? ScrollBarState.Expanded
                : _over || _held ? ScrollBarState.Thin
                : ScrollBarState.Hidden;
            SetState(state);
            Schedule();
        }

        // Moves the thumb to the position, with a transform: no layout.
        private void Place()
        {
            if (_tree.Nodes.IsAlive(_thumb))
            {
                float start = ThumbStart();
                _tree.SetTransform(_thumb, _vertical ? Matrix3x2.CreateTranslation(0, start) : Matrix3x2.CreateTranslation(start, 0));
            }
        }

        private float Along(Vector2 value) => _vertical ? value.Y : value.X;

        private float Along(Size value) => _vertical ? value.Height : value.Width;

        // The thumb's start in the area, from the position's share of the largest position.
        private float ThumbStart()
        {
            float max = Along(_scrollable.MaxOffset.Get());
            return max > 0 ? Math.Clamp(Along(_scrollable.Offset.Get()) / max, 0, 1) * Room() : 0;
        }

        // The thumb's length as it is drawn and hit.
        private float ThumbLength()
        {
            Rect thumb = _tree.DrawnRectOf(_thumb);
            return _vertical ? thumb.Height : thumb.Width;
        }

        // How far the thumb moves: the area's length less the thumb's.
        private float Room() => Math.Max(0, TrackLength() - ThumbLength());

        // The pointer's place along the axis in the area, from its place in the bar's box.
        private float AlongArea(Vector2 at)
        {
            Rect area = BoxInBar(_area);
            return _vertical ? at.Y - area.Y : at.X - area.X;
        }

        // A piece's box in the bar's box: an annotated bar's track and arrows are inside boxes of their own.
        private Rect BoxInBar(NodeHandle piece)
        {
            Rect box = _tree.Nodes.GetRef(piece).Layout.Rect;
            for (NodeHandle at = _tree.Nodes.GetRef(piece).Parent; !at.IsNone && at != _root; at = _tree.Nodes.GetRef(at).Parent)
            {
                Rect parent = _tree.Nodes.GetRef(at).Layout.Rect;
                box = box with { X = box.X + parent.X, Y = box.Y + parent.Y };
            }

            return box;
        }

        private bool Contains(NodeHandle piece, Vector2 at)
        {
            if (piece.IsNone)
            {
                return false;
            }

            Rect box = BoxInBar(piece);
            return at.X >= box.X && at.Y >= box.Y && at.X < box.X + box.Width && at.Y < box.Y + box.Height;
        }

        // A press: an arrow and the track move at once and repeat while held; the thumb drags from where it is held. On an annotated
        // bar, a press beside the arrows does nothing, and one on the track or the labels jumps there and drags.
        private void Down(in PointerEvent e)
        {
            if (e.Button != PointerButton.Left || _press != Press.None)
            {
                return;
            }

            Vector2 at = e.LocalPosition;
            if (_annotated is not null && !Contains(_start, at) && !Contains(_end, at) && !Contains(_middle, at))
            {
                return;
            }

            // A new press may put the ghost back after a refused one (Refused).
            _refused = false;

            // The capture first: it sends the node the press captured before a cancel, which ends no press yet.
            e.Capture(Element);
            e.StopPropagation();
            (_pointerId, _input, _at) = (e.PointerId, e.Input, at);

            // The piece is found from the boxes, not from the node hit: a piece the theme made with no hit region of its own is hit
            // as the bar.
            float along = AlongArea(_at);
            float start = ThumbStart();
            if (Contains(_start, _at))
            {
                _press = Press.Start;
            }
            else if (Contains(_end, _at))
            {
                _press = Press.End;
            }
            else if (_annotated is not null)
            {
                (_press, _grab) = (Press.Thumb, 0);
            }
            else if (along >= start && along < start + ThumbLength())
            {
                _press = Press.Thumb;
                _grab = along - start;
            }
            else
            {
                _press = Press.Track;
                _toward = along < start ? -1 : 1;
            }

            Hold(held: true);
            if (_annotated is not null)
            {
                Hover(in e);
                if (_press == Press.Thumb)
                {
                    Drag(AnnotatedScrollBarScrollKind.Press);
                    return;
                }
            }

            if (_press != Press.Thumb)
            {
                if (Repeats())
                {
                    Step();
                }

                Start(_tree.KeyboardRepeat.Delay);
            }
        }

        private void Move(in PointerEvent e)
        {
            if (_annotated is not null && (_press == Press.None || e.PointerId == _pointerId))
            {
                Hover(in e);
            }

            if (_press == Press.None || e.PointerId != _pointerId)
            {
                return;
            }

            e.StopPropagation();
            _at = e.LocalPosition;
            if (_press == Press.Thumb)
            {
                Drag(AnnotatedScrollBarScrollKind.Drag);
                return;
            }

            // The pointer comes back to the piece, or past the thumb: the repeats start again after the delay, as at a press.
            bool repeats = Repeats();
            if (repeats && !_ticking)
            {
                Start(_tree.KeyboardRepeat.Delay);
            }
            else if (!repeats && _ticking)
            {
                _ticking = false;
                LeaveClock();
            }
        }

        private void Up(in PointerEvent e)
        {
            if (_press != Press.None && e.PointerId == _pointerId && e.Button == PointerButton.Left)
            {
                e.StopPropagation();
                EndPress();
                if (_annotated is not null)
                {
                    Released(in e);
                }
            }
        }

        // A lost capture (the window went inactive) ends the press as a release does.
        private void Cancel(in PointerEvent e)
        {
            if (_press != Press.None && e.PointerId == _pointerId)
            {
                EndPress();
                if (_annotated is not null)
                {
                    Released(in e);
                }
            }
        }

        private void EndPress()
        {
            // A snapping container's thumb goes to the nearer border when it is let go (design §3.4.1, "スナップ").
            if (_press == Press.Thumb && _scrollable is ScrollState state && state.TrySnapNearest(_vertical, out Vector2 nearest))
            {
                Write(Along(nearest), AnnotatedScrollBarScrollKind.Drag);
            }

            (_press, _input) = (Press.None, null);
            if (_ticking)
            {
                _ticking = false;
                LeaveClock();
            }

            Hold(held: false);
        }

        // Whether a held arrow or track repeats now: the pointer is on the arrow, or on the track past the thumb's end in the way
        // the press moves.
        private bool Repeats()
        {
            switch (_press)
            {
                case Press.Start:
                    return Contains(_start, _at);
                case Press.End:
                    return Contains(_end, _at);
                case Press.Track:
                    if (!Contains(_area, _at))
                    {
                        return false;
                    }

                    float along = AlongArea(_at);
                    float start = ThumbStart();
                    return _toward < 0 ? along < start : along >= start + ThumbLength();
                default:
                    return false;
            }
        }

        // One step of a held arrow or track: 50 logical pixels, or an annotated bar's small change, or a page.
        private void Step()
        {
            float arrow = _annotated is null ? ArrowStep : SmallChange();
            float step = _press switch
            {
                Press.Start => -arrow,
                Press.End => arrow,
                _ => _toward * PageShare * Along(_scrollable.Viewport.Get()),
            };

            // A snapping container goes to its next border instead (design §3.4.1, "スナップ").
            float along =
                _scrollable is ScrollState state && state.TrySnapStep(_vertical ? new Vector2(0, step) : new Vector2(step, 0), out Vector2 border)
                    ? Along(border)
                    : Along(_scrollable.Offset.Get()) + step;
            Write(along, _press == Press.Start ? AnnotatedScrollBarScrollKind.ArrowStart : AnnotatedScrollBarScrollKind.ArrowEnd);
        }

        // The thumb dragged: the start of the thumb under the point held, as a share of the room it moves in, times the largest
        // position now, so that a range that changes during the drag (a virtualized list's estimate) keeps the thumb under the
        // pointer (zed's compute_click_offset, scrollbar.rs lines 1121 to 1152). An annotated bar holds the thumb at its start.
        private void Drag(AnnotatedScrollBarScrollKind kind)
        {
            float room = Room();
            float share = room > 0 ? Math.Clamp((AlongArea(_at) - _grab) / room, 0, 1) : 0;
            Write(share * Along(_scrollable.MaxOffset.Get()), kind);
        }

        // Writes a position the bar moves to; an annotated bar asks its options first, with the position kept in the range.
        private void Write(float along, AnnotatedScrollBarScrollKind kind)
        {
            if (_annotated?.Scrolling is { } ask)
            {
                along = Math.Clamp(along, 0, Math.Max(0, Along(_scrollable.MaxOffset.Get())));
                if (!ask(along, kind))
                {
                    Refused();
                    return;
                }
            }

            Vector2 offset = _scrollable.Offset.Get();
            _scrollable.ScrollTo(_vertical ? new Vector2(offset.X, along) : new Vector2(along, offset.Y), ScrollSource.ScrollBar);
        }

        // The repeats from now: the first is due after the delay.
        private void Start(TimeSpan delay)
        {
            _last = Now;
            _due = _last + delay;
            _ticking = true;
            _tree.WindowOfPart(_root).Animations.Add(this);
        }

        private void Scrolled(ScrollSource source) => Activity();

        private void Enter(in PointerEvent e)
        {
            _over = true;
            _enteredAt = Now;
            Schedule();
            if (_annotated is not null)
            {
                Hover(in e);
            }
        }

        private void Leave(in PointerEvent e)
        {
            _over = false;
            _leftAt = _activeAt = Now;
            Schedule();
            if (_annotated is not null)
            {
                Left();
            }
        }

        private void Hold(bool held)
        {
            _held = held;
            if (!held)
            {
                _leftAt = _activeAt = Now;
            }

            Schedule();
        }

        // An annotated bar is expanded whenever it shows (design §13.1, "The shape of the annotated scroll bar", item 2): where a
        // bar would be thin, it is expanded, and its marks, labels, ghost, and detail label hide with it.
        private void SetState(ScrollBarState state)
        {
            if (_annotated is not null && state == ScrollBarState.Thin)
            {
                state = ScrollBarState.Expanded;
            }

            if (_state.Peek() != state)
            {
                _state.Set(state);
                if (_annotated is not null)
                {
                    ShowAnnotations(state != ScrollBarState.Hidden);
                }
            }

            // A hidden bar takes no pointer: a press on the content under it reaches the content.
            if (_tree.Nodes.IsAlive(_root))
            {
                _tree.SetHitTestVisible(_root, state != ScrollBarState.Hidden);
            }
        }

        // What the clock waits for next: under the pointer, to expand; held, nothing; expanded, to go back to thin; thin, to hide. An
        // annotated bar, expanded wherever another is thin, only hides.
        private void Schedule()
        {
            ScrollBarState state = _state.Peek();
            TimeSpan now = Now;
            if (!_hides || state == ScrollBarState.Hidden || (_over && state == ScrollBarState.Expanded) || (!_over && _held))
            {
                Wait(Waiting.None, TimeSpan.Zero);
            }
            else if (_over)
            {
                Wait(Waiting.Expand, _enteredAt + ExpandDelay - now);
            }
            else if (state == ScrollBarState.Expanded && _annotated is null)
            {
                Wait(Waiting.Contract, _leftAt + ContractDelay - now);
            }
            else
            {
                Wait(Waiting.Hide, _activeAt + HideDelay - now);
            }
        }

        // Waits on the timer; a time already past acts at once. A timer already set to fire no later is kept, and when it fires it
        // waits again for the rest: each move of a mouse over the container moves the time to hide later, and does not reset the
        // timer.
        private void Wait(Waiting waiting, TimeSpan delay)
        {
            _waiting = waiting;
            if (waiting == Waiting.None)
            {
                if (_armedAt != TimeSpan.MaxValue)
                {
                    _ = _timer?.Change(Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
                    _armedAt = TimeSpan.MaxValue;
                }

                return;
            }

            TimeSpan now = Now;
            _dueAt = now + delay;
            if (delay <= TimeSpan.Zero)
            {
                Elapsed();
                return;
            }

            if (_ui is null)
            {
                _waiting = Waiting.None;
                return;
            }

            if (_armedAt <= _dueAt)
            {
                return;
            }

            _armedAt = _dueAt;
            if (_timer is null)
            {
                _timer = _tree
                    .WindowOfPart(_root)
                    .Time.CreateTimer(static state => ((ScrollBarDriver)state!).TimerFired(), this, delay, Timeout.InfiniteTimeSpan);
            }
            else
            {
                _ = _timer.Change(delay, Timeout.InfiniteTimeSpan);
            }
        }

        // The timer may fire on another thread: its work runs on the UI thread. A timer kept for a later time waits for the rest.
        private void TimerFired()
        {
            if (SynchronizationContext.Current != _ui)
            {
                _ui!.Post(Fire, this);
                return;
            }

            _armedAt = TimeSpan.MaxValue;
            if (_waiting != Waiting.None && Now < _dueAt)
            {
                Wait(_waiting, _dueAt - Now);
                return;
            }

            Elapsed();
        }

        private void Elapsed()
        {
            if (!_tree.Nodes.IsAlive(_root))
            {
                return;
            }

            // What the timer waited for still holds: each change of the pointer, the press, and the state waits again (Schedule).
            Waiting waiting = _waiting;
            _waiting = Waiting.None;
            switch (waiting)
            {
                case Waiting.Expand:
                    SetState(ScrollBarState.Expanded);
                    break;
                case Waiting.Contract:
                    SetState(ScrollBarState.Thin);
                    break;
                case Waiting.Hide:
                    SetState(ScrollBarState.Hidden);
                    break;
            }

            Schedule();
        }
    }
}
