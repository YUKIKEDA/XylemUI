using XylemUI.Primitives;
using XylemUI.Testing;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;

namespace XylemUI.Desktop.Tests;

// Which parts learn of an icon made later (design §13.1, "テーマ"; Issue #1614), in a headless window. An icon is a leaf of text,
// which needs HarfBuzz (Windows only until rows P04 and P06), so these tests are here, not in XylemUI.Primitives.Tests (IconTests),
// which CI runs on Linux and macOS.
public sealed class IconPartTests
{
    private static readonly IconGlyph Glyph = new("Icons", 0xF10A, 20);

    /// <summary>
    /// An icon made later runs the effects of the parts above it, once, when it is in its place, and no other part's.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A headless app of a column, which is a part, of 100 boxes, each a part, that show two icons while a signal of their own is
    ///   true, false at first. A part is a node with an effect that reads <c>IconsMade</c> of it and counts its runs and the icons
    ///   under it.
    ///
    /// Steps:
    /// - Pump; set the first box's signal and pump.
    ///
    /// Expected:
    /// - Before: one run of each part. After: one more of the column's and of the first box's, which finds two icons, and none of the
    ///   other 99.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task IconMadeLater_RunsThePartsAboveIt_AndNoOther()
    {
        const int Parts = 100;
        Signal<bool>[] shown = [.. Enumerable.Range(0, Parts).Select(static _ => Signal.Create(false))];
        var parts = new Part[Parts];
        Part? column = null;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
        {
            for (int i = 0; i < Parts; i++)
            {
                parts[i] = new Part(Box(Show(shown[i], static () => Row(Primitive.Icon(Glyph), Primitive.Icon(Glyph)))));
            }

            column = new Part(Column([.. parts.Select(static p => p.Root)]));
            return column.Root;
        });
        _ = app.PumpAndSettle();
        int[] before = [column!.Runs, .. parts.Select(static p => p.Runs)];

        shown[0].Set(true);
        _ = app.PumpAndSettle();

        Assert.All(before, static runs => Assert.Equal(1, runs));
        Assert.Equal((2, 2), (column.Runs, column.Icons));
        Assert.Equal((2, 2), (parts[0].Runs, parts[0].Icons));
        Assert.All(parts[1..], static p => Assert.Equal(1, p.Runs));
    }

    /// <summary>
    /// An icon that moves to another part is no new icon; a part whose effect or node is gone is told of nothing, and an icon that is
    /// gone before the parts are told tells nobody.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A headless app of a column of two boxes, each a part as above, the first with an icon, the second shown while a signal is
    ///   true.
    ///
    /// Steps:
    /// - Move the icon from the first box to the second. Hide the second box; pump. In a batch, make a scope with a new icon in the
    ///   first box and dispose it. In another, make an icon in the first box.
    ///
    /// Expected:
    /// - No run of either part until the last step, which runs the first box's effect once.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task IconMovedOrGone_RunsNoPart()
    {
        Signal<bool> second = Signal.Create(true);
        Part? first = null;
        Part? other = null;
        Element icon = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
        {
            first = new Part(Box(icon = Primitive.Icon(Glyph)));
            return Column(first.Root, Show(second, () => (other = new Part(Box())).Root));
        });
        _ = app.PumpAndSettle();
        UiTree tree = app.Tree;
        (int firstRuns, int otherRuns) = (first!.Runs, other!.Runs);

        tree.DetachAfter(first.Root.Node, default, icon.Node);
        tree.AppendChild(other.Root.Node, icon.Node);
        _ = app.PumpAndSettle();
        Assert.Equal((firstRuns, otherRuns), (first.Runs, other.Runs));

        second.Set(false);
        _ = app.PumpAndSettle();
        ReactiveRuntime.Batch(() => Scope.Dispose(Scope.Create(() => Add(tree, first.Root))));
        Assert.Equal((firstRuns, otherRuns), (first.Runs, other.Runs));

        ScopeHandle made = default;
        ReactiveRuntime.Batch(() => made = Scope.Create(() => Add(tree, first.Root)));
        Assert.Equal((firstRuns + 1, otherRuns), (first.Runs, other.Runs));
        Scope.Dispose(made);
        _ = app.PumpAndSettle();
    }

    /// <summary>
    /// A frame in which no icon is made allocates nothing in a tree of parts that watch for icons.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A headless app of 100 boxes with an icon each, each a part as above, whose effect also reads a signal and dresses nothing.
    ///
    /// Steps:
    /// - Pump. Under <c>PerformanceAssert.DoesNotAllocate</c>, 200 runs: write the signal, which runs every part's effect, and pump.
    ///
    /// Expected:
    /// - 0 bytes in every window.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task FrameWithNoNewIcon_AllocatesNothing()
    {
        Signal<int> value = Signal.Create(0);
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Column([
                .. Enumerable
                    .Range(0, 100)
                    .Select(part =>
                    {
                        Element box = Box(Primitive.Icon(Glyph));
                        _ = Effect.Create(() =>
                        {
                            _ = Primitive.IconsMade(box);
                            _ = value.Get();
                        });
                        return box;
                    }),
            ])
        );
        _ = app.PumpAndSettle();
        _ = PerformanceAssert.DoesNotAllocate(200, run =>
        {
            value.Set(run + 1);
            app.Pump(TimeSpan.Zero);
        });
    }

    private static void Add(UiTree tree, Element box)
    {
        UiWindow? previous = UiWindow.Current;
        UiWindow.Current = tree.MainWindow;
        try
        {
            NodeHandle icon = Primitive.Icon(Glyph).Node;
            tree.AppendChild(box.Node, icon);
        }
        finally
        {
            UiWindow.Current = previous;
        }
    }

    // A node with an effect that dresses the icons under it, as a theme's part has.
    private sealed class Part
    {
        public Part(Element root)
        {
            Root = root;
            _ = Effect.Create(() =>
            {
                _ = Primitive.IconsMade(root);
                var icons = new List<Element>();
                Primitive.IconsUnder(root, icons);
                (Runs, Icons) = (Runs + 1, icons.Count);
            });
        }

        public Element Root { get; }

        public int Runs { get; private set; }

        public int Icons { get; private set; }
    }
}
