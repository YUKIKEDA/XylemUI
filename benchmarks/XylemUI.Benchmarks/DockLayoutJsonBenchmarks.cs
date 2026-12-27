using BenchmarkDotNet.Attributes;
using XylemUI.Primitives;

namespace XylemUI.Benchmarks;

// The time and the allocation of writing and reading a dock's layout of 20 panels (row DK2, Issue #2073, design §13.1, "測ること"):
// 13 documents in four groups (three side by side, the middle one split in two) and one floating window, and 7 tools at the left
// and bottom edges, two of them folded and one closed. An app does each once, at its start and its end. The panels are made once,
// in the setup, so that Read counts the layout's work and not the app's.
[MemoryDiagnoser]
public class DockLayoutJsonBenchmarks
{
    private static readonly Func<Element> NoContent = () => throw new InvalidOperationException("The model never makes content.");

    private readonly Dictionary<string, DockPanel> _panels = [];
    private DockLayout _layout = null!;
    private string _json = null!;

    [GlobalSetup]
    public void Setup()
    {
        UiThread.Initialize();
        for (int i = 1; i <= 13; i++)
        {
            _panels[$"d{i}"] = new DockPanel(Signal.Create($"d{i}"), NoContent);
        }

        for (int i = 1; i <= 7; i++)
        {
            _panels[$"t{i}"] = new DockPanel(Signal.Create($"t{i}"), NoContent)
            {
                Kind = DockPanelKind.Tool,
                DefaultPlace = i < 4 ? DockSide.Left : DockSide.Bottom,
            };
        }

        DockLayout layout = DockLayout.Create(Panel);
        for (int i = 1; i <= 13; i++)
        {
            layout = layout.Open($"d{i}");
        }

        layout = layout
            .Move("d5", DockTarget.Split("d1", DockSide.Right))
            .Move("d9", DockTarget.Split("d5", DockSide.Right))
            .Move("d6", DockTarget.Tabs("d5"))
            .Move("d7", DockTarget.Split("d5", DockSide.Bottom))
            .Move("d10", DockTarget.Tabs("d9"))
            .Float("d12", new Rect(100, 100, 600, 400));
        foreach (string tool in (string[])["t1", "t2", "t3", "t4", "t5", "t6", "t7"])
        {
            layout = layout.Show(tool);
        }

        _layout = layout.AutoHide("t5", true).AutoHide("t6", true).Close("t7");
        _json = _layout.ToJson(1);
    }

    [Benchmark]
    public string Write() => _layout.ToJson(1);

    [Benchmark]
    public DockLayout? Read() => DockLayout.FromJson(_json, 1, Panel);

    private DockPanel? Panel(string id) => _panels.GetValueOrDefault(id);
}
