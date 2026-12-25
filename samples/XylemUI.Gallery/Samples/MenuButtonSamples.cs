using XylemUI;
using XylemUI.Theme.Fluent;
using static XylemUI.Elements;

namespace Gallery.Samples;

/// <summary>
/// The samples of the drop-down button and the split button pages (design §13.1, "The button group").
/// </summary>
internal static class MenuButtonSamples
{
    /// <summary>
    /// Makes a drop-down button whose menu chooses how a list is sorted.
    /// </summary>
    /// <returns>The sample.</returns>
    public static Element DropDown()
    {
        var open = Signal.Create(false);
        var sort = Signal.Create("Name");
        return Row(
                Fluent.DropDownButton(
                    Text("Sort"),
                    open,
                    () =>
                        Fluent.MenuList(
                            Fluent.MenuItem(Text("Name"), () => sort.Set("Name")),
                            Fluent.MenuItem(Text("Date"), () => sort.Set("Date")),
                            Fluent.MenuItem(Text("Size"), () => sort.Set("Size"))
                        )
                ),
                Text(() => "Sorted by " + sort.Get())
            )
            .Gap(16)
            .AlignItems(AlignItems.Center);
    }

    /// <summary>
    /// Makes a split button: its first part saves, and its second opens the other ways to save.
    /// </summary>
    /// <returns>The sample.</returns>
    public static Element Split()
    {
        var open = Signal.Create(false);
        var last = Signal.Create("Nothing yet");
        return Row(
                Fluent.SplitButton(
                    Text("Save"),
                    () => last.Set("Saved"),
                    open,
                    () =>
                        Fluent.MenuList(
                            Fluent.MenuItem(Text("Save as"), () => last.Set("Saved as")),
                            Fluent.MenuItem(Text("Save all"), () => last.Set("Saved all"))
                        )
                ),
                Text(() => last.Get())
            )
            .Gap(16)
            .AlignItems(AlignItems.Center);
    }
}
