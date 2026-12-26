using XylemUI.Primitives;
using XylemUI.Testing;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;

namespace XylemUI.Desktop.Tests;

// What a hot reload does (design §2.13, "ホットリロード", row H1b): the runtime's update, from the thread that applied it, makes
// every open window again from its root on the UI thread; the old trees' effects stop, and the signals keep their values. The
// update is called here as the runtime's agent calls it; the runs under dotnet watch are the acceptance's.
[Collection(HotReloadGroup.Name)]
public sealed class HotReloadTests
{
    /// <summary>
    /// An update from another thread makes the root again on the UI thread, and the root's signal keeps its value.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Signals are kept. A headless window whose root makes one signal and counts its runs; the signal is set to 5.
    ///
    /// Steps:
    /// - Call the update from a worker thread; pump.
    ///
    /// Expected:
    /// - The root ran twice; its second signal is the first, holding 5; one rebuild ran, and no exception was reported.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Update_FromAWorker_RebuildsTheRoot_AndKeepsItsSignal()
    {
        using IDisposable keep = HotReloadGroup.KeepSignals();
        var made = new List<Signal<int>>();
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
        {
            var count = Signal.Create(0);
            made.Add(count);
            return Box();
        });
        made[0].Set(5);

        await Task.Run(() => HotReload.UpdateApplication(null), TestContext.Current.CancellationToken);
        _ = app.PumpAndSettle();

        Assert.Equal(2, made.Count);
        Assert.Same(made[0], made[1]);
        Assert.Equal(5, made[1].Peek());
        Assert.Equal(1, HotReload.RebuildCount);
        Assert.Empty(app.TakeExceptions());
    }

    /// <summary>
    /// The old tree's effects stop with it: after a rebuild, a change runs the new root's effect alone.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Signals are kept. A headless window whose root makes an effect that counts its runs of a signal made outside the window.
    ///
    /// Steps:
    /// - Rebuild; pump; set the signal; pump.
    ///
    /// Expected:
    /// - Three runs: the first root's, the second root's, and the second root's again for the change.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Rebuild_StopsTheOldEffects()
    {
        using IDisposable keep = HotReloadGroup.KeepSignals();
        Signal<int> tick = Signal.Create(0);
        int runs = 0;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
        {
            _ = Effect.Create(() =>
            {
                _ = tick.Get();
                runs++;
            });
            return Box();
        });

        HotReload.UpdateApplication(null);
        _ = app.PumpAndSettle();
        tick.Set(1);
        _ = app.PumpAndSettle();

        Assert.Equal(3, runs);
    }

    /// <summary>
    /// A signal whose name changed starts from its first value; the others keep theirs.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Signals are kept. A headless window whose root makes a signal <c>kept</c> and, by a version the test sets, a signal named
    ///   <c>before</c> or one named <c>after</c>, each first holding 1. Both signals of version 0 are set to 9.
    ///
    /// Steps:
    /// - Set the version to 1, as an edit that renames <c>before</c>; rebuild; pump.
    ///
    /// Expected:
    /// - <c>kept</c> holds 9 and is the same signal; <c>after</c> holds 1.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task RenamedSignal_StartsFromItsFirstValue()
    {
        using IDisposable keep = HotReloadGroup.KeepSignals();
        int version = 0;
        var kept = new List<Signal<int>>();
        var renamed = new List<Signal<int>>();
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
        {
            var same = Signal.Create(1);
            kept.Add(same);
            if (version == 0)
            {
                var before = Signal.Create(1);
                renamed.Add(before);
            }
            else
            {
                var after = Signal.Create(1);
                renamed.Add(after);
            }

            return Box();
        });
        kept[0].Set(9);
        renamed[0].Set(9);

        version = 1;
        HotReload.UpdateApplication(null);
        _ = app.PumpAndSettle();

        Assert.Same(kept[0], kept[1]);
        Assert.Equal(9, kept[1].Peek());
        Assert.NotSame(renamed[0], renamed[1]);
        Assert.Equal(1, renamed[1].Peek());
    }

    /// <summary>
    /// A virtualized list scrolled to its middle takes its rows' signals back: the rebuild lays the window out before it ends.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Signals are kept. A headless window whose root is a box of 200 x 100 with a <c>VirtualFor</c> of 50 items, rows 20 high
    ///   (a fixed extent, so that the kept position is the same row), each row making a signal recorded by its item; the list's
    ///   state is the test's. Scrolled to item 30 at the start.
    ///
    /// Steps:
    /// - Record the rows' signals; rebuild; pump.
    ///
    /// Expected:
    /// - Item 30's row was made before and after, and each item made both times holds its first signal.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ScrolledVirtualList_KeepsItsRowsSignals()
    {
        using IDisposable keep = HotReloadGroup.KeepSignals();
        Signal<IReadOnlyList<int>> items = Signal.Create<IReadOnlyList<int>>([.. Enumerable.Range(0, 50)]);
        var state = new VirtualListState();
        var rows = new Dictionary<int, Signal<int>>();
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Box()
                .Width(200)
                .Height(100)
                .Overflow(Overflow.Visible, Overflow.Scroll)
                .VirtualFor(
                    items,
                    static item => item,
                    row =>
                    {
                        var mark = Signal.Create(0);
                        rows[row.Get()] = mark;
                        return Box().Height(20);
                    },
                    state,
                    new VirtualOptions { FixedExtent = 20 }
                )
        );
        state.ScrollToIndex(30, ScrollAlign.Top);
        _ = app.PumpAndSettle();
        var first = new Dictionary<int, Signal<int>>(rows);
        rows.Clear();

        HotReload.UpdateApplication(null);
        _ = app.PumpAndSettle();

        Assert.Contains(30, first.Keys);
        Assert.Contains(30, rows.Keys);
        foreach (int item in rows.Keys.Where(first.ContainsKey))
        {
            Assert.Same(first[item], rows[item]);
        }
    }

    /// <summary>
    /// The windows a window owns stay open through a rebuild (row MW1, design §6.0.1), where the user put them: each is made again from
    /// the code its owner's new root gives, keeps its signals, and follows its element of the new tree.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Signals are kept. A headless window with a modal Window element, open; its content makes a signal, a virtualized list whose
    ///   rows make signals, and another Window element, open, whose content makes a signal. Each records what it made. The second window
    ///   is moved, and its first signal set to 5, the third window's to 7. The modal window's Closing records the run of the root it is of.
    ///
    /// Steps:
    /// - Rebuild; pump. Close the second window as the user. Open it again with its signal.
    ///
    /// Expected:
    /// - The same three windows, the moved one where it was, and the first still takes no input. Each content ran twice and took its
    ///   signals back with their values, the rows of the list too. Nothing was reported.
    /// - The close asks the new tree's Closing alone, closes the third window too, and gives the first its input back; the new tree's signal opens a new window.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task OwnedWindows_StayOpen_AndAreRebuiltWithTheirOwner()
    {
        using IDisposable keep = HotReloadGroup.KeepSignals();
        Signal<bool> open = Signal.Create(true);
        Signal<IReadOnlyList<int>> items = Signal.Create<IReadOnlyList<int>>([.. Enumerable.Range(0, 5)]);
        var counts = new List<Signal<int>>();
        var inner = new List<Signal<int>>();
        var rows = new List<Signal<int>>();
        var asked = new List<int>();
        int runs = 0;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
        {
            int run = ++runs;
            return Window(
                open,
                () =>
                {
                    var count = Signal.Create(0);
                    counts.Add(count);
                    return Column(
                        Box()
                            .Width(100)
                            .Height(100)
                            .Overflow(Overflow.Visible, Overflow.Scroll)
                            .VirtualFor(
                                items,
                                static item => item,
                                _ =>
                                {
                                    var mark = Signal.Create(0);
                                    rows.Add(mark);
                                    return Box().Height(20);
                                },
                                new VirtualListState(),
                                new VirtualOptions { FixedExtent = 20 }
                            ),
                        Window(Signal.Create(true), () =>
                        {
                            var deep = Signal.Create(0);
                            inner.Add(deep);
                            return Box();
                        })
                    );
                },
                new OwnedWindowOptions { IsModal = true, Closing = _ => asked.Add(run) }
            );
        });
        _ = app.PumpAndSettle();
        HeadlessWindow[] before = [.. app.Windows];
        var moved = new WindowPlacement(new ScreenPoint(700, 500), 300, 200, WindowState.Normal);
        before[1].MoveTo(moved);
        counts[0].Set(5);
        inner[0].Set(7);
        foreach (Signal<int> row in rows)
        {
            row.Set(9);
        }

        int made = rows.Count;
        HotReload.RebuildAll();
        _ = app.PumpAndSettle();

        Assert.Equal(3, before.Length);
        Assert.Equal(before, app.Windows);
        Assert.Equal(moved, before[1].Placement);
        Assert.False(before[0].TakesInput);
        Assert.Equal([5, 5], counts.Select(count => count.Peek()));
        Assert.Equal([7, 7], inner.Select(count => count.Peek()));
        Assert.True(made > 0);
        Assert.Equal(made * 2, rows.Count);
        Assert.All(rows, row => Assert.Equal(9, row.Peek()));
        Assert.Empty(app.TakeExceptions());

        before[1].Close();
        _ = app.PumpAndSettle();

        Assert.Equal([2], asked);
        Assert.Same(before[0], Assert.Single(app.Windows));
        Assert.True(before[0].TakesInput);
        Assert.False(open.Peek());

        open.Set(true);
        _ = app.PumpAndSettle();

        Assert.Equal(3, app.Windows.Count);
        Assert.NotSame(before[1], app.Windows[1]);
        app.AssertNoLeakedScopes();
    }

    /// <summary>
    /// An owned window whose element the new code has no more closes with the old tree, and gives its owner the input back.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Signals are kept. A headless window whose first root has a modal Window element, open, and whose second root has none.
    ///
    /// Steps:
    /// - Rebuild; pump.
    ///
    /// Expected:
    /// - The first window alone is open and takes input. Closing was not asked, and nothing was reported.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task OwnedWindow_OfAnElementTakenOut_Closes()
    {
        using IDisposable keep = HotReloadGroup.KeepSignals();
        int runs = 0;
        int asked = 0;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            ++runs == 1 ? Window(Signal.Create(true), Box, new OwnedWindowOptions { IsModal = true, Closing = _ => asked++ }) : Box()
        );
        _ = app.PumpAndSettle();
        HeadlessWindow main = app.Windows[0];
        Assert.False(main.TakesInput);

        HotReload.RebuildAll();
        _ = app.PumpAndSettle();

        Assert.Same(main, Assert.Single(app.Windows));
        Assert.True(main.TakesInput);
        Assert.Equal(0, asked);
        Assert.Empty(app.TakeExceptions());
        app.AssertNoLeakedScopes();
    }

    /// <summary>
    /// The rebuilt root reads the window's file dialogs as the first one did (design §6.0.3, "持ち主"): a dialog it opens is the
    /// window's.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Signals are kept. A headless window whose root reads <see cref="FileDialogs.Current"/> each time it runs.
    ///
    /// Steps:
    /// - Rebuild the open windows; pump; open a file through what the second run read; pump; cancel the request; pump.
    ///
    /// Expected:
    /// - The root ran twice and read a value both times; one request was recorded, over the window, and the call returned null.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task RebuiltRoot_ReadsTheWindowsFileDialogs()
    {
        using IDisposable keep = HotReloadGroup.KeepSignals();
        var read = new List<IFileDialogs?>();
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
        {
            read.Add(FileDialogs.Current.Use());
            return Box();
        });

        HotReload.RebuildAll();
        _ = app.PumpAndSettle();
        Task<string?> opened = read[^1]!.OpenFileAsync();
        _ = app.PumpAndSettle();
        HeadlessFileDialogRequest request = Assert.Single(app.FileDialogs.Requests);
        request.Cancel();
        _ = app.PumpAndSettle();

        Assert.Equal(2, read.Count);
        Assert.All(read, Assert.NotNull);
        Assert.Same(app.Windows[0], request.Window);
        Assert.Null(await opened);
    }

    /// <summary>
    /// A window that closed is not rebuilt.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Signals are kept. A headless window, disposed.
    ///
    /// Steps:
    /// - Rebuild the open windows.
    ///
    /// Expected:
    /// - The root ran once; no rebuild ran.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ClosedWindow_IsNotRebuilt()
    {
        using IDisposable keep = HotReloadGroup.KeepSignals();
        int runs = 0;
        HeadlessApp app = await HeadlessApp.StartAsync(() =>
        {
            runs++;
            return Box();
        });
        await app.DisposeAsync();

        HotReload.RebuildAll();

        Assert.Equal(1, runs);
        Assert.Equal(0, HotReload.RebuildCount);
    }

    /// <summary>
    /// A validation the app holds outside the root goes to the rebuilt field: the old field gives it up, the new one takes it, and
    /// nothing is reported.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Signals are kept. A <c>FieldValidation</c> made outside the window; a headless window whose root is a field with a text field
    ///   and that validation.
    ///
    /// Steps:
    /// - Rebuild; pump; rebuild again; pump.
    ///
    /// Expected:
    /// - Each time, no exception is reported, and the validation's field is one whose node is in the window's tree.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task HeldValidation_GoesToTheRebuiltField()
    {
        using IDisposable keep = HotReloadGroup.KeepSignals();
        Signal<string> name = Signal.Create(string.Empty);
        var validation = new FieldValidation<string>(name, static v => v.Length == 0 ? "Required" : null);
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Field(Elements.Text("Name"), () => TextField(name), new FieldOptions { Validation = validation })
        );

        for (int round = 0; round < 2; round++)
        {
            HotReload.RebuildAll();
            _ = app.PumpAndSettle();

            Assert.Empty(app.TakeExceptions());
            FieldEntry field = Assert.IsType<FieldEntry>(validation.Field);
            Assert.True(field.Tree.Nodes.IsAlive(field.Target));
        }
    }

    /// <summary>
    /// A text editing the app holds outside the root goes to the rebuilt text field, and nothing is reported.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Signals are kept. A <c>TextEditing</c> made outside the window; a headless window whose root is a text field with it.
    ///
    /// Steps:
    /// - Rebuild; pump; rebuild again; pump.
    ///
    /// Expected:
    /// - Each time, no exception is reported, and the editing's field is a node of the window's tree.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task HeldTextEditing_GoesToTheRebuiltField()
    {
        using IDisposable keep = HotReloadGroup.KeepSignals();
        Signal<string> text = Signal.Create(string.Empty);
        var editing = new TextEditing();
        await using HeadlessApp app = await HeadlessApp.StartAsync(() => TextField(text, new TextFieldOptions { Editing = editing }));

        for (int round = 0; round < 2; round++)
        {
            HotReload.RebuildAll();
            _ = app.PumpAndSettle();

            Assert.Empty(app.TakeExceptions());
            Assert.True(app.Tree.Nodes.IsAlive(editing.Field));
        }
    }

    /// <summary>
    /// A rebuild makes every open window of the app again, the first and one the app opened later, each with its signals.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Signals are kept. A headless app whose first window's root makes a signal, set to 5, and a text of it; a second window, opened
    ///   by <c>HeadlessApp.OpenWindow</c>, whose root makes another, set to 7, and a text of it. Each root counts its runs.
    ///
    /// Steps:
    /// - Rebuild; pump.
    ///
    /// Expected:
    /// - Each root ran twice; the first window shows "first 5" and the second "second 7"; no exception is reported.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task EveryOpenWindow_IsRebuilt_WithItsSignals()
    {
        using IDisposable keep = HotReloadGroup.KeepSignals();
        int firstRuns = 0;
        int secondRuns = 0;
        Signal<int>? first = null;
        Signal<int>? second = null;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
        {
            firstRuns++;
            Signal<int> count = Signal.Create(0);
            first ??= count;
            return Elements.Text(() => "first " + count.Get());
        });
        HeadlessWindow other = app.OpenWindow(() =>
        {
            secondRuns++;
            Signal<int> count = Signal.Create(0);
            second ??= count;
            return Elements.Text(() => "second " + count.Get());
        });
        first!.Set(5);
        second!.Set(7);
        _ = app.PumpAndSettle();

        HotReload.RebuildAll();
        _ = app.PumpAndSettle();

        Assert.Equal(2, firstRuns);
        Assert.Equal(2, secondRuns);
        _ = app.Find("first 5");
        _ = other.Find("second 7");
        Assert.Empty(app.TakeExceptions());
    }

    /// <summary>
    /// The kinds of edit of the row's end condition, each as the code after it runs: a changed lambda, a signal made in a child
    /// function, a signal added before another, and a signal whose type changed. The signals keep their values, and only the one whose
    /// type changed starts from its first value.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Signals are kept. A headless window whose root, by a version the test sets, returns a box or a column (the lambda's body),
    ///   makes the signal <c>count</c> after, at version 1, a new signal <c>added</c>, calls a child function that makes the signal
    ///   <c>child</c>, and makes the signal <c>typed</c> as an <see cref="int"/> or, at version 1, as a <see cref="string"/>. <c>count</c>,
    ///   <c>child</c> and <c>typed</c> are set at version 0.
    ///
    /// Steps:
    /// - Set the version to 1; rebuild; pump.
    ///
    /// Expected:
    /// - <c>count</c> and <c>child</c> are the same signals with their values; <c>added</c> holds its first value; <c>typed</c> is a
    ///   new signal holding its first value; no exception is reported.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task EditKinds_KeepTheSignals_AndATypeChangeStartsAgain()
    {
        using IDisposable keep = HotReloadGroup.KeepSignals();
        int version = 0;
        var counts = new List<Signal<int>>();
        var children = new List<Signal<int>>();
        var fresh = new List<Signal<int>>();
        var typedInts = new List<Signal<int>>();
        var typedStrings = new List<Signal<string>>();
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
        {
            if (version == 1)
            {
                var added = Signal.Create(7);
                fresh.Add(added);
            }

            var count = Signal.Create(0);
            counts.Add(count);
            children.Add(Child());
            if (version == 0)
            {
                var typed = Signal.Create(1);
                typedInts.Add(typed);
            }
            else
            {
                var typed = Signal.Create("first");
                typedStrings.Add(typed);
            }

            return version == 0 ? Box() : Column();
        });
        counts[0].Set(5);
        children[0].Set(6);
        typedInts[0].Set(8);

        version = 1;
        HotReload.RebuildAll();
        _ = app.PumpAndSettle();

        Assert.Same(counts[0], counts[1]);
        Assert.Equal(5, counts[1].Peek());
        Assert.Same(children[0], children[1]);
        Assert.Equal(6, children[1].Peek());
        Assert.Equal(7, Assert.Single(fresh).Peek());
        Assert.Equal("first", Assert.Single(typedStrings).Peek());
        Assert.Empty(app.TakeExceptions());
    }

    // A child function of the root, as a part's function: its signal is keyed in the root's scope by its own call.
    private static Signal<int> Child()
    {
        var child = Signal.Create(0);
        return child;
    }

    /// <summary>
    /// A rebuild gives the focus, the caret and selection of a text field, and a scroll position back to the nodes at the same
    /// places (design §2.13, "フォーカス、キャレット、スクロール").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Signals are kept. A headless window whose root is a scroll view of 100 px high around a column of a text field "first", a
    ///   text field "second" holding "hello", and a box of 400 px. The second field has the focus, the selection from 1 to 3, and
    ///   the view is scrolled by 40 px.
    ///
    /// Steps:
    /// - Rebuild; pump.
    ///
    /// Expected:
    /// - The focused node is the new second field; its selection is from 1 to 3; the view's position is 40 px; the root ran twice.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Rebuild_PutsTheFocusCaretAndScrollBack()
    {
        using IDisposable keep = HotReloadGroup.KeepSignals();
        Signal<string> first = Signal.Create("first");
        Signal<string> second = Signal.Create("hello");
        int runs = 0;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
        {
            runs++;
            return ScrollView(Column(TextField(first), TextField(second).TestId("second"), Box().Height(400))).Height(100).TestId("view");
        });
        Assert.True(app.Focus(app.Find("second")));
        _ = app.PumpAndSettle();
        _ = app.Keyboard.Press(Key.Home);
        _ = app.Keyboard.Press(Key.Right);
        _ = app.Keyboard.Press(Key.Right, KeyModifiers.Shift);
        _ = app.Keyboard.Press(Key.Right, KeyModifiers.Shift);
        app.Tree.ScrollStateOf(app.Find("view").Node)!.ScrollTo(new System.Numerics.Vector2(0, 40));
        _ = app.PumpAndSettle();
        TextSelection before = SelectionOf(app);

        HotReload.RebuildAll();
        _ = app.PumpAndSettle();

        Assert.Equal(2, runs);
        Assert.Equal(new TextSelection(1, 3), before);
        Assert.Equal(app.Find("second").Node, app.Tree.Focus.Focused);
        Assert.Equal(new TextSelection(1, 3), SelectionOf(app));
        Assert.Equal(40, app.Tree.ScrollOffsetOf(app.Find("view").Node).Y);
        Assert.Empty(app.TakeExceptions());
    }

    /// <summary>
    /// In a virtualized list scrolled down, the focus and the caret of a row that shows go back to that row: it is made at the scroll
    /// position put back.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Signals are kept. A headless window whose root is a list of 100 px high showing, of 100 items, only the rows that show: each
    ///   row a text field of 20 px high holding "row" and its number. The list is scrolled by 1000 px; the field of row 52 has the
    ///   focus and the selection from 1 to 2.
    ///
    /// Steps:
    /// - Rebuild; pump.
    ///
    /// Expected:
    /// - The list's position is 1000 px; the focused node is the new field of row 52; its selection is from 1 to 2.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Rebuild_PutsTheFocusAndCaretBack_InAVirtualizedRowScrolledTo()
    {
        using IDisposable keep = HotReloadGroup.KeepSignals();
        var texts = new Signal<string>[100];
        for (int i = 0; i < texts.Length; i++)
        {
            texts[i] = Signal.Create("row" + i);
        }

        IReadOnlyList<int> numbers = [.. Enumerable.Range(0, 100)];
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Box()
                .Width(200)
                .Height(100)
                .Overflow(Overflow.Visible, Overflow.Scroll)
                .TestId("list")
                .VirtualFor(
                    new Signal<IReadOnlyList<int>>(numbers, null),
                    static i => i,
                    item => TextField(texts[item.Get()]).Height(20).TestId("field" + item.Get())
                )
        );
        _ = app.PumpAndSettle();
        app.Tree.ScrollStateOf(app.Find("list").Node)!.ScrollTo(new System.Numerics.Vector2(0, 1000));
        _ = app.PumpAndSettle();
        Assert.True(app.Focus(app.Find("field52")));
        _ = app.PumpAndSettle();
        _ = app.Keyboard.Press(Key.Home);
        _ = app.Keyboard.Press(Key.Right);
        _ = app.Keyboard.Press(Key.Right, KeyModifiers.Shift);
        _ = app.PumpAndSettle();
        TextSelection before = SelectionOf(app);

        HotReload.RebuildAll();
        _ = app.PumpAndSettle();

        Assert.Equal(new TextSelection(1, 2), before);
        Assert.Equal(1000, app.Tree.ScrollOffsetOf(app.Find("list").Node).Y);
        Assert.Equal(app.Find("field52").Node, app.Tree.Focus.Focused);
        Assert.Equal(new TextSelection(1, 2), SelectionOf(app));
    }

    /// <summary>
    /// The focus in a row of a list goes back to the row of the same item, when the edit kept the order and when it moved the row to
    /// another place; for rows of buttons, as apps write them, and of boxes that take the focus.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Signals are kept. A headless window whose root is a column with a row for each of "a", "b", "c", in that order at version 0
    ///   and, when the case reorders, as "b", "c", "a" at version 1, from a signal that is not kept, or from a kept one made in the
    ///   root (which keeps the first order; the case does not reorder then). A row is a button with the
    ///   item's text, or a box that takes the focus, with the item as its test ID. The row of "b" has the focus.
    ///
    /// Steps:
    /// - Set the version to 1; rebuild; pump.
    ///
    /// Expected:
    /// - The focused node is the new row of "b": the first row when the case reorders, the second otherwise. A failure writes the
    ///   focused node's place from the window's root.
    /// </remarks>
    /// <param name="buttons">Whether the rows are buttons.</param>
    /// <param name="reorder">Whether the edit moves the rows.</param>
    /// <param name="kept">Whether the rows' list is a kept signal, made by <c>Signal.Create</c> in the root, which keeps its order.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(true, false, false)]
    [InlineData(true, true, false)]
    [InlineData(false, false, false)]
    [InlineData(false, true, false)]
    [InlineData(true, false, true)]
    [InlineData(false, false, true)]
    public async Task Rebuild_PutsTheFocusBackInTheRowOfTheSameItem(bool buttons, bool reorder, bool kept)
    {
        using IDisposable keep = HotReloadGroup.KeepSignals();
        int version = 0;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
        {
            IReadOnlyList<string> order = version == 1 && reorder ? ["b", "c", "a"] : ["a", "b", "c"];

            // A kept signal, as an app makes it in its root, keeps the order it had; one that is not kept has the edit's order.
            Signal<IReadOnlyList<string>> items = kept ? Signal.Create(order) : new Signal<IReadOnlyList<string>>(order, null);
            return Column()
                .For(
                    items,
                    static item => item,
                    item =>
                        buttons ? Button(item.Get(), static () => { }).TestId(item.Get()) : Box().Width(50).Height(20).Focusable().TestId(item.Get())
                );
        });
        Assert.True(app.Focus(app.Find("b")));
        _ = app.PumpAndSettle();
        Assert.Equal(app.Find("b").Node, app.Tree.Focus.Focused);

        version = 1;
        HotReload.RebuildAll();
        _ = app.PumpAndSettle();

        Element b = app.Find("b");
        NodeHandle focused = app.Tree.Focus.Focused;
        HotReloadPlaces.Saved now = HotReloadPlaces.Save(app.Tree, app.Tree.Nodes.GetRef(app.Tree.WindowRoot).FirstChild);
        Assert.True(
            b.Node == focused,
            $"The focus is on {focused}, at [{string.Join(", ", now.Focus ?? [])}] from the window's root; the row of b is {b.Node}."
        );
        NodeHandle firstRow = app.Tree.Nodes.GetRef(app.Tree.Nodes.GetRef(b.Node).Parent).FirstChild;
        Assert.Equal(reorder, firstRow == b.Node);
    }

    /// <summary>
    /// After a rebuild the node under a pointer that did not move is hovered again, and a press that went on is cancelled: its release
    /// clicks nothing.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Signals are kept. A headless window whose root is a button of 100 x 40 at the top left that counts its clicks, and a box
    ///   of 100 x 40 under it. The pointer is over the box; then over the button, pressed.
    ///
    /// Steps:
    /// - Rebuild with the pointer over the box; pump. Move it to the button and press; rebuild; pump; release.
    ///
    /// Expected:
    /// - After the first rebuild the new box is hovered. After the release the button clicked 0 times.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Rebuild_HoversAgain_AndCancelsThePress()
    {
        using IDisposable keep = HotReloadGroup.KeepSignals();
        int clicks = 0;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Column(Button("press", () => clicks++).Width(100).Height(40).TestId("button"), Box().Width(100).Height(40).Focusable().TestId("box"))
        );
        app.Pointer.Move(50, 60);
        _ = app.PumpAndSettle();

        HotReload.RebuildAll();
        _ = app.PumpAndSettle();
        bool hovered = (app.Tree.Nodes.GetRef(app.Find("box").Node).Pseudo & PseudoState.Hovered) != 0;
        app.Pointer.Move(50, 20);
        app.Pointer.Down();
        _ = app.PumpAndSettle();
        HotReload.RebuildAll();
        _ = app.PumpAndSettle();
        app.Pointer.Up();
        _ = app.PumpAndSettle();

        Assert.True(hovered);
        Assert.Equal(0, clicks);
    }

    // The selection of the focused text field, as its input method reads it.
    /// <summary>
    /// A window that another one owns takes its focus, caret and selection, and scroll position back too: its root is made again with
    /// its owner's.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Signals are kept. A headless window that owns an open one, whose root is a scroll view of 100 px high around a column of a text
    ///   field "field" holding "hello" and a box of 400 px. The field has the focus and the selection from 1 to 2; the view is
    ///   scrolled by 10 px.
    ///
    /// Steps:
    /// - Rebuild; pump.
    ///
    /// Expected:
    /// - The same second window; its content ran twice. The focused node of its tree is the new field, the selection is from 1 to 2, and
    ///   the view's position is 10 px. Nothing was reported.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Rebuild_PutsTheFocusCaretAndScrollBack_InAnOwnedWindow()
    {
        using IDisposable keep = HotReloadGroup.KeepSignals();
        Signal<bool> open = Signal.Create(true);
        Signal<string> text = Signal.Create("hello");
        int runs = 0;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() => Window(open, () =>
            {
                runs++;
                return ScrollView(Column(TextField(text).TestId("field"), Box().Height(400))).Height(100).TestId("view");
            }));
        _ = app.PumpAndSettle();
        HeadlessWindow owned = app.Windows[1];
        Assert.True(owned.Focus(owned.Find("field")));
        _ = app.PumpAndSettle();
        _ = owned.Keyboard.Press(Key.Home);
        _ = owned.Keyboard.Press(Key.Right);
        _ = owned.Keyboard.Press(Key.Right, KeyModifiers.Shift);
        owned.Tree.ScrollStateOf(owned.Find("view").Node)!.ScrollTo(new System.Numerics.Vector2(0, 10));
        _ = app.PumpAndSettle();
        TextSelection before = owned.Ime.Client!.Selection;

        HotReload.RebuildAll();
        _ = app.PumpAndSettle();

        Assert.Same(owned, app.Windows[1]);
        Assert.Equal(2, runs);
        Assert.Equal(new TextSelection(1, 2), before);
        Assert.Equal(owned.Find("field").Node, owned.Tree.Focus.Focused);
        Assert.Equal(new TextSelection(1, 2), owned.Ime.Client!.Selection);
        Assert.Equal(10, owned.Tree.ScrollOffsetOf(owned.Find("view").Node).Y);
        Assert.Empty(app.TakeExceptions());
    }

    private static TextSelection SelectionOf(HeadlessApp app) => app.Ime.Client!.Selection;
}
