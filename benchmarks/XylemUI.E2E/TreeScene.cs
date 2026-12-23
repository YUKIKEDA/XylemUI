using System.Diagnostics;
using XylemUI.Primitives;
using XylemUI.Text;
using XylemUI.Theme.Fluent;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.E2E;

// The frames scene (Scene.Build) as a UI tree drawn by WindowFrames (row V1b): the marker, the 1,000 rectangles as absolutely
// positioned boxes that move with the frame as the scene's do, and the line of text as a text leaf in the scene's font. A frame
// moves the boxes (SetStyle), lays the tree out, and changes the background of a hidden node, so that the frame draws although the
// moves are layout changes; then WindowFrames builds the display list from the tree. The target records when Draw and Present start
// and end, so that the draw stage's time is apart from the layout's. With hover (row V1c), the boxes stay where the first frame put
// them, each with a hovered background, and a frame moves the pointer from one box to another through the window's input instead:
// the frame is drawn for the hover's change of color alone, with no layout. The two boxes are the first two in the tree's order
// that the window's hit test gives at their own middles: where the boxes wrap depends on the window's logical size, and boxes 0
// and 1, which main aims at, can lie under a later box (at 798 x 599 box 674 covers box 1's middle, and half of the moves hovered
// box 674; row M1c, Issue #947). With scroll (row V2), the boxes are in a scroll container
// as large as the window, with a box far below that gives it room to scroll, and stay where the first frame put them; a frame
// changes the scroll position, which draws the boxes moved inside a clip with no layout (design §3.4.1). With a list (row P02e),
// the tree holds, in place of the boxes, a box as large as the window that scrolls vertically over 10,000 rows 20 high, made with
// VirtualFor ("virtual") or with For in a column ("for"); a frame scrolls it 7 more pixels, so that the virtualized list makes a row
// and takes one out about every third frame. Its layout time is the materialization stage's rounds with their layout passes. The list
// "sticky" (row B4, design §13.1, "The list and data group") is the virtualized one in groups of 100 whose first row stays at the
// viewport's start (VirtualOptions.StickyParent): every frame draws the header over the rows, and every 100th row pushes it out.
//
// The tree is the window core's of a hosted Scene (row PL1, design §6.0): its frames, its input, and the loop's scheduler are the
// ones an app's window has, and its WindowFrames tells the loop's scheduler of each present itself. The nodes hang under the core's
// root node, which takes the window's size, as the scene's own root did; the scene does not mount a root function. The frames stay
// run by the caller's own callback (Frames.Run, External.App), which runs RunFrame, so that the figures compare with the records
// made before the host (Issue #928).
internal sealed class TreeScene : IDisposable
{
    private readonly Scene _scene;
    private readonly WindowCore _core;
    private readonly UiTree _tree;
    private readonly NodeHandle _root;
    private readonly NodeHandle[] _boxes = new NodeHandle[Scene.Rectangles];
    private readonly NodeHandle _hidden;
    private readonly NodeHandle _marker;
    private readonly TimingTarget _target;
    private readonly WindowInput? _input;
    private readonly ScrollState? _scroll;
    private readonly ScopeHandle _listScope;
    private readonly ScopeHandle _barScope;
    private readonly NodeHandle _bar;
    private readonly ScopeHandle _avatarScope;
    private readonly NodeHandle _halos;
    private readonly NodeHandle _faces;
    private readonly ScopeHandle _tileScope;
    private readonly int _tilesDrawn;
    private readonly Signal<AvatarActivity> _activity = Signal.Create(AvatarActivity.Active);
    private readonly bool _list;
    private readonly int[] _targets = [-1, -1];
    private int _barsToggled;
    private int _avatarsToggled;
    private int _sinceToggle;

    public TreeScene(
        Scene scene,
        bool noText,
        bool hover = false,
        bool scroll = false,
        string list = "",
        bool bars = false,
        int avatars = 0,
        int tiles = 0,
        bool tileClip = true
    )
    {
        if (bars && !scroll && list.Length == 0)
        {
            throw new ArgumentException("The bars go on a box that scrolls: give --scroll or --list with --bars.", nameof(bars));
        }

        _scene = scene;
        _core = scene.Core ?? throw new ArgumentException("A tree scene draws in the host's window: make the scene with hosted.", nameof(scene));
        _target = scene.Timing ?? throw new ArgumentException("The host gave the core no timing target.", nameof(scene));
        _tree = _core.Tree;
        _root = _core.RootNode;
        _marker = Absolute(_root, 0, 0, 40, 40);
        _tree.SetBackground(_marker, new Paint(Scene.Marker));
        if (avatars > 0)
        {
            float s = scene.Window.ScaleFactor;
            (_avatarScope, _halos, _faces) = MountAvatars(avatars, scene.Renderer.Width / s, scene.Renderer.Height / s);
            _hidden = _tree.CreateNode(new LayoutStyle { Hidden = true });
            _tree.AppendChild(_root, _hidden);
            FirstFrame();
            return;
        }

        if (tiles > 0)
        {
            float s = scene.Window.ScaleFactor;
            _tileScope = MountTiles(tiles, scene.Renderer.Width / s, scene.Renderer.Height / s);
            _hidden = _tree.CreateNode(new LayoutStyle { Hidden = true });
            _tree.AppendChild(_root, _hidden);
            FirstFrame();
            _tilesDrawn = Unclip(_root, tileClip);
            if (!tileClip)
            {
                PresentOnResizePath();
            }

            return;
        }

        if (list.Length > 0)
        {
            _list = true;
            float s = scene.Window.ScaleFactor;
            (_scroll, _listScope) = MountList(list, scene.Renderer.Width / s, scene.Renderer.Height / s, bars);
            if (bars)
            {
                _bar = _tree.Nodes.GetRef(_tree.Nodes.GetRef(_root).LastChild).LastChild;
            }

            _hidden = _tree.CreateNode(new LayoutStyle { Hidden = true });
            _tree.AppendChild(_root, _hidden);
            FirstFrame();
            return;
        }

        NodeHandle parent = _root;
        if (scroll)
        {
            var all = LengthPercentageAuto.Px(0);
            parent = _tree.CreateNode(
                new LayoutStyle
                {
                    Position = Position.Absolute,
                    Inset = new EdgeInsets<LengthPercentageAuto>(all, all, all, all),
                    OverflowY = Overflow.Scroll,
                }
            );
            _tree.AppendChild(_root, parent);
            _ = Absolute(parent, 0, 2_000, 16, 16);
            _scroll = _tree.ScrollStateFor(parent);
            if (bars)
            {
                NodeHandle container = parent;
                _barScope = InScope(() => _ = Themed(() => new Element(_tree, container).ScrollBars(BarOptions())));
                _bar = _tree.Nodes.GetRef(container).LastChild;
            }
        }

        for (int i = 0; i < _boxes.Length; i++)
        {
            _boxes[i] = Absolute(parent, 0, 0, 16, 16);
            _tree.SetBackground(_boxes[i], new Paint((i & 1) == 0 ? Color.FromRgb(0xCC3333) : Color.FromRgb(0x33AA66)));
            if (hover)
            {
                _tree.SetHoveredStyle(_boxes[i], new PaintStyle { Background = Color.FromRgb(0xE8E8E8) });
            }
        }

        // The scene draws the line at the baseline 30; the leaf's top is its ascent above (the test font's 1160 in 1000 units per em).
        if (!noText)
        {
            NodeHandle line = _tree.CreateTextNode(
                Place(60, 30 - (24 * 1.16f), float.NaN, float.NaN),
                new TextStyle(FontRequest.Default, 24, TextLanguage.FromTag("ja"), float.NaN)
            );
            _tree.SetText(line, Scene.Line);
            _tree.SetTextColor(line, Color.FromRgb(0xE8E8E8));
            _tree.AppendChild(_root, line);
        }

        _hidden = _tree.CreateNode(new LayoutStyle { Hidden = true });
        _tree.AppendChild(_root, _hidden);
        if (hover)
        {
            _input = _core.Input;
            _ = Update(0);
        }
        else if (scroll)
        {
            _ = Update(0);
        }

        FirstFrame();
        if (hover)
        {
            ChooseTargets();
        }
    }

    public TimingTarget Target => _target;

    // With hover, the indexes in _boxes of the two boxes the moves aim at, in turn.
    public ReadOnlySpan<int> HoverTargets => _targets;

    // Draws the marker in Scene.PressedMarker after an odd number of key presses (the input measurement, row R3): a paint update
    // of the node, drawn by the next RunFrame.
    public void SetPressed(bool pressed) => _tree.SetBackground(_marker, new Paint(pressed ? Scene.PressedMarker : Scene.Marker));

    // With hover, the milliseconds the input took to deliver the frame's move.
    public double InputMilliseconds { get; private set; }

    // With hover, the moves after which the node the window's hit test gives at the move's point, in the display list the input
    // tested (WindowInput.HitAt: the frames' list, with no popup), was not hovered: the move did not reach the node under it
    // (.cursor/rules/bench.mdc, a scene checks each input).
    public int HoverMisses { get; private set; }

    // With hover, the moves whose point the hit test gives to a box other than the target (_boxes[_targets[frame & 1]]): a later
    // box in the tree's order lies over the target's middle and is the front-most region there (DisplayList.HitTestAt walks the
    // regions from the last). ChooseTargets picks targets that no box covers, so a run counts none; Frames throws when it does.
    // The index in _boxes of the first such box, or -1.
    public int HoverOnOtherBox { get; private set; }

    public int HoverOtherBoxIndex { get; private set; } = -1;

    // The accessibility stage (design §2.10), which the scene runs before the frame and times on its own, so that build_ms keeps
    // what it timed on main's direct window, where the tree has no accessibility tree (PL1-e2e, "計測の後の調べ"; Issue #928). The
    // stage in the frame after it finds no mark and returns. Returns the milliseconds.
    public double UpdateAccessibility()
    {
        long start = Stopwatch.GetTimestamp();
        _tree.UpdateAccessibility();
        return Stopwatch.GetElapsedTime(start).TotalMilliseconds;
    }

    // The number of times the window's own display list was built, the first frame's and the synchronous resizes' included.
    public int MainBuilds => _core.Frames.MainBuilds;

    // Moves the boxes as Scene.Build moves the rectangles, and lays the tree out; returns the milliseconds of the layout pass. With
    // hover after the first frame, moves the pointer over the first box or the second instead, which changes the hover.
    public double Update(int frame)
    {
        ToggleBars(frame);
        if (!_halos.IsNone)
        {
            ToggleAvatars(frame);
            _tree.SetBackground(_hidden, new Paint((frame & 1) == 0 ? Color.FromRgb(0x000000) : Color.FromRgb(0xFFFFFF)));
            long avatarStart = Stopwatch.GetTimestamp();
            LayoutEngine.RunLayoutPass(_tree);
            return Stopwatch.GetElapsedTime(avatarStart).TotalMilliseconds;
        }

        if (!_tileScope.IsNone)
        {
            _tree.SetBackground(_hidden, new Paint((frame & 1) == 0 ? Color.FromRgb(0x000000) : Color.FromRgb(0xFFFFFF)));
            long tileStart = Stopwatch.GetTimestamp();
            LayoutEngine.RunLayoutPass(_tree);
            return Stopwatch.GetElapsedTime(tileStart).TotalMilliseconds;
        }

        if (_list && _scroll is not null)
        {
            float range = Math.Max(1, _scroll.MaxOffsetValue.Y);
            _ = _scroll.SetOffset(new System.Numerics.Vector2(0, (frame * 7) % range));
            long listStart = Stopwatch.GetTimestamp();
            for (int round = 0; round <= 32 && _tree.Materialize(round); round++)
            {
                LayoutEngine.RunLayoutPass(_tree);
            }

            LayoutEngine.RunLayoutPass(_tree);
            _tree.PublishLayoutValues();
            double ms = Stopwatch.GetElapsedTime(listStart).TotalMilliseconds;
            _tree.SetBackground(_hidden, new Paint((frame & 1) == 0 ? Color.FromRgb(0x000000) : Color.FromRgb(0xFFFFFF)));
            return ms;
        }

        if (_input is not null && frame > 0)
        {
            NodeHandle target = _boxes[_targets[frame & 1]];
            (int x, int y) = Middle(target);
            var move = new PointerInput(
                PointerInputKind.Move,
                x,
                y,
                PointerButton.None,
                PointerButtons.None,
                KeyModifiers.None,
                0,
                TimeSpan.Zero,
                PointerType.Mouse
            );
            long started = Stopwatch.GetTimestamp();
            _input.Handle(move);
            InputMilliseconds = Stopwatch.GetElapsedTime(started).TotalMilliseconds;
            NodeHandle hit = _core.Frames.List.HitTest(move.X, move.Y);
            if (hit.IsNone || !Hovered(hit))
            {
                HoverMisses++;
            }

            if (hit != target)
            {
                NoteOtherBox(hit);
            }

            return 0;
        }

        // A new position each frame, within the room the far box gives: no box moves in the layout.
        if (_scroll is not null && frame > 0)
        {
            _ = _scroll.SetOffset(new System.Numerics.Vector2(0, (frame * 3) % 1_000));
            long layoutStart = Stopwatch.GetTimestamp();
            LayoutEngine.RunLayoutPass(_tree);
            return Stopwatch.GetElapsedTime(layoutStart).TotalMilliseconds;
        }

        float scale = _scene.Window.ScaleFactor;
        int width = (int)(_scene.Renderer.Width / scale);
        int height = (int)(_scene.Renderer.Height / scale);
        for (int i = 0; i < _boxes.Length; i++)
        {
            float x = ((i * 37) + (frame * 3)) % Math.Max(1, width - 20);
            float y = 50 + ((i * 11) % Math.Max(1, height - 70));
            _tree.SetStyle(_boxes[i], Place(x, y, 16, 16));
        }

        _tree.SetBackground(_hidden, new Paint((frame & 1) == 0 ? Color.FromRgb(0x000000) : Color.FromRgb(0xFFFFFF)));
        long start = Stopwatch.GetTimestamp();
        LayoutEngine.RunLayoutPass(_tree);
        return Stopwatch.GetElapsedTime(start).TotalMilliseconds;
    }

    public void RunFrame() => _core.Frames.RunFrame();

    // Sends the tree's own requests for a frame to the caller's frame callback, which runs RunFrame, in place of the window core's
    // WindowFrames.RunFrame. The window's scheduler holds one callback, and a request of the tree made between two frames (a key
    // that changes the marker, a click, an activation) replaced the callback that animates the scene, which then drew only when
    // something asked (PR #943's measurement of `app --tree`). On main the tree's frames had a scheduler of their own that did
    // nothing, so every frame was the callback's; this keeps that. The window core's other requests (a touchpad's gesture, a
    // window shown again) still go to WindowFrames.
    public void SendFrameRequestsTo(Action callback)
    {
        IFrameScheduler scheduler = _scene.HostWindow!.FrameScheduler;
        _tree.FrameNeeded = () => scheduler.RequestFrame(callback);
    }

    // Counts a move whose point the hit test gave to a node other than the target, and keeps the index of the first such box.
    private void NoteOtherBox(NodeHandle hit)
    {
        HoverOnOtherBox++;
        if (HoverOtherBoxIndex >= 0)
        {
            return;
        }

        for (int i = 0; i < _boxes.Length; i++)
        {
            if (_boxes[i] == hit)
            {
                HoverOtherBoxIndex = i;
                return;
            }
        }
    }

    // Picks the two boxes the moves aim at: the first two in the tree's order whose middle the hit test of the first frame's list,
    // the one the input tests, gives to the box itself. Worked out from the boxes' places in logical pixels, they are boxes 0 and 1,
    // main's targets, at 800 x 600, and boxes 0 and 21 at 798 x 599.
    private void ChooseTargets()
    {
        int found = 0;
        for (int i = 0; i < _boxes.Length && found < _targets.Length; i++)
        {
            (int x, int y) = Middle(_boxes[i]);
            if (_core.Frames.List.HitTest(x, y) == _boxes[i])
            {
                _targets[found++] = i;
            }
        }

        if (found < _targets.Length)
        {
            throw new InvalidOperationException($"The hover scene found {found} boxes that no other box covers at their middles; it needs 2.");
        }
    }

    // The point a move to a box goes to, in physical pixels: the middle of the 16 x 16 box.
    private (int X, int Y) Middle(NodeHandle box)
    {
        float pixels = _scene.Window.ScaleFactor;
        Rect rect = _tree.GetRect(box);
        return ((int)((rect.X + 8) * pixels), (int)((rect.Y + 8) * pixels));
    }

    private bool Hovered(NodeHandle node) => (_tree.Nodes.GetRef(node).Pseudo & PseudoState.Hovered) != 0;

    // One frame on the synchronous resize path at the window's size, through the window core's Resize as the host's WM_SIZE calls
    // it, without the message and the swap chain's resize (design §2.11.1; the WM_SIZE path is HostResize's).
    public void PresentOnResizePath()
    {
        float scale = _scene.Window.ScaleFactor;
        _core.Resize(new Size(_scene.Renderer.Width / scale, _scene.Renderer.Height / scale), scale);
    }

    public void Dispose()
    {
        if (_list)
        {
            Scope.Dispose(_listScope);
        }

        if (!_barScope.IsNone)
        {
            Scope.Dispose(_barScope);
        }

        if (!_avatarScope.IsNone)
        {
            Scope.Dispose(_avatarScope);
        }

        if (!_tileScope.IsNone)
        {
            Scope.Dispose(_tileScope);
        }
    }

    // With --bars, whether this frame drew the bars: 1 drawn, 2 hidden (the bar's root hidden from the layout, so that the draw
    // stage skips it), 0 for the two frames after a change, which the comparison leaves out, and for a scene with no bars.
    public int BarsPhase =>
        _bar.IsNone || _sinceToggle < 2 ? 0
        : (_barsToggled & 1) == 0 ? 1
        : 2;

    // Hides the bars every 60 frames and shows them again 60 frames later, so that the frames with and without them alternate in
    // one process, in blocks, against the same layout of memory (design §13.1, "The scroll group", "Measures" 2).
    private void ToggleBars(int frame)
    {
        if (_bar.IsNone)
        {
            return;
        }

        _sinceToggle++;
        if (frame == 0 || frame % 60 != 0)
        {
            return;
        }

        _barsToggled++;
        _sinceToggle = 0;
        LayoutStyle style = _tree.Nodes.GetRef(_bar).Layout.Style;
        _tree.SetStyle(_bar, style with { Hidden = (_barsToggled & 1) != 0 });
    }

    // With --avatars, whether this frame drew the avatars with their halos: 1 with them, 2 the same avatars with no activity and
    // so no halo, 0 for the two frames after a change, which the comparison leaves out, and for a scene with no avatars.
    public int AvatarPhase =>
        _halos.IsNone || _sinceToggle < 2 ? 0
        : (_avatarsToggled & 1) == 0 ? 1
        : 2;

    // Every 60 frames hides the avatars with halos and shows the ones without, or back (design §13.1, "そのほかの組"): the two
    // forms alternate in one process against the same layout of memory, as --bars does. Every 30 frames the activity changes
    // between Active and Unset, so that the halos move all the time: their margin over durationUltraSlow (500 ms, 30 frames at
    // 60 Hz) and their opacity over durationSlower. Unset, not Inactive, keeps the root's scale and opacity still, so that the
    // difference is the halo's alone.
    private void ToggleAvatars(int frame)
    {
        _sinceToggle++;
        if (frame == 0)
        {
            return;
        }

        if (frame % 30 == 0)
        {
            _activity.Set(_activity.Get() == AvatarActivity.Active ? AvatarActivity.Unset : AvatarActivity.Active);
        }

        if (frame % 60 != 0)
        {
            return;
        }

        _avatarsToggled++;
        _sinceToggle = 0;
        bool plain = (_avatarsToggled & 1) != 0;
        _tree.SetStyle(_halos, _tree.Nodes.GetRef(_halos).Layout.Style with { Hidden = plain });
        _tree.SetStyle(_faces, _tree.Nodes.GetRef(_faces).Layout.Style with { Hidden = !plain });
    }

    // The avatars of --avatars, in a scope of their own under the root: `count` Fluent avatars of size 32 with initials and a
    // presence badge at row R11's places (Scene.BuildAvatars, docs/benchmarks/r11-clip-out.md), standing still, twice: once with
    // the activity and the ring (the halos) and once with no activity, hidden. Dark Fluent and English, as the bars.
    private (ScopeHandle Scope, NodeHandle Halos, NodeHandle Faces) MountAvatars(int count, float width, float height)
    {
        NodeHandle halos = Group(hidden: false);
        NodeHandle faces = Group(hidden: true);
        ScopeHandle scope = InScope(() =>
            _ = Themed(() =>
            {
                for (int i = 0; i < count; i++)
                {
                    float x = (i * 37) % Math.Max(1, width - 40);
                    float y = 50 + ((i * 11) % Math.Max(1, height - 90));
                    var plain = new AvatarOptions { Name = "Anna Bell", Presence = Signal.Create(PresenceStatus.Available) };
                    _tree.AppendChild(halos, Elements.Box(Fluent.Avatar(plain with { Activity = _activity })).Absolute(x, y).Node);
                    _tree.AppendChild(faces, Elements.Box(Fluent.Avatar(plain)).Absolute(x, y).Node);
                }

                return default;
            })
        );
        return (scope, halos, faces);
    }

    // With --tiles, the tiles the grid drew: the clipped tile roots it found (Unclip).
    public int TilesDrawn => _tilesDrawn;

    // The grid of --tiles (row B4's 13a, the tile's rounded clip): a Fluent GridView of `count` tiles, dark, 10 a line, whose lines
    // fit the window so that every tile is made and drawn, each a picture (a dark box 0.7 of the tile with a lighter band under it,
    // as the golden's "Dark" tile), every fifth one selected, so that its frame and inner line draw too.
    private ScopeHandle MountTiles(int count, float width, float height)
    {
        int lines = (count + 9) / 10;
        float extent = MathF.Floor((height - 50 - ((lines - 1) * 4)) / lines);
        var items = new int[count];
        var selection = new SelectionModel<int>(SelectionMode.Multiple);
        for (int i = 0; i < count; i++)
        {
            items[i] = i;
            if (i % 5 == 0)
            {
                selection.Select(i);
            }
        }

        NodeHandle root = _root;
        return InScope(() =>
            _ = Themed(() =>
            {
                Element grid = Fluent
                    .GridView(
                        Signal.Create<IReadOnlyList<int>>(items),
                        i => i,
                        selection,
                        _ =>
                            Elements.Column(
                                Elements.Box().Height(extent * 0.7f).Background(new Paint(Color.FromRgb(0x202020))),
                                Elements.Box().Height(extent * 0.3f).Background(new Paint(Color.FromRgb(0x5A6B7C)))
                            ),
                        new TileLayout
                        {
                            Columns = 10,
                            TileExtent = extent,
                            MainSpacing = 4,
                            CrossSpacing = 4,
                        }
                    )
                    .Absolute(0, 50)
                    .Width(width)
                    .Height(height - 50);
                _tree.AppendChild(root, grid.Node);
                return default;
            })
        );
    }

    // Counts the tile roots under a node, the boxes that clip on both axes and do not scroll, and with `clip` false turns their
    // clip off, so that the same grid draws with no rounded clip per tile.
    private int Unclip(NodeHandle handle, bool clip)
    {
        int found = 0;
        ref UiNode node = ref _tree.Nodes.GetRef(handle);
        LayoutStyle style = node.Layout.Style;
        if (style.OverflowX == Overflow.Clip && style.OverflowY == Overflow.Clip && !style.IsScrollContainer)
        {
            found++;
            if (!clip)
            {
                _tree.SetStyle(handle, style with { OverflowX = Overflow.Visible, OverflowY = Overflow.Visible });
            }
        }

        for (NodeHandle child = _tree.Nodes.GetRef(handle).FirstChild; !child.IsNone; child = _tree.Nodes.GetRef(child).NextSibling)
        {
            found += Unclip(child, clip);
        }

        return found;
    }

    private NodeHandle Group(bool hidden)
    {
        var all = LengthPercentageAuto.Px(0);
        NodeHandle group = _tree.CreateNode(
            new LayoutStyle
            {
                Position = Position.Absolute,
                Inset = new EdgeInsets<LengthPercentageAuto>(all, all, all, all),
                Hidden = hidden,
            }
        );
        _tree.AppendChild(_root, group);
        return group;
    }

    // The Fluent bars that always show: expanded, with the track and the arrows, which every frame draws.
    private static ScrollBarOptions BarOptions() => Fluent.ScrollBarOptions(ScrollBarVisibility.Always);

    // Makes the elements under the dark Fluent theme and the English strings, which the bars read.
    private static Element Themed(Func<Element> body)
    {
        Signal<FluentTheme> theme = Signal.Create(FluentTheme.Create(ThemeVariant.Dark, Density.Standard, null));
        return Localization.Provide(Signal.Create(CldrLocales.En), () => FluentTheme.Current.Provide(theme, body));
    }

    // Runs the work in a new scope of the tree, as a window's root function would.
    private ScopeHandle InScope(Action work)
    {
        UiTree.Current = _tree;
        try
        {
            return Scope.Create(work);
        }
        finally
        {
            UiTree.Current = null;
        }
    }

    // The first frame as the window core's Mount runs it after the root function (design §6.0, "The order of creation", step 7):
    // the frame the new nodes asked for is cancelled, and the frame runs at once on the synchronous resize path; then assistive
    // technology that asked while the window showed gets the tree.
    private void FirstFrame()
    {
        _scene.HostWindow!.FrameScheduler.CancelFrame();
        PresentOnResizePath();
        _scene.HostWindow.RootMounted();
    }

    private static LayoutStyle Place(float x, float y, float width, float height) =>
        new()
        {
            Position = Position.Absolute,
            Inset = new EdgeInsets<LengthPercentageAuto>(
                LengthPercentageAuto.Px(x),
                LengthPercentageAuto.Px(y),
                LengthPercentageAuto.Auto,
                LengthPercentageAuto.Auto
            ),
            Width = float.IsNaN(width) ? Length.Auto : Length.Px(width),
            Height = float.IsNaN(height) ? Length.Auto : Length.Px(height),
        };

    // The box that scrolls over 10,000 rows, in a scope of its own, put under the root: a virtualized list, or For in a column.
    private (ScrollState Scroll, ScopeHandle Scope) MountList(string list, float width, float height, bool bars)
    {
        IReadOnlySignal<IReadOnlyList<int>> items = Signal.Create<IReadOnlyList<int>>([.. Enumerable.Range(0, 10_000)]);
        var state = new VirtualListState();
        Element box = default;
        UiTree.Current = _tree;
        ScopeHandle scope;
        try
        {
            scope = Scope.Create(() =>
            {
                // A row's key is its item, so the item of a row never changes and one read is the row's color (XYLEM110).
#pragma warning disable XYLEM110
                Element Row(IReadOnlySignal<int> item) =>
                    Elements.Box().Height(20).Background(new Paint((item.Get() & 1) == 0 ? Color.FromRgb(0xCC3333) : Color.FromRgb(0x33AA66)));
#pragma warning restore XYLEM110
                VirtualOptions? options =
                    list == "sticky" ? new VirtualOptions { StickyParent = static i => i % 100 == 0 ? -1 : i - (i % 100) } : null;
                Element Box() =>
                    list is "virtual" or "sticky"
                        ? Elements
                            .Box()
                            .Width(width)
                            .Height(height)
                            .Overflow(Overflow.Visible, Overflow.Scroll)
                            .VirtualFor(items, static i => i, Row, state, options)
                        : Elements.ScrollView(Elements.Column().For(items, static i => i, Row), state.Scroll).Width(width).Height(height);
                box = bars ? Themed(() => Box().ScrollBars(BarOptions())) : Box();
                _tree.AppendChild(_root, box.Node);
            });
        }
        finally
        {
            UiTree.Current = null;
        }

        return (state.Scroll, scope);
    }

    private NodeHandle Absolute(NodeHandle parent, float x, float y, float width, float height)
    {
        NodeHandle node = _tree.CreateNode(Place(x, y, width, height));
        _tree.AppendChild(parent, node);
        return node;
    }

    // What the host gives the window core as its target (Win32PlatformApp.WrapTarget): passes the draws and presents on to the
    // renderer, and records when the last Draw and Present started and ended, and how many presents passed.
    internal sealed class TimingTarget(IRenderTarget inner) : IRenderTarget
    {
        public long DrawStart { get; private set; }

        public long DrawEnd { get; private set; }

        public long PresentEnd { get; private set; }

        public int Presents { get; private set; }

        public void Draw(ReadOnlySpan<DisplayList> lists, Color clearColor, GlyphAtlas atlas, TextureCache images)
        {
            DrawStart = Stopwatch.GetTimestamp();
            inner.Draw(lists, clearColor, atlas, images);
            DrawEnd = Stopwatch.GetTimestamp();
        }

        public void CaptureInto(DisplayList list, ImageHandle image, Color clearColor, GlyphAtlas atlas, TextureCache images) =>
            inner.CaptureInto(list, image, clearColor, atlas, images);

        public void Present()
        {
            inner.Present();
            PresentEnd = Stopwatch.GetTimestamp();
            Presents++;
        }
    }
}
