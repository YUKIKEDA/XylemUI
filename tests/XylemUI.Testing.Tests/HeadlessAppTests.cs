using System.Numerics;
using XylemUI.Testing.XUnit;
using XylemUI.TestSupport;
using XylemUI.Text;
using static XylemUI.Elements;

namespace XylemUI.Testing.Tests;

// The headless app (design §12.2, §12.4, §12.5): its frames and timers on the virtual clock, the input it sends, the nodes it finds,
// and what it checks at its end. The trees here hold no text, so these tests run where HarfBuzz is not built.
public sealed class HeadlessAppTests
{
    private static readonly Color Red = Color.FromRgb(0xFF0000);
    private static readonly Color Blue = Color.FromRgb(0x0000FF);

    /// <summary>
    /// A frame asked for runs in one iteration that advances the clock by one frame interval; then the app is settled.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An app of a box whose background is a signal; the first frame has run.
    ///
    /// Steps:
    /// - Set the signal, which asks for a frame; pump until settled.
    ///
    /// Expected:
    /// - One iteration; the clock advanced by 1/60 s; one more frame presented; a second pump runs nothing.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task PumpAndSettle_AFrameAskedFor_RunsItOneIntervalLater()
    {
        var color = Signal.Create<Paint>(Red);
        await using HeadlessApp app = await HeadlessApp.StartAsync(() => Box().Width(10).Height(10).Background(color));
        int presents = app.PresentCount;
        TimeSpan before = app.Time.Elapsed;

        color.Set(Blue);
        Assert.Equal(1, app.PumpAndSettle());
        Assert.Equal(before + new HeadlessOptions().FrameInterval, app.Time.Elapsed);
        Assert.Equal(presents + 1, app.PresentCount);
        Assert.Equal(0, app.PumpAndSettle());
    }

    /// <summary>
    /// The start runs the frame that the root function's nodes asked for and leaves none: a pump right after it runs nothing.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A root function of a column of two boxes with a background, which ask for a frame as they are made.
    ///
    /// Steps:
    /// - Start the app; pump until settled.
    ///
    /// Expected:
    /// - The first frame presented, and the pump ran 0 iterations.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task StartAsync_RunsTheFirstFrame_AndLeavesNoneAsked()
    {
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Column(Box().Width(10).Height(10).Background(Red), Box().Width(10).Height(10).Background(Blue))
        );
        Assert.Equal(1, app.PresentCount);
        Assert.Equal(0, app.PumpAndSettle());
    }

    /// <summary>
    /// A pump waits for a running animation, frame by frame on the virtual clock, and an app that ends with one running fails at its
    /// disposal (design §2.14, "Tests").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Two apps of a box whose root makes an animation of 100 ms, at a frame interval of 1/60 s.
    ///
    /// Steps:
    /// - In the first, animate to 1 and pump until settled. In the second, animate to 1 and dispose it without a pump.
    ///
    /// Expected:
    /// - The first pump runs 8 iterations and ends with the value at 1: the first frame starts the move, and 1/60 s is 166,666
    ///   ticks, so 6 frames reach 99.9996 ms and the 7th reaches 100 ms; the second disposal throws <see cref="InvalidOperationException"/> naming a frame.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task PumpAndSettle_WaitsForAnAnimation_AndARunningOneFailsTheEnd()
    {
        Animation animation = null!;
        await using (
            HeadlessApp app = await HeadlessApp.StartAsync(() =>
            {
                animation = Animation.Create(TimeSpan.FromMilliseconds(100));
                return Box();
            })
        )
        {
            animation.AnimateTo(1);
            Assert.Equal(8, app.PumpAndSettle());
            Assert.Equal(1, animation.Value.Get());
        }

        HeadlessApp running = await HeadlessApp.StartAsync(() =>
        {
            animation = Animation.Create(TimeSpan.FromMilliseconds(100));
            return Box();
        });
        animation.AnimateTo(1);
        InvalidOperationException error = await Assert.ThrowsAsync<InvalidOperationException>(() => running.DisposeAsync().AsTask());
        Assert.Contains("a frame", error.Message, StringComparison.Ordinal);
    }

    /// <summary>
    /// The keyboard types text as one text input for each code point, to the focused node, and sends no control character.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An app of a focusable box that logs each text it gets and stops it; the box has the focus.
    ///
    /// Steps:
    /// - Type "a", the emoji U+1F600, a Tab, and "b" in one string.
    ///
    /// Expected:
    /// - The box got "a", "😀", and "b"; the typing reports every text sent handled.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task KeyboardType_Text_SendsEachCodePointToTheFocus()
    {
        var texts = new List<string>();
        Element box = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            box = Box()
                .Width(20)
                .Height(20)
                .Focusable()
                .OnTextInput(EventPhase.Bubble, (in TextInputEvent e) =>
                {
                    texts.Add(e.Text);
                    e.StopPropagation();
                })
        );
        Assert.True(app.Focus(box));

        bool handled = app.Keyboard.Type("a😀\tb");
        _ = app.PumpAndSettle();

        Assert.Equal(["a", "😀", "b"], texts);
        Assert.True(handled);
    }

    /// <summary>
    /// The app's text fields use the app's clipboard in memory, and a caret that does not blink unless the options ask for it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An app with the default options, and one with <see cref="HeadlessOptions.CaretBlink"/>.
    ///
    /// Steps:
    /// - Look <see cref="Clipboard.Current"/> up in the first app's root function; set its text and read the app's clipboard. Read the
    ///   settings of each app's tree.
    ///
    /// Expected:
    /// - The root finds the app's clipboard, empty at the start, and the app's holds what was set. The first app's caret does not blink;
    ///   the second blinks every 530 ms. Both have a caret 1 wide and Windows' default selection colors.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ClipboardAndCaret_DefaultOptions_AreInMemoryAndSteady()
    {
        IClipboard? provided = null;
        await using HeadlessApp steady = await HeadlessApp.StartAsync(() =>
        {
            provided = Clipboard.Current.Use();
            return Box();
        });
        await using HeadlessApp blinking = await HeadlessApp.StartAsync(() => Box(), new HeadlessOptions { CaretBlink = true });

        Assert.Same(steady.Clipboard, provided);
        Assert.Null(steady.Clipboard.Text);
        Assert.True(provided!.SetText("copied"));
        Assert.Equal("copied", steady.Clipboard.Text);
        Assert.Equal(TextEditingSettings.Default with { CaretBlink = null }, steady.Tree.TextEditing);
        Assert.Equal(TextEditingSettings.Default, blinking.Tree.TextEditing);
        Assert.Equal(TimeSpan.FromMilliseconds(530), blinking.Tree.TextEditing.CaretBlink);
    }

    /// <summary>
    /// With no frame asked for, a pump jumps the clock to the next timer and fires it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An app of a box, settled; a one-shot timer due 5 s later on the app's clock.
    ///
    /// Steps:
    /// - Pump until settled.
    ///
    /// Expected:
    /// - The timer fired, at 5 s after it was made; one iteration.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task PumpAndSettle_NoFrame_JumpsToTheNextTimer()
    {
        await using HeadlessApp app = await HeadlessApp.StartAsync(() => Box());
        TimeSpan start = app.Time.Elapsed;
        TimeSpan firedAt = TimeSpan.MinValue;
        using ITimer timer = app.Time.CreateTimer(_ => firedAt = app.Time.Elapsed, null, TimeSpan.FromSeconds(5), Timeout.InfiniteTimeSpan);

        Assert.Equal(1, app.PumpAndSettle());
        Assert.Equal(start + TimeSpan.FromSeconds(5), firedAt);
    }

    /// <summary>
    /// Work posted to the UI thread's synchronization context runs in a pump.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An app of a box, settled.
    ///
    /// Steps:
    /// - Post a callback to <see cref="SynchronizationContext.Current"/>; pump until settled.
    ///
    /// Expected:
    /// - The callback ran.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task PumpAndSettle_RunsTheUiQueue()
    {
        await using HeadlessApp app = await HeadlessApp.StartAsync(() => Box());
        bool ran = false;
        SynchronizationContext.Current!.Post(_ => ran = true, null);

        _ = app.PumpAndSettle();
        Assert.True(ran);
    }

    /// <summary>
    /// A timer that never stops keeps the app from settling: the pump throws after the iterations allowed and names what was left.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An app of a box whose background a periodic timer of 10 ms flips, with at most 50 iterations.
    ///
    /// Steps:
    /// - Pump until settled; stop the timer and pump again.
    ///
    /// Expected:
    /// - The first pump throws <see cref="InvalidOperationException"/> naming 50 iterations; after the timer stops, the app
    ///   settles.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task PumpAndSettle_NeverSettles_ThrowsAfterTheIterationsAllowed()
    {
        var color = Signal.Create<Paint>(Red);
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () => Box().Width(10).Height(10).Background(color),
            new HeadlessOptions { MaxIterations = 50 }
        );
        using ITimer timer = app.Time.CreateTimer(
            _ => color.Set(color.Get().Color == Red ? Blue : Red),
            null,
            TimeSpan.FromMilliseconds(10),
            TimeSpan.FromMilliseconds(10)
        );

        InvalidOperationException error = Assert.Throws<InvalidOperationException>(() => app.PumpAndSettle());
        Assert.Contains("50 iterations", error.Message, StringComparison.Ordinal);
        timer.Dispose();
        _ = app.PumpAndSettle();
    }

    /// <summary>
    /// A pump of a duration fires the timers due in it and runs one frame.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An app of a box whose background a one-shot timer due 100 ms later changes.
    ///
    /// Steps:
    /// - Pump 50 ms; then pump 50 ms more.
    ///
    /// Expected:
    /// - After 50 ms nothing presented; after 100 ms the timer fired and one frame presented, and no frame is left.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Pump_FiresTheTimersDue_AndRunsOneFrame()
    {
        var color = Signal.Create<Paint>(Red);
        await using HeadlessApp app = await HeadlessApp.StartAsync(() => Box().Width(10).Height(10).Background(color));
        using ITimer timer = app.Time.CreateTimer(_ => color.Set(Blue), null, TimeSpan.FromMilliseconds(100), Timeout.InfiniteTimeSpan);
        int presents = app.PresentCount;

        app.Pump(TimeSpan.FromMilliseconds(50));
        Assert.Equal(presents, app.PresentCount);
        app.Pump(TimeSpan.FromMilliseconds(50));
        Assert.Equal(presents + 1, app.PresentCount);
        Assert.Equal(0, app.PumpAndSettle());
    }

    /// <summary>
    /// An app that ends with a timer still due fails at its disposal, and one with a frame asked for does too.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Two apps of a box: one with a timer due 1 s later, one whose background was set without a pump.
    ///
    /// Steps:
    /// - Dispose each.
    ///
    /// Expected:
    /// - Each disposal throws <see cref="InvalidOperationException"/>: "1 timers" for the first, "a frame" for the second.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task DisposeAsync_AFrameOrATimerLeft_Throws()
    {
        HeadlessApp timed = await HeadlessApp.StartAsync(() => Box());
        ITimer timer = timed.Time.CreateTimer(_ => { }, null, TimeSpan.FromSeconds(1), Timeout.InfiniteTimeSpan);
        InvalidOperationException left = await Assert.ThrowsAsync<InvalidOperationException>(() => timed.DisposeAsync().AsTask());
        Assert.Contains("1 timers", left.Message, StringComparison.Ordinal);
        timer.Dispose();

        var color = Signal.Create<Paint>(Red);
        HeadlessApp framed = await HeadlessApp.StartAsync(() => Box().Width(10).Height(10).Background(color));
        color.Set(Blue);
        InvalidOperationException frame = await Assert.ThrowsAsync<InvalidOperationException>(() => framed.DisposeAsync().AsTask());
        Assert.Contains("a frame", frame.Message, StringComparison.Ordinal);
    }

    /// <summary>
    /// Find returns the one node of a test ID and throws for none and for two; FindAll returns them in preorder, or none.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An app of a column: a box "a", a row holding boxes "b" and "c", and a box "b" after the row.
    ///
    /// Steps:
    /// - Find "a", "b", and "z"; find all of "b" and of "z".
    ///
    /// Expected:
    /// - "a" is the first box; "b" and "z" throw <see cref="InvalidOperationException"/> (two and none); all of "b" are the box in
    ///   the row and then the last box; all of "z" is empty.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Find_ByTestId_OneOrThrows_AndFindAllIsInPreorder()
    {
        Element a = default;
        Element inRow = default;
        Element last = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Column(a = Box().TestId("a"), Row(inRow = Box().TestId("b"), Box().TestId("c")), last = Box().TestId("b"))
        );

        Assert.Equal(a, app.Find("a"));
        Assert.Contains("2 nodes", Assert.Throws<InvalidOperationException>(() => app.Find("b")).Message, StringComparison.Ordinal);
        Assert.Contains("No node", Assert.Throws<InvalidOperationException>(() => app.Find("z")).Message, StringComparison.Ordinal);
        Assert.Equal([inRow, last], app.FindAll("b"));
        Assert.Empty(app.FindAll("z"));
    }

    /// <summary>
    /// Find and FindAll look in the open popups too, after the window's tree, back to front.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An app of a box "p" with two open popups: the first holds a box "p", the second, opened from the first's, a box "q".
    ///
    /// Steps:
    /// - Settle; find "q"; find all of "p".
    ///
    /// Expected:
    /// - "q" is the second popup's box; all of "p" are the window's box and then the first popup's.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Find_LooksInTheOpenPopups_AfterTheWindow()
    {
        Element inWindow = default;
        Element inFirst = default;
        Element inSecond = default;
        var open = Signal.Create(true);
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            inWindow = Box()
                .Width(10)
                .Height(10)
                .TestId("p")
                .Popup(open, () =>
                    inFirst = Box().Width(10).Height(10).TestId("p").Popup(open, () => inSecond = Box().Width(10).Height(10).TestId("q"))
                )
        );
        _ = app.PumpAndSettle();

        Assert.Equal(inSecond, app.Find("q"));
        Assert.Equal([inWindow, inFirst], app.FindAll("p"));
    }

    /// <summary>
    /// A test ID set again replaces the old one, and a node that is removed takes its test ID with it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An app of a column holding a box "old" given the ID "new" after, and a box "shown" that a signal shows.
    ///
    /// Steps:
    /// - Find "old" and "new"; hide the box; pump; find all of "shown".
    ///
    /// Expected:
    /// - "old" finds nothing and "new" the box; after the box is hidden, "shown" finds nothing.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task TestId_Replaced_AndGoneWithItsNode()
    {
        var visible = Signal.Create(true);
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Column(Box().TestId("old").TestId("new"), Show(visible, () => Box().TestId("shown")))
        );
        Assert.Empty(app.FindAll("old"));
        _ = app.Find("new");
        _ = app.Find("shown");

        visible.Set(false);
        _ = app.PumpAndSettle();
        Assert.Empty(app.FindAll("shown"));
    }

    /// <summary>
    /// A click goes to the node at the center of the box it names, through hit testing, as the OS's mouse messages go.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An app of a row of two boxes of 40 x 20, "left" and "right", each counting its clicks.
    ///
    /// Steps:
    /// - Click "right" twice and "left" once.
    ///
    /// Expected:
    /// - "right" counted 2 and "left" 1; the pointer is at the center of "left", (20, 10).
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Click_GoesToTheNodeAtTheCenterOfTheBox()
    {
        int left = 0;
        int right = 0;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Row(Box().Width(40).Height(20).TestId("left").OnClick(() => left++), Box().Width(40).Height(20).TestId("right").OnClick(() => right++))
        );

        app.Pointer.Click(app.Find("right"));
        app.Pointer.Click(app.Find("right"));
        app.Pointer.Click(app.Find("left"));
        Assert.Equal((1, 2), (left, right));
        Assert.Equal((20, 10), app.Pointer.Position);
        _ = app.PumpAndSettle();
    }

    /// <summary>
    /// A click goes to the center of the node's drawn box: the drawn size a scroll bar's thumb has (design §5.0, "描く大きさ")
    /// changes the box, not the layout's.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An app of a column of one box of 100 x 20, "thumb", counting its clicks, given a drawn height of 80.
    ///
    /// Steps:
    /// - Pump; click "thumb".
    ///
    /// Expected:
    /// - The pointer is at (50, 40), the center of the drawn box (0, 0, 100, 80), not (50, 10) of the layout's; "thumb" counted 1.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Click_GoesToTheCenterOfTheDrawnBox()
    {
        int clicks = 0;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() => Column(Box().Width(100).Height(20).TestId("thumb").OnClick(() => clicks++)));

        Element thumb = app.Find("thumb");
        thumb.TreeOrThrow().SetDrawnSize(thumb.Node, float.NaN, 80);
        _ = app.PumpAndSettle();
        app.Pointer.Click(thumb);
        Assert.Equal(((50, 40), 1), (app.Pointer.Position, clicks));
        _ = app.PumpAndSettle();
    }

    /// <summary>
    /// The center of a node in a scrolled container is moved by the scroll position, so a click reaches the node that shows there.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An app of a scroll view 100 high over a column of five boxes 100 high, "b0" to "b4", each counting its clicks; a scale of 2.
    ///
    /// Steps:
    /// - Scroll to 100; pump; click "b1".
    ///
    /// Expected:
    /// - The pointer is at (50, 50) logical, (100, 100) physical, and "b1" counted 1, no other box.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Click_InAScrolledContainer_ReachesTheNodeShownThere()
    {
        var clicks = new int[5];
        var state = new ScrollState();
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
            {
                var boxes = new Element[5];
                for (int i = 0; i < 5; i++)
                {
                    int index = i;
                    boxes[i] = Box().Width(100).Height(100).TestId($"b{i}").OnClick(() => clicks[index]++);
                }

                return ScrollView(Column(boxes), state).Width(100).Height(100);
            },
            new HeadlessOptions { Scale = 2 }
        );

        state.ScrollTo(new Vector2(0, 100));
        _ = app.PumpAndSettle();
        app.Pointer.Click(app.Find("b1"));
        Assert.Equal((100, 100), app.Pointer.Position);
        Assert.Equal([0, 1, 0, 0, 0], clicks);
    }

    /// <summary>
    /// A pinned child of a scrolled container stays where it is drawn: a click reaches it there, and its accessibility box is there
    /// (row B10, design §13.1, "The scroll group").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An app of a scroll view 100 x 100 over a column of five boxes 100 high, each counting its clicks, and a pinned child "pin"
    ///   20 x 20 at its top right, a button that counts its clicks; a scale of 2.
    ///
    /// Steps:
    /// - Scroll to 100; pump; click "pin"; read its accessibility.
    ///
    /// Expected:
    /// - The pointer is at (90, 10) logical, (180, 20) physical; "pin" counted 1 and no box counted any.
    /// - Its accessibility box is (80, 0, 20, 20).
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Click_APinnedChildInAScrolledContainer_ReachesItWhereItIsDrawn()
    {
        var clicks = new int[5];
        int pinClicks = 0;
        var state = new ScrollState();
        Element pin = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
            {
                var boxes = new Element[5];
                for (int i = 0; i < 5; i++)
                {
                    int index = i;
                    boxes[i] = Box().Width(100).Height(100).OnClick(() => clicks[index]++);
                }

                Element view = ScrollView(Column(boxes), state).Width(100).Height(100);
                pin = Box()
                    .Width(20)
                    .Height(20)
                    .TestId("pin")
                    .OnClick(() => pinClicks++)
                    .Accessible(new AccessibilityInfo { Role = SemanticsRole.Button, Name = "Pin" })
                    .Pinned(top: 0, right: 0);
                UiWindow.Current!.Tree.AppendChild(view.Node, pin.Node);
                return view;
            },
            new HeadlessOptions { Scale = 2 }
        );

        state.ScrollTo(new Vector2(0, 100));
        _ = app.PumpAndSettle();
        app.Pointer.Click(app.Find("pin"));

        Assert.Equal((180, 20), app.Pointer.Position);
        Assert.Equal(1, pinClicks);
        Assert.Equal([0, 0, 0, 0, 0], clicks);
        Assert.Equal(new Rect(80, 0, 20, 20), app.AccessibilityOf(pin).Bounds);
    }

    /// <summary>
    /// A looping list tells Scrolled with the app as the source when the app moves it to an index and when a drag that ends between
    /// rows comes to rest on the middle row; the drag's own moves tell the pan (row B10, design §13.1, "The scroll group").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An app of a box 200 x 140 whose height scrolls, holding a looping list of 12 items in rows 20 high; its state records the
    ///   notices.
    ///
    /// Steps:
    /// - Move the list to index 600, centered; pump. Touch down at (100, 100), move up 32 in steps of 4, 1 ms apart, with a pump after
    ///   each; hold 200 ms; release; pump.
    ///
    /// Expected:
    /// - The move to the index tells App alone. The drag tells Pan, one or more times, and then App once, for the rest on a whole row.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Scrolled_ALoopingList_TellsTheAppForItsMoves()
    {
        var state = new VirtualListState();
        Signal<IReadOnlyList<int>> items = Signal.Create<IReadOnlyList<int>>([.. Enumerable.Range(0, 12)]);
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Box()
                .Width(200)
                .Height(140)
                .Overflow(Overflow.Visible, Overflow.Scroll)
                .VirtualFor(items, static i => i, static item => Box().Height(20), state, new VirtualOptions { Loop = true })
        );
        _ = app.PumpAndSettle();
        var told = new List<ScrollSource>();
        state.Scroll.Scrolled += told.Add;

        state.ScrollToIndex(600, ScrollAlign.Center);
        _ = app.PumpAndSettle();
        ScrollSource[] moved = [.. told];
        told.Clear();
        Touch(PointerInputKind.Down, 100);
        for (int y = 96; y >= 68; y -= 4)
        {
            app.Time.Advance(TimeSpan.FromMilliseconds(1));
            Touch(PointerInputKind.Move, y);
            _ = app.PumpAndSettle();
        }

        app.Time.Advance(TimeSpan.FromMilliseconds(200));
        Touch(PointerInputKind.Up, 68);
        _ = app.PumpAndSettle();

        Assert.Equal([ScrollSource.App], moved);
        Assert.Equal(ScrollSource.App, told[^1]);
        Assert.NotEmpty(told[..^1]);
        Assert.All(told[..^1], source => Assert.Equal(ScrollSource.Pan, source));
        Assert.Equal(0f, state.Scroll.Offset.Get().Y % 20f);

        void Touch(PointerInputKind kind, int y) =>
            app.Input.Handle(
                new PointerInput(
                    kind,
                    100,
                    y,
                    kind == PointerInputKind.Move ? PointerButton.None : PointerButton.Left,
                    kind == PointerInputKind.Up ? PointerButtons.None : PointerButtons.Left,
                    KeyModifiers.None,
                    kind == PointerInputKind.Move ? 0 : 1,
                    app.Time.Elapsed,
                    PointerType.Touch,
                    PointerId: 1
                )
            );
    }

    /// <summary>
    /// A key goes to the focused node, and the window's activation moves the focus out and back in.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An app of a focusable box "box" that records its key downs and its focus events.
    ///
    /// Steps:
    /// - Focus it; press Enter; make the window inactive, then active.
    ///
    /// Expected:
    /// - Focus returns true; the press reported handled is false, and the box saw Enter; the focus events are FocusIn, FocusOut,
    ///   FocusIn.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Keyboard_GoesToTheFocusedNode_AndActivationMovesTheFocus()
    {
        var keys = new List<Key>();
        var focus = new List<FocusEventKind>();
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Box()
                .Width(10)
                .Height(10)
                .TestId("box")
                .Focusable()
                .On(KeyEventKind.Down, EventPhase.Bubble, (in KeyEvent e) => keys.Add(e.Key))
                .On(FocusEventKind.FocusIn, EventPhase.Bubble, (in FocusEvent e) => focus.Add(e.Kind))
                .On(FocusEventKind.FocusOut, EventPhase.Bubble, (in FocusEvent e) => focus.Add(e.Kind))
        );

        Assert.True(app.Focus(app.Find("box")));
        Assert.False(app.Keyboard.Press(Key.Enter));
        app.SetActive(false);
        app.SetActive(true);
        _ = app.PumpAndSettle();
        Assert.Equal([Key.Enter], keys);
        Assert.Equal([FocusEventKind.FocusIn, FocusEventKind.FocusOut, FocusEventKind.FocusIn], focus);
    }

    /// <summary>
    /// The leak check passes for scopes the root owns, and names an effect that nothing owns.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Two apps of a box: one with an effect made in its root function, one whose root function posts work to the UI queue that
    ///   makes an effect there, where no scope is current, so nothing owns it.
    ///
    /// Steps:
    /// - Check the first; pump the second and check it.
    ///
    /// Expected:
    /// - The first passes; the second throws <see cref="InvalidOperationException"/> naming one scope, an effect.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task AssertNoLeakedScopes_OwnedPasses_AnUnownedEffectIsNamed()
    {
        await using (
            HeadlessApp owned = await HeadlessApp.StartAsync(() =>
            {
                _ = Effect.Create(() => { });
                return Box();
            })
        )
        {
            owned.AssertNoLeakedScopes();
        }

        Effect? leaked = null;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
        {
            SynchronizationContext.Current!.Post(_ => leaked = Effect.Create(() => { }, "Leaky"), null);
            return Box();
        });
        _ = app.PumpAndSettle();
        InvalidOperationException error = Assert.Throws<InvalidOperationException>(app.AssertNoLeakedScopes);
        Assert.Contains("1 scopes", error.Message, StringComparison.Ordinal);
        Assert.Contains("Leaky (effect)", error.Message, StringComparison.Ordinal);
        leaked!.Dispose();
    }

    /// <summary>
    /// The scopes of an app that is still alive are not the leaks of an app started after it, also when the scope tracker was
    /// turned off in between: the tracker keeps what it recorded (PR #1078's review, O3).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The scope tracker off.
    ///
    /// Steps:
    /// - Start an app of a column of two boxes and leave it alive; turn the tracker off. Start a second app of a box, check it for
    ///   leaks, and dispose it; dispose the first.
    ///
    /// Expected:
    /// - The tracker records the first app's scopes; the second app's check passes.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task AssertNoLeakedScopes_AnEarlierAppStillAlive_IsNotALeak()
    {
        bool was = ScopeTracker.IsEnabled;
        ScopeTracker.IsEnabled = false;
        try
        {
            await using HeadlessApp earlier = await HeadlessApp.StartAsync(() => Column(Box(), Box()));
            int tracked = 0;
            ScopeTracker.ForEachActiveScope(_ => tracked++);
            ScopeTracker.IsEnabled = false;

            await using HeadlessApp app = await HeadlessApp.StartAsync(() => Box());
            app.AssertNoLeakedScopes();

            Assert.True(tracked > 0);
        }
        finally
        {
            ScopeTracker.IsEnabled = was;
        }
    }

    /// <summary>
    /// An app starts only on the UI thread.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A test thread of xUnit's, not the UI thread.
    ///
    /// Steps:
    /// - Start an app.
    ///
    /// Expected:
    /// - It throws <see cref="InvalidOperationException"/> that names HeadlessSession.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [Fact]
    public async Task StartAsync_OffTheUiThread_Throws()
    {
        InvalidOperationException error = await Assert.ThrowsAsync<InvalidOperationException>(() => HeadlessApp.StartAsync(() => Box()));
        Assert.Contains("HeadlessSession", error.Message, StringComparison.Ordinal);
    }

    /// <summary>
    /// A worker of an app posts through <see cref="UiDispatcher.Current"/>, which is the session's dispatcher, and the message
    /// reaches the app's receiver at the next pump. Two apps one after the other use the same dispatcher: disposing the first
    /// leaves it in place for the second.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Two apps of a box, started one after the other, whose root functions each add a receiver of <c>Ping</c> that records the
    ///   number and whether it runs on the UI thread.
    ///
    /// Steps:
    /// - Start the first app. A worker thread reads <see cref="UiDispatcher.Current"/> and posts <c>Ping</c> 1 to it; join it and
    ///   pump until settled. Dispose the app.
    /// - Start the second app and do the same with <c>Ping</c> 2.
    ///
    /// Expected:
    /// - Both workers read the session's dispatcher (<see cref="HeadlessSession.Dispatcher"/>).
    /// - The first app's receiver got 1, and the second's got 2, each on the UI thread.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task StartAsync_TwoAppsInTurn_AWorkerPostsThroughCurrentToEach()
    {
        (IUiDispatcher first, List<int> firstReceived, bool firstOnUiThread) = await PostThroughCurrentAsync(1);
        (IUiDispatcher second, List<int> secondReceived, bool secondOnUiThread) = await PostThroughCurrentAsync(2);

        Assert.Same(HeadlessSession.Dispatcher, first);
        Assert.Same(HeadlessSession.Dispatcher, second);
        Assert.Equal([1], firstReceived);
        Assert.Equal([2], secondReceived);
        Assert.True(firstOnUiThread);
        Assert.True(secondOnUiThread);
    }

    /// <summary>
    /// Disposing the app disposes the rasterizer its renderer made, which the glyph atlas, given that one rasterizer, leaves to the
    /// app; the rasterizer goes before the renderer that made it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A renderer of the test's own that counts the rasterizers it makes, and whose rasterizer and itself write their disposal
    ///   into one list.
    ///
    /// Steps:
    /// - Start an app of a box with the renderer; copy the list; dispose the app.
    ///
    /// Expected:
    /// - The renderer made one rasterizer. The copy is empty; after the disposal the list is the rasterizer, then the renderer.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task DisposeAsync_DisposesTheRasterizerTheRendererMade_BeforeTheRenderer()
    {
        var renderer = new RecordingRenderer();
        HeadlessApp app = await HeadlessApp.StartAsync(() => Box(), new HeadlessOptions { Renderer = () => renderer });
        string[] before = [.. renderer.Disposed];

        await app.DisposeAsync();

        Assert.Equal(1, renderer.Rasterizers);
        Assert.Empty(before);
        Assert.Equal(["rasterizer", "renderer"], renderer.Disposed);
    }

    /// <summary>
    /// A root wrapper that throws fails the start (a root function that throws shows the error node instead, design §2.2.2), and
    /// the app it leaves disposes the rasterizer its renderer made, before the renderer, as a disposal does.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A renderer of the test's own that counts the rasterizers it makes, and whose rasterizer and itself write their disposal
    ///   into one list.
    ///
    /// Steps:
    /// - Start an app with the renderer and a root wrapper that throws <see cref="InvalidOperationException"/>.
    ///
    /// Expected:
    /// - The start throws that exception; the renderer made one rasterizer; the list is the rasterizer, then the renderer.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task StartAsync_ARootWrapperThatThrows_DisposesTheRasterizerTheRendererMade()
    {
        var renderer = new RecordingRenderer();
        var thrown = new InvalidOperationException("The root wrapper of the test throws.");

        Exception caught = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            HeadlessApp.StartAsync(() => Box(), new HeadlessOptions { Renderer = () => renderer, RootWrapper = _ => throw thrown })
        );

        Assert.Same(thrown, caught);
        Assert.Equal(1, renderer.Rasterizers);
        Assert.Equal(["rasterizer", "renderer"], renderer.Disposed);
    }

    // Starts an app whose root adds a receiver of Ping, posts Ping(number) from a worker through UiDispatcher.Current, pumps until
    // settled, and disposes the app. Returns what the worker read and what the receiver got.
    private static async Task<(IUiDispatcher Read, List<int> Received, bool OnUiThread)> PostThroughCurrentAsync(int number)
    {
        var received = new List<int>();
        bool onUiThread = false;
        IUiDispatcher? read = null;
        await using (
            HeadlessApp app = await HeadlessApp.StartAsync(() =>
            {
                UiMessage.On<Ping>(ping =>
                {
                    received.Add(ping.Number);
                    onUiThread = UiThread.CheckAccess();
                });
                return Box();
            })
        )
        {
            var worker = TestThread.Start(() =>
            {
                read = UiDispatcher.Current;
                read.Post(new Ping(number));
            });
            worker.Join();
            _ = app.PumpAndSettle();
        }

        return (read!, received, onUiThread);
    }

    private sealed record Ping(int Number) : UiMessage;

    // A renderer that draws nothing, counts the rasterizers it makes, and writes into Disposed when its rasterizer ("rasterizer") and
    // itself ("renderer") are disposed.
    private sealed class RecordingRenderer : HeadlessRenderer
    {
        public List<string> Disposed { get; } = [];

        public int Rasterizers { get; private set; }

        internal override IRenderTarget Target { get; } = new HeadlessTarget(null);

        internal override IGlyphRasterizer CreateRasterizer()
        {
            Rasterizers++;
            return new RecordingRasterizer(Disposed);
        }

        internal override void Resize(int width, int height) { }

        internal override Color[] Capture(out int width, out int height)
        {
            (width, height) = (0, 0);
            return [];
        }

        protected override void Dispose(bool disposing)
        {
            Disposed.Add("renderer");
            base.Dispose(disposing);
        }
    }

    // A rasterizer that gives every glyph an empty box, as the headless one does, and writes its disposal into the list.
    private sealed class RecordingRasterizer(List<string> disposed) : IGlyphRasterizer, IDisposable
    {
        public GlyphBox Measure(in GlyphKey glyph) => default;

        public void Rasterize(in GlyphKey glyph, Span<byte> destination, int stride) { }

        public void Dispose() => disposed.Add("rasterizer");
    }

    /// <summary>
    /// A click on a node goes to the place the node is drawn at: its own transform and its ancestors' are applied (design §12.4).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A box of 200 by 200, at the window's origin, that holds a box of 20 by 20 at its top left, whose clicks are counted; the
    ///   transforms of the case are on the outer and on the inner box.
    ///
    /// Steps:
    /// - Click the inner box.
    ///
    /// Expected:
    /// - The pointer is at the center of the inner box as it is drawn, and the inner box has one click.
    /// </remarks>
    /// <param name="outerScale">The outer box's scale, about its center.</param>
    /// <param name="innerX">How far the inner box is moved to the right by its transform.</param>
    /// <param name="x">The x where the inner box's center is drawn.</param>
    /// <param name="y">The y.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(1, 0, 10, 10)]
    [InlineData(1, 60, 70, 10)]
    [InlineData(0.5f, 0, 55, 55)]
    [InlineData(0.5f, 60, 85, 55)]
    public async Task Click_ANodeWithATransform_LandsWhereItIsDrawn(float outerScale, float innerX, int x, int y)
    {
        int clicks = 0;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Column(
                Column(
                        Box()
                            .Width(20)
                            .Height(20)
                            .Background(Red)
                            .Transform(Matrix3x2.CreateTranslation(innerX, 0))
                            .TestId("inner")
                            .OnClick(() => clicks++)
                    )
                    .Width(200)
                    .Height(200)
                    .Transform(Matrix3x2.CreateScale(outerScale))
            )
        );

        app.Pointer.Click(app.Find("inner"));

        Assert.Equal((x, y), app.Pointer.Position);
        Assert.Equal(1, clicks);
    }
}
