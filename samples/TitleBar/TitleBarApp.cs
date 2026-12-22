using XylemUI;
using XylemUI.Primitives;
using XylemUI.Theme.Fluent;
using static XylemUI.Elements;

namespace TitleBar;

/// <summary>
/// The app of the real-machine record of row TB1's title bar (design §6.0.2, "確かめ方"): the Fluent title bar, whose content is
/// the window's title and a search field, and below it the window's state as the tree reads it.
/// </summary>
public static class TitleBarApp
{
    /// <summary>
    /// Makes the root: a column of the title bar and a line of the window's state (active, maximized) and of what was searched.
    /// </summary>
    /// <returns>The column.</returns>
    public static Element Root()
    {
        WindowControls controls = WindowControls.Current.Use();
        var search = Signal.Create(string.Empty);

        // The field is a part the bar holds that takes presses and the focus, so the window's hit test leaves it to the tree.
        Element field = Primitive.TextField(search, new TextFieldOptions { Placeholder = "Search" }).Width(200).MinWidth(200).Padding(8, 2);

        // The bar holds a search box besides the title, so it takes WinUI's expanded height (design §13.2, "大きさ"). The row
        // around the title may shrink below its content (MinWidth 0), and the field keeps its 200, so that in a narrow window the
        // title gives up the room and the bar cuts it with an ellipsis (design §13.2, "題を切ること").
        Element bar = Fluent.TitleBar(
            Row(Text(controls.Title).Padding(12, 0), field).AlignItems(AlignItems.Center).Gap(16).MinWidth(0),
            new TitleBarStyle { Height = TitleBarHeight.Expanded }
        );
        Element state = Text(
                (ref text) =>
                    text.Write(
                        $"active: {(controls.IsActive.Get() ? "yes" : "no")}, maximized: {(controls.IsMaximized.Get() ? "yes" : "no")}, search: {search.Get()}"
                    )
            )
            .Padding(16);
        return Column(bar, state).WidthFraction(1);
    }
}
