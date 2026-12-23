using XylemUI.Primitives;
using XylemUI.Testing;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;

namespace XylemUI.Primitives.Tests;

// The icon's arguments (design §5.0.4, "Icons", row IC1), and which parts learn of an icon made later (Issue #1614). An icon is a
// text node, which these tests do not draw: a bad argument is refused before any node is made, so no tree is needed. The drawn icon
// is tested with the Fluent fonts in XylemUI.Theme.Fluent.Tests.
public sealed class IconTests
{
    private static readonly IconGlyph Glyph = new("Icons", 0xF10A, 20);

    /// <summary>
    /// A glyph with no family, a code point that is not a Unicode scalar value, and a size that is not a finite number greater than
    /// 0 are refused.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - No window's root function runs.
    ///
    /// Steps:
    /// - Make an icon of a glyph with an empty family; of U+D800 (a surrogate); of U+110000; of a size of 0 in the glyph; of a size
    ///   of NaN given.
    ///
    /// Expected:
    /// - <see cref="ArgumentException"/> three times, then <see cref="ArgumentOutOfRangeException"/> twice: each before the missing
    ///   root function is noticed.
    /// </remarks>
    [Fact]
    public void Icon_BadGlyphOrSize_IsRefused()
    {
        _ = Assert.Throws<ArgumentException>(() => Primitive.Icon(new IconGlyph(string.Empty, 0xF10A, 24)));
        _ = Assert.Throws<ArgumentException>(() => Primitive.Icon(new IconGlyph("Icons", 0xD800, 24)));
        _ = Assert.Throws<ArgumentException>(() => Primitive.Icon(new IconGlyph("Icons", 0x110000, 24)));
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => Primitive.Icon(new IconGlyph("Icons", 0xF10A, 0)));
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => Primitive.Icon(new IconGlyph("Icons", 0xF10A, 24), float.NaN));
    }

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
        UiTree? previous = UiTree.Current;
        UiTree.Current = tree;
        try
        {
            NodeHandle icon = Primitive.Icon(Glyph).Node;
            tree.AppendChild(box.Node, icon);
        }
        finally
        {
            UiTree.Current = previous;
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
