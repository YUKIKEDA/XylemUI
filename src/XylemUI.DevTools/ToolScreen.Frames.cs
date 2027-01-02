using XylemUI.Primitives;
using XylemUI.Theme.Fluent;

namespace XylemUI;

// The graphs of the frames (design §12.6, "フレームのグラフの形"): the one in the window, and the one over the app's window, both of the window
// of the selected part.
internal sealed partial class ToolScreen
{
    private readonly FrameGraph _graph = new();
    private readonly Signal<bool> _overlays = Signal.Create(false);
    private FrameOverlay? _overlay;
    private InspectedWindow? _overlaid;

    /// <summary>
    /// Gets the graph in the window.
    /// </summary>
    internal FrameGraph Graph => _graph;

    private Element OverlayButton() => Fluent.ToggleButton(Elements.Text("Graph over app"), _overlays, () => Post(ShowOverlay)).TestId("overlay");

    // The graph over the window of the selected part, or none. A window that gets or loses it draws one frame, marked as the tools'.
    private void ShowOverlay()
    {
        InspectedWindow? window =
            _overlays.Peek() && _core is { IsClosed: false } && _selected is { } row && !row.Window.Core.IsClosed ? row.Window : null;
        if (window == _overlaid)
        {
            return;
        }

        _overlay?.Leave();
        _overlaid = window;
        _overlay = window is null ? null : new FrameOverlay(window);
        window?.Core.Frames.SetGraph(_overlay);
    }

    private void ShowFrames()
    {
        if (_selected is { } row)
        {
            _graph.Read(row.Window);
        }

        ShowOverlay();
    }

    private void LeaveOverlay()
    {
        _overlay?.Leave();
        _overlay = null;
        _overlaid = null;
    }

    // The tree and the values over the graph, whose height the user drags.
    private Element WithGraph(Element parts, IReadOnlySignal<Color> quiet)
    {
        Signal<IReadOnlyList<string>> panes = Signal.Create<IReadOnlyList<string>>(["parts", "frames"]);
        return Fluent.SplitView(
            panes,
            static pane => pane,
            static pane =>
                pane == "parts"
                    ? new SplitPane(Signal.Create(1d)) { Minimum = 160, Name = "Parts and values" }
                    : new SplitPane(Signal.Create(160d))
                    {
                        Minimum = 96,
                        KeepsPixels = true,
                        Name = "Frames",
                    },
            pane => pane.Get() == "parts" ? parts.WidthFraction(1).HeightFraction(1) : _graph.Root(quiet),
            new SplitViewOptions { Orientation = SemanticsOrientation.Vertical }
        );
    }
}
