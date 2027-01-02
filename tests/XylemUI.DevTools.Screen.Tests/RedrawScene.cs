using System.Runtime.CompilerServices;
using XylemUI.Theme.Fluent;
using static XylemUI.Elements;

namespace XylemUI.DevToolsScreenTests;

// An app whose writes are the lines of this file, which the list "Redraws" names: four boxes of one color, the first of
// which can go, and a count.
// The writes are in code that the JIT does not optimize, as an app's is while it is written, so each has its own line; and they stay on the
// same lines while the tests change, for the pictures.
internal sealed class RedrawScene
{
    private static readonly Color Blue = Color.FromRgb(0x0F6CBD);
    private static readonly Color Green = Color.FromRgb(0x107C10);

    private readonly Signal<bool> _green = Signal.Create(false);
    private readonly Signal<int> _count = Signal.Create(0);
    private readonly Signal<bool> _showsFirst = Signal.Create(true);

    public Element Root()
    {
        IReadOnlySignal<Paint> color = Computed.Create<Paint>(() => _green.Get() ? Green : Blue);
        return Column(
                Row(
                        Show(_showsFirst, () => Box().Width(40).Height(24).Background(color).TestId("b1")),
                        Box().Width(40).Height(24).Background(color).TestId("b2"),
                        Box().Width(40).Height(24).Background(color).TestId("b3"),
                        Box().Width(40).Height(24).Background(color).TestId("b4")
                    )
                    .Gap(8),
                Elements.Text(() => "Sent " + _count.Get()).TestId("count"),
                Fluent.Button(Elements.Text("Send"), () => { }).TestId("send")
            )
            .Gap(12)
            .Padding(16);
    }

    [MethodImpl(MethodImplOptions.NoOptimization)]
    public void Paint() => _green.Set(!_green.Peek());

    [MethodImpl(MethodImplOptions.NoOptimization)]
    public void Count() => _count.Set(_count.Peek() + 1);

    [MethodImpl(MethodImplOptions.NoOptimization)]
    public void HideFirst() => _showsFirst.Set(false);
}
