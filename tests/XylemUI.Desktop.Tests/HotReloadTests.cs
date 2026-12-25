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
}
