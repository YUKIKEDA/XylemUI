using XylemUI;
using XylemUI.Primitives;
using XylemUI.Theme.Fluent;
using static XylemUI.Elements;

namespace Docking;

/// <summary>
/// The app of row DK3's check (design §13.1, "ドッキング"): a Fluent dock of two groups of documents side by side, the tools
/// "Explorer" and "Search" at the left edge and "Output" at the bottom one, and "Properties" folded to the right edge. Each panel has
/// a text field of its own, named after it, so that the focus in a panel is read.
/// </summary>
public static class DockingApp
{
    /// <summary>
    /// Makes the root: the dock, which fills the window.
    /// </summary>
    /// <returns>The row of the dock.</returns>
    public static Element Root()
    {
        Signal<DockLayout> layout = Signal.Create(Start());
        var options = new DockOptions
        {
            CloseRequested = id => layout.Set(layout.Get().Close(id)),
            Empty = static () => Text("No document is open.").Padding(16),
        };
        return Row(Fluent.Dock(layout, options).FlexGrow(1).MinWidth(0)).WidthFraction(1).HeightFraction(1);
    }

    private static DockLayout Start() =>
        DockLayout
            .Create(PanelOf)
            .Open("Program.cs")
            .Open("README.md")
            .Open("Theme.cs", DockTarget.Split("README.md", DockSide.Right))
            .Show("Explorer")
            .Show("Search")
            .Show("Output")
            .Show("Properties")
            .AutoHide("Properties", true)
            .Select("Explorer")
            .Select("README.md");

    private static DockPanel PanelOf(string id) =>
        new(Signal.Create(id), () => Content(id))
        {
            Kind = id.Contains('.') ? DockPanelKind.Document : DockPanelKind.Tool,
            DefaultPlace = id switch
            {
                "Explorer" or "Search" => DockSide.Left,
                "Output" => DockSide.Bottom,
                _ => DockSide.Right,
            },
            Icon = id switch
            {
                "Explorer" => static () => Primitive.Icon(FluentIcons.Folder16Regular, 16),
                "Search" => static () => Primitive.Icon(FluentIcons.Search16Regular, 16),
                _ => null,
            },
        };

    private static Element Content(string id) =>
        Column(Fluent.Field(Text($"Note of {id}"), static () => Fluent.TextField(Signal.Create(string.Empty)))).Padding(12);
}
