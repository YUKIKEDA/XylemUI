using System.Numerics;
using XylemUI.Testing;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;

namespace XylemUI.Primitives.Tests;

// The scroll bar (row B10, design §13.1, "The scroll group") in a headless window of 800 × 600, on the virtual clock. Unless a test
// says otherwise, a scroll view of 200 × 200 at the top left holds a box 800 high, so the largest position is 600, and gets its bars
// from ScrollBars: the vertical bar is 12 wide at x = 188 (the pointer's x of 194 is on it), its track is 200 long, the thumb 50
// (a quarter), and the room the thumb moves in 150, so the thumb's start is a quarter of the position. A step of the remarks that
// pumps a time runs it as frames 10 ms apart (Frames), as the repeats run on the window's frames.
public sealed class ScrollBarTests
{
    private const int BarX = 194;
    private static readonly TimeSpan Ms = TimeSpan.FromMilliseconds(1);
    private static readonly TimeSpan Frame = 10 * Ms;
    private static readonly ScrollBarOptions Always = new() { Visibility = ScrollBarVisibility.Always };
    private static readonly ScrollBarOptions AutoHide = new() { Visibility = ScrollBarVisibility.AutoHide };

    /// <summary>
    /// The thumb's drawn length is the viewport's share of the content, and its place the position's share of the room it moves in; a
    /// scroll moves it with a transform and asks for no layout, from the app and from the wheel. The thumb is laid out at its
    /// smallest length (row R14).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The scene, with a bar that always shows.
    ///
    /// Steps:
    /// - Read the thumb's drawn box, its layout's box, and its place. Scroll to (0, 300); read whether a layout is asked for and the
    ///   thumb's place. Run the frame. Send a wheel of (0, 100) over the content; read the same; settle. Make the box 1,000 high
    ///   (largest position 800), the position kept at 400; settle; read the thumb's drawn length, its layout's length, and its place.
    ///
    /// Expected:
    /// - The thumb is drawn at (0, 0, 12, 50) in the track and laid out at (0, 0, 12, 30), at 0. After the scroll, no layout is asked
    ///   for and the thumb is at 75; after the wheel, none either and it is at 100. After the range changed, the thumb is drawn 40
    ///   long (a fifth), still laid out 30 long, and at 80 (400 of 800 of the room of 160), with no change of the position.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Thumb_SharesTheRange_AndMovesWithNoLayout()
    {
        await using Scene scene = await Scene.StartAsync(Always);
        Rect box = scene.Drawn(scene.Thumb);
        Rect laid = scene.Rect(scene.Thumb);
        float first = scene.ThumbAt();

        scene.State.ScrollTo(new Vector2(0, 300));
        bool layoutAfterScroll = scene.App.Tree.MainWindow.LayoutRoots.Count > 0;
        float afterScroll = scene.ThumbAt();
        _ = scene.App.PumpAndSettle();
        scene.Wheel(100, 100, 100);
        bool layoutAfterWheel = scene.App.Tree.MainWindow.LayoutRoots.Count > 0;
        float afterWheel = scene.ThumbAt();
        _ = scene.App.PumpAndSettle();
        _ = scene.Content.Height(1000);
        _ = scene.App.PumpAndSettle();

        Assert.Equal(new Rect(0, 0, 12, 50), box);
        Assert.Equal(new Rect(0, 0, 12, 30), laid);
        Assert.Equal(0, first);
        Assert.False(layoutAfterScroll);
        Assert.Equal(75, afterScroll);
        Assert.False(layoutAfterWheel);
        Assert.Equal(100, afterWheel);
        Assert.Equal((40f, 30f, 80f), (scene.Drawn(scene.Thumb).Height, scene.Rect(scene.Thumb).Height, scene.ThumbAt()));
    }

    /// <summary>
    /// A change of the range lays out no node of the bar: the thumb's length is written as its drawn size, which marks the paint and
    /// the hit test alone (row R14), and the track's new length after a layout writes it too.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The scene, with a bar that always shows, settled; a record of the nodes whose layout runs, and of the bar's nodes (the bar
    ///   and its descendants).
    ///
    /// Steps:
    /// - Make the box 1,000 high; settle; read the thumb's drawn length and the bar's nodes the layout ran. Then make the scroll box
    ///   300 high; settle; read the thumb's drawn length.
    ///
    /// Expected:
    /// - The layout ran for the box and ran for no node of the bar; the thumb is drawn 40 long, a fifth of the track of 200. After the
    ///   scroll box grew, the thumb is drawn 90 long, 0.3 of the track of 300.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task RangeChange_LaysOutNoNodeOfTheBar()
    {
        await using Scene scene = await Scene.StartAsync(Always);
        UiTree tree = scene.App.Tree;
        NodeHandle bar = tree.Nodes.GetRef(tree.Nodes.GetRef(scene.Thumb.Node).Parent).Parent;
        var barNodes = new HashSet<NodeHandle>();
        Collect(tree, bar, barNodes);
        var ran = new List<NodeHandle>();
        tree.LayoutRunHook = ran.Add;

        _ = scene.Content.Height(1000);
        _ = scene.App.PumpAndSettle();
        float shorter = scene.Drawn(scene.Thumb).Height;
        bool contentRan = ran.Contains(scene.Content.Node);
        List<NodeHandle> barRan = [.. ran.Where(barNodes.Contains)];
        tree.LayoutRunHook = null;
        _ = scene.Scroll.Height(300);
        _ = scene.App.PumpAndSettle();

        Assert.True(contentRan);
        Assert.Empty(barRan);
        Assert.Equal(40, shorter);
        Assert.Equal(90, scene.Drawn(scene.Thumb).Height);
    }

    private static void Collect(UiTree tree, NodeHandle node, HashSet<NodeHandle> into)
    {
        _ = into.Add(node);
        for (NodeHandle child = tree.Nodes.GetRef(node).FirstChild; !child.IsNone; child = tree.Nodes.GetRef(child).NextSibling)
        {
            Collect(tree, child, into);
        }
    }

    /// <summary>
    /// The thumb is no shorter than its smallest length, 30 by default and the options' value when given.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The scene with a box 100,000 high, whose viewport's share of the track is 0.4 px; a bar that always shows, with the default
    ///   options and with a smallest length of 10.
    ///
    /// Steps:
    /// - Read the thumb's length.
    ///
    /// Expected:
    /// - 30, then 10.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Thumb_KeepsItsSmallestLength()
    {
        float defaulted;
        await using (Scene scene = await Scene.StartAsync(Always, contentHeight: 100_000))
        {
            defaulted = scene.Drawn(scene.Thumb).Height;
        }

        await using Scene given = await Scene.StartAsync(Always with { MinThumbLength = 10 }, contentHeight: 100_000);

        Assert.Equal(30, defaulted);
        Assert.Equal(10, given.Drawn(given.Thumb).Height);
    }

    /// <summary>
    /// Dragging the thumb keeps the point pressed in it under the pointer and writes the pointer's share of the room times the
    /// largest position of that moment, so a range that changes during the drag keeps the thumb under the pointer; the position
    /// is written as the scroll bar's.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The scene, with a bar that always shows; the sources of Scrolled are recorded.
    ///
    /// Steps:
    /// - Press the thumb at y = 25, 25 below its start; move to y = 100; read the position. Make the box 1,200 high (largest position
    ///   1,000, thumb 33.3, room 166.7) and settle. Move to (100, 110), off the bar, which holds the pointer; read the position;
    ///   settle; read the thumb's place; release.
    ///
    /// Expected:
    /// - 300 (the thumb's start at 75 is half the room of 150). 510 (85 of 166.7 times 1,000), and the thumb at 85: 25 above the
    ///   pointer, as pressed. Every notice is the scroll bar's.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Drag_KeepsTheGrabPoint_AndMapsToTheLargestPositionOfTheMoment()
    {
        await using Scene scene = await Scene.StartAsync(Always);
        var sources = new List<ScrollSource>();
        scene.State.Scrolled += sources.Add;

        scene.App.Pointer.Move(BarX, 25);
        scene.App.Pointer.Down();
        scene.App.Pointer.Move(BarX, 100);
        float first = scene.State.Offset.Get().Y;
        _ = scene.Content.Height(1200);
        _ = scene.App.PumpAndSettle();
        scene.App.Pointer.Move(100, 110);
        float second = scene.State.Offset.Get().Y;
        _ = scene.App.PumpAndSettle();
        float thumb = scene.ThumbAt();
        scene.App.Pointer.Up();
        _ = scene.App.PumpAndSettle();

        Assert.Equal(300, first);
        Assert.Equal(510, second, 0.01f);
        Assert.Equal(85, thumb, 0.01f);
        Assert.NotEmpty(sources);
        Assert.All(sources, source => Assert.Equal(ScrollSource.ScrollBar, source));
    }

    /// <summary>
    /// A press on the track below the thumb moves a page, 0.8 times the viewport, at once, repeats after the key repeat delay and then
    /// every 50 ms, stops when the thumb reaches the pointer, and goes on after the delay when the pointer is past the thumb again.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The scene, with a bar that always shows; the headless key repeat delay of 300 ms.
    ///
    /// Steps:
    /// - Press the track at y = 150, reading the position; run frames for 290 ms, 10 ms, 50 ms, and 1 s, reading it after each. Move
    ///   to y = 190; run frames for 290 ms and 10 ms, reading it; release; run frames for 1 s.
    ///
    /// Expected:
    /// - 160 at the press (thumb 40 to 90); 160, 320 (80 to 130), 480 (120 to 170, over the pointer), and 480 still. Then 480 and 600,
    ///   the end; 600 after the release.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Track_PagesTowardThePointer_RepeatsAndStopsAtTheThumb()
    {
        await using Scene scene = await Scene.StartAsync(Always);
        var seen = new List<float>();

        scene.App.Pointer.Move(BarX, 150);
        scene.App.Pointer.Down();
        seen.Add(scene.State.Offset.Get().Y);
        foreach (int ms in new[] { 290, 10, 50, 1000 })
        {
            Frames(scene.App, ms * Ms);
            seen.Add(scene.State.Offset.Get().Y);
        }

        scene.App.Pointer.Move(BarX, 190);
        foreach (int ms in new[] { 290, 10 })
        {
            Frames(scene.App, ms * Ms);
            seen.Add(scene.State.Offset.Get().Y);
        }

        scene.App.Pointer.Up();
        Frames(scene.App, TimeSpan.FromSeconds(1));
        _ = scene.App.PumpAndSettle();

        Assert.Equal([160, 160, 320, 480, 480, 480, 600], seen);
        Assert.Equal(600, scene.State.Offset.Get().Y);
    }

    /// <summary>
    /// A press on the track above the thumb pages back, and repeats until the start.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The scene, with a bar that always shows, scrolled to the end (thumb 150 to 200).
    ///
    /// Steps:
    /// - Press the track at y = 20; read the position; run frames for 300 ms, 50 ms, and 50 ms, reading it after each; release.
    ///
    /// Expected:
    /// - 440, 280, 120, and 0.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Track_AboveTheThumb_PagesBack()
    {
        await using Scene scene = await Scene.StartAsync(Always);
        scene.State.ScrollTo(new Vector2(0, 600));
        _ = scene.App.PumpAndSettle();
        var seen = new List<float>();

        scene.App.Pointer.Move(BarX, 20);
        scene.App.Pointer.Down();
        seen.Add(scene.State.Offset.Get().Y);
        foreach (int ms in new[] { 300, 50, 50 })
        {
            Frames(scene.App, ms * Ms);
            seen.Add(scene.State.Offset.Get().Y);
        }

        scene.App.Pointer.Up();
        _ = scene.App.PumpAndSettle();

        Assert.Equal([440, 280, 120, 0], seen);
    }

    /// <summary>
    /// An arrow moves the position 50 px at once and repeats while held, first after the OS's key repeat delay, read at each press,
    /// then every 50 ms whatever the key repeat's interval; it does not repeat while the pointer is off it, and starts again after the
    /// delay when the pointer comes back.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The scene, with a bar that always shows and arrows 12 long at both ends (end arrow at y = 188 to 200).
    ///
    /// Steps:
    /// - Press the end arrow; read the position; run frames for 290 ms, 10 ms, and 50 ms, reading it after each. Move off the arrow to
    ///   y = 150; run frames for 200 ms; read. Move back; run frames for 290 ms and 10 ms, reading; release; run frames for 500 ms;
    ///   read. Set the key repeat to 500 ms and 30 ms; press the start arrow; run frames for 490 ms, 10 ms, 40 ms, and 10 ms, reading
    ///   the position after the press and each; release.
    ///
    /// Expected:
    /// - 50, 50, 100, 150; 150; 150, 200; 200. Then 150, 150, 100, 100 (no repeat 30 ms after the first), 50.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Arrows_Move50_AndRepeatAfterTheKeyDelayEvery50Ms()
    {
        await using Scene scene = await Scene.StartAsync(Always with { Arrow = static (_, _) => Box().Height(12) });
        var seen = new List<float>();
        void Read() => seen.Add(scene.State.Offset.Get().Y);

        scene.App.Pointer.Move(BarX, 194);
        scene.App.Pointer.Down();
        Read();
        foreach (int ms in new[] { 290, 10, 50 })
        {
            Frames(scene.App, ms * Ms);
            Read();
        }

        scene.App.Pointer.Move(BarX, 150);
        Frames(scene.App, 200 * Ms);
        Read();
        scene.App.Pointer.Move(BarX, 194);
        foreach (int ms in new[] { 290, 10 })
        {
            Frames(scene.App, ms * Ms);
            Read();
        }

        scene.App.Pointer.Up();
        Frames(scene.App, 500 * Ms);
        Read();

        scene.App.SetKeyboardRepeat(new KeyboardRepeat(500 * Ms, 30 * Ms));
        scene.App.Pointer.Move(BarX, 6);
        scene.App.Pointer.Down();
        Read();
        foreach (int ms in new[] { 490, 10, 40, 10 })
        {
            Frames(scene.App, ms * Ms);
            Read();
        }

        scene.App.Pointer.Up();
        _ = scene.App.PumpAndSettle();

        Assert.Equal([50, 50, 100, 150, 150, 150, 200, 200, 150, 150, 100, 100, 50], seen);
    }

    /// <summary>
    /// On a container that snaps (design §3.4.1, "スナップ", question 56), the thumb goes to the nearer border when it is released,
    /// and an arrow's and the track's step go to the next border; each move is the scroll bar's.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The scene, with a bar that always shows and arrows 12 long at both ends, its box given a snap of no interval (borders every
    ///   200, the viewport's height; largest position 600); the sources of Scrolled are recorded.
    ///
    /// Steps:
    /// - Press the thumb 13 below its start (y = 25) and move to y = 100; read the position; release; read it. Put the position at 0;
    ///   press the end arrow and release it at once; read. Put it at 0; press the track at y = 150 and release at once; read.
    ///
    /// Expected:
    /// - The drag puts the position between borders (340.9: the thumb's start at 75 of its room of 132, 176 of track less the 44 of the thumb, times 600) and the release
    ///   at 400. The arrow puts it at 200, not 50; the track at 200, not 160. Every notice is the scroll bar's or the app's.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Snap_TheThumbsReleaseAndTheSteps_GoToBorders()
    {
        await using Scene scene = await Scene.StartAsync(Always with { Arrow = static (_, _) => Box().Height(12) }, view: static box =>
            box.ScrollSnap()
        );
        var sources = new List<ScrollSource>();
        scene.State.Scrolled += sources.Add;

        scene.App.Pointer.Move(BarX, 25);
        scene.App.Pointer.Down();
        scene.App.Pointer.Move(BarX, 100);
        float dragged = scene.State.Offset.Get().Y;
        scene.App.Pointer.Up();
        float released = scene.State.Offset.Get().Y;

        scene.State.ScrollTo(Vector2.Zero);
        _ = scene.App.PumpAndSettle();
        scene.App.Pointer.Move(BarX, 194);
        scene.App.Pointer.Down();
        scene.App.Pointer.Up();
        float arrow = scene.State.Offset.Get().Y;

        scene.State.ScrollTo(Vector2.Zero);
        _ = scene.App.PumpAndSettle();
        scene.App.Pointer.Move(BarX, 150);
        scene.App.Pointer.Down();
        scene.App.Pointer.Up();
        float track = scene.State.Offset.Get().Y;
        _ = scene.App.PumpAndSettle();

        Assert.Equal(340.9f, dragged, 0.1f);
        Assert.Equal(400, released);
        Assert.Equal(200, arrow);
        Assert.Equal(200, track);
        Assert.All(sources, source => Assert.Contains(source, new[] { ScrollSource.ScrollBar, ScrollSource.App }));
    }

    /// <summary>
    /// Each visibility shows the bar as it says: a bar that hides starts hidden, lies over the content, and stays in the accessibility
    /// tree; one that always shows is expanded and keeps its room; Never shows none, keeps no room, and is not in the tree. System
    /// follows the OS, whose headless default hides the bars.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The scene with each visibility.
    ///
    /// Steps:
    /// - Read the viewport's width, the bar's state, and the scroll bars in the accessibility tree.
    ///
    /// Expected:
    /// - System: 200, hidden, one. AutoHide: 200, hidden, one. Always: 188, expanded, one. Never: 200, hidden, none.
    /// </remarks>
    /// <param name="visibility">The visibility.</param>
    /// <param name="width">The viewport's width expected.</param>
    /// <param name="state">The state expected.</param>
    /// <param name="bars">The scroll bars expected in the accessibility tree.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(ScrollBarVisibility.System, 200f, ScrollBarState.Hidden, 1)]
    [InlineData(ScrollBarVisibility.AutoHide, 200f, ScrollBarState.Hidden, 1)]
    [InlineData(ScrollBarVisibility.Always, 188f, ScrollBarState.Expanded, 1)]
    [InlineData(ScrollBarVisibility.Never, 200f, ScrollBarState.Hidden, 0)]
    public async Task Visibility_ShowsTheBarAsItSays(ScrollBarVisibility visibility, float width, ScrollBarState state, int bars)
    {
        await using Scene scene = await Scene.StartAsync(new ScrollBarOptions { Visibility = visibility });

        Assert.Equal(width, scene.State.Viewport.Get().Width);
        Assert.Equal(state, scene.BarState);
        Assert.Equal(bars, scene.App.FindByRole(SemanticsRole.ScrollBar).Count);
    }

    /// <summary>
    /// A bar of the OS's setting follows it when it changes: shown and keeping its room while the OS shows scroll bars, hidden over
    /// the content when it hides them.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The scene with the default options, in an app whose OS shows the scroll bars.
    ///
    /// Steps:
    /// - Read the viewport's width and the state; let the OS hide the bars; read; let it show them; read.
    ///
    /// Expected:
    /// - 188 and expanded; 200 and hidden; 188 and expanded.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task System_FollowsTheOsSetting()
    {
        await using Scene scene = await Scene.StartAsync(headless: new HeadlessOptions { AutoHideScrollBars = false });
        var seen = new List<(float, ScrollBarState)>();
        void Read() => seen.Add((scene.State.Viewport.Get().Width, scene.BarState));

        Read();
        scene.App.SetAutoHideScrollBars(true);
        _ = scene.App.PumpAndSettle();
        Read();
        scene.App.SetAutoHideScrollBars(false);
        _ = scene.App.PumpAndSettle();
        Read();

        Assert.Equal([(188, ScrollBarState.Expanded), (200, ScrollBarState.Hidden), (188, ScrollBarState.Expanded)], seen);
    }

    /// <summary>
    /// A bar whose axis cannot scroll is not shown and not in the accessibility tree, while a bar that always shows keeps its room:
    /// the content's width does not depend on whether it overflows. It shows when the content grows.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The scene with a box 100 high, which fits, and a bar that always shows.
    ///
    /// Steps:
    /// - Read the viewport's width and the scroll bars in the accessibility tree; make the box 800 high; settle; read the same.
    ///
    /// Expected:
    /// - 188 and none; 188 and one.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task NoRange_HidesTheBar_AndKeepsTheRoom()
    {
        await using Scene scene = await Scene.StartAsync(Always, contentHeight: 100);
        float width = scene.State.Viewport.Get().Width;
        int bars = scene.App.FindByRole(SemanticsRole.ScrollBar).Count;

        _ = scene.Content.Height(800);
        _ = scene.App.PumpAndSettle();

        Assert.Equal((188f, 0), (width, bars));
        Assert.Equal((188f, 1), (scene.State.Viewport.Get().Width, scene.App.FindByRole(SemanticsRole.ScrollBar).Count));
    }

    /// <summary>
    /// A bar that hides shows thin when the position moves and when a mouse or a pen moves over the container, not when a touch
    /// moves, and hides after 2 seconds of neither.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The scene with a bar that hides.
    ///
    /// Steps:
    /// - Scroll to (0, 100); pump 1,999 ms and 1 ms, reading the state after the scroll and each. Move the mouse over the content;
    ///   read; pump 2 s; read. Put a touch down on the content, move it 1 px, and lift it; read. Move a pen over the content without
    ///   contact; read; pump 2 s; read.
    ///
    /// Expected:
    /// - Thin, thin, hidden; thin, hidden; hidden; thin, hidden.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task AutoHide_ShowsOnAMoveOrTheMouse_AndHidesAfter2Seconds()
    {
        await using Scene scene = await Scene.StartAsync(AutoHide);
        var seen = new List<ScrollBarState>();
        void Read() => seen.Add(scene.BarState);

        scene.State.ScrollTo(new Vector2(0, 100));
        Read();
        scene.App.Pump(1999 * Ms);
        Read();
        scene.App.Pump(Ms);
        Read();
        scene.App.Pointer.Move(50, 50);
        Read();
        scene.App.Pump(TimeSpan.FromSeconds(2));
        Read();
        scene.Send(PointerInputKind.Down, 60, 60, PointerType.Touch, contact: true);
        scene.Send(PointerInputKind.Move, 61, 60, PointerType.Touch, contact: true);
        scene.Send(PointerInputKind.Up, 61, 60, PointerType.Touch, contact: false);
        Read();
        scene.Send(PointerInputKind.Move, 70, 70, PointerType.Pen, contact: false);
        Read();
        scene.App.Pump(TimeSpan.FromSeconds(2));
        Read();
        _ = scene.App.PumpAndSettle();

        Assert.Equal(
            [
                ScrollBarState.Thin,
                ScrollBarState.Thin,
                ScrollBarState.Hidden,
                ScrollBarState.Thin,
                ScrollBarState.Hidden,
                ScrollBarState.Hidden,
                ScrollBarState.Thin,
                ScrollBarState.Hidden,
            ],
            seen
        );
    }

    /// <summary>
    /// A bar that hides expands after the pointer is over it for 0.4 seconds, does not hide while the pointer stays, goes back to thin
    /// 0.5 seconds after the pointer leaves, and hides 2 seconds after it left.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The scene with a bar that hides, shown by a move of the mouse over the content and a frame.
    ///
    /// Steps:
    /// - Move the mouse onto the bar; pump 399 ms, 1 ms, and 10 s, reading the state after each. Move off the bar; pump 499 ms, 1 ms,
    ///   1,499 ms, and 1 ms, reading after each.
    ///
    /// Expected:
    /// - Thin, expanded, expanded; expanded, thin, thin, hidden.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task AutoHide_ExpandsUnderThePointer_AndContractsAfterItLeaves()
    {
        await using Scene scene = await Scene.StartAsync(AutoHide);
        var seen = new List<ScrollBarState>();
        scene.App.Pointer.Move(100, 100);
        scene.App.Pump(Frame);

        scene.App.Pointer.Move(BarX, 100);
        foreach (int ms in new[] { 399, 1, 10_000 })
        {
            scene.App.Pump(ms * Ms);
            seen.Add(scene.BarState);
        }

        scene.App.Pointer.Move(100, 100);
        foreach (int ms in new[] { 499, 1, 1499, 1 })
        {
            scene.App.Pump(ms * Ms);
            seen.Add(scene.BarState);
        }

        _ = scene.App.PumpAndSettle();

        Assert.Equal(
            [
                ScrollBarState.Thin,
                ScrollBarState.Expanded,
                ScrollBarState.Expanded,
                ScrollBarState.Expanded,
                ScrollBarState.Thin,
                ScrollBarState.Thin,
                ScrollBarState.Hidden,
            ],
            seen
        );
    }

    /// <summary>
    /// A bar that hides does not hide while a drag holds it, the pointer off the bar included, and hides after the release.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The scene with a bar that hides, shown by a move of the mouse and a frame.
    ///
    /// Steps:
    /// - Press the thumb; move the pointer off the bar, to (100, 120); pump 5 s; read the state. Release; pump 2.5 s; read.
    ///
    /// Expected:
    /// - Not hidden; hidden.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task AutoHide_DoesNotHideWhileDragged()
    {
        await using Scene scene = await Scene.StartAsync(AutoHide);
        scene.App.Pointer.Move(100, 100);
        scene.App.Pump(Frame);

        scene.App.Pointer.Move(BarX, 25);
        scene.App.Pointer.Down();
        scene.App.Pointer.Move(100, 120);
        scene.App.Pump(TimeSpan.FromSeconds(5));
        ScrollBarState held = scene.BarState;
        scene.App.Pointer.Up();
        scene.App.Pump(2500 * Ms);
        ScrollBarState released = scene.BarState;
        _ = scene.App.PumpAndSettle();

        Assert.NotEqual(ScrollBarState.Hidden, held);
        Assert.Equal(ScrollBarState.Hidden, released);
    }

    /// <summary>
    /// A hidden bar takes no pointer: a press where it lies reaches the content; a shown bar takes it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The scene with a bar that hides, whose box counts its clicks.
    ///
    /// Steps:
    /// - Click at (194, 150); read the clicks and the position. Move the mouse over the content and run a frame; click there again.
    ///
    /// Expected:
    /// - 1 click and the position 0; then 1 click still and the position 160, a page.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task HiddenBar_LetsThePointerThrough()
    {
        int clicks = 0;
        await using Scene scene = await Scene.StartAsync(AutoHide, content: box => box.OnClick(() => clicks++));

        scene.App.Pointer.Click(BarX, 150);
        (int, float) hidden = (clicks, scene.State.Offset.Get().Y);
        scene.App.Pointer.Move(100, 100);
        scene.App.Pump(Frame);
        scene.App.Pointer.Click(BarX, 150);
        _ = scene.App.PumpAndSettle();

        Assert.Equal((1, 0f), hidden);
        Assert.Equal((1, 160f), (clicks, scene.State.Offset.Get().Y));
    }

    /// <summary>
    /// A press on the bar leaves the focus where it was, whichever node holds it, and Tab passes over the bar.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The scene with a bar that always shows and arrows; the scroll view takes the focus, as a list box does; a focusable box in
    ///   the content and one below the view.
    ///
    /// Steps:
    /// - For each focus (none, the box below, the box in the content): focus it and pump; press and release the thumb, the track,
    ///   and an arrow; read the focus. Then focus the box in the content and press Tab.
    ///
    /// Expected:
    /// - The focus is where it was after each press. Tab goes to the box below.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Press_KeepsTheFocus_AndTabPassesOver()
    {
        Element inner = default;
        await using Scene scene = await Scene.StartAsync(
            Always with
            {
                Arrow = static (_, _) => Box().Height(12),
            },
            content: box => Column(inner = Box().Height(20).Focusable(), box),
            view: static view => _ = view.Focusable()
        );
        var kept = new List<bool>();

        foreach (Element? focus in new Element?[] { null, scene.Outside, inner })
        {
            if (focus is { } node)
            {
                _ = scene.App.Focus(node);
            }

            _ = scene.App.PumpAndSettle();
            NodeHandle before = scene.App.Tree.MainWindow.Focus.Focused;
            foreach (int y in new[] { 30, 150, 194 })
            {
                scene.App.Pointer.Move(BarX, y);
                scene.App.Pointer.Down();
                scene.App.Pointer.Up();
                _ = scene.App.PumpAndSettle();
                kept.Add(scene.App.Tree.MainWindow.Focus.Focused == before);
            }
        }

        _ = scene.App.Focus(inner);
        _ = scene.App.PumpAndSettle();
        _ = scene.App.Keyboard.Press(XylemUI.Key.Tab);
        _ = scene.App.PumpAndSettle();

        Assert.Equal(Enumerable.Repeat(true, 9), kept);
        Assert.Equal(scene.Outside.Node, scene.App.Tree.MainWindow.Focus.Focused);
    }

    /// <summary>
    /// Assistive technology sees a scroll bar with its orientation and name, no children, and a read-only range whose value is the
    /// position and whose maximum is the largest position; a horizontal bar is named "Horizontal".
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The scene with a box 800 × 800 that scrolls both ways and bars that always show (viewport 188 × 188, largest positions 612).
    ///
    /// Steps:
    /// - Read both bars' nodes; scroll to (20, 100); settle; read the vertical bar's range.
    ///
    /// Expected:
    /// - The vertical bar: role ScrollBar, name "Vertical", vertical, read-only, no children, range 0 to 612 at 0 with the steps 50
    ///   and 150.4. The horizontal one: "Horizontal", horizontal, at 0. After the scroll, the vertical bar's value is 100.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Accessibility_NamesTheBars_AndReadsTheirRanges()
    {
        await using Scene scene = await Scene.StartAsync(Always, contentWidth: 800);
        IReadOnlyList<Element> bars = scene.App.FindByRole(SemanticsRole.ScrollBar);
        AccessibilityNodeInfo vertical = scene.App.AccessibilityOf(bars[0]);
        AccessibilityNodeInfo horizontal = scene.App.AccessibilityOf(bars[1]);

        scene.State.ScrollTo(new Vector2(20, 100));
        _ = scene.App.PumpAndSettle();

        Assert.Equal(2, bars.Count);
        Assert.Equal(
            (SemanticsRole.ScrollBar, "Vertical", SemanticsOrientation.Vertical, true, 0),
            (vertical.Role, vertical.Name, vertical.Orientation, (vertical.States & SemanticsStates.ReadOnly) != 0, vertical.ChildCount)
        );
        Assert.Equal(
            new SemanticsRange(0, 612, 0, 50, 150.4),
            vertical.Range!.Value with
            {
                LargeStep = Math.Round(vertical.Range!.Value.LargeStep, 3),
            }
        );
        Assert.Equal(
            (SemanticsRole.ScrollBar, "Horizontal", SemanticsOrientation.Horizontal, 0.0),
            (horizontal.Role, horizontal.Name, horizontal.Orientation, horizontal.Range!.Value.Value)
        );
        Assert.Equal(100, scene.App.AccessibilityOf(bars[0]).Range!.Value.Value);
    }

    /// <summary>
    /// Where both bars show, the vertical one ends above the horizontal one and each keeps its room; where the horizontal one does
    /// not show, the vertical one runs the whole height.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The scene with a box 800 × 800 that scrolls both ways and bars that always show.
    ///
    /// Steps:
    /// - Read both bars' boxes and the viewport; make the box 100 wide, which fits; settle; read the vertical bar's box.
    ///
    /// Expected:
    /// - (188, 0, 12, 188) and (0, 188, 188, 12), viewport 188 × 188; then (188, 0, 12, 200).
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task BothBars_LeaveTheCornerWhileBothShow()
    {
        await using Scene scene = await Scene.StartAsync(Always, contentWidth: 800);
        IReadOnlyList<Element> bars = scene.App.FindByRole(SemanticsRole.ScrollBar);
        Rect vertical = scene.Rect(bars[0]);
        Rect horizontal = scene.Rect(bars[1]);
        Size viewport = scene.State.Viewport.Get();

        _ = scene.Content.Width(100);
        _ = scene.App.PumpAndSettle();

        Assert.Equal(new Rect(188, 0, 12, 188), vertical);
        Assert.Equal(new Rect(0, 188, 188, 12), horizontal);
        Assert.Equal(new Size(188, 188), viewport);
        Assert.Equal(new Rect(188, 0, 12, 200), scene.Rect(bars[0]));
    }

    /// <summary>
    /// A bar made apart from a scroll container reads and moves any <see cref="IScrollable"/>, telling it the scroll bar moved it;
    /// its range follows the scrollable even where the thumb stays as it was.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A scrollable of the test whose largest position is (0, 600) and viewport 200 × 200; a vertical bar that always shows, 200
    ///   high, at the top left.
    ///
    /// Steps:
    /// - Find the bar's node, which makes the accessibility tree; make the largest position (0, 1200) and the viewport 400 × 400,
    ///   which leave the thumb's share and place as they were; settle; read the bar's range; put them back; settle.
    /// - Press the thumb at (6, 25); move to (6, 100); release; read the bar's node.
    ///
    /// Expected:
    /// - The range first reads the maximum 1200 and the large step 320.
    /// - The scrollable was moved to (0, 300) by the scroll bar, and the bar's range reads 300.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ScrollBar_ReadsAndMovesAnyScrollable()
    {
        var scrollable = new TestScrollable();
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Row(ScrollBar(scrollable, SemanticsOrientation.Vertical, Always).Height(200))
        );
        _ = app.PumpAndSettle();
        Element bar = app.FindByRole(SemanticsRole.ScrollBar)[0];
        scrollable.Resize(new Vector2(0, 1200), new Size(400, 400));
        _ = app.PumpAndSettle();
        SemanticsRange grown = app.AccessibilityOf(bar).Range!.Value;
        scrollable.Resize(new Vector2(0, 600), new Size(200, 200));
        _ = app.PumpAndSettle();

        app.Pointer.Move(6, 25);
        app.Pointer.Down();
        app.Pointer.Move(6, 100);
        app.Pointer.Up();
        _ = app.PumpAndSettle();

        Assert.Equal((1200.0, 320.0), (grown.Maximum, Math.Round(grown.LargeStep, 3)));
        Assert.Equal(
            (new Vector2(0, 300), ScrollSource.ScrollBar, 300.0),
            (scrollable.Offset.Get(), scrollable.LastSource, app.AccessibilityOf(bar).Range!.Value.Value)
        );
    }

    /// <summary>
    /// A press on the bar goes no further than the bar: the scroll container's handlers of the press do not run.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The scene with a bar that always shows; the scroll view counts the presses that bubble to it.
    ///
    /// Steps:
    /// - Press and release the thumb at y = 25, then the track at y = 150; press and release the content at (100, 100).
    ///
    /// Expected:
    /// - One press reached the scroll view: the content's.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Press_GoesNoFurtherThanTheBar()
    {
        int presses = 0;
        await using Scene scene = await Scene.StartAsync(Always, view: view =>
            view.On(PointerEventKind.Down, EventPhase.Bubble, (in PointerEvent _) => presses++)
        );

        foreach ((int x, int y) in new[] { (BarX, 25), (BarX, 150), (100, 100) })
        {
            scene.App.Pointer.Move(x, y);
            scene.App.Pointer.Down();
            scene.App.Pointer.Up();
        }

        _ = scene.App.PumpAndSettle();

        Assert.Equal(1, presses);
    }

    /// <summary>
    /// The horizontal bar drags along x: the thumb's share of the room times the largest position of x, y left as it was.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The scene with a box 800 × 800 that scrolls both ways and bars that always show: the horizontal bar at y = 188, its track
    ///   188 long, its thumb 44.18 (188 of 800), the room 143.82, the largest x 612; scrolled to (0, 40).
    ///
    /// Steps:
    /// - Press the horizontal thumb at (20, 194); move to (92, 194); release.
    ///
    /// Expected:
    /// - The position is (72 / 143.82 × 612, 40).
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task HorizontalBar_DragsAlongX()
    {
        await using Scene scene = await Scene.StartAsync(Always, contentWidth: 800);
        scene.State.ScrollTo(new Vector2(0, 40));
        _ = scene.App.PumpAndSettle();

        scene.App.Pointer.Move(20, 194);
        scene.App.Pointer.Down();
        scene.App.Pointer.Move(92, 194);
        scene.App.Pointer.Up();
        _ = scene.App.PumpAndSettle();

        Vector2 offset = scene.State.Offset.Get();
        Assert.Equal(72f / (188f - (188f * 188f / 800f)) * 612f, offset.X, 0.01f);
        Assert.Equal(40, offset.Y);
    }

    /// <summary>
    /// A scroll container with no scroll state gets one from <see cref="Primitive.ScrollBars"/>, and its bar shows its range.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A box of 200 × 200 whose height scrolls, with no scroll state, holding a box 800 high, given bars that always show.
    ///
    /// Steps:
    /// - Settle; read the box's scroll state and the scroll bars in the accessibility tree.
    ///
    /// Expected:
    /// - A state whose largest position is (0, 600), and one scroll bar.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ScrollBars_OnABoxWithNoState_AttachesOne()
    {
        Element view = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Column(view = Box(Box().Height(800)).Width(200).Height(200).Overflow(Overflow.Visible, Overflow.Scroll).ScrollBars(Always))
        );
        _ = app.PumpAndSettle();

        Assert.Equal(new Vector2(0, 600), app.Tree.ScrollStateOf(view.Node)?.MaxOffset.Get());
        Assert.Single(app.FindByRole(SemanticsRole.ScrollBar));
    }

    /// <summary>
    /// The bar refuses an orientation that is neither way, the options refuse values out of their ranges, and a container that
    /// scrolls on neither axis takes no bars.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A headless app whose root function makes the parts.
    ///
    /// Steps:
    /// - Make a bar with no orientation; options with a thickness of 0 and NaN, a smallest thumb length of −1, and a visibility of 9;
    ///   put bars on a box whose overflow is visible.
    ///
    /// Expected:
    /// - ArgumentOutOfRangeException for the orientation and each option; ArgumentException for the box.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Arguments_OutOfTheirRanges_AreRefused()
    {
        var thrown = new List<string?>();
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
        {
            thrown.Add(Assert.Throws<ArgumentOutOfRangeException>(() => ScrollBar(new ScrollState(), SemanticsOrientation.None)).ParamName);
            thrown.Add(Assert.Throws<ArgumentException>(() => Box().ScrollBars()).ParamName);
            return Box();
        });
        thrown.Add(Assert.Throws<ArgumentOutOfRangeException>(() => new ScrollBarOptions { Thickness = 0 }).ParamName);
        thrown.Add(Assert.Throws<ArgumentOutOfRangeException>(() => new ScrollBarOptions { Thickness = float.NaN }).ParamName);
        thrown.Add(Assert.Throws<ArgumentOutOfRangeException>(() => new ScrollBarOptions { MinThumbLength = -1 }).ParamName);
        thrown.Add(Assert.Throws<ArgumentOutOfRangeException>(() => new ScrollBarOptions { Visibility = (ScrollBarVisibility)9 }).ParamName);

        Assert.Equal(["orientation", "container", "Thickness", "Thickness", "MinThumbLength", "Visibility"], thrown);
    }

    /// <summary>
    /// The wheel's steady state with bars that hide allocates nothing: the scroll, the bar shown thin, the frames that draw it, and
    /// the bar hidden again.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The scene with a box 800 × 800 that scrolls both ways and bars that hide; warmed up with the iteration.
    ///
    /// Steps:
    /// - 1,000 iterations in the windows of <c>PerformanceAssert.DoesNotAllocate</c>: a wheel of (0, 50) over the content, settle
    ///   (the bar shows and hides), a wheel of (0, −50), settle.
    ///
    /// Expected:
    /// - No allocation.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task SteadyState_WheelWithBars_AllocatesNothing()
    {
        await using Scene scene = await Scene.StartAsync(AutoHide, contentWidth: 800);

        void Step(int i)
        {
            scene.Wheel(100, 100, 50);
            _ = scene.App.PumpAndSettle();
            scene.Wheel(100, 100, -50);
            _ = scene.App.PumpAndSettle();
        }

        for (int i = 0; i < 100; i++)
        {
            Step(i);
        }

        _ = PerformanceAssert.DoesNotAllocate(1_000, Step);
    }

    /// <summary>
    /// A bar disabled during a drag ends the drag and gives the pointer's capture back, as a release does; moves after it leave the
    /// position.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The scene, with a bar that always shows.
    ///
    /// Steps:
    /// - Press the thumb at y = 25; move to y = 100; read the position and whether the pointer is captured. Disable the scroll view,
    ///   and with it the bar; read the capture. Move to y = 190; release; settle; read the position and whether the window holds the
    ///   capture of the mouse.
    ///
    /// Expected:
    /// - 300 and a capture during the drag; no capture after the bar is disabled; 300 after the move and the release, and the
    ///   window's capture ended at the release (design §7).
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Disabled_DuringADrag_EndsItAndReleasesTheCapture()
    {
        Element scroll = default;
        await using Scene scene = await Scene.StartAsync(Always, view: view => scroll = view);

        scene.App.Pointer.Move(BarX, 25);
        scene.App.Pointer.Down();
        scene.App.Pointer.Move(BarX, 100);
        float dragged = scene.State.Offset.Get().Y;
        bool captured = !scene.App.Input.Capture.IsNone;
        scene.App.Tree.SetDisabled(scroll.Node, true);
        _ = scene.App.PumpAndSettle();
        bool capturedAfter = !scene.App.Input.Capture.IsNone;
        scene.App.Pointer.Move(BarX, 190);
        scene.App.Pointer.Up();
        _ = scene.App.PumpAndSettle();

        Assert.Equal((300f, true, false), (dragged, captured, capturedAfter));
        Assert.Equal(300, scene.State.Offset.Get().Y);
        Assert.False(scene.App.Platform.Captured);
    }

    /// <summary>
    /// Each move of a mouse over the container moves the time to hide later without setting a new timer, and the frames that
    /// show, expand, contract, and hide a bar allocate nothing.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The scene with a bar that hides.
    ///
    /// Steps:
    /// - Move the mouse over the content; read the timers. Pump 1 s; move it 1 px; read the timers; pump 1 s, 999 ms, and 1 ms,
    ///   reading the state after each.
    /// - 20 times, then 200 times measured: move the mouse over the content, run a frame, move it onto the bar, pump 400 ms, move it off the bar, pump
    ///   500 ms and 2 s, reading the states.
    ///
    /// Expected:
    /// - The same count of timers after both moves; thin, thin, hidden: 2 s after the second move.
    /// - Each cycle is thin, expanded, thin, hidden; no bytes were allocated.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task MovesOverTheContainer_MoveTheTimeToHide_AndTheStatesAllocateNothing()
    {
        await using Scene scene = await Scene.StartAsync(AutoHide);
        var seen = new List<ScrollBarState>();

        scene.Send(PointerInputKind.Move, 50, 50, PointerType.Mouse, contact: false);
        int timers = scene.App.Time.PendingTimers;
        scene.App.Pump(TimeSpan.FromSeconds(1));
        scene.Send(PointerInputKind.Move, 51, 50, PointerType.Mouse, contact: false);
        int timersAfter = scene.App.Time.PendingTimers;
        scene.App.Pump(TimeSpan.FromSeconds(1));
        seen.Add(scene.BarState);
        scene.App.Pump(999 * Ms);
        seen.Add(scene.BarState);
        scene.App.Pump(Ms);
        seen.Add(scene.BarState);

        Assert.Equal(timers, timersAfter);
        Assert.Equal([ScrollBarState.Thin, ScrollBarState.Thin, ScrollBarState.Hidden], seen);

        var states = new ScrollBarState[4];
        bool cycled = true;

        void Cycle(int i)
        {
            scene.Send(PointerInputKind.Move, 50, 50, PointerType.Mouse, contact: false);
            scene.App.Pump(Frame);
            states[0] = scene.BarState;
            scene.Send(PointerInputKind.Move, BarX, 100, PointerType.Mouse, contact: false);
            scene.App.Pump(400 * Ms);
            states[1] = scene.BarState;
            scene.Send(PointerInputKind.Move, 50, 50, PointerType.Mouse, contact: false);
            scene.App.Pump(500 * Ms);
            states[2] = scene.BarState;
            scene.App.Pump(TimeSpan.FromSeconds(2));
            states[3] = scene.BarState;
            cycled &= states is [ScrollBarState.Thin, ScrollBarState.Expanded, ScrollBarState.Thin, ScrollBarState.Hidden];
        }

        for (int i = 0; i < 20; i++)
        {
            Cycle(i);
        }

        _ = PerformanceAssert.DoesNotAllocate(200, Cycle);
        Assert.True(cycled, string.Join(", ", states));
    }

    /// <summary>
    /// The end of a bar's scope stops listening to the scrollable, takes the bar's repeats off the window's frames, and disposes its
    /// timer.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A scrollable of the test; a vertical bar that hides over it, 200 high at the top left, shown while a signal is true; the
    ///   count of timers read.
    ///
    /// Steps:
    /// - Scroll the scrollable to (0, 100) as the app; run a frame; press the track at (6, 150); read the listeners, the running animations, and
    ///   the timers. Set the signal to false; settle; read them again; pump 3 s.
    ///
    /// Expected:
    /// - One listener, a running animation, and one timer more than before while the bar is there; no listener, no animation, and
    ///   the timers of before after it is gone; the scrollable is at (0, 260), the one page of the press, moved by the scroll bar,
    ///   and the 3 s after brought no repeat.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ScopeEnd_StopsListening_AndDisposesTheTimer()
    {
        var scrollable = new TestScrollable();
        var shown = Signal.Create(true);
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Row(Show(shown, () => ScrollBar(scrollable, SemanticsOrientation.Vertical, AutoHide).Height(200)))
        );
        _ = app.PumpAndSettle();
        int before = app.Time.PendingTimers;

        scrollable.ScrollTo(new Vector2(0, 100), ScrollSource.App);
        app.Pump(Frame);
        app.Pointer.Move(6, 150);
        app.Pointer.Down();
        (int Listeners, bool Running, int Timers) during = (scrollable.Listeners, app.Tree.MainWindow.Animations.Count > 0, app.Time.PendingTimers);
        shown.Set(false);
        _ = app.PumpAndSettle();
        (int Listeners, bool Running, int Timers) after = (scrollable.Listeners, app.Tree.MainWindow.Animations.Count > 0, app.Time.PendingTimers);
        app.Pump(TimeSpan.FromSeconds(3));
        app.Pointer.Up();

        Assert.Equal((1, true, before + 1), during);
        Assert.Equal((0, false, before), after);
        Assert.Equal((new Vector2(0, 260), ScrollSource.ScrollBar), (scrollable.Offset.Get(), scrollable.LastSource));
    }

    /// <summary>
    /// The bars of a virtualized list's box stay its children while the list makes and drops rows, are laid out at its edge, and a
    /// drag of the thumb scrolls the list (design §13.1, "The scroll group", "The virtualized list").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A box of 200 × 200 that scrolls vertically over 1,000 rows 20 high made with VirtualFor (largest position 19,800), with the
    ///   bars that always show: the thumb is 30 long (its least) and moves in 170.
    ///
    /// Steps:
    /// - Press the thumb at (194, 15); move to (194, 100), 85 down, frame by frame; release; settle. Read the position, the box's
    ///   last child, and the bar's box.
    ///
    /// Expected:
    /// - The position 9,900, half the largest; the last child is the pinned bar, at (188, 0) and 12 × 200.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task VirtualList_KeepsItsBar_AndTheThumbScrollsIt()
    {
        IReadOnlySignal<IReadOnlyList<int>> items = Signal.Create<IReadOnlyList<int>>([.. Enumerable.Range(0, 1_000)]);
        var state = new VirtualListState();
        Element box = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Row(
                box = Box()
                    .Width(200)
                    .Height(200)
                    .Overflow(Overflow.Visible, Overflow.Scroll)
                    .VirtualFor(items, static i => i, static _ => Box().Height(20), state)
                    .ScrollBars(Always)
            )
        );
        _ = app.PumpAndSettle();

        app.Pointer.Move(BarX, 15);
        app.Pointer.Down();
        for (int y = 15; y <= 100; y += 5)
        {
            app.Pointer.Move(BarX, y);
            app.Pump(Frame);
        }

        app.Pointer.Up();
        _ = app.PumpAndSettle();
        NodeHandle last = app.Tree.Nodes.GetRef(box.Node).LastChild;
        Rect bar = app.Tree.GetRect(last);

        Assert.Equal(9_900, state.Scroll.Offset.Get().Y, 0.5f);
        Assert.True(app.Tree.Nodes.GetRef(last).Layout.Style.Pinned);
        Assert.Equal(new Rect(188, 0, 12, 200), bar);
    }

    /// <summary>
    /// A row whose template pins it is linked once, as a row: the box keeps its bar after the rows, and no row twice, while the list
    /// makes and drops rows.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The box of <see cref="VirtualList_KeepsItsBar_AndTheThumbScrollsIt"/> whose rows' template is pinned (<c>.Pinned()</c>).
    ///
    /// Steps:
    /// - Scroll to 4,000 by the scroll state; settle; walk the box's children.
    ///
    /// Expected:
    /// - 36 children that are rows, each once (the 10 the viewport shows and 13 on each side for the cache extent of 250), then the
    ///   bar, the box's last child and its only child that is not a row.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task VirtualList_PinnedRows_AreLinkedOnce()
    {
        IReadOnlySignal<IReadOnlyList<int>> items = Signal.Create<IReadOnlyList<int>>([.. Enumerable.Range(0, 1_000)]);
        var state = new VirtualListState();
        Element box = default;
        var rows = new HashSet<NodeHandle>();
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Row(
                box = Box()
                    .Width(200)
                    .Height(200)
                    .Overflow(Overflow.Visible, Overflow.Scroll)
                    .VirtualFor(
                        items,
                        static i => i,
                        item =>
                        {
                            Element row = Box().Height(20).Pinned();
                            _ = rows.Add(row.Node);
                            return row;
                        },
                        state
                    )
                    .ScrollBars(Always)
            )
        );
        _ = app.PumpAndSettle();

        state.Scroll.ScrollTo(new Vector2(0, 4_000));
        _ = app.PumpAndSettle();
        var linked = new List<NodeHandle>();
        for (NodeHandle child = app.Tree.Nodes.GetRef(box.Node).FirstChild; !child.IsNone; child = app.Tree.Nodes.GetRef(child).NextSibling)
        {
            linked.Add(child);
        }

        NodeHandle bar = linked[^1];

        Assert.Equal((36, 36), (linked.Count(rows.Contains), linked.Where(rows.Contains).Distinct().Count()));
        Assert.Equal(
            (false, true, bar),
            (rows.Contains(bar), app.Tree.Nodes.GetRef(bar).Layout.Style.Pinned, app.Tree.Nodes.GetRef(box.Node).LastChild)
        );
        Assert.Equal(37, linked.Count);
    }

    /// <summary>
    /// A node the list holds over its rows (<c>SetOverlay</c>) goes before the box's bar, where the list puts it back when it links
    /// its rows again: the bar draws and hits over it before the first relink and after it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The box of <see cref="VirtualList_KeepsItsBar_AndTheThumbScrollsIt"/>, settled; then a node set as its overlay.
    ///
    /// Steps:
    /// - Read the box's last two children. Scroll to 4,000 by the scroll state; settle; read them again.
    ///
    /// Expected:
    /// - The overlay, then the bar, both times.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task VirtualList_Overlay_StaysUnderTheBar_AfterARelink()
    {
        IReadOnlySignal<IReadOnlyList<int>> items = Signal.Create<IReadOnlyList<int>>([.. Enumerable.Range(0, 1_000)]);
        var state = new VirtualListState();
        Element box = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Row(
                box = Box()
                    .Width(200)
                    .Height(200)
                    .Overflow(Overflow.Visible, Overflow.Scroll)
                    .VirtualFor(items, static i => i, static _ => Box().Height(20), state)
                    .ScrollBars(Always)
            )
        );
        _ = app.PumpAndSettle();
        NodeHandle bar = app.Tree.Nodes.GetRef(box.Node).LastChild;
        NodeHandle overlay = app.Tree.CreateNode(new LayoutStyle());
        app.Tree.VirtualHostOf(box.Node)!.SetOverlay(overlay);
        (NodeHandle, NodeHandle) LastTwo()
        {
            NodeHandle before = default;
            NodeHandle child = app.Tree.Nodes.GetRef(box.Node).FirstChild;
            for (; !app.Tree.Nodes.GetRef(child).NextSibling.IsNone; child = app.Tree.Nodes.GetRef(child).NextSibling)
            {
                before = child;
            }

            return (before, child);
        }

        (NodeHandle, NodeHandle) first = LastTwo();
        state.Scroll.ScrollTo(new Vector2(0, 4_000));
        _ = app.PumpAndSettle();
        (NodeHandle, NodeHandle) relinked = LastTwo();

        Assert.Equal((overlay, bar), first);
        Assert.Equal((overlay, bar), relinked);
    }

    /// <summary>
    /// A pinned child of a virtualized list's box that is hidden from the layout gets an empty box, and so does its subtree.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The box of <see cref="VirtualList_KeepsItsBar_AndTheThumbScrollsIt"/>, settled, its bar at (188, 0) and 12 × 200.
    ///
    /// Steps:
    /// - Hide the bar from the layout (its style's Hidden); settle; read the bar's box and the box of its first child, the track.
    ///
    /// Expected:
    /// - Both empty.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task VirtualList_HiddenPinnedChild_GetsAnEmptyBox()
    {
        IReadOnlySignal<IReadOnlyList<int>> items = Signal.Create<IReadOnlyList<int>>([.. Enumerable.Range(0, 1_000)]);
        Element box = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Row(
                box = Box()
                    .Width(200)
                    .Height(200)
                    .Overflow(Overflow.Visible, Overflow.Scroll)
                    .VirtualFor(items, static i => i, static _ => Box().Height(20), new VirtualListState())
                    .ScrollBars(Always)
            )
        );
        _ = app.PumpAndSettle();
        NodeHandle bar = app.Tree.Nodes.GetRef(box.Node).LastChild;
        NodeHandle track = app.Tree.Nodes.GetRef(bar).FirstChild;
        Rect shown = app.Tree.GetRect(track);

        app.Tree.SetStyle(bar, app.Tree.Nodes.GetRef(bar).Layout.Style with { Hidden = true });
        _ = app.PumpAndSettle();

        Assert.NotEqual(default, shown);
        Assert.Equal((default(Rect), default(Rect)), (app.Tree.GetRect(bar), app.Tree.GetRect(track)));
    }

    // Runs frames 10 ms apart for a time, as a window's refresh moves it.
    private static void Frames(HeadlessApp app, TimeSpan duration)
    {
        for (TimeSpan left = duration; left > TimeSpan.Zero; left -= Frame)
        {
            app.Pump(left < Frame ? left : Frame);
        }
    }

    // A scroll view of 200 × 200 at the top left with its bars, and a focusable box below it.
    /// <summary>
    /// The vertical bar of ScrollBars is at the container's right where the locale's text runs left to right and at its left where
    /// it runs right to left, as Flutter's (design §13.1, "The parts that take scroll bars", question 17); the horizontal bar stays
    /// at the bottom, short of the corner of the two bars, which is at the bottom right or the bottom left.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A scroll view of 200 × 200 that scrolls on both axes over a box of 400 × 800, with bars that hide (they take no room), in a
    ///   provided locale: "en", "ar", or "he".
    ///
    /// Steps:
    /// - Read the boxes of the vertical and the horizontal bar in the container.
    ///
    /// Expected:
    /// - "en": the vertical bar (188, 0, 12, 188), the horizontal one (0, 188, 188, 12). "ar" and "he": the vertical bar
    ///   (0, 0, 12, 188), the horizontal one (12, 188, 188, 12).
    /// </remarks>
    /// <param name="tag">The locale's tag.</param>
    /// <param name="rightToLeft">Whether its text runs right to left.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData("en", false)]
    [InlineData("ar", true)]
    [InlineData("he", true)]
    public async Task Bars_TakeTheSideOfTheTextsDirection(string tag, bool rightToLeft)
    {
        await using Sides sides = await Sides.StartAsync(tag);

        (Rect vertical, Rect horizontal) = sides.Bars();

        Assert.Equal(rightToLeft ? new Rect(0, 0, 12, 188) : new Rect(188, 0, 12, 188), vertical);
        Assert.Equal(rightToLeft ? new Rect(12, 188, 188, 12) : new Rect(0, 188, 188, 12), horizontal);
    }

    /// <summary>
    /// The bars move to the other side when the locale changes to one whose text runs the other way.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The scene of the test above in the locale "en", whose signal the test changes.
    ///
    /// Steps:
    /// - Set the locale to "ar" and settle; read the bars' boxes. Set it back to "en" and settle; read them.
    ///
    /// Expected:
    /// - After "ar": the vertical bar (0, 0, 12, 188), the horizontal one (12, 188, 188, 12). After "en": (188, 0, 12, 188) and
    ///   (0, 188, 188, 12).
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Bars_FollowTheLocale_WhenItChanges()
    {
        await using Sides sides = await Sides.StartAsync("en");

        sides.Locale.Set(Locale.Parse("ar"));
        _ = sides.App.PumpAndSettle();
        (Rect, Rect) rightToLeft = sides.Bars();
        sides.Locale.Set(Locale.Parse("en"));
        _ = sides.App.PumpAndSettle();
        (Rect, Rect) leftToRight = sides.Bars();

        Assert.Equal((new Rect(0, 0, 12, 188), new Rect(12, 188, 188, 12)), rightToLeft);
        Assert.Equal((new Rect(188, 0, 12, 188), new Rect(0, 188, 188, 12)), leftToRight);
    }

    /// <summary>
    /// The vertical bar and its room follow a direction written on the container or above it rather than the locale, and the
    /// locale again once it is taken away (design §3.5, "途中の段").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A scroll view of 200 × 200 that scrolls on both axes over a box of 400 × 800, with bars that always show (each keeps 12 of
    ///   room), in the locale "en" or "ar".
    ///
    /// Steps:
    /// - Write the direction the locale does not have on the view; settle; read the vertical bar's box and the view's room at the left.
    ///   Take the direction away; settle; read them.
    ///
    /// Expected:
    /// - Right to left, by either: the vertical bar at 0 and 12 of room at the left. Left to right: 188 and 0. The horizontal bar is not
    ///   read: content wider than a view with a written direction goes out at its left, which scrolls from row P03b3 on.
    /// </remarks>
    /// <param name="tag">The locale's tag.</param>
    /// <param name="rightToLeft">Whether its text runs right to left.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData("en", false)]
    [InlineData("ar", true)]
    public async Task Bars_FollowAWrittenDirection_BeforeTheLocale(string tag, bool rightToLeft)
    {
        await using Sides sides = await Sides.StartAsync(tag, Always);
        UiTree tree = sides.App.Tree;
        NodeHandle view = sides.View.Node;

        tree.SetDirection(view, rightToLeft ? Direction.Ltr : Direction.Rtl);
        _ = sides.App.PumpAndSettle();
        (float X, float Room) written = (sides.Vertical().X, tree.Nodes.GetRef(view).Layout.Style.ScrollbarGutterLeft);
        tree.SetDirection(view, null);
        _ = sides.App.PumpAndSettle();
        (float X, float Room) byLocale = (sides.Vertical().X, tree.Nodes.GetRef(view).Layout.Style.ScrollbarGutterLeft);

        (float, float) atLeft = (0, 12);
        (float, float) atRight = (188, 0);
        Assert.Equal(rightToLeft ? atRight : atLeft, written);
        Assert.Equal(rightToLeft ? atLeft : atRight, byLocale);
    }

    /// <summary>
    /// A vertical bar that does not hide keeps its room at the side it is on: at the left where the text runs right to left, so the
    /// content starts after the bar and the bar covers none of it; the range the content scrolls and the place a focused node is
    /// brought to leave that room out (design §13.1, "The side of the bars in right-to-left text", question 18).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A scroll view of 200 × 200 that scrolls on both axes over a focusable box of 400 × 800, with bars that always show (each
    ///   keeps 12 of room), in the locale "en" or "ar".
    ///
    /// Steps:
    /// - Read the boxes of the content and the vertical bar, and the scroll range. Scroll to the range's end; read the content's
    ///   box. Focus the content and settle; read the position.
    ///
    /// Expected:
    /// - "en": the content at (0, 0, 400, 800), the vertical bar at (188, 0, 12, 188). "ar": the content at (12, 0, 400, 800), right
    ///   of the bar at (0, 0, 12, 188). Both: the range (212, 612), which is the content less the viewport of 188 × 188; at the end,
    ///   the content's right edge at the viewport's end, 188 for "en" and 200 for "ar". Focused, the content, larger than the
    ///   viewport, starts at the viewport's start: the position (0, 0).
    /// </remarks>
    /// <param name="tag">The locale's tag.</param>
    /// <param name="rightToLeft">Whether its text runs right to left.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData("en", false)]
    [InlineData("ar", true)]
    public async Task AlwaysShownBar_KeepsItsRoomAtItsSide(string tag, bool rightToLeft)
    {
        await using Sides sides = await Sides.StartAsync(tag, Always);
        HeadlessApp app = sides.App;
        NodeHandle view = sides.View.Node;

        Rect content = app.Tree.GetRect(sides.Content.Node);
        Rect vertical = sides.Bars().Vertical;
        Vector2 range = app.Tree.ScrollRangeOf(view);
        app.Tree.ScrollStateOf(view)!.ScrollTo(range);
        _ = app.PumpAndSettle();
        Rect end = app.Tree.GetRect(sides.Content.Node);
        _ = app.Focus(sides.Content);
        _ = app.PumpAndSettle();

        Assert.Equal(rightToLeft ? new Rect(12, 0, 400, 800) : new Rect(0, 0, 400, 800), content);
        Assert.Equal(rightToLeft ? new Rect(0, 0, 12, 188) : new Rect(188, 0, 12, 188), vertical);
        Assert.Equal(new Vector2(212, 612), range);
        Assert.Equal(rightToLeft ? 200 : 188, end.X + end.Width - range.X, 0.01f);
        Assert.Equal(Vector2.Zero, app.Tree.ScrollOffsetOf(view));
    }

    // A scroll view of 200 × 200 that scrolls on both axes over a focusable box of 400 × 800, with bars (that hide unless the test
    // says), in a locale the test sets.
    private sealed class Sides : IAsyncDisposable
    {
        private Sides(HeadlessApp app, Signal<Locale> locale, Element view, Element content) =>
            (App, Locale, View, Content) = (app, locale, view, content);

        public HeadlessApp App { get; }

        public Signal<Locale> Locale { get; }

        public Element View { get; }

        public Element Content { get; }

        public static async Task<Sides> StartAsync(string tag, ScrollBarOptions? options = null)
        {
            Signal<Locale> locale = Signal.Create(XylemUI.Locale.Parse(tag));
            Element view = default;
            Element content = default;
            HeadlessApp app = await HeadlessApp.StartAsync(() =>
                Localization.Locale.Provide(locale, () =>
                    view = ScrollView(content = Box().Width(400).Height(800).Focusable())
                        .Width(200)
                        .Height(200)
                        .Overflow(Overflow.Scroll, Overflow.Scroll)
                        .ScrollBars(options ?? AutoHide)
                )
            );
            _ = app.PumpAndSettle();
            return new Sides(app, locale, view, content);
        }

        // The boxes of the vertical bar and the horizontal one, in the container.
        public (Rect Vertical, Rect Horizontal) Bars() => (Vertical(), BoxOf(SemanticsOrientation.Horizontal));

        public Rect Vertical() => BoxOf(SemanticsOrientation.Vertical);

        private Rect BoxOf(SemanticsOrientation orientation)
        {
            Element bar = App.FindByRole(SemanticsRole.ScrollBar).Single(b => App.AccessibilityOf(b).Orientation == orientation);
            return App.Tree.GetRect(bar.Node);
        }

        public ValueTask DisposeAsync() => App.DisposeAsync();
    }

    private sealed class Scene : IAsyncDisposable
    {
        private ScrollBarLook _look;

        private Scene() { }

        public HeadlessApp App { get; private set; } = null!;

        public ScrollState State { get; } = new();

        public Element Content { get; private set; }

        public Element Scroll { get; private set; }

        public Element Thumb { get; private set; }

        public Element Outside { get; private set; }

        // The state of the first bar made, the vertical one.
        public ScrollBarState BarState => _look.State.Get();

        public static async Task<Scene> StartAsync(
            ScrollBarOptions? options = null,
            float contentHeight = 800,
            float contentWidth = 0,
            Func<Element, Element>? content = null,
            HeadlessOptions? headless = null,
            Action<Element>? view = null
        )
        {
            var scene = new Scene();
            bool looked = false;
            ScrollBarOptions made = (options ?? new ScrollBarOptions()) with
            {
                Track = look =>
                {
                    if (!looked)
                    {
                        (scene._look, looked) = (look, true);
                    }

                    return Box();
                },
                Thumb = _ =>
                {
                    Element thumb = Box();
                    if (scene.Thumb.Tree is null)
                    {
                        scene.Thumb = thumb;
                    }

                    return thumb;
                },
            };
            scene.App = await HeadlessApp.StartAsync(
                () =>
                {
                    Element box = Box().Height(contentHeight);
                    if (contentWidth > 0)
                    {
                        _ = box.Width(contentWidth);
                    }

                    scene.Content = content?.Invoke(box) ?? box;
                    Element scroll = ScrollView(scene.Content, scene.State).Width(200).Height(200);
                    scene.Scroll = scroll;
                    view?.Invoke(scroll);
                    if (contentWidth > 0)
                    {
                        _ = scroll.Overflow(Overflow.Scroll, Overflow.Scroll);
                    }

                    scene.Outside = Box().Width(50).Height(20).Focusable();
                    return Column(scroll.ScrollBars(made), scene.Outside);
                },
                headless
            );
            _ = scene.App.PumpAndSettle();
            return scene;
        }

        // The thumb's place along the track: the y of its transform.
        public float ThumbAt() => App.Tree.Nodes.GetRef(Thumb.Node).Visual?.Transform?.M32 ?? 0;

        public Rect Rect(Element element) => App.Tree.Nodes.GetRef(element.Node).Layout.Rect;

        // The box the element is drawn and hit at: its layout's, at its drawn size (row R14).
        public Rect Drawn(Element element) => App.Tree.DrawnRectOf(element.Node);

        public void Wheel(int x, int y, float delta) =>
            App.Input.Handle(
                new PointerInput(
                    PointerInputKind.Wheel,
                    x,
                    y,
                    PointerButton.None,
                    PointerButtons.None,
                    KeyModifiers.None,
                    0,
                    App.Time.Elapsed,
                    PointerType.Mouse,
                    Delta: new Vector2(0, delta)
                )
            );

        // A touch or a pen in contact holds the left button.
        public void Send(PointerInputKind kind, int x, int y, PointerType type, bool contact) =>
            App.Input.Handle(
                new PointerInput(
                    kind,
                    x,
                    y,
                    kind is PointerInputKind.Down or PointerInputKind.Up ? PointerButton.Left : PointerButton.None,
                    contact ? PointerButtons.Left : PointerButtons.None,
                    KeyModifiers.None,
                    kind is PointerInputKind.Down or PointerInputKind.Up ? 1 : 0,
                    App.Time.Elapsed,
                    type,
                    PointerId: type == PointerType.Touch ? 1 : 2
                )
            );

        public ValueTask DisposeAsync() => App.DisposeAsync();
    }

    // A scrollable of the test: its range set by hand, and the source of its last move.
    private sealed class TestScrollable : IScrollable
    {
        private readonly Signal<Vector2> _offset = Signal.Create(Vector2.Zero);

        private readonly Signal<Vector2> _maxOffset = Signal.Create(new Vector2(0, 600));

        private readonly Signal<Size> _viewport = Signal.Create(new Size(200, 200));

        public event Action<ScrollSource>? Scrolled;

        public IReadOnlySignal<Vector2> Offset => _offset;

        public IReadOnlySignal<Vector2> MaxOffset => _maxOffset;

        public IReadOnlySignal<Size> Viewport => _viewport;

        public ScrollSource? LastSource { get; private set; }

        public int Listeners => Scrolled?.GetInvocationList().Length ?? 0;

        public void ScrollTo(Vector2 offset, ScrollSource source)
        {
            _offset.Set(Vector2.Clamp(offset, Vector2.Zero, MaxOffset.Get()));
            LastSource = source;
            Scrolled?.Invoke(source);
        }

        // Both at once, as a scroll container publishes them after a layout.
        public void Resize(Vector2 maxOffset, Size viewport) =>
            ReactiveRuntime.Batch(() =>
            {
                _maxOffset.Set(maxOffset);
                _viewport.Set(viewport);
            });
    }
}
