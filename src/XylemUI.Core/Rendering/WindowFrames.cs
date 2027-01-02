using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using XylemUI.Text;
using XylemUI.Text.LineBreak;

namespace XylemUI;

/// <summary>
/// Runs the frames of one window (design §5.0, "The draw stage and the frame drive"): lays its tree out, draws the tree into a
/// display list, and draws and presents the list. A frame with neither a layout request nor a paint update draws and presents
/// nothing.
/// </summary>
/// <remarks>
/// It belongs to the UI thread, as the tree does. The tree asks for a frame (<see cref="UiWindow.FrameNeeded"/>) when work is first
/// queued after a frame started, so work queued while a frame is drawn asks for the next one. Effects need no step of their own:
/// they have run when the batch that set their signals closed (design §2.2).
/// </remarks>
internal sealed partial class WindowFrames
{
    // How far a clip reaches past the box on an axis that does not clip (overflow-x: clip with overflow-y: visible), in logical
    // pixels: farther than a window shows.
    private const float UnclippedReach = 1_000_000;

    // The rounds of the materialization stage a frame runs after its first layout pass at most: each makes at least twice as many
    // more rows as the one before, so 32 rounds reach more items than a list can hold.
    private const int MaxMaterializationRounds = 32;

    // The layout passes a frame runs at most, the first one included: an effect that changes the tree from a value a layout wrote
    // is laid out again in the same frame, and the requests left after the last are the next frame's (design §3.4.1, "layout が出す値を
    // Signal に書く時"; Avalonia's LayoutManager.MaxPasses, 10).
    private const int MaxLayoutPasses = 10;

    // Beside the number of scopes DrawResolved pushed: the last is a clip to a path.
    private const int CutToPath = 1 << 8;

    private readonly UiWindow _window;
    private readonly UiTree _tree;
    private readonly NodeHandle _root;
    private readonly IRenderTarget _target;
    private readonly GlyphAtlas _atlas;
    private readonly IFrameScheduler _scheduler;
    private readonly Action _runFrame;

    // The present of a frame drawn, made once (RequestPresent).
    private readonly Action _presentDrawn;

    // The frames that run now, of every window of the UI thread.
    private static int _running;
    private readonly TimeProvider _time;
    private static readonly Color RootText = Color.FromRgb(0x000000);

    /// <summary>
    /// The states whose looks lie over a node's values, the later the stronger (design §2.13), each just over the look of the same state of
    /// its group's mark: checked first, under the hovered and the pressed looks, so that a checked button still shows them (design §13.1);
    /// selected over checked and under hovered, so that a selected row still shows the pointer over it; open and drag over after pressed
    /// and under the focus states, so that a focus ring still shows over them; the focus states; and disabled last, so that its look wins:
    /// a disabled node is never pressed, and it is focused only when it takes the focus while disabled (design §13.1), when its look lies
    /// over the focus looks too. The inner ring takes the strongest that sets one, in this order.
    /// The tree reads them in this order too, for the visibility the looks set (design §2.13, "状態の間だけ見せる").
    /// </summary>
    internal static readonly PseudoState[] LookOrder =
    [
        PseudoState.Checked,
        PseudoState.Selected,
        PseudoState.Hovered,
        PseudoState.Pressed,
        PseudoState.Open,
        PseudoState.DragOver,
        PseudoState.FocusWithin,
        PseudoState.Focused,
        PseudoState.FocusVisible,
        PseudoState.Disabled,
    ];

    private readonly DisplayList _list = new();

    // The text scales of the transforms between builds, and the timer of the frame that draws a scale that stopped moving at its
    // size (design §5.0.3, "拡大が動く文字", row R13): set for the earliest time one stops, and its UI thread.
    private readonly ScaleMotion _motion = new();
    private ITimer? _settleTimer;
    private TimeSpan _settleDue = TimeSpan.MaxValue;
    private SynchronizationContext? _settleUi;

    // The list being built: the window's, or a popup's; and how many nodes that take no pointer the node being drawn is in.
    private DisplayList _building;
    private int _noHitDepth;

    // The nodes whose inner ring is drawn after their children, innermost last, with their boxes: kept here, not in locals of
    // DrawNode, so that its children's draws hold no more locals than before the ring (design §13.1, "focus-visible"; a held local
    // made each node's draw slower, docs/benchmarks/b1-fluent.md).
    private RingEntry[] _rings = new RingEntry[8];
    private int _ringCount;

    // The lists drawn in a frame, the window's first and the popups' back to front (design §7.3, "Display lists").
    private DisplayList[] _drawn = new DisplayList[4];
    private float _scale = 1;
    private TextRenderingParameters _textRendering;

    // How the list being built draws text: the window's way, or gray for a popup drawn over a native view (design §5.0.6).
    private TextRenderingParameters _listText;

    // The atlas's frame the window's lists were last built in, all of them, and the generation of the atlas when they were last drawn:
    // another window's glyphs may have taken the room of theirs since (design §6.0.1, "フレームの番号").
    private long _atlasFrame;
    private long _atlasGeneration;

    private bool _resizing;

    // Whether a frame is drawn and not presented yet (design §2.11, "描いて出していないフレーム"), and whether the frame's stages run now.
    private bool _unpresented;
    private bool _inStages;

    // The color the text of the popups' roots starts from: the theme's (WindowSurface.SetForeground), black until it is told.
    private Color _popupText = RootText;

    // Whether the window is neither hidden nor minimized, and whether a frame was asked for while it was (design §2.11, "Frames of
    // hidden and minimized windows").
    private bool _visible = true;
    private bool _closed;
    private bool _frameWanted;

    // Whether the target lost its GPU device and is not made again yet (design §5.0.2): the frames wait as a hidden window's do.
    private bool _targetLost;

    // What takes the picture of the next frame that draws (CaptureNextFrame); null but for the developer tools' screenshot.
    private FrameCaptured? _capture;

    // The times of the last frames; null but for the developer tools.
    private FrameLog? _log;

    /// <summary>
    /// Initializes a new instance of the <see cref="WindowFrames"/> class, and asks the scheduler for a frame whenever the tree
    /// queues work.
    /// </summary>
    /// <param name="window">The window.</param>
    /// <param name="root">The window's root, which takes the window's size.</param>
    /// <param name="target">What the frames draw on.</param>
    /// <param name="atlas">The glyph atlas the target draws glyphs from.</param>
    /// <param name="scheduler">The frame scheduler of the UI thread.</param>
    /// <param name="clearColor">The color behind the tree.</param>
    /// <param name="textRendering">How the window draws text (<see cref="TextRendering"/>); the OS's defaults when not given.</param>
    /// <param name="time">The clock a frame reads its time from (design §2.11, "The frame's time"); the system's when not given.</param>
    /// <exception cref="ArgumentException"><paramref name="textRendering"/> is bilevel with ClearType coverage.</exception>
    public WindowFrames(
        UiWindow window,
        NodeHandle root,
        IRenderTarget target,
        GlyphAtlas atlas,
        IFrameScheduler scheduler,
        Color clearColor,
        TextRenderingParameters? textRendering = null,
        TimeProvider? time = null
    )
    {
        ArgumentNullException.ThrowIfNull(window);
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(atlas);
        ArgumentNullException.ThrowIfNull(scheduler);
        _window = window;
        _tree = window.Tree;
        _root = root;
        _target = target;
        _atlas = atlas;
        _atlasFrame = atlas.Frame;
        _scheduler = scheduler;
        ClearColor = clearColor;
        _textRendering = CheckTextRendering(textRendering ?? TextRenderingParameters.Default, nameof(textRendering));
        _listText = _textRendering;
        _time = time ?? TimeProvider.System;
        _window.Time = _time;
        _runFrame = RunFrame;
        _presentDrawn = PresentDrawn;
        _building = _list;
        _window.FrameNeeded = RequestFrame;
        _window.CachedImages.TargetConnected(target.TextureDevice);
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="WindowFrames"/> class for the only window of a tree: the tests and the benchmarks
    /// make a tree and not a window.
    /// </summary>
    /// <param name="tree">The window's tree.</param>
    /// <param name="root">The window's root, which takes the window's size.</param>
    /// <param name="target">What the frames draw on.</param>
    /// <param name="atlas">The glyph atlas the target draws glyphs from.</param>
    /// <param name="scheduler">The frame scheduler of the UI thread.</param>
    /// <param name="clearColor">The color behind the tree.</param>
    /// <param name="textRendering">How the window draws text; the OS's defaults when not given.</param>
    /// <param name="time">The clock a frame reads its time from; the system's when not given.</param>
    /// <exception cref="ArgumentException"><paramref name="textRendering"/> is bilevel with ClearType coverage.</exception>
    public WindowFrames(
        UiTree tree,
        NodeHandle root,
        IRenderTarget target,
        GlyphAtlas atlas,
        IFrameScheduler scheduler,
        Color clearColor,
        TextRenderingParameters? textRendering = null,
        TimeProvider? time = null
    )
        : this(tree?.MainWindow!, root, target, atlas, scheduler, clearColor, textRendering, time) { }

    /// <summary>
    /// Gets the color behind the tree; <see cref="SetClearColor"/> replaces it.
    /// </summary>
    public Color ClearColor { get; private set; }

    /// <summary>
    /// Gets or sets how the window draws text: grayscale or ClearType, and bilevel where the OS does not smooth fonts (design
    /// §5.0.3). The window sets it again when its value changes (<c>Win32Window.TextRenderingChanged</c>, row T2), and the next
    /// frame draws the whole tree again with it.
    /// </summary>
    /// <exception cref="ArgumentException">The value is bilevel with ClearType coverage.</exception>
    public TextRenderingParameters TextRendering
    {
        get => _textRendering;
        set => SetTextRendering(value);
    }

    /// <summary>
    /// Gets the number of frames that drew and presented.
    /// </summary>
    public int PresentCount { get; private set; }

    /// <summary>
    /// Gets the window's display list of the last frame that drew, whose hit regions the input tests (design §7, "Pointer input");
    /// each popup has a list of its own (<see cref="PopupHandle.List"/>).
    /// </summary>
    internal DisplayList List => _list;

    /// <summary>
    /// Gets the glyph atlas the window draws glyphs from.
    /// </summary>
    internal GlyphAtlas Atlas => _atlas;

    /// <summary>
    /// Gets or sets a value indicating whether the OS's fonts changed since the window last drew: the fonts the change retired are
    /// closed once no window that draws has this set (<see cref="FontChanges"/>).
    /// </summary>
    internal bool FontsPending { get; set; }

    /// <summary>
    /// Gets a value indicating whether a frame of any window runs: the frames share the work arrays of the text, so another window's
    /// frame does not run inside one (design §6.0.1, "フレームの中の OpenWindow").
    /// </summary>
    internal static bool IsRunning => _running > 0;

    /// <summary>
    /// Gets or sets what runs once after the next frame of the window: a host shows a window whose first frame had to wait.
    /// </summary>
    internal Action? AfterFrame { get; set; }

    /// <summary>
    /// Gets the window.
    /// </summary>
    internal UiWindow Window => _window;

    /// <summary>
    /// Gets the window's tree.
    /// </summary>
    internal UiTree Tree => _tree;

    /// <summary>
    /// Gets a value indicating whether the window is neither hidden nor minimized (<see cref="SetVisible"/>).
    /// </summary>
    internal bool IsVisible => _visible;

    /// <summary>
    /// Gets a value indicating whether a frame was asked for and has not started: while it is <see langword="false"/>, what the
    /// window shows is what its tree says (design §12.6, the wait after an input). A window that is hidden keeps it until it shows.
    /// </summary>
    internal bool IsFrameRequested { get; private set; }

    /// <summary>
    /// Gets a value indicating whether a frame was asked for that the window will run: it is shown and its target has a device. A
    /// hidden or minimized window keeps <see cref="IsFrameRequested"/> until it shows, and runs no frame meanwhile (design §4.5,
    /// "いつ閉じるか": such a window does not keep the UI thread busy).
    /// </summary>
    internal bool RunsRequestedFrame => IsFrameRequested && _visible && !_targetLost;

    /// <summary>
    /// Gets or sets where the frames write their times (design §12.6): the developer tools set it, and <see langword="null"/>
    /// writes none.
    /// </summary>
    internal FrameLog? Log
    {
        get => _log;
        set => _log = value;
    }

    /// <summary>
    /// Gets the time between two refreshes of the window's screen (<see cref="IFrameScheduler.RefreshInterval"/>).
    /// </summary>
    internal TimeSpan? RefreshInterval => _scheduler.RefreshInterval;

    /// <summary>
    /// Gets what the frames draw on, whose GPU time the developer tools measure.
    /// </summary>
    internal IRenderTarget Target => _target;

    /// <summary>
    /// Gets the window's scale, from logical to physical pixels, that the last <see cref="Resize"/> gave.
    /// </summary>
    internal float Scale => _scale;

    /// <summary>
    /// Gets the number of times a display list was built, the window's or a popup's: a node's hit region index is valid in the list
    /// of the build it was written in (<see cref="NodeInput.HitBuild"/>, <see cref="ListOf(int)"/>).
    /// </summary>
    internal int Builds { get; private set; }

    /// <summary>
    /// Gets a value indicating whether a display list is being built: a message the OS sends while the draw stage calls out (a
    /// sent <c>WM_NCHITTEST</c>) finds the list half written (design §6.0.2, "どの表示リストか").
    /// </summary>
    internal bool IsBuilding { get; private set; }

    /// <summary>
    /// Gets the number of times the window's own display list was built: a frame where only a popup changed does not build it
    /// (design §7.3, "Display lists").
    /// </summary>
    internal int MainBuilds { get; private set; }

    /// <summary>
    /// Gets the number of layout passes the last frame ran: 0 when it had no layout request, more than 1 when an effect changed the
    /// tree from a value the layout wrote (<see cref="MaxLayoutPasses"/> at most).
    /// </summary>
    internal int LayoutPasses { get; private set; }

    /// <summary>
    /// Gets the number of rounds of the materialization stage and the layout that the last frame's passes ran after their first
    /// (design §3.4, "フレームの中の段"): 0 when every list's rows filled its range and measured to the length its box was given.
    /// </summary>
    internal int MaterializationRounds { get; private set; }

    /// <summary>
    /// Returns the display list of a build, if it is still the list's last: the window's, or an open popup's.
    /// </summary>
    /// <param name="build">The build (<see cref="NodeInput.HitBuild"/>).</param>
    /// <returns>The list, or <see langword="null"/> when no list holds that build any more.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal DisplayList? ListOf(int build) => build > 0 && _list.Build == build ? _list : PopupListOf(build);

    // A popup's list of the build, apart from ListOf, which each handler of a pointer's event calls.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private DisplayList? PopupListOf(int build)
    {
        if (build <= 0)
        {
            return null;
        }

        IReadOnlyList<PopupHandle> open = _window.Popups.Opened;
        for (int i = 0; i < open.Count; i++)
        {
            if (open[i].List.Build == build)
            {
                return open[i].List;
            }
        }

        return null;
    }

    /// <summary>
    /// Gets a value indicating whether <see cref="FindNativeView"/> has lists to look in: the window's has a native view, or a popup is
    /// open. Every input asks this first, so that a window without one looks for none.
    /// </summary>
    internal bool MayShowNativeViews
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => _list.HasNativeViews || _window.Popups.Count > 0;
    }

    /// <summary>
    /// Finds the native view a node shows in the last display lists, the window's or an open popup's
    /// (<see cref="DisplayList.FindNativeView"/>).
    /// </summary>
    /// <param name="node">The node.</param>
    /// <param name="toBox">Takes a point of the window's client area to the view's box.</param>
    /// <returns>The view; <see langword="null"/> when the node shows none.</returns>
    internal INativeView? FindNativeView(NodeHandle node, out Matrix3x2 toBox)
    {
        INativeView? view = _list.FindNativeView(node, out toBox);
        if (view is null && _window.Popups.Count > 0)
        {
            IReadOnlyList<PopupHandle> open = _window.Popups.Opened;
            for (int i = 0; i < open.Count && view is null; i++)
            {
                view = open[i].List.FindNativeView(node, out toBox);
            }
        }

        return view;
    }

    /// <summary>
    /// Returns the display list of the render root a node is in: the window's, or its popup's.
    /// </summary>
    /// <param name="node">A live node.</param>
    /// <returns>The list.</returns>
    internal DisplayList ListFor(NodeHandle node) => _window.Popups.PopupContaining(node)?.List ?? _list;

    /// <summary>
    /// Gets the time of the frame running, or of the last one: read once from the clock at the start of each frame, so that what
    /// moves with time in the frame (a touch's fling) sees the same time (design §2.11, "The frame's time").
    /// </summary>
    internal TimeSpan FrameTime { get; private set; }

    /// <summary>
    /// Gets or sets the window's input, whose hover a frame that built the display list tests again after presenting
    /// (<see cref="WindowInput.Rehit"/>).
    /// </summary>
    internal WindowInput? Input { get; set; }

    /// <summary>
    /// Runs one frame: the layout pass, and the values it gave the nodes written to their signals; while an effect that reads them
    /// changes the tree, the layout pass again, up to 10 passes (design §3.4.1, "layout が出す値を Signal に書く時"); then, when the frame
    /// had a layout request or a paint update, the display list built again from the tree, its glyphs resolved, and drawn and
    /// presented. A frame with neither ends after the layout pass.
    /// </summary>
    public void RunFrame()
    {
        // A callback the scheduler held when the window was hidden, or a frame the window's timer runs during a drag: nothing runs,
        // not even the clock is read, and the frame is run when the window is back. The frame of a picture the developer tools ask for
        // runs, and is not presented (CaptureNextFrame); a target that lost its device runs no frame.
        if (_targetLost || (!_visible && !(DevToolsSupport.IsSupported && _capture is not null)))
        {
            _frameWanted = true;
            return;
        }

        _running++;
        _inStages = true;
        _tree.IsInFrame = true;
        try
        {
            if (_log is not null && DevToolsSupport.IsSupported)
            {
                RunLogged(_log);
            }
            else
            {
                RunStages();
            }
        }
        finally
        {
            _inStages = false;
            _tree.IsInFrame = false;
            _running--;
        }

        _tree.SettleContents(_window);
        if (AfterFrame is { } after)
        {
            AfterFrame = null;
            after();
        }
    }

    // A frame with its times written to the log, one that throws too.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private void RunLogged(FrameLog log)
    {
        int presents = PresentCount;
        log.Begin();
        try
        {
            RunStages();
        }
        finally
        {
            // A frame whose present waits for the GPU drew too.
            log.End(PresentCount != presents || _unpresented, LayoutPasses);
        }
    }

    // The frame of a window that shows, or of a picture that the developer tools asked for.
    private void RunStages()
    {
        IsFrameRequested = false;
        FrameTime = _time.GetElapsedTime(0);

        // The popups asked for while their anchors were in no root open now, and are laid out in this frame (design §7.3).
        if (_window.Popups.HasWaiting)
        {
            _window.Popups.OpenWaiting();
        }

        // The animations first, at the frame's time: what they set is laid out and drawn in this frame (design §2.14).
        _window.Animations.Tick(FrameTime);
        ExternalSurface.SendHeldBack();

        // The pictures of apps that are copied by now, before the layout: one of another size marks its node in this frame.
        bool pictures = _window.Rows.Surfaces.Count > 0 && ExternalSurface.ShowNewest(_window.Rows.Surfaces);

        // Before the layout pass: a touchpad's pan scrolls with this frame's time, and its changes are this frame's (row I1c). The
        // next frame it needs is asked for once a resize's frame no longer holds the requests back.
        bool gestures = Input?.UpdateGestures(FrameTime) == true;

        // The materialization stage and the layout pass, after the changes of this frame's positions.
        bool popups = _window.Popups.Count > 0;
        bool mainLayout = false;
        MaterializationRounds = 0;
        bool layout = LayOut(popups, ref mainLayout);
        LayoutPasses = layout ? 1 : 0;

        // Cleared after the pass: the requests a pass puts back after an exception, or leaves at its cycle limit, ask for no frame
        // of their own, and are tried by the next frame something else asks for (design §2.4.1); a leaf that keeps throwing would
        // otherwise draw and present every frame (PR #313's review). A mark made from here on asks for the next frame.
        _window.ClearFrameRequest();
        _resizing = false;

        // An animation that still runs asks for the next frame; with none running, no frame is asked for (design §2.14).
        if (_window.Animations.Count > 0)
        {
            _window.NoteWork();
        }

        if (gestures)
        {
            RequestFrame();
        }

        // After the pass and its frame request, what the layout gave the nodes is written in one batch: the scroll ranges, the
        // sizes, and the rows that show (design §3.4.1, "layout が出す値を Signal に書く時"); then the counts of the children that do not
        // fit (design §13.1, "Overflow"), after each pass, so that the frame ends with the last pass's. A scroll with no layout still
        // moves the rows that show. An effect that reads them and changes the tree is laid out again in this frame, up to MaxLayoutPasses passes;
        // the requests after the last, and any other work an effect asks for, ask for the next frame.
        SkipToMark();
        layout |= Settle(layout, popups, ref mainLayout);
        Mark(FrameStage.AfterLayout);

        // An effect of this frame closed the window. A hidden window's frame goes on: it is a picture's (CaptureNextFrame).
        if (_closed)
        {
            return;
        }

        // With the ranges written: a position it changes is a paint update of this frame (design §7, "Bring into view"), and a fling
        // that goes on asks for the next frame (design §7, "Touch and pen").
        if (Input?.AdvanceFlings(FrameTime) == true)
        {
            RequestFrame();
        }

        // A drag at the edge of a scroll container scrolls it, one frame at a time (design §7, "Drag and drop").
        if (Input?.AdvanceDragScroll(FrameTime) == true)
        {
            RequestFrame();
        }

        _window.Focus.RevealPending(Input);

        // The pictures of subtrees that are due (design §13.1, "タブの一覧"), once the scroll positions of this frame are known: what
        // they change is laid out in this frame.
        bool captured = _window.Pictures.Count > 0 && DrawPictures(popups, ref layout, ref mainLayout);

        // After the layout: each popup's frame against its anchor, which may close a popup whose anchor scrolled (design §7.3). A
        // scroll marks the container for paint alone, so a frame with paint updates places them too.
        if (popups && (layout || _window.PaintUpdates.Count > 0))
        {
            PlacePopups();
        }

        // The accessibility tree, once made, takes this frame's changes after the layout and the popups' frames (design §2.10).
        SkipToMark();
        _window.UpdateAccessibility();

        // Then the items that came to the end of a virtualized list are read: their rows have their names (design §3.4, "下にそろえる一覧").
        _window.ReadNewItems();
        Mark(FrameStage.Accessibility);

        // The pictures copied since the start of the frame: what a frame callback drew may be shown in its own frame (design §5.0.5).
        pictures |= _window.Rows.Surfaces.Count > 0 && ExternalSurface.ShowNewest(_window.Rows.Surfaces);
        pictures |= ReplacesStandIns();
        bool rootsChanged = _window.TakePopupsChanged();
        bool changed = layout || _window.PaintUpdates.Count > 0 || rootsChanged || captured;
        bool overlay = _overlayChanged && DevToolsSupport.IsSupported;
        if (!changed && !pictures && !overlay)
        {
            return;
        }

        if (overlay)
        {
            _overlayChanged = false;
            if (!changed && !pictures)
            {
                _log?.NoteTools();
            }
        }

        // The marks go before the list is built, so that one made while it is built asks for the next frame. With another picture of
        // an app alone, no list is built: the commands of the last frame draw it.
        bool main = mainLayout || rootsChanged || captured || (changed && _window.Popups.Count == 0);
        if (_log is not null && DevToolsSupport.IsSupported)
        {
            _log.Taken();
        }

        foreach (NodeHandle node in _window.TakePaintUpdates())
        {
            if (_tree.Nodes.IsAlive(node))
            {
                ref DirtyState dirty = ref _tree.Nodes.GetRef(node).Dirty;
                if (dirty.Window != _window.Number)
                {
                    // Another window took it since (UiWindow.TakeNode), and draws it.
                    continue;
                }

                dirty.SelfDirty &= DirtyFlags.Layout;
                if (!main)
                {
                    main = NoteRootToBuild(node);
                }
            }
        }

        if (!Build(main, pictures || overlay))
        {
            return;
        }

        _ = ReplacesStandIns();

        // Before the present, after which the back buffer has no defined content. A publish without the developer tools leaves it out.
        if (DevToolsSupport.IsSupported && _capture is not null)
        {
            if (!ReadCapture())
            {
                return;
            }

            // The picture had none of the overlay: what is presented has.
            if (HasOverlays && !_targetLost)
            {
                _ = Build(main: false, redraw: true);
            }
        }

        // A frame the target could not hold (a GPU buffer over its limit) is not presented: the window keeps its last picture, and
        // its animated images ask for no next frame, which would be dropped too (design §5.0.2, "インスタンスのバッファの上限"). The
        // frame is presented at once when the GPU has finished the one presented before; otherwise the scheduler presents it when
        // the GPU has, handling the window's messages meanwhile (design §2.11, "待つ順"). The scheduler reads the event either way,
        // and after the present it tells when the GPU finishes this frame (row R2, the margin of the late start).
        if (!_target.DroppedLastDraw)
        {
            _unpresented = true;
            nint gpuDone = _target.LastFrameDoneEvent;
            if (gpuDone == 0)
            {
                PresentDrawn();
            }
            else
            {
                _scheduler.RequestPresent(gpuDone, _presentDrawn);
            }
        }

        // The hit regions changed: a pointer that did not move may be over other nodes now (design §7, "Pointer input").
        Input?.Rehit();
    }

    /// <summary>
    /// Tells the frames that the frame drawn last will not be presented: the synchronous resize path waited for the GPU as long as
    /// it may and gave up (design §2.11, "同期のリサイズ"). The next frame, which this asks for, builds and draws every list again.
    /// </summary>
    internal void PresentDropped()
    {
        _unpresented = false;
        _window.MarkRootsToBuild();
        RequestFrame();
    }

    // The present of the frame drawn last, at once or when the GPU finished the frame before (the scheduler's RequestPresent). Only
    // a frame that is shown is counted, so that the frame clock goes to its timer after one that was hidden by other windows
    // (design §2.11, "Present が返す状態"); a loss went to the recovery inside the target.
    private void PresentDrawn()
    {
        // A frame given up (PresentDropped), or one of a window that closed or lost its target since it was drawn.
        if (!_unpresented || _closed || _targetLost)
        {
            _unpresented = false;
            return;
        }

        _unpresented = false;

        // The present's time is a stage of the frame when it runs inside it; one that waited for the GPU runs after the frame's
        // log ended, and the wait is not a stage (design §12.6).
        bool logged = _inStages;
        if (logged)
        {
            SkipToMark();
        }

        PresentResult result = _target.Present();
        if (logged)
        {
            Mark(FrameStage.Present);
        }

        if (result == PresentResult.Shown)
        {
            _scheduler.FramePresented();
            PresentCount++;

            // The first frame after a change of the OS's fonts drew every list again, with no font the change retired (design §4.5,
            // "退いたフォント"). A frame not shown counts for nothing: the next one draws again.
            if (FontsPending)
            {
                _tree.Text?.FontChanges.Drew(this);
            }

            // Fonts that were not used close after a frame, not inside it (design §4.5, "使っていないフォントを閉じる").
            _tree.Text?.FontChanges.Framed();
        }

        // The animated images this frame drew ask for their next frames (design §5.0.4, "How it advances").
        _window.CachedImages.FrameEnded();
    }

    /// <summary>
    /// Gives the window's new size to the tree and runs a frame at once: the synchronous resize path (design §2.11.1), which a
    /// window calls from its size message after resizing its target.
    /// </summary>
    /// <param name="size">The client size, in logical pixels.</param>
    /// <param name="scale">The window's scale, from logical to physical pixels.</param>
    public void Resize(Size size, float scale)
    {
        // The new size's layout request would ask for a frame; this one runs it now, so no other is asked for until the frame
        // clears the request (RunFrame), after which a mark asks for the next one as usual.
        if (_visible && !_targetLost)
        {
            _resizing = true;
        }

        SetSize(size, scale);
        RunFrame();
    }

    /// <summary>
    /// Gives the window's new size to the tree, whose next frame lays it out: the part of <see cref="Resize"/> before its frame.
    /// </summary>
    /// <param name="size">The client size, in logical pixels.</param>
    /// <param name="scale">The window's scale, from logical to physical pixels.</param>
    internal void SetSize(Size size, float scale)
    {
        _scale = scale;
        _window.Scale = scale;
        Invalidation.NotifyWindowResized(_window, _root, size);
        _window.Popups.ResizeAll(size);
    }

    /// <summary>
    /// Tells the frames whether the window shows: a window that is hidden or minimized runs no frame (design §2.11, "Frames of
    /// hidden and minimized windows"). While it does not show, a frame that is asked for is only remembered, and
    /// <see cref="RunFrame"/> and <see cref="Resize"/> lay out, draw, and present nothing; when it shows again, a remembered frame
    /// is asked for once. A window shows until it is told otherwise, so one that was never shown runs its frames.
    /// </summary>
    /// <param name="visible"><see langword="false"/> when the window was hidden or minimized; <see langword="true"/> when it is
    /// back.</param>
    public void SetVisible(bool visible)
    {
        _visible = visible;
        _window.SetVisible(visible);

        // A window hidden before it drew after a change of the OS's fonts is not waited for (design §4.5, "退いたフォント").
        if (!visible && FontsPending)
        {
            DropLists();
            _tree.Text?.FontChanges.Drew(this);
        }

        if (visible && !_targetLost && _frameWanted)
        {
            _frameWanted = false;
            RequestFrame();
        }
    }

    /// <summary>
    /// Tells the frames that the window closed: no frame runs from here on, a frame running stops after its layout, and whoever waits
    /// for a picture (<see cref="CaptureNextFrame"/>) is told that there is none.
    /// </summary>
    internal void Close()
    {
        _closed = true;
        SetVisible(false);
        FrameCaptured? captured = _capture;
        _capture = null;
        captured?.Invoke(null, 0, 0);
    }

    /// <summary>
    /// Replaces the color behind the tree (design §13.2, "根の箱"): another color marks the root to be drawn again, so that the next
    /// frame draws and presents with it; the same color does nothing.
    /// </summary>
    /// <param name="color">The color.</param>
    public void SetClearColor(Color color)
    {
        if (color != ClearColor)
        {
            ClearColor = color;
            Invalidation.Invalidate(_tree, _root, ChangeKind.Color);
        }
    }

    /// <summary>
    /// Sets the color the text of each popup's root starts from (<see cref="WindowSurface.SetForeground"/>); another marks the
    /// window's root to be drawn again, which builds every popup's list with it.
    /// </summary>
    /// <param name="color">The color.</param>
    public void SetPopupText(Color color)
    {
        if (color != _popupText)
        {
            _popupText = color;
            Invalidation.Invalidate(_tree, _root, ChangeKind.Color);
        }
    }

    // After a layout pass: writes what it gave the nodes, and lays out again what the effects that read it changed, up to
    // MaxLayoutPasses passes in the frame (RunFrame). Returns whether a later pass had a layout request.
    private bool Settle(bool laidOut, bool popups, ref bool mainLayout)
    {
        bool layout = false;
        while (true)
        {
            int requests = _window.LayoutRequestsMade;
            if (laidOut)
            {
                _tree.PublishLayoutValues(_window);
                _tree.PublishOverflow(_window);
            }
            else
            {
                UiTree.NoteVirtualPositions(_window);
            }

            if (requests == _window.LayoutRequestsMade || LayoutPasses == MaxLayoutPasses)
            {
                break;
            }

            // The effect's request asked for the next frame, unless it marked a node whose request was put back after an exception
            // (the request was there, so the mark added none and asked for nothing): a later pass always runs with the next frame
            // asked for, so that what its watchers write joins that request (design §3.4.1).
            _window.NoteWork();
            Mark(FrameStage.AfterLayout);
            laidOut = LayOut(popups, ref mainLayout);
            layout |= laidOut;
            LayoutPasses++;
        }

        return layout;
    }

    // One layout pass of the frame: the materialization stage, which makes the rows each virtualized list's range needs and takes out
    // the others (design §2.10, §3.4), then the layout of the requests; then the rounds of both while a list's range is not filled.
    // Returns whether there was a request to lay out after the materialization stage, or one was laid out outside a frame since the last
    // (UiWindow.LaidOutOutside), and notes the display lists the roots are in.
    private bool LayOut(bool popups, ref bool mainLayout)
    {
        SkipToMark();
        _tree.ArriveContents(_window);
        _ = _tree.Materialize(_window, 0);
        bool layout = _window.LayoutRoots.Count > 0;
        mainLayout |= layout && (!popups || NoteLayoutRoots());

        // The requests laid out outside a frame are gone, and with them which lists they were in: all are built.
        if (_window.LaidOutOutside)
        {
            _window.LaidOutOutside = false;
            layout = true;
            mainLayout = true;
        }

        LayoutEngine.RunLayoutPass(_window);

        // Rows shorter than their estimate may leave a list's range unfilled: the list makes more and lays its box out again, in
        // this frame (design §3.4, "The frame's stages"). Each round makes twice as many more rows as the one before. A box whose
        // length the pass took from its content's, which its measured rows changed, is laid out again from its parent too.
        for (int round = 1; round <= MaxMaterializationRounds && _tree.Materialize(_window, round); round++)
        {
            LayoutEngine.RunLayoutPass(_window);
            MaterializationRounds++;
        }

        // The parts that place what they draw from the new boxes (a slider's thumbs, design §13.1) write it after each pass. After the
        // first, before the frame's request is cleared, their paint updates of this frame ask for no frame after it. A later pass runs
        // after the clear, for requests an effect made, which asked for the next frame already: the updates join that request, and
        // that next frame lays out and draws nothing (design §3.4.1).
        if (layout)
        {
            UiTree.TellWatchersAfterLayout(_window);
        }

        Mark(FrameStage.Layout);
        return layout;
    }

    // Whether what the target drew in place of something it could not draw yet can be drawn as it is now (design §5.0, "The first path").
    // Until then the next frame is asked for, which draws nothing when nothing else changed.
    private bool ReplacesStandIns()
    {
        if (!_target.DrewStandIns)
        {
            return false;
        }

        if (_target.CanReplaceStandIns)
        {
            return true;
        }

        RequestFrame();
        return false;
    }

    // Builds the lists that changed and draws them all, the window's first. With the window's, every popup's is built too, since
    // their frames were placed again; with a popup's alone, the atlas does not start a frame, so that the glyphs the other lists drew
    // with stay in it (design §7.3, "Display lists"). When another window's glyphs took the room of this one's since, every list is
    // built again (design §6.0.1, "追い出し"). With `redraw`, they are drawn also when none changed. Returns whether they were drawn.
    private bool Build(bool main, bool redraw)
    {
        IReadOnlyList<PopupHandle> open = _window.Popups.Opened;
        int count = 1 + open.Count;
        if (_drawn.Length < count + 2)
        {
            // Two more than the lists, for the developer tools' overlay and graph.
            Array.Resize(ref _drawn, Math.Max(count + 2, _drawn.Length * 2));
        }

        // Until another window starts a frame of the atlas, the plots of this window's lists are used in the current one, and none of
        // them can be evicted.
        int refused = _atlas.RefusedCount;
        bool shared = _atlas.Frame != _atlasFrame;
        bool built = false;
        _motion.Begin(FrameTime);
        if (!main && !(shared && _atlas.Generation != _atlasGeneration))
        {
            built = BuildPopups(open, all: false);
            if (!built && !redraw)
            {
                return false;
            }

            // The popups' new glyphs may have taken the room of the lists that were not built. So may a path, which the target paints into
            // the atlas as it draws: in a frame another window started, only the glyphs of the lists built in it are kept.
            main = shared && (_atlas.Generation != _atlasGeneration || AnyPath(open));
        }
        else
        {
            // The lists that a redraw sends again hold the places of glyphs that may be gone.
            main = main || redraw || AnyToBuild(open);
            if (!main)
            {
                return false;
            }
        }

        if (main)
        {
            BuildAll(open, shared);
        }

        CollectDrawn(open);

        // Not in the picture the tools take.
        if (HasOverlays && _capture is null && DevToolsSupport.IsSupported)
        {
            int lists = count;
            long before = _atlas.Generation;
            count = AddOverlays(lists);
            built = true;
            if (!main && shared && _atlas.Generation != before)
            {
                // The overlay's new glyphs may have taken the room of the window's lists.
                main = true;
                BuildAll(open, shared);
                CollectDrawn(open);
                count = AddOverlays(lists);
            }
        }

        // Without a frame of the atlas, the plots the window's list used cannot be evicted, and an atlas at its page limit refuses the
        // popup's new glyphs until the next one; the next frame builds the window's list, which starts it, and draws them (PR #552's
        // review). A glyph refused to another window in the same frame of the atlas is refused here without being counted.
        if (!main && built && (_atlas.RefusedCount != refused || (shared && _atlas.FullInFrame)))
        {
            _window.RebuildWindow();
        }

        _atlasGeneration = _atlas.Generation;
        ArmSettle();

        SkipToMark();
        _target.Draw(_drawn.AsSpan(0, count), ClearColor, _atlas, _window.Images);
        Mark(FrameStage.Submit);
        _drawn.AsSpan(0, count).Clear();
        return true;
    }

    // Builds every list of the window. A window starts a frame of the atlas when it drew in the current one, and joins it when another
    // window started it: so the windows that draw in turn keep their glyphs from each other, and the atlas grows over its maximum
    // instead of rasterizing each window's glyphs again in every frame. A window that finds the atlas full in a frame it shares starts
    // one of its own, in which the other windows' glyphs give their room.
    private void BuildAll(IReadOnlyList<PopupHandle> open, bool shared)
    {
        if (!shared)
        {
            _atlas.BeginFrame();
        }

        BuildLists(open);
        if (shared && _atlas.FullInFrame)
        {
            _atlas.BeginFrame();
            BuildLists(open);
        }

        _atlasFrame = _atlas.Frame;
        MainBuilds++;
        _motion.EndWindowBuild();
    }

    // Puts the window's lists in the order they are drawn: its own, then the popups'.
    private void CollectDrawn(IReadOnlyList<PopupHandle> open)
    {
        _drawn[0] = _list;
        for (int i = 0; i < open.Count; i++)
        {
            _drawn[i + 1] = open[i].List;
        }
    }

    private void BuildLists(IReadOnlyList<PopupHandle> open)
    {
        BuildList(_list, _root, RootText, grayText: false);
        _ = BuildPopups(open, all: true);
    }

    // Builds the popups that changed, or all of them. Those after a list with a native view draw gray text (design §5.0.6).
    private bool BuildPopups(IReadOnlyList<PopupHandle> open, bool all)
    {
        bool built = false;
        bool overView = open.Count > 0 && _list.NativeViews.Length > 0 && _target.LayersNativeViews;
        for (int i = 0; i < open.Count; i++)
        {
            PopupHandle popup = open[i];
            if (all || popup.NeedsBuild || popup.HasGrayText != overView)
            {
                popup.NeedsBuild = false;
                popup.HasGrayText = overView;
                BuildList(popup.List, popup.Root, _popupText, overView);
                built = true;
            }

            overView |= popup.List.NativeViews.Length > 0 && _target.LayersNativeViews;
        }

        return built;
    }

    private static bool AnyToBuild(IReadOnlyList<PopupHandle> open)
    {
        for (int i = 0; i < open.Count; i++)
        {
            if (open[i].NeedsBuild)
            {
                return true;
            }
        }

        return false;
    }

    // The window's way to draw text, without ClearType.
    private TextRenderingParameters GrayText => _textRendering with { Coverage = GlyphCoverage.Gray };

    private bool AnyPath(IReadOnlyList<PopupHandle> open)
    {
        if (_list.Paths.Length > 0)
        {
            return true;
        }

        for (int i = 0; i < open.Count; i++)
        {
            if (open[i].List.Paths.Length > 0)
            {
                return true;
            }
        }

        return false;
    }

    // With `grayText`, the list is drawn into a transparent picture over a native view, whose pixels ClearType's coverage would need.
    private void BuildList(DisplayList list, NodeHandle root, Color text, bool grayText)
    {
        list.Reset(_scale);
        list.Build = ++Builds;
        list.Motion = _motion;
        _building = list;
        if (grayText)
        {
            _listText = GrayText;
            list.GatherInk();
        }

        IsBuilding = true;
        SkipToMark();
        try
        {
            DrawNode(root, 0, 0, text, hitsOnly: false);
        }
        finally
        {
            _building = _list;
            _listText = _textRendering;
            _noHitDepth = 0;
            _ringCount = 0;
            ResetShadows();
            IsBuilding = false;
        }

        Mark(FrameStage.DisplayList);
        list.ResolveGlyphs(_atlas);
        Mark(FrameStage.Glyphs);
    }

    // The two marks of the developer tools' log (design §12.6): the time since the last one goes to no stage, or to the stage that
    // ends. A publish without the tools has neither.
    private void SkipToMark()
    {
        if (_log is not null && DevToolsSupport.IsSupported)
        {
            _log.Skip();
        }
    }

    private void Mark(FrameStage stage)
    {
        if (_log is not null && DevToolsSupport.IsSupported)
        {
            _log.Mark(stage);
        }
    }

    // Before the layout pass, while popups are open: marks the popups whose roots have a layout request to be built, and returns
    // whether the window's tree has one.
    private bool NoteLayoutRoots()
    {
        bool main = false;
        foreach (LayoutRequest request in CollectionsMarshal.AsSpan(_window.LayoutRoots))
        {
            if (_tree.Nodes.IsAlive(request.Node))
            {
                main |= NoteRootToBuild(request.Node);
            }
        }

        return main;
    }

    // Marks the popup a node is in to be built; returns whether the node is in the window's tree instead.
    private bool NoteRootToBuild(NodeHandle node)
    {
        if (_window.Popups.PopupContaining(node) is { } popup)
        {
            popup.NeedsBuild = true;
            return false;
        }

        return true;
    }

    // Places each popup's frame against its anchor after a layout (design §7.3, "Placement"): its anchor rectangle in the window, its
    // size, and the window's client area as the bounds. A popup that is not modal (of Transient, only with light dismiss) closes when a
    // scroll container its anchor is in has scrolled since it was first placed; any popup closes when its anchor is gone.
    private void PlacePopups()
    {
        Rect window = _tree.Nodes.GetRef(_root).Layout.Rect;
        var bounds = new Rect(0, 0, window.Width, window.Height);
        IReadOnlyList<PopupHandle> open = _window.Popups.Opened;
        for (int i = 0; i < open.Count; i++)
        {
            PopupHandle popup = open[i];
            if (popup.Closing)
            {
                continue;
            }

            // A drag's preview goes where the drag put it, and outlives its anchor and its anchor's scroll (design §7.3).
            if (popup.Options.IsDragImage)
            {
                ref LayoutState image = ref _tree.Nodes.GetRef(popup.Frame).Layout;
                Vector2 at = _window.Popups.DragImageAt;
                if (image.Rect.X != at.X || image.Rect.Y != at.Y)
                {
                    image.Rect = image.Rect with { X = at.X, Y = at.Y };
                    popup.NeedsBuild = true;
                }

                continue;
            }

            if (!_tree.Nodes.IsAlive(popup.Anchor) || ScrolledAway(popup))
            {
                // Its children close with it; the walk starts again, as the list changed.
                popup.Block.Dismiss();
                i = -1;
                continue;
            }

            PopupPlacement placement = popup.Options.Placement;
            if (placement.Fills)
            {
                continue;
            }

            // An attached popup moves with its anchor, and hides while a scroll container above the anchor shows none of it (design
            // §7.3, "Closing" of "The three kinds of popup").
            Rect anchor;
            if (popup.Options.IsAttachedShow)
            {
                NodeHandle target = popup.Options.PlacementTarget;
                Rect box = WindowBox(!target.IsNone && _tree.Nodes.IsAlive(target) ? target : popup.Anchor);
                HideOutOfView(popup, box);
                anchor = placement.AnchorRect ?? AttachedAnchor(popup, box);
            }
            else
            {
                anchor = placement.AnchorRect ?? WindowBox(popup.Anchor);
            }

            ref LayoutState frame = ref _tree.Nodes.GetRef(popup.Frame).Layout;
            Rect placed = PopupPositioner.Place(
                placement,
                anchor,
                new Size(frame.Rect.Width, frame.Rect.Height),
                bounds,
                out bool flippedX,
                out bool flippedY
            );

            // The side it faces its anchor with, read by the content's draw functions in this frame (design §7.3, "The side it was
            // placed on"), found only for a popup whose content took the reader. A change builds the popup's list again even where its
            // frame stays: a popup slid to the window's edge whose anchor, in another popup, moved along it, in a frame that does not
            // build the main list.
            PopupSide side = PopupSide.None;
            float anchorAt = 0;
            if (popup.Block.ReadsPlacedSide)
            {
                side = PopupPositioner.SideOf(placement, anchor, placed, flippedX, flippedY, out anchorAt);
            }

            if (popup.Block.Placed(flippedX, flippedY, side, anchorAt))
            {
                popup.NeedsBuild = true;
            }

            if (placed.X != frame.Rect.X || placed.Y != frame.Rect.Y)
            {
                frame.Rect = frame.Rect with { X = placed.X, Y = placed.Y };
                popup.NeedsBuild = true;
            }
        }
    }

    // Whether a scroll container above the anchor of a popup that closes on a scroll (not modal, and a popup of Transient only with
    // light dismiss) scrolled since the popup was first placed.
    private bool ScrolledAway(PopupHandle popup)
    {
        Vector3 scroll = ScrollAbove(popup.Anchor);
        if (!popup.Placed)
        {
            popup.Placed = true;
            popup.AnchorScroll = scroll;
            return false;
        }

        return scroll != popup.AnchorScroll && popup.Options.ClosesOnScroll;
    }

    // The rectangle an attached popup is placed against: the range of its anchor's text (PopupOptions.AnchorRange) where the anchor
    // has a client of the text input that is laid out, the anchor's box otherwise (design §7.3, "Where the second kind goes").
    private Rect AttachedAnchor(PopupHandle popup, Rect box)
    {
        if (
            popup.Options.AnchorRange?.Get() is { } range
            && _tree.TextInputClientOf(popup.Anchor) is { } client
            && client.BoundsOf(range.Start, range.End, out Rect bounds)
        )
        {
            return bounds;
        }

        return box;
    }

    // Hides an attached popup while a scroll container above its anchor shows none of the anchor's box, and shows it again when one
    // does; the frame's style changes only when the answer does.
    private void HideOutOfView(PopupHandle popup, Rect anchor)
    {
        bool hidden = false;
        for (NodeHandle at = _tree.Nodes.GetRef(popup.Anchor).Parent; !at.IsNone && !hidden; at = _tree.Nodes.GetRef(at).Parent)
        {
            if (_tree.Nodes.GetRef(at).Layout.Style.IsScrollContainer)
            {
                Rect view = WindowBox(at);
                hidden =
                    anchor.X >= view.X + view.Width
                    || anchor.Y >= view.Y + view.Height
                    || anchor.X + anchor.Width <= view.X
                    || anchor.Y + anchor.Height <= view.Y;
            }
        }

        LayoutStyle style = _tree.WrittenStyleOf(popup.Frame);
        if (style.Hidden != hidden)
        {
            _tree.SetStyle(popup.Frame, style with { Hidden = hidden });
            popup.NeedsBuild = true;
        }
    }

    // The sum of the scroll positions of the scroll containers above a node, up to its render root, and of their zoom factors less 1
    // (design §7, "Gestures"), which a zoom changes; a container does not move its pinned child (LayoutStyle.Pinned).
    private Vector3 ScrollAbove(NodeHandle node)
    {
        Vector3 sum = Vector3.Zero;
        NodeHandle below = node;
        for (NodeHandle at = _tree.Nodes.GetRef(node).Parent; !at.IsNone; at = _tree.Nodes.GetRef(at).Parent)
        {
            if (_tree.Nodes.GetRef(at).Layout.Style.IsScrollContainer && !_tree.Nodes.GetRef(below).Layout.Style.Pinned)
            {
                Vector2 offset = _tree.ScrollOffsetOf(at);
                sum += new Vector3(offset, (_tree.ScrollStateOf(at)?.ZoomValue ?? 1) - 1);
            }

            below = at;
        }

        return sum;
    }

    /// <summary>
    /// Returns a node's border box in the window's logical pixels, as the frame draws it (<see cref="UiTree.WindowBoxOf"/>).
    /// </summary>
    /// <param name="node">A live node.</param>
    /// <returns>The box.</returns>
    internal Rect WindowBox(NodeHandle node) => _tree.WindowBoxOf(node);

    // A new way of drawing text marks the root to be drawn again, so the next frame draws the whole tree with it.
    private void SetTextRendering(TextRenderingParameters value)
    {
        CheckTextRendering(value, nameof(value));
        if (value != _textRendering)
        {
            _textRendering = value;
            _listText = value;
            Invalidation.Invalidate(_tree, _root, ChangeKind.Color);
        }
    }

    // Bilevel text has no ClearType coverage, and the frame's DrawLine would throw on it. Refusing the value where it is given keeps
    // the throw out of the frame, which would stop in the middle after the marks are cleared (PR #317's review).
    private static TextRenderingParameters CheckTextRendering(TextRenderingParameters value, string name) =>
        value.IsAliased && value.Coverage == GlyphCoverage.Rgb ? throw new ArgumentException("Bilevel text has no ClearType coverage.", name) : value;

    /// <summary>
    /// Stops the timer of the frame that draws a scale that stopped moving at its size, when the window's root goes.
    /// </summary>
    internal void StopTimers()
    {
        _settleTimer?.Dispose();
        _settleTimer = null;
        _settleDue = TimeSpan.MaxValue;
    }

    // After a build that drew a moving scale at its step: one frame is asked for when the earliest of them stops, by a timer and not
    // by a frame each vsync (design §5.0.3, "拡大が動く文字"). A timer set for that time or before is kept.
    private void ArmSettle()
    {
        if (_motion.Deadline is not { } due || due >= _settleDue)
        {
            return;
        }

        _settleDue = due;
        _settleUi = SynchronizationContext.Current;
        TimeSpan wait = due > FrameTime ? due - FrameTime : TimeSpan.Zero;
        if (_settleTimer is null)
        {
            _settleTimer = _time.CreateTimer(static state => ((WindowFrames)state!).SettleTick(), this, wait, Timeout.InfiniteTimeSpan);
        }
        else
        {
            _ = _settleTimer.Change(wait, Timeout.InfiniteTimeSpan);
        }
    }

    // The timer may ring on another thread: its work runs on the UI thread.
    private void SettleTick()
    {
        if (_settleUi is { } ui && SynchronizationContext.Current != ui)
        {
            ui.Post(static state => ((WindowFrames)state!).Settled(), this);
            return;
        }

        Settled();
    }

    // Every list is built in the next frame, which draws the scales that stopped at their sizes and sets the timer again for the
    // ones still moving.
    private void Settled()
    {
        if (_settleTimer is null)
        {
            return;
        }

        _settleDue = TimeSpan.MaxValue;
        _motion.ClearDeadline();
        _window.MarkRootsToBuild();
    }

    /// <summary>
    /// Takes a change of the OS's fonts (design §4.5, "OS のフォントの変化"): the window's lists and its popups' are built again in its
    /// next frame. A hidden or minimized window, which draws no frame until it is back, drops its lists now.
    /// </summary>
    /// <returns>Whether the window draws, and so is waited for before the fonts the change retired are closed.</returns>
    internal bool NoteFontsChanged()
    {
        _window.RebuildWindow();
        if (!_visible)
        {
            DropLists();
        }

        return _visible;
    }

    /// <summary>
    /// Tells the frames that the target lost its GPU device (design §5.0.2, "作り直しの時と回数"): until <see cref="TargetRecreated"/>,
    /// a frame that is asked for is only remembered, as a hidden window's, and the input and the effects go on.
    /// </summary>
    internal void TargetLost() => _targetLost = true;

    /// <summary>
    /// Tells the frames that the target was made again on a new device (design §5.0.2, "Core との契約"): the images are decoded again
    /// and show their loading parts meanwhile, the pictures of subtrees are drawn again, and the next frame builds and draws every
    /// list, also when nothing changed ("描き直し").
    /// </summary>
    internal void TargetRecreated()
    {
        _targetLost = false;
        _frameWanted = false;
        ChangeLog? log = DevToolsSupport.IsSupported ? ChangeLog.Current : null;
        ChangeSource before = log?.Enter(ChangeSource.Device) ?? ChangeSource.None;
        try
        {
            _window.CachedImages.TargetRecreated(_target.TextureDevice);
            foreach (ISubtreePictures pictures in _window.Pictures)
            {
                pictures.PicturesLost();
            }

            _window.RebuildWindow();
        }
        finally
        {
            log?.Leave(before);
        }

        RequestFrame();

        // A picture asked for while the target was lost: a hidden window runs no other frame (CaptureNextFrame).
        if (DevToolsSupport.IsSupported && !_visible && _capture is not null)
        {
            RunFrame();
        }
    }

    /// <summary>
    /// Asks for a frame that builds and draws the window and its popups again, and gives its picture before it is presented: the
    /// developer tools' screenshot (design §12.6). A window that is hidden or minimized runs the frame at once, inside the call, and
    /// does not present it: its tree and its target keep the size they had when it showed, which it has again when it is restored, as a
    /// size message of the minimizing changes neither.
    /// </summary>
    /// <param name="captured">Takes the picture, on the UI thread, inside the frame.</param>
    internal void CaptureNextFrame(FrameCaptured captured)
    {
        _capture += captured;
        _window.MarkRootsToBuild();
        if (!_visible)
        {
            RunFrame();
        }
    }

    // Returns whether the frame goes on to its present: not while the window does not show. Out of line: a frame draws without it.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private bool ReadCapture()
    {
        FrameCaptured captured = _capture!;
        _capture = null;
        if (_target.DroppedLastDraw)
        {
            // The target could not hold the frame, and may hold no later one either: whoever asked is told now that there is no picture.
            captured(null, 0, 0);
        }
        else
        {
            (Color[]? pixels, int width, int height) = (null, 0, 0);
            if (!_targetLost)
            {
                pixels = _target.ReadBack(out width, out height);
            }

            if (_targetLost)
            {
                // The draw or the read found the GPU device lost: the first frame of the target made again gives the picture.
                _capture = captured;
                return _visible;
            }

            _log?.NoteCapture();
            captured(pixels, width, height);
        }

        if (!_visible)
        {
            // The frame took the tree's changes, and nobody saw them: the window draws all of it again when it shows.
            _window.MarkRootsToBuild();
        }

        return _visible;
    }

    // Drops the commands of the window's list and its popups', whose glyphs may name a font about to be closed; the next frame that
    // draws builds them all again (MarkRootsToBuild).
    private void DropLists()
    {
        _list.Reset(_scale);
        foreach (PopupHandle popup in _window.Popups.Opened)
        {
            popup.List.Reset(_scale);
        }

        _window.MarkRootsToBuild();
    }

    /// <summary>
    /// Asks the scheduler for the next frame, unless a resize runs one now.
    /// </summary>
    internal void RequestFrame()
    {
        if (!_visible || _targetLost)
        {
            _frameWanted = true;
            IsFrameRequested = true;
        }
        else if (!_resizing)
        {
            // The frame wanted while the window was hidden is this one: an image that goes on when the window shows asks before SetVisible.
            _frameWanted = false;
            IsFrameRequested = true;
            _scheduler.RequestFrame(_runFrame);
        }
    }

    // A node and its subtree, in tree order (design §5.0, "Opacity, transforms, and pseudo-states"): the look resolved with the
    // node's pseudo-states, the transform, the cut-out, and the opacity around the subtree, then the shadow, the background and
    // border, the hit region, the draw function, the text, and the children. Under an opacity of 0 only the hit regions are written.
    // The refs are taken again after each call that can run the user's code (design §2.5).
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void DrawNode(NodeHandle handle, float parentX, float parentY, Color inheritedText, bool hitsOnly)
    {
        // The field first: AppContext looks the switch's name up at every read.
        if (_tree.NodeTimes is { } times && DevToolsSupport.IsSupported)
        {
            DrawTimed(times, handle, parentX, parentY, inheritedText, hitsOnly);
        }
        else
        {
            DrawNodeNow(handle, parentX, parentY, inheritedText, hitsOnly);
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private void DrawTimed(NodeTimes times, NodeHandle handle, float parentX, float parentY, Color inheritedText, bool hitsOnly)
    {
        times.Enter(handle);
        try
        {
            DrawNodeNow(handle, parentX, parentY, inheritedText, hitsOnly);
        }
        finally
        {
            times.Exit();
        }
    }

    private void DrawNodeNow(NodeHandle handle, float parentX, float parentY, Color inheritedText, bool hitsOnly)
    {
        ref UiNode node = ref _tree.Nodes.GetRef(handle);

        // A hidden subtree is neither drawn nor hit, whether it takes no place or keeps it (design §3.2, "Nodes not shown"). The
        // visibility is read from the input part this draw reads anyway.
        NodeInput? input = node.Input;
        if (node.Layout.Style.Hidden || node.OverflowHidden || input is { Invisible: true })
        {
            return;
        }

        _building.DrawingNode(handle);

        // A subtree marked to take no pointer, or a popup's that leaves, writes no hit region (design §7.3, "Passing the pointer"):
        // counted in a field, as a parameter of this method made each node's draw about 10 ns longer (the PR for Issue #551).
        bool marked = node.IsInert || input is { HitTestInvisible: true };
        if (marked)
        {
            _noHitDepth++;
        }

        Rect rect = node.Layout.Rect;
        var box = new Rect(parentX + rect.X, parentY + rect.Y, rect.Width, rect.Height);
        NodeVisual? visual = node.Visual;

        // A scroll container takes the wheel over the parts of it no child takes (design §3.4.1), a text leaf with links takes
        // the pointer over them (design §4.8), and a text leaf a selection area selects is found by its region (§4.10), looked for
        // only while the tree has an area.
        bool writesHit =
            input?.WritesHitRegion == true
            || node.Layout.Style.IsScrollContainer
            || node.Text?.Ranges?.HasLinks == true
            || (_tree.SelectionAreas > 0 && node.Text is not null && _tree.IsSelectableText(handle));
        Color text = inheritedText;
        int pushed = 0;
        if (visual is not null)
        {
            // A drawn size gives the node's own box another width or height from the same top left (design §5.0, "The drawn size",
            // row R14): its look, hit region, draw function, transform, cut-out, and content clip take it, and its children keep
            // their places from its top left.
            if (visual.DrawnSize is { } drawn)
            {
                box = drawn.Apply(box);
            }

            // A child of a strip's item or of a cell that stays at the visible start of its span is moved across with its subtree,
            // drawn and hit there (design §3.4, "項目の中の子を、見えている始まりの端に留める"), with no layout.
            if (_tree.SpanPins > 0 && _tree.SpanPinOf(handle) is not null)
            {
                box = new Rect(box.X + SpanPin.ShiftOf(_tree, handle), box.Y, box.Width, box.Height);
            }

            PseudoStyles? styles = visual.States;
            if (styles is not null)
            {
                writesHit |= styles.Hovered is not null || styles.HasPressed;
            }

            Rect shown = node.Layout.Line == LineAxis.None ? box : _building.LineBox(node.Layout.Line, box, fromEnd: true);

            // Most nodes have no look of the state they are in and no scope: their values go to the box as they are. The others are
            // resolved apart, so that the style's and the scopes' locals are not in this frame, which every node pays for: with them
            // here the frame was 968 bytes, zeroed on each call, and the draw stage of `frames --tree` took 12 µs longer for 1,000
            // boxes (row V1c). A node with a look of a state group's mark is resolved there too, in no state of its own (design §2.13,
            // "親の状態に従う子の見た目"): one mark of its state looks says so.
            bool styled = styles is not null && (node.Pseudo != PseudoState.None || styles.Grouped);
            if (styled || visual.Scoped || visual.Transitions is not null || visual.Presence < 1)
            {
                pushed = DrawResolved(handle, visual, node.Pseudo, node.Layout.Border, shown, ref text, ref hitsOnly);
            }
            else
            {
                text = visual.Foreground ?? text;
                if (visual.TextShadows is { } shadows)
                {
                    PushShadows(shadows);
                    pushed = ShadowsPushed;
                }

                if (!hitsOnly)
                {
                    DrawBox(visual, node.Layout.Border, shown);
                }
            }
        }

        if (_outlining && DevToolsSupport.IsSupported)
        {
            _building.HitRegion(handle, box.X, box.Y, box.Width, box.Height, visual?.DrawnRadii ?? default);
        }
        else if (writesHit && _noHitDepth == 0)
        {
            WriteHitRegion(handle, box, visual?.DrawnRadii ?? default);
        }

        if (!hitsOnly && visual?.Draw is { } draw)
        {
            // A text leaf's draw function takes the color the leaf's own text is drawn in: its own color over the resolved one
            // (design §5.0, "The color of text").
            CallDraw(draw, handle, box, node.Text is { } drawnText ? TextColor(drawnText, visual, text) : text);
        }

        ref UiNode after = ref _tree.Nodes.GetRef(handle);
        if (!hitsOnly && after.Text is { } leaf)
        {
            // Asked before the text's own data is read, which takes longer than the check (design §5.0, "Lines beside the clip").
            Vector4 clip = _building.ClipOfText();
            if (!IsTextBeside(clip, leaf, box.X, box.Y, after.Layout.Rect))
            {
                Edges inset = leaf.PaddingBorder;
                Color ink = TextColor(leaf, visual, text);
                DrawText(leaf, box.X + inset.Left, box.Y + inset.Top, ink, clip);
                if (leaf.Ranges is { IsLinkStop: true } && (after.Pseudo & PseudoState.FocusVisible) != 0)
                {
                    DrawLinkRing(handle, leaf, box.X + inset.Left, box.Y + inset.Top, ink);
                }
            }
        }

        ref UiNode container = ref _tree.Nodes.GetRef(handle);
        NodeHandle child = container.FirstChild;
        int clips = 0;
        if (!child.IsNone && container.Layout.Style.ClipsChildren)
        {
            clips = PushChildScopes(handle, box);
        }

        // What follows the children in one value: the clips to pop, whether a state's ring is drawn over them, and the mark of a
        // subtree that takes no pointer. A state's ring goes over the children, outside their clip and inside the node's own
        // scopes, so that a part that fills the node, as a split button's parts fill it, does not hide the ring of its focus
        // (design §13.1, "The two remaining parts of focus-visible"); a node in no state has none.
        int rest = (clips << 2) | (marked ? 1 : 0);
        if (!hitsOnly && visual?.States is { } ringStyles && (container.Pseudo != PseudoState.None || ringStyles.Grouped))
        {
            PushRing(handle, box);
            rest |= 2;
        }

        // A virtualized list draws the rows in its viewport alone: the rows of the cache extent and the rows it keeps are laid out or
        // held, and neither drawn nor hit (design §3.4).
        IVirtualHost? list = !child.IsNone && container.Layout.Style.Algorithm is LayoutAlgorithm.Virtual ? _tree.VirtualHostOf(handle) : null;

        // A scroll container draws its children out of line, its pinned children after the others (DrawScrolled); every other
        // node keeps this loop, which reads no child's style.
        if (container.Layout.Style.IsScrollContainer)
        {
            rest = DrawScrolled(handle, child, list, box, text, hitsOnly, rest);
        }
        else if (container.Layout.Style.Algorithm is LayoutAlgorithm.Cells { Host: { FrozenCells: > 0 } cells })
        {
            DrawFrozenRow(cells, child, box, text, hitsOnly);
        }
        else
        {
            // The inline objects a trimmed text hid are neither drawn nor hit (design §4.13, "Inline objects").
            TextLeaf? trimmed = container.Text is { IsTrimmed: true, Ranges.HasInlines: true } owner ? owner : null;
            while (!child.IsNone)
            {
                if ((list is null || list.Draws(child)) && (trimmed is null || !TrimmedAway(trimmed, child)))
                {
                    DrawNode(child, box.X, box.Y, text, hitsOnly);
                }

                child = _tree.Nodes.GetRef(child).NextSibling;
            }

            if (list is not null && (list.StickyCount > 0 || !list.Overlay.IsNone))
            {
                DrawSticky(list, box, text, hitsOnly);
            }
        }

        for (int pop = rest >> 2; pop > 0; pop--)
        {
            _building.Pop();
        }

        if ((rest & 2) != 0)
        {
            // The node's own ring is seen whole: its clip to a path ends first (design §5.0, "An element's clip to a path").
            if ((pushed & CutToPath) != 0)
            {
                _building.Pop();
                pushed = (pushed & ~CutToPath) - 1;
            }

            RingEntry ringed = _rings[--_ringCount];
            DrawInnerRing(ringed.Node, ringed.Box);
        }

        pushed &= ~CutToPath;
        if (pushed >= ShadowsPushed)
        {
            PopShadows();
            pushed -= ShadowsPushed;
        }

        for (; pushed > 0; pushed--)
        {
            _building.Pop();
        }

        if ((rest & 1) != 0)
        {
            _noHitDepth--;
        }
    }

    // A table's row with frozen columns (design §3.4, "先頭の列の固定"): the other cells first, cut at the frozen cells' end where they
    // stay, then the frozen cells, its first ones, moved by the scroll across to their place at the position 0 and over the others;
    // out of DrawNode, which every node calls.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private void DrawFrozenRow(CellsHost cells, NodeHandle first, Rect box, Color text, bool hitsOnly)
    {
        VirtualColumns columns = cells.Columns;
        float shift = columns.FrozenShift;
        int frozen = cells.FrozenCells;
        float edge = box.X + cells.ContentLeft + columns.PositionValue(frozen) + shift;
        _building.PushClip(
            edge,
            box.Y - UnclippedReach,
            Math.Max(0, box.X + box.Width + UnclippedReach - edge),
            box.Height + (2 * UnclippedReach),
            default
        );
        NodeHandle child = first;
        for (int k = 0; !child.IsNone; k++, child = _tree.Nodes.GetRef(child).NextSibling)
        {
            if (k >= frozen)
            {
                DrawNode(child, box.X, box.Y, text, hitsOnly);
            }
        }

        _building.Pop();
        child = first;
        for (int k = 0; k < frozen && !child.IsNone; k++, child = _tree.Nodes.GetRef(child).NextSibling)
        {
            DrawNode(child, box.X + shift, box.Y, text, hitsOnly);
        }
    }

    // The rows of a virtualized list that stay at the viewport's start, after its other rows and over them, each moved from its own
    // place to its place there (design §13.1, "The list and data group"), and then the node the box holds over its rows; out of
    // DrawNode, which every node calls.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private void DrawSticky(IVirtualHost list, Rect box, Color text, bool hitsOnly)
    {
        // The deepest row first, so that a row pushed out slides under the rows above it in its chain.
        bool horizontal = list.Horizontal;
        for (int slot = list.StickyCount - 1; slot >= 0; slot--)
        {
            NodeHandle row = list.StickyRow(slot, out float shift);
            if (!row.IsNone)
            {
                DrawNode(row, horizontal ? box.X + shift : box.X, horizontal ? box.Y : box.Y + shift, text, hitsOnly);
            }
        }

        // The node the box holds over its rows (a list box's rubber band) goes over them all.
        NodeHandle overlay = list.Overlay;
        if (!overlay.IsNone && _tree.Nodes.IsAlive(overlay))
        {
            DrawNode(overlay, box.X, box.Y, text, hitsOnly);
        }
    }

    // Draws a scroll container's children, out of DrawNode, which every node calls (a check of each child there cost every node of
    // a tree that does not scroll, docs/benchmarks/b10-pinned.md). The pinned children go after the others, the rows a virtualized
    // list keeps at its start after its rows, and the pinned children outside the scroll translation (design §13.1, "The scroll
    // group"): the translation, the last scope the children's scopes pushed, is popped first, and the clip stays. Returns what
    // follows the children with the popped scope taken out.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private int DrawScrolled(NodeHandle handle, NodeHandle first, IVirtualHost? list, Rect box, Color text, bool hitsOnly, int rest)
    {
        bool pins = false;
        for (NodeHandle child = first; !child.IsNone; child = _tree.Nodes.GetRef(child).NextSibling)
        {
            if (_tree.Nodes.GetRef(child).Layout.Style.Pinned)
            {
                pins = true;
            }
            else if (list is null || list.Draws(child))
            {
                DrawNode(child, box.X, box.Y, text, hitsOnly);
            }
        }

        if (list is not null && (list.StickyCount > 0 || !list.Overlay.IsNone))
        {
            DrawSticky(list, box, text, hitsOnly);
        }

        if (!pins)
        {
            return rest;
        }

        if (rest >> 2 == 2)
        {
            _building.Pop();
            rest -= 4;
        }

        for (NodeHandle child = _tree.Nodes.GetRef(handle).FirstChild; !child.IsNone; child = _tree.Nodes.GetRef(child).NextSibling)
        {
            if (_tree.Nodes.GetRef(child).Layout.Style.Pinned)
            {
                DrawNode(child, box.X, box.Y, text, hitsOnly);
            }
        }

        return rest;
    }

    // Keeps a node whose ring is drawn after its children (DrawNode).
    private void PushRing(NodeHandle handle, Rect box)
    {
        if (_ringCount == _rings.Length)
        {
            Array.Resize(ref _rings, _rings.Length * 2);
        }

        _rings[_ringCount++] = new RingEntry(handle, box);
    }

    // A node whose ring is drawn after its children, with its box. A plain struct, not a value tuple, whose comparers NativeAOT
    // would compile: the tuple made the executable 2,560 bytes larger (docs/benchmarks/b1-fluent.md).
    private readonly struct RingEntry(NodeHandle node, Rect box)
    {
        public NodeHandle Node { get; } = node;

        public Rect Box { get; } = box;
    }

    // The scopes of a node's children when its overflow is not visible (design §3.4.1, "The scroll container"): a clip to the
    // padding box, rounded by the inner radii (the outer ones less the border, CSS's inner border edge), on the axes that clip; a
    // scroll container clips both. Inside it, a scroll container moves its children by its scroll position, which is a translation
    // the list folds into the coordinates (§5.0). Its own box and hit region stay. Returns the scopes pushed.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private int PushChildScopes(NodeHandle handle, Rect box)
    {
        ref UiNode node = ref _tree.Nodes.GetRef(handle);
        ref readonly LayoutStyle style = ref node.Layout.Style;
        Edges border = node.Layout.Border;
        CornerRadii outer = node.Visual?.DrawnRadii ?? default;

        // Each inner radius is the outer one less the wider of the corner's two borders: CSS takes the horizontal radius less the
        // side's width and the vertical one less the top's or bottom's, an ellipse that a circular radius cannot hold. The two
        // agree for a uniform border.
        bool scrolls = style.IsScrollContainer;
        bool clipX = scrolls || style.OverflowX != Overflow.Visible;
        bool clipY = scrolls || style.OverflowY != Overflow.Visible;
        float x = clipX ? box.X + border.Left : box.X - UnclippedReach;
        float y = clipY ? box.Y + border.Top : box.Y - UnclippedReach;
        float width = clipX ? Math.Max(0, box.Width - border.Left - border.Right) : box.Width + (2 * UnclippedReach);
        float height = clipY ? Math.Max(0, box.Height - border.Top - border.Bottom) : box.Height + (2 * UnclippedReach);
        var inner = new CornerRadii(
            Math.Max(0, outer.TopLeft - Math.Max(border.Left, border.Top)),
            Math.Max(0, outer.TopRight - Math.Max(border.Right, border.Top)),
            Math.Max(0, outer.BottomRight - Math.Max(border.Right, border.Bottom)),
            Math.Max(0, outer.BottomLeft - Math.Max(border.Left, border.Bottom))
        );
        _building.PushClip(x, y, width, height, inner);
        if (!scrolls)
        {
            return 1;
        }

        Matrix3x2 transform = _tree.ContentTransformOf(handle, new Vector2(box.X, box.Y));
        if (transform.IsIdentity)
        {
            return 1;
        }

        _building.PushTransform(transform);
        return 2;
    }

    // The color a text leaf is drawn in: its own, which may be on its way to a new one (NodeProperties.Foreground), or the one around it.
    private static Color TextColor(TextLeaf leaf, NodeVisual? visual, Color around) =>
        leaf.Color is not { } own ? around
        : visual?.Transitions is { } transitions ? transitions.ShownForeground ?? own
        : own;

    // A node with a look of its state or a scope: its values, with the hovered, the pressed, and the focus styles laid over them where
    // the node is in that state, each over the look of the same state of its group's mark where the mark is in it; the transform,
    // the cut-out, the opacity, and the clip to a path pushed around the subtree; then its box. Returns the scopes pushed, with CutToPath
    // when the last is the path's, plus ShadowsPushed when the node says which shadows its text has.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private int DrawResolved(NodeHandle handle, NodeVisual visual, PseudoState state, Edges border, Rect box, ref Color text, ref bool hitsOnly)
    {
        Paint? background = visual.Background;
        Paint? borderPaint = visual.BorderPaint;
        Color? foreground = visual.Foreground;
        float opacity = visual.Opacity;
        Matrix3x2? transform = visual.Transform;
        TextShadows? textShadows = visual.TextShadows;
        if (visual.States is { } styles)
        {
            // The looks of the nearest ancestor marked with the node's key, each just under the node's own look of the same state
            // (design §2.13, "親の状態に従う子の見た目", question 5): the node's own hover wins while the pointer is over it.
            GroupStyles? group = styles.Grouped ? styles.Group : null;
            PseudoState marked = group is null ? PseudoState.None : _tree.GroupStateOf(handle, group.Key);

            // The looks in their order, each read through a call that keeps its copy out of this frame. Written out state by state,
            // each look's copy had a slot of its own here, and 3.9 KB of the frame was zeroed on each call (2.2 KB in DrawInnerRing);
            // read this way, the draw stage of 1,000 hovered leaves is 56 µs shorter (Issue #1541).
            PseudoState left = state | marked;
            foreach (PseudoState one in LookOrder)
            {
                if (left == PseudoState.None)
                {
                    break;
                }

                left &= ~one;
                if ((marked & one) != 0 && group!.Of(one) is { } fromGroup)
                {
                    Over(fromGroup, ref background, ref borderPaint, ref foreground, ref opacity, ref transform, ref textShadows);
                }

                if ((state & one) != 0 && styles.Of(one) is { } own)
                {
                    Over(own, ref background, ref borderPaint, ref foreground, ref opacity, ref transform, ref textShadows);
                }
            }
        }

        CornerRadii radii = visual.Radii;
        BoxShadow? shadow = visual.Shadow;
        if (visual.Transitions is { } transitions)
        {
            // A text leaf with a color of its own is drawn in that color, so that is what moves; the elements in the text keep the
            // color around it, which the leaf's own color does not change (design §5.0, "The color of text").
            Color? own = _tree.Nodes.GetRef(handle).Text?.Color;
            Color? moving = own ?? foreground;
            transitions.Apply(FrameTime, ref background, ref borderPaint, ref moving, ref opacity, ref transform, ref radii, ref shadow);
            foreground = own is null ? moving : foreground;
            if (transitions.HasTextShadows)
            {
                FollowShadows(transitions, _tree.Nodes.GetRef(handle).Text, ref textShadows);
            }
        }

        // A Show's part on its way in or out: its own opacity times how far in it is, scaled about its center toward its scale when
        // out, and moved toward where it is when out, by its own size for an offset in parts of it (design §2.14, "Extending
        // ShowMotion").
        if (visual.Presence < 1)
        {
            Enter(visual, box.Width, box.Height, ref opacity, ref transform);
        }

        text = foreground ?? text;
        int pushed = 0;
        if (transform is { } matrix)
        {
            // About the box's center: moved there, transformed, and moved back (System.Numerics applies the left one first).
            var center = new Vector2(box.X + (box.Width * 0.5f), box.Y + (box.Height * 0.5f));
            _building.PushTransform(Matrix3x2.CreateTranslation(-center) * matrix * Matrix3x2.CreateTranslation(center));
            pushed++;
        }

        // The cut-out goes inside the transform, which moves it with the node, and around the opacity's group, so that a layer of
        // the group is cut once as it is composited rather than child by child (design §5.0, "The clip that cuts out"). It is pushed
        // under an opacity of 0 too, for the hit regions.
        NodeClips? clips = visual.Clips;
        if (clips?.CutOut is { } cut)
        {
            Rect at = cut.Box;
            _building.PushClipOut(box.X + at.X, box.Y + at.Y, at.Width, at.Height, cut.Radii);
            pushed++;
        }

        PathGeometry? path = clips is { IsCutToPath: true } ? ClipPathOf(handle, clips, new Size(box.Width, box.Height)) : null;
        if (opacity == 0)
        {
            hitsOnly = true;
        }
        else if (opacity < 1 && !hitsOnly && !(path is not null && RingOf(handle) is null))
        {
            _building.PushOpacity(opacity);
            pushed++;
            opacity = 1;
        }

        // The clip to a path is the innermost, so that the node's ring can be drawn outside it and take the opacity. With no ring, the layer
        // of the clip takes the opacity itself. It is pushed under an opacity of 0 too, for the hit regions.
        if (path is not null)
        {
            _building.PushClip(path, new Vector2(box.X, box.Y), hitsOnly ? 1 : opacity);
            pushed = (pushed + 1) | CutToPath;
        }

        if (!hitsOnly)
        {
            DrawBox(shadow, radii, background, borderPaint, border, box);
        }

        if (textShadows is not null)
        {
            PushShadows(textShadows);
            pushed += ShadowsPushed;
        }

        return pushed;
    }

    // The path a node is cut to, written again for its size when that changed. An exception goes to ErrorReporting, as a draw function's
    // does, and the path before stays.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private PathGeometry? ClipPathOf(NodeHandle handle, NodeClips clips, Size size)
    {
        if (clips.HasShape)
        {
            try
            {
                if (clips.Update(size))
                {
                    ErrorReporting.Succeeded(ExceptionSource.Paint, _tree, handle);
                }
            }
            catch (Exception exception) when (exception is not InvariantViolationException)
            {
                ErrorReporting.Report(exception, ExceptionSource.Paint, null, _tree, handle);
            }
        }

        return clips.Path;
    }

    // The box of a node with its own values, read here so that their copies are not in DrawNode's frame.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private void DrawBox(NodeVisual visual, Edges border, Rect box) =>
        DrawBox(visual.Shadow, visual.Radii, visual.Background, visual.BorderPaint, border, box);

    // The user's draw function, apart from DrawNode so that only a node with one pays for the exception's frame. An exception goes to
    // ErrorReporting, and the scopes the function left open are closed, so that the rest of the frame is drawn
    // and presented (design §5.0, "The draw function's exceptions"). Flutter reports a paint's exception and paints the siblings.
    // The node's resolved text color goes in the context, for a text layout whose style has no color (row T15); its resolved shadows
    // stay in the field that the leaves read, with a text leaf's own over them.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private void CallDraw(DrawFunc draw, NodeHandle handle, Rect box, Color text)
    {
        DisplayList list = _building;
        int depth = list.ScopeDepth;
        list.HitsSuppressed = _noHitDepth > 0;
        TextShadows? around = _textShadows;
        _textShadows = _tree.Nodes.GetRef(handle).Text is { } leaf ? OwnShadows(leaf) : around;
        try
        {
            draw(new DrawingContext(list, handle, this, text), box);
            ErrorReporting.Succeeded(ExceptionSource.Paint, _tree, handle);
        }
        catch (Exception exception) when (exception is not InvariantViolationException)
        {
            ErrorReporting.Report(exception, ExceptionSource.Paint, null, _tree, handle);
        }
        finally
        {
            list.HitsSuppressed = false;
            _textShadows = around;
        }

        list.PopTo(depth);
    }

    // A style's set values replace the look's; the unset ones keep it.
    private static void Over(
        in PaintStyle style,
        ref Paint? background,
        ref Paint? borderPaint,
        ref Color? foreground,
        ref float opacity,
        ref Matrix3x2? transform,
        ref TextShadows? textShadows
    )
    {
        background = style.Background ?? background;
        borderPaint = style.BorderPaint ?? borderPaint;
        foreground = style.Foreground ?? foreground;
        opacity = style.Opacity ?? opacity;
        transform = style.Transform ?? transform;
        textShadows = style.TextShadows ?? textShadows;
    }

    // What a part of a Show on its way in or out adds to its look, from its presence and its size.
    private static void Enter(NodeVisual visual, float width, float height, ref float opacity, ref Matrix3x2? transform)
    {
        // A curve that goes below 0 carries the presence below it: the opacity stays at 0, while the scale and the offset follow
        // the curve (Issue #1165).
        float presence = visual.Presence;
        opacity *= MathF.Max(presence, 0);
        float scale = visual.PresenceScale + ((1 - visual.PresenceScale) * presence);
        if (scale != 1)
        {
            transform = Matrix3x2.CreateScale(scale) * (transform ?? Matrix3x2.Identity);
        }

        Vector2 offset = visual.PresenceOffset * (1 - presence);
        if (visual.PresenceBySize)
        {
            offset *= new Vector2(width, height);
        }

        if (offset != Vector2.Zero)
        {
            transform = (transform ?? Matrix3x2.Identity) * Matrix3x2.CreateTranslation(offset);
        }
    }

    // The node's box as its hit region, and where it is in the list, so that the input finds the node's state for its local position.
    private void WriteHitRegion(NodeHandle handle, Rect box, in CornerRadii radii)
    {
        ref UiNode node = ref _tree.Nodes.GetRef(handle);
        if (node.Input is { } input)
        {
            input.HitEntry = _building.HitEntries.Length;
            input.HitBuild = _building.Build;
        }

        if (node.Text?.Ranges is { } ranges)
        {
            ranges.HitEntry = _building.HitEntries.Length;
            ranges.HitBuild = _building.Build;
        }

        _building.HitRegion(handle, box.X, box.Y, box.Width, box.Height, radii);
    }

    // A pseudo-state's ring just inside the border (design §13.1, "The two remaining parts of focus-visible"): the ring of the
    // strongest state that sets one, in the order the looks lie over each other, as a border of the ring's width around the padding
    // box, rounded by the inner radii (the outer ones less the border, as the clip of the children); a ring with insets lies that far
    // further in on each side, each corner less the smaller inset of its two sides (Issue #1800, after WinUI's FocusVisualMargin,
    // FocusRectManager.cpp lines 68 to 89, whose margin is the same on every side). It is drawn inside the box the layout gave, so it changes no layout (§11.6, Invariant 14).
    [MethodImpl(MethodImplOptions.NoInlining)]
    private void DrawInnerRing(NodeHandle handle, Rect box)
    {
        // A leaf whose links take the focus draws the ring around its focused link, for each line (DrawLinkRing).
        ref UiNode node = ref _tree.Nodes.GetRef(handle);
        if (RingOf(handle) is not { Width: > 0 } inside || node.Text?.Ranges is { IsLinkStop: true })
        {
            return;
        }

        Edges border = node.Layout.Border;
        CornerRadii outer = node.Visual!.DrawnRadii;
        float i = inside.Inset;
        float insetLeft = inside.InsetLeft ?? i;
        float insetRight = inside.InsetRight ?? i;
        float width = Math.Max(0, box.Width - border.Left - border.Right - insetLeft - insetRight);
        float height = Math.Max(0, box.Height - border.Top - border.Bottom - (2 * i));
        var inner = new CornerRadii(
            Math.Max(0, outer.TopLeft - Math.Max(border.Left, border.Top) - Math.Min(insetLeft, i)),
            Math.Max(0, outer.TopRight - Math.Max(border.Right, border.Top) - Math.Min(insetRight, i)),
            Math.Max(0, outer.BottomRight - Math.Max(border.Right, border.Bottom) - Math.Min(insetRight, i)),
            Math.Max(0, outer.BottomLeft - Math.Max(border.Left, border.Bottom) - Math.Min(insetLeft, i))
        );

        // The two rings' far edges on whole pixels, each ring at least a pixel (row W3, design §6.1.1): two rings of 1.5 are 2 and 1.
        float scale = _building.Scale;
        float w = PixelThickness.Snap(inside.Width, scale);
        var edge = new Border(new BorderWidths(w, w, w, w), new Paint(inside.Color));
        _building.FillRect(box.X + border.Left + insetLeft, box.Y + border.Top + i, width, height, new Paint(default(Color)), inner, edge);

        // The second color, a ring just inside the first (as wide unless its own width is given), rounded by the radii less the first
        // ring's width.
        if (inside.Inside is { } second && (inside.InsideWidth ?? inside.Width) is > 0 and float written)
        {
            float w2 = MathF.Max(1, PixelThickness.Round((inside.Width + written) * scale) - PixelThickness.Round(inside.Width * scale)) / scale;
            var within = new CornerRadii(
                Math.Max(0, inner.TopLeft - w),
                Math.Max(0, inner.TopRight - w),
                Math.Max(0, inner.BottomRight - w),
                Math.Max(0, inner.BottomLeft - w)
            );
            var secondEdge = new Border(new BorderWidths(w2, w2, w2, w2), new Paint(second));
            float x = box.X + border.Left + insetLeft + w;
            float y = box.Y + border.Top + i + w;
            _building.FillRect(x, y, Math.Max(0, width - (2 * w)), Math.Max(0, height - (2 * w)), new Paint(default(Color)), within, secondEdge);
        }
    }

    // The ring of the strongest state of a node that sets one, or null.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private InnerRing? RingOf(NodeHandle handle)
    {
        ref UiNode node = ref _tree.Nodes.GetRef(handle);
        PseudoState state = node.Pseudo;
        if (node.Visual!.States is not { } styles)
        {
            return null;
        }

        // The group looks lie just under the node's own looks of the same states, as in DrawResolved, and are read the same way.
        GroupStyles? group = styles.Grouped ? styles.Group : null;
        PseudoState marked = group is null ? PseudoState.None : _tree.GroupStateOf(handle, group.Key);
        InnerRing? ring = null;
        PseudoState left = state | marked;
        foreach (PseudoState one in LookOrder)
        {
            if (left == PseudoState.None)
            {
                break;
            }

            left &= ~one;
            if ((marked & one) != 0 && group!.Of(one)?.InnerRing is { } fromGroup)
            {
                ring = fromGroup;
            }

            if ((state & one) != 0 && styles.Of(one)?.InnerRing is { } own)
            {
                ring = own;
            }
        }

        return ring;
    }

    // The ring of a leaf whose links take the focus, around the focused link for each piece of a line it is on (design §13.1,
    // "文書の表示", "フォーカスの輪", as Chromium's outline of an inline and WinUI's focus rectangles of a Hyperlink): the ring of its
    // states, or the link's text color 2 wide when they set none. The ring lies around the piece's glyphs, its width out at each
    // side, over the line's height.
    private void DrawLinkRing(NodeHandle handle, TextLeaf text, float left, float y, Color color)
    {
        int link = _window.Focus.Focused == handle ? _window.Focus.FocusedLink : -1;
        ShapingResult? result = text.Shaped?.Result;
        LineBreakCache? cache = text.LineBreaks;
        if (link < 0 || result is null || cache is null || cache.Committed < 0 || text.Ranges is not { } ranges)
        {
            return;
        }

        InnerRing ring = _tree.Nodes.GetRef(handle).Visual?.States is not null && RingOf(handle) is { } own ? own : default;
        if (ring.Width <= 0)
        {
            Color ink = color;
            foreach (PaintRun run in ranges.Paint)
            {
                if (run.Link == link)
                {
                    ink = Look(ranges, run).Color ?? color;
                    break;
                }
            }

            ring = new InnerRing(ink, 2);
        }

        LineLayoutResult layout = cache[cache.Committed].Layout;
        float top = y;
        foreach (LaidLine line in layout.Lines)
        {
            (float height, float _) = LayoutEngine.TextLine(text, result, line.Span);
            float x = left + text.LineLeft(line.Width);
            var pieces = new Pieces(layout.Glyphs.Slice(line.GlyphStart, line.GlyphCount), ranges.Paint, byFont: false);
            float from = float.NaN;
            float to = 0;
            while (pieces.Next(out int _, out int _, out PaintRun run, out float pieceLeft, out float pieceRight))
            {
                if (run.Link == link && pieceRight > pieceLeft)
                {
                    from = float.IsNaN(from) ? pieceLeft : from;
                    to = pieceRight;
                    continue;
                }

                DrawRingPiece(ring, x, top, height, ref from, to);
            }

            DrawRingPiece(ring, x, top, height, ref from, to);
            top += height;
        }
    }

    // One piece of a link's ring on a line, when one is open; it is closed.
    private void DrawRingPiece(in InnerRing ring, float x, float top, float height, ref float from, float to)
    {
        if (float.IsNaN(from))
        {
            return;
        }

        float w = ring.Width;
        var edge = new Border(new BorderWidths(w, w, w, w), new Paint(ring.Color));
        _building.FillRect(x + from - w, top, to - from + (2 * w), height, new Paint(default(Color)), default, edge);
        if (ring.Inside is { } second && (ring.InsideWidth ?? w) is > 0 and float w2)
        {
            var secondEdge = new Border(new BorderWidths(w2, w2, w2, w2), new Paint(second));
            _building.FillRect(x + from, top + w, to - from, Math.Max(0, height - (2 * w)), new Paint(default(Color)), default, secondEdge);
        }

        from = float.NaN;
    }

    private void DrawBox(BoxShadow? shadow, in CornerRadii radii, Paint? background, Paint? borderPaint, Edges border, Rect box)
    {
        if (shadow is { } cast)
        {
            _building.DrawShadow(box.X, box.Y, box.Width, box.Height, radii, cast);
        }

        bool hasBorder = borderPaint is not null && (border.Left > 0 || border.Top > 0 || border.Right > 0 || border.Bottom > 0);
        if (background is not null || hasBorder)
        {
            Paint fill = background ?? new Paint(default(Color));
            Border? edge = hasBorder ? new Border(new BorderWidths(border.Left, border.Top, border.Right, border.Bottom), borderPaint!.Value) : null;
            _building.FillRect(box.X, box.Y, box.Width, box.Height, fill, radii, edge);
        }
    }

    // Whether a trimmed text leaf's child is an inline object in the text its lines hid.
    private static bool TrimmedAway(TextLeaf leaf, NodeHandle child)
    {
        if (leaf.LineBreaks is not { Committed: >= 0 } cache)
        {
            return false;
        }

        TrimmedText trim = cache[cache.Committed].Trim;
        foreach (InlineObject inline in leaf.Ranges!.Inlines)
        {
            if (inline.Child == child)
            {
                return inline.Position >= trim.HiddenStart && inline.Position < trim.HiddenEnd;
            }
        }

        return false;
    }

    /// <summary>
    /// Draws the lines a text layout committed, from its box's top left (<see cref="DrawingContext.DrawText(TextLayout, float, float)"/>).
    /// </summary>
    /// <param name="layout">The text, whose layout committed its lines.</param>
    /// <param name="x">The left edge of the box, in logical pixels.</param>
    /// <param name="y">The top edge of the box, in logical pixels.</param>
    /// <param name="color">The color of the text.</param>
    /// <remarks>
    /// A text of one line keeps where it was drawn, so that a frame that draws it there again does not ask the atlas for its glyphs
    /// (design §5.0.3, "The places a text layout keeps").
    /// </remarks>
    internal void DrawLaidText(TextLayout layout, float x, float y, Color color)
    {
        TextLeaf text = layout.Leaf;
        bool under = HasShadows(text) && DrawUnderText(text, x, y, _building.ClipOfText());
        if (text.LineBreaks is not { Committed: >= 0 } cache || text.Selection is { IsEmpty: false } || text.Ranges is not null)
        {
            DrawText(text, x, y, color, _building.ClipOfText(), under);
            return;
        }

        LineBreakEntry entry = cache[cache.Committed];
        PlacedLine? placed = layout.Placed;
        GlyphCoverage coverage = _listText.Coverage;
        bool aliased = _listText.IsAliased;
        if (
            placed?.Atlas is not null
            && placed.BreakWidth == entry.Width
            && _building.TryDrawPlaced(
                placed,
                _atlas,
                x + text.LineLeft(placed.LineWidth) - placed.HangsLeft,
                y + placed.Baseline,
                color,
                coverage,
                aliased
            )
        )
        {
            return;
        }

        ReadOnlySpan<LaidLine> lines = entry.Layout.Lines;
        if (text.Shaped?.Result is not { } result || lines.Length != 1)
        {
            placed?.Forget();
            DrawText(text, x, y, color, _building.ClipOfText(), under);
            return;
        }

        LaidLine line = lines[0];
        (float height, float baseline) = LayoutEngine.TextLine(text, result, line.Span);
        float left = x + text.LineLeft(line.Width);
        Vector4 clip = _building.ClipOfText();
        VerifyLineOverhang(text);
        if (IsBeside(clip, left, y, left + line.Width, y + height) && IsLineBeside(clip, text, left, y, line.Width, height))
        {
            return;
        }

        left -= line.HangsLeft;
        placed ??= layout.Placed = new PlacedLine();
        placed.BreakWidth = entry.Width;
        placed.LineWidth = line.Width;
        placed.HangsLeft = line.HangsLeft;
        placed.Baseline = baseline;
        _building.DrawLineAndKeep(
            placed,
            entry.Layout.Glyphs.Slice(line.GlyphStart, line.GlyphCount),
            result.Runs,
            result.Styles,
            _atlas,
            left,
            y + placed.Baseline,
            color,
            coverage,
            aliased,
            Near(entry.Layout, 0, result, left, clip)
        );
    }

    // The lines of the width the layout committed, from the content box's top left, each at its baseline and its left edge.
    private void DrawText(TextLeaf text, float left, float y, Color color, in Vector4 clip) =>
        DrawText(text, left, y, color, clip, HasShadows(text) && DrawUnderText(text, left, y, clip));

    // The same, with what goes under the text (DrawUnderText) drawn already or not.
    private void DrawText(TextLeaf text, float left, float y, Color color, in Vector4 clip, bool under)
    {
        ShapingResult? result = text.Shaped?.Result;
        LineBreakCache? cache = text.LineBreaks;
        if (result is null || cache is null || cache.Committed < 0)
        {
            return;
        }

        VerifyLineOverhang(text);
        LineBreakEntry entry = cache[cache.Committed];
        LineLayoutResult layout = entry.Layout;

        // Only a trimmed leaf reads the range its lines hid (design §4.13).
        TrimmedText trim = cache.IsTrimmed ? entry.Trim : default;
        ReadOnlySpan<LaidGlyph> glyphs = layout.Glyphs;
        LeafSelection? selection = text.Selection is { IsEmpty: false } selected ? selected : null;
        float top = y;
        ReadOnlySpan<LaidLine> lines = layout.Lines;
        for (int i = 0; i < lines.Length; i++)
        {
            LaidLine line = lines[i];
            (float height, float baseline) = LayoutEngine.TextLine(text, result, line.Span);

            // Each line from its left edge, which the alignment places (design §4.12).
            float x = left + text.LineLeft(line.Width);
            if (IsBeside(clip, x, top, x + line.Width, top + height) && IsLineBeside(clip, text, x, top, line.Width, height))
            {
                top += height;
                continue;
            }

            // Its first glyph is left of that by what hangs there.
            x -= line.HangsLeft;
            GlyphWindow near = Near(layout, i, result, x, clip);

            // The last line of a text trimmed at its end holds the lines hidden after it too, behind its ellipsis (design §4.13).
            int reach = trim.Trimmed ? Math.Max(line.Span.End, trim.HiddenEnd) : line.Span.End;
            if (selection is not null && selection.Start < reach && selection.End > line.Span.Start)
            {
                ReadOnlySpan<LaidGlyph> on = glyphs.Slice(line.GlyphStart, line.GlyphCount);
                DrawSelected(text.Ranges, selection, result, trim, on, near, x, top, height, top + baseline, color, !under);
                top += height;
                continue;
            }

            if (text.Ranges is { } ranges)
            {
                DrawRanges(ranges, result, glyphs.Slice(line.GlyphStart, line.GlyphCount), near, x, top, height, top + baseline, color, !under);
                top += height;
                continue;
            }

            _building.DrawLine(
                glyphs.Slice(line.GlyphStart + near.Start, near.End - near.Start),
                result.GlyphRuns,
                result.GlyphStyles,
                _atlas,
                x,
                top + baseline,
                color,
                _listText.Coverage,
                _listText.IsAliased,
                near.Pen
            );
            top += height;
        }
    }
}
