using XylemUI.Text;
using static XylemUI.Elements;
using static XylemUI.Tests.FrameDoubles;

namespace XylemUI.Tests;

// The keys of the signals a hot reload keeps (design §2.13, "ホットリロード", the table of scope keys, row H1a): a window's root
// built again keeps the signals made where they were made before. The calls here are intercepted by XylemUI's generator, as an
// app's are; the generator's own tests check the call names (XylemUI.Generators.Tests). A rebuild here is what row H1b's will
// be: the table moves the tree's signals aside, the old root is disposed, and the root is made again under the same window's
// serial number.
[Collection(HotReloadGroup.Name)]
public sealed class HotReloadKeysTests(UiThreadFixture ui)
{
    private static readonly Color Gray = Color.FromRgb(0x808080);

    /// <summary>
    /// A window's root made again under its serial number takes the signal made there before, with its value; a root under another
    /// window's number makes a new one.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Signals are kept. Window 1, whose root makes one signal; its value is set to 5.
    ///
    /// Steps:
    /// - Start a rebuild; dispose the root; make a root under window 2, then under window 1; end the rebuild.
    ///
    /// Expected:
    /// - Window 2's signal is a new one holding 0; window 1's is the first signal, holding 5.
    /// </remarks>
    [Fact]
    public void WindowRoot_TheSameSerial_KeepsItsSignal() =>
        ui.Invoke(() =>
        {
            using IDisposable keep = HotReloadGroup.KeepSignals();
            var made = new List<Signal<int>>();
            Element Root()
            {
                _ = Count(made);
                return Box();
            }

            using var first = new Scene(1);
            first.Mount(Root);
            made[0].Set(5);
            using var second = new Scene(2);
            HotReloadKeys.BeginRebuild();
            first.DisposeRoot();
            second.Mount(Root);
            first.Mount(Root);
            HotReloadKeys.EndRebuild();

            Assert.Equal(3, made.Count);
            Assert.NotSame(made[0], made[1]);
            Assert.Equal(0, made[1].Peek());
            Assert.Same(made[0], made[2]);
            Assert.Equal(5, made[2].Peek());
        });

    /// <summary>
    /// Two calls of one name in one scope are told apart by their count, and each takes its own signal back.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Signals are kept. A root that calls the same function twice, each call making a signal.
    ///
    /// Steps:
    /// - Rebuild the root.
    ///
    /// Expected:
    /// - The first two signals differ; the rebuilt root's first is the first, and its second the second.
    /// </remarks>
    [Fact]
    public void SameName_InOneScope_IsToldApartByItsCount() =>
        ui.Invoke(() =>
        {
            using IDisposable keep = HotReloadGroup.KeepSignals();
            var made = new List<Signal<int>>();
            Element Root()
            {
                _ = Count(made);
                _ = Count(made);
                return Box();
            }

            using var scene = new Scene(1);
            scene.Mount(Root);
            scene.Rebuild(Root);

            Assert.Equal(4, made.Count);
            Assert.NotSame(made[0], made[1]);
            Assert.Same(made[0], made[2]);
            Assert.Same(made[1], made[3]);
        });

    /// <summary>
    /// A part of <c>Show</c> is keyed by its branch: the part shown again after a rebuild takes its signal back, the fallback does
    /// not take the true part's, and a part made again after its scope went makes a new one.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Signals are kept. A root with a <c>Show</c> whose true part and fallback each make a signal by the same call; the condition
    ///   is true.
    ///
    /// Steps:
    /// - Rebuild. Set the condition false; rebuild. Set it true.
    ///
    /// Expected:
    /// - The true part's signal after the rebuild is the first one. The fallback's is another, and the rebuilt fallback's is the
    ///   fallback's. The true part made after it again is a new one.
    /// </remarks>
    [Fact]
    public void ShowPart_IsKeyedByItsBranch() =>
        ui.Invoke(() =>
        {
            using IDisposable keep = HotReloadGroup.KeepSignals();
            Signal<bool> when = Signal.Create(true);
            var made = new List<Signal<int>>();
            Element Part()
            {
                _ = Count(made);
                return Box();
            }

            Element Root() => Column(Show(when, Part, fallback: Part));

            using var scene = new Scene(1);
            scene.Mount(Root);
            scene.Rebuild(Root);
            when.Set(false);
            scene.Rebuild(Root);
            when.Set(true);

            Assert.Equal(5, made.Count);
            Assert.Same(made[0], made[1]);
            Assert.NotSame(made[0], made[2]);
            Assert.Same(made[2], made[3]);
            Assert.NotSame(made[0], made[4]);
        });

    /// <summary>
    /// A row of <c>For</c> is keyed by its item's key: rows in another order after a rebuild, or moved before it, take their own
    /// signals back, and a row removed before a rebuild makes a new one.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Signals are kept. A root with a <c>For</c> over the items a, b, and c, each row making a signal, recorded by its item.
    ///
    /// Steps:
    /// - Start a rebuild; dispose the root; set the items to c, b, a; make the root; end the rebuild. Set the items to b, c, a (the
    ///   rows move); rebuild. Set them to c, a (b's row goes); set them to a, b, c (b's row is made again); rebuild.
    ///
    /// Expected:
    /// - After each rebuild, the rows of a and c hold the signals they held first. b's row holds its first signal after the first
    ///   two rebuilds, and a new one after its row went; that one is kept by the third rebuild.
    /// </remarks>
    [Fact]
    public void ForRow_IsKeyedByItsItem_InAnyOrder() =>
        ui.Invoke(() =>
        {
            using IDisposable keep = HotReloadGroup.KeepSignals();
            Signal<IReadOnlyList<string>> items = Signal.Create<IReadOnlyList<string>>(["a", "b", "c"]);
            var rows = new Dictionary<string, Signal<int>>();
            Element Root() =>
                Column()
                    .For(
                        items,
                        static item => item,
                        row =>
                        {
                            rows[row.Get()] = Count([]);
                            return Box();
                        }
                    );

            using var scene = new Scene(1);
            scene.Mount(Root);
            var first = new Dictionary<string, Signal<int>>(rows);
            HotReloadKeys.BeginRebuild();
            scene.DisposeRoot();
            items.Set(["c", "b", "a"]);
            scene.Mount(Root);
            HotReloadKeys.EndRebuild();
            var reordered = new Dictionary<string, Signal<int>>(rows);
            items.Set(["b", "c", "a"]);
            scene.Rebuild(Root);
            var moved = new Dictionary<string, Signal<int>>(rows);
            items.Set(["c", "a"]);
            items.Set(["a", "b", "c"]);
            Signal<int> remade = rows["b"];
            scene.Rebuild(Root);

            foreach (string item in first.Keys)
            {
                Assert.Same(first[item], reordered[item]);
                Assert.Same(first[item], moved[item]);
            }

            Assert.Same(first["a"], rows["a"]);
            Assert.Same(first["c"], rows["c"]);
            Assert.NotSame(first["b"], remade);
            Assert.Same(remade, rows["b"]);
        });

    /// <summary>
    /// A row of <c>For</c> over a list signal is keyed by its item's key too.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Signals are kept. A root with a <c>For</c> over a list signal of a, b, and c, each row making a signal, recorded by its
    ///   item.
    ///
    /// Steps:
    /// - Start a rebuild; dispose the root; set the list to c, a, b; make the root; end the rebuild.
    ///
    /// Expected:
    /// - Each row holds the signal it held first.
    /// </remarks>
    [Fact]
    public void ForRow_OverAListSignal_IsKeyedByItsItem() =>
        ui.Invoke(() =>
        {
            using IDisposable keep = HotReloadGroup.KeepSignals();
            ListSignal<string, string> items = Signal.CreateList<string, string>(["a", "b", "c"], static item => item);
            var rows = new Dictionary<string, Signal<int>>();
            Element Root() =>
                Column()
                    .For(items, row =>
                    {
                        rows[row.Get()] = Count([]);
                        return Box();
                    });

            using var scene = new Scene(1);
            scene.Mount(Root);
            var first = new Dictionary<string, Signal<int>>(rows);
            HotReloadKeys.BeginRebuild();
            scene.DisposeRoot();
            items.Set(["c", "a", "b"]);
            scene.Mount(Root);
            HotReloadKeys.EndRebuild();

            Assert.Equal(first, rows);
        });

    /// <summary>
    /// A row of <c>VirtualFor</c> is keyed by its item's key: a list scrolled to its middle and rebuilt takes each shown row's signal
    /// back, though the rows are made in another order; the rows of a looping list are keyed by their item and copy.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Signals are kept. A window of 200 x 100 whose root is a box of 200 x 100 with a <c>VirtualFor</c> of 50 items, rows 20
    ///   high with a fixed extent (so that the position the state keeps is the same row), each row making a signal recorded by its
    ///   item; the list's state is the test's. Laid out and drawn.
    ///
    /// Steps:
    /// - Without the loop: scroll to item 30 at the start; draw. With it: nothing. Record the rows' signals. Rebuild, drawing
    ///   before the rebuild ends.
    ///
    /// Expected:
    /// - Item 30's row was made, and holds its signal after the rebuild (without the loop). Each recorded item's row holds its recorded signal again.
    /// </remarks>
    /// <param name="loop">Whether the list loops.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void VirtualForRow_IsKeyedByItsItem_InAScrolledList(bool loop) =>
        ui.Invoke(() =>
        {
            using IDisposable keep = HotReloadGroup.KeepSignals();
            Signal<IReadOnlyList<int>> items = Signal.Create<IReadOnlyList<int>>([.. Enumerable.Range(0, 50)]);
            var state = new VirtualListState();
            var rows = new Dictionary<int, Signal<int>>();
            var made = new List<int>();
            Element Root() =>
                Box()
                    .Width(200)
                    .Height(100)
                    .Overflow(Overflow.Visible, Overflow.Scroll)
                    .VirtualFor(
                        items,
                        static item => item,
                        row =>
                        {
                            // A looping list shows an item in each copy; the first copy's row is the one recorded.
                            _ = rows.TryAdd(row.Get(), Count([]));
                            made.Add(row.Get());
                            return Box().Height(20);
                        },
                        state,
                        new VirtualOptions { Loop = loop, FixedExtent = 20 }
                    );

            using var scene = new Scene(1);
            scene.Mount(Root);
            scene.Start();
            if (!loop)
            {
                state.ScrollToIndex(30, ScrollAlign.Top);
                scene.Draw();
            }

            var first = new Dictionary<int, Signal<int>>(rows);
            int[] shown = [.. made.Distinct()];
            rows.Clear();
            made.Clear();
            scene.Rebuild(Root, draw: true);

            if (!loop)
            {
                Assert.Contains(30, shown);
                Assert.Same(first[30], rows[30]);
            }

            Assert.NotEmpty(made);
            foreach (int item in made.Distinct().Where(first.ContainsKey))
            {
                Assert.Same(first[item], rows[item]);
            }
        });

    /// <summary>
    /// Any other scope is keyed by its maker's name and its ordinal among the live scopes of that name: two take their own signals
    /// back, and a scope made after one of its name was disposed takes that one's key.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Signals are kept. A root that makes two scopes named <c>Panel</c>, each making a signal.
    ///
    /// Steps:
    /// - Rebuild. Read the keys of the two scopes. Dispose the first; make a third <c>Panel</c> under the root; read its key.
    ///
    /// Expected:
    /// - The rebuilt scopes hold the first and the second signal. The keys differ; the third scope's key is the first one's.
    /// </remarks>
    [Fact]
    public void OtherScope_IsKeyedByItsOrdinalAmongItsName() =>
        ui.Invoke(() =>
        {
            using IDisposable keep = HotReloadGroup.KeepSignals();
            var made = new List<Signal<int>>();
            var panels = new List<ScopeHandle>();
            Element Root()
            {
                panels.Add(Scope.Create(() => Count(made), "Panel"));
                panels.Add(Scope.Create(() => Count(made), "Panel"));
                return Box();
            }

            using var scene = new Scene(1);
            scene.Mount(Root);
            scene.Rebuild(Root);
            string? one = HotReloadKeys.KeyOf(panels[2].Value);
            string? two = HotReloadKeys.KeyOf(panels[3].Value);
            Scope.Dispose(panels[2]);
            ScopeHandle third = default;
            _ = Scope.Run(scene.RootScope, () => third = Scope.Create(() => Count(made), "Panel"));

            Assert.Same(made[0], made[2]);
            Assert.Same(made[1], made[3]);
            Assert.NotNull(one);
            Assert.NotEqual(one, two);
            Assert.Equal(one, HotReloadKeys.KeyOf(third.Value));
        });

    /// <summary>
    /// A signal made in an effect is not kept; a scope made in an effect takes its key under the keyed scope above the effect.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Signals are kept. A root with an effect that makes a signal, and a scope named <c>Inner</c> that makes another.
    ///
    /// Steps:
    /// - Rebuild.
    ///
    /// Expected:
    /// - The effect's signal is a new one; the inner scope's is the one it made before.
    /// </remarks>
    [Fact]
    public void Effect_HasNoKey_AndItsScopesTakeTheKeyAbove() =>
        ui.Invoke(() =>
        {
            using IDisposable keep = HotReloadGroup.KeepSignals();
            var inEffect = new List<Signal<int>>();
            var inScope = new List<Signal<int>>();
            Element Root()
            {
                _ = Effect.Create(() =>
                {
                    _ = Count(inEffect);
                    _ = Scope.Create(() => Count(inScope), "Inner");
                });
                return Box();
            }

            using var scene = new Scene(1);
            scene.Mount(Root);
            scene.Rebuild(Root);

            Assert.Equal(2, inEffect.Count);
            Assert.NotSame(inEffect[0], inEffect[1]);
            Assert.Equal(2, inScope.Count);
            Assert.Same(inScope[0], inScope[1]);
        });

    /// <summary>
    /// A signal made outside every scope, or in a scope with no window above it, is always a new one and is not recorded.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Signals are kept; a rebuild has started.
    ///
    /// Steps:
    /// - Make a signal by the same call twice outside every scope, then twice in a scope made with no window's mark.
    ///
    /// Expected:
    /// - The four signals all differ, and the table records none.
    /// </remarks>
    [Fact]
    public void OutsideAWindow_MakesANewSignal() =>
        ui.Invoke(() =>
        {
            using IDisposable keep = HotReloadGroup.KeepSignals();
            var made = new List<Signal<int>>();
            HotReloadKeys.BeginRebuild();
            _ = Count(made);
            _ = Count(made);
            ScopeHandle loose = Scope.Create(() =>
            {
                _ = Count(made);
                _ = Count(made);
            });
            HotReloadKeys.EndRebuild();
            Scope.Dispose(loose);

            Assert.Equal(4, made.Distinct().Count());
            Assert.Equal(0, HotReloadKeys.LiveCount);
        });

    /// <summary>
    /// A signal of the same name and another type is not taken: the call makes a new one.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Signals are kept. A root that makes a signal of <see cref="int"/> under the call name <c>x</c>.
    ///
    /// Steps:
    /// - Rebuild with a root that makes a signal of <see cref="string"/> under the same name.
    ///
    /// Expected:
    /// - The new signal holds its own first value.
    /// </remarks>
    [Fact]
    public void AnotherType_UnderTheSameName_MakesANewSignal() =>
        ui.Invoke(() =>
        {
            using IDisposable keep = HotReloadGroup.KeepSignals();
            Signal<string>? text = null;
            using var scene = new Scene(1);
            scene.Mount(() =>
            {
                _ = KeptSignals.Create("x", 1);
                return Box();
            });
            scene.Rebuild(() =>
            {
                text = KeptSignals.Create("x", "first");
                return Box();
            });

            Assert.Equal("first", text!.Peek());
        });

    /// <summary>
    /// With the switch off, the intercepted call makes a new signal and the scopes get no key.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Signals are not kept (the default of a test run, where the runtime applies no update). Window 1, whose root makes a signal.
    ///
    /// Steps:
    /// - Rebuild.
    ///
    /// Expected:
    /// - The two signals differ; the table has no scope and no signal.
    /// </remarks>
    [Fact]
    public void SwitchOff_KeepsNothing() =>
        ui.Invoke(() =>
        {
            HotReloadKeys.Clear();
            var made = new List<Signal<int>>();
            Element Root()
            {
                _ = Count(made);
                return Box();
            }

            using var scene = new Scene(1);
            scene.Mount(Root);
            scene.Rebuild(Root);

            Assert.False(KeptSignals.IsActive);
            Assert.NotSame(made[0], made[1]);
            Assert.Equal(0, HotReloadKeys.KeyedScopeCount);
            Assert.Equal(0, HotReloadKeys.LiveCount);
        });

    /// <summary>
    /// With the switch off, an intercepted <c>Signal.Create</c> allocates what the signal's own constructor allocates, and no more.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Signals are not kept. An array of 100 signals made before, so that each signal is kept and allocated on the heap.
    ///
    /// Steps:
    /// - Make one signal each way to warm up. Count the bytes the thread allocates for 100 signals made with the constructor, then
    ///   for 100 made with the intercepted call.
    ///
    /// Expected:
    /// - The two counts are equal.
    /// </remarks>
    [Fact]
    public void SwitchOff_InterceptedCreate_AllocatesOnlyTheSignal() =>
        ui.Invoke(() =>
        {
            var kept = new Signal<int>[100];
            kept[0] = new Signal<int>(0, null);
            kept[0] = Signal.Create(0);
            PerformanceAssert.EndBackgroundGc();
            long start = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < kept.Length; i++)
            {
                kept[i] = new Signal<int>(i, null);
            }

            long direct = GC.GetAllocatedBytesForCurrentThread() - start;
            PerformanceAssert.EndBackgroundGc();
            start = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < kept.Length; i++)
            {
                kept[i] = Signal.Create(i);
            }

            long intercepted = GC.GetAllocatedBytesForCurrentThread() - start;

            Assert.False(KeptSignals.IsActive);
            Assert.Equal(direct, intercepted);
        });

    // A part's state: one signal, intercepted under XylemUI.Tests.HotReloadKeysTests.Count/count, recorded in the list.
    private static Signal<int> Count(List<Signal<int>> made)
    {
        var count = Signal.Create(0);
        made.Add(count);
        return count;
    }

    // A window's tree with a root node, whose root scope is made under the window's serial number, as WindowCore makes it; no
    // frame is drawn.
    private sealed class Scene : IDisposable
    {
        private readonly int _serial;
        private readonly GlyphAtlas _atlas = new(new NoGlyphs());
        private readonly CountingScheduler _scheduler = new();
        private readonly WindowFrames _frames;

        public Scene(int serial)
        {
            _serial = serial;
            Root = Tree.CreateNode(new LayoutStyle());
            _frames = new WindowFrames(Tree, Root, new CountingTarget(), _atlas, _scheduler, Gray);
        }

        public UiTree Tree { get; } = new();

        public ScopeHandle RootScope { get; private set; }

        private NodeHandle Root { get; }

        public void Mount(Func<Element> root)
        {
            if (KeptSignals.IsActive)
            {
                HotReloadKeys.NextIsWindow(_serial);
            }

            UiWindow.Current = Tree.MainWindow;
            try
            {
                RootScope = Scope.Create(() => Tree.AppendChild(Root, root().Node));
            }
            finally
            {
                UiWindow.Current = null;
            }
        }

        // Lays out and draws the window of 200 x 100 the first time.
        public void Start() => _frames.Resize(new Size(200, 100), 1);

        // Runs the frame the tree asked for.
        public void Draw() => _scheduler.Run();

        // A rebuild as row H1b's will be: the signals moved aside, the old root disposed, the root made again, and, when the
        // scene has frames, the frame that lays it out run before the rebuild ends, since a virtualized list makes its rows there.
        public void Rebuild(Func<Element> root, bool draw = false)
        {
            if (KeptSignals.IsActive)
            {
                HotReloadKeys.BeginRebuild();
            }

            DisposeRoot();
            Mount(root);
            if (draw)
            {
                Draw();
            }

            if (KeptSignals.IsActive)
            {
                HotReloadKeys.EndRebuild();
            }
        }

        public void DisposeRoot()
        {
            if (Scope.IsAlive(RootScope))
            {
                Scope.Dispose(RootScope);
            }
        }

        public void Dispose()
        {
            DisposeRoot();
            _atlas.Dispose();
        }
    }
}
