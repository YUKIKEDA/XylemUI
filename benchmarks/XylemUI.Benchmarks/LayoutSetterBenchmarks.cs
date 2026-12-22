using BenchmarkDotNet.Attributes;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.Benchmarks;

// The layout setters a part's theme effect writes (Issue #1559; design §2.13, "スタイルのメソッドチェーン"): six of them on a box
// in a row, as a Fluent button's dress writes its width, height, padding, margin, border, and smallest width.
// - Same: each with the value the box holds, as at a light and dark switch. Before Issue #1559 each call made a closure and a
//   delegate and wrote a new style that marked the layout; now it compares and returns.
// - Other: each with another value at each call (two sets in turn), as at a change of the density or a first build: the style is
//   written and the layout marked, before and after.
[MemoryDiagnoser]
public class LayoutSetterBenchmarks
{
    private Element _box;
    private bool _flip;

    [GlobalSetup]
    public void Setup()
    {
        UiThread.Initialize();
        var tree = new UiTree();
        NodeHandle root = tree.CreateNode(new LayoutStyle { Algorithm = LayoutAlgorithm.Flex.Row });
        NodeHandle box = tree.CreateNode(new LayoutStyle());
        tree.AppendChild(root, box);
        _box = new Element(tree, box);
        Write(_box, 0);
    }

    [Benchmark(Baseline = true)]
    public Element Same() => Write(_box, 0);

    [Benchmark]
    public Element Other()
    {
        _flip = !_flip;
        return Write(_box, _flip ? 1 : 0);
    }

    private static Element Write(Element box, float more) =>
        box.Width(96 + more)
            .Height(32 + more)
            .Padding(12 + more, 5)
            .Margin(0, more, 0, 0)
            .Border(1 + more, Color.FromRgb(0x202020))
            .MinWidth(96 + more);
}
