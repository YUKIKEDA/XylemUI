using XylemUI;
using XylemUI.Primitives;
using XylemUI.Theme.Fluent;
using static XylemUI.Elements;

namespace PropertyGridSample;

/// <summary>
/// The app of the real-machine check of row B4's Fluent property grid (design §13.1, "PropertyGrid の値"): the settings of an
/// editor in three categories, each a text field or a number box, the ones with a default with a "Reset to default" button that
/// shows while the value is not the default, under the search field.
/// </summary>
public static class PropertyGridApp
{
    /// <summary>
    /// Makes the window's content: the Fluent property grid, filling the window.
    /// </summary>
    /// <returns>The content.</returns>
    public static Element Root() =>
        Fluent
            .PropertyGrid(
                Signal.Create<IReadOnlyList<PropertyItem>>([
                    Text("Title", "Appearance", "The text in the window's title bar", "Untitled"),
                    Number("Font size", "Appearance", "The size of the editor's text, in points", 14),
                    Text("Font family", "Appearance", "The font the editor's text is drawn in", "Cascadia Code"),
                    Number("Tab size", "Editor", "The number of spaces a tab is as wide as", 4),
                    Number("Ruler", "Editor", "The column the ruler is drawn at", 80),
                    Text("Word separators", "Editor", null, "`~!@#$%^&*()-=+[{]}"),
                    Text("Encoding", "Files", "The encoding new files are saved in", "UTF-8"),
                    Text("Line ending", "Files", "The line ending new files are saved with", "CRLF"),
                    Number("Auto save delay", "Files", "The milliseconds after a change before the file is saved", 1000),
                ]),
                item => item.Name
            )
            .Padding(16);

    // An item of a text field whose value can go back to its default.
    private static PropertyItem Text(string name, string category, string? description, string initial)
    {
        Signal<string> value = Signal.Create(initial);
        return new PropertyItem(name, category, () => Fluent.TextField(value))
        {
            Description = description,
            Reset = () => value.Set(initial),
            IsDefault = Computed.Create(() => value.Get() == initial),
        };
    }

    // An item of a number box whose value can go back to its default.
    private static PropertyItem Number(string name, string category, string? description, double initial)
    {
        Signal<double?> value = Signal.Create<double?>(initial);
        return new PropertyItem(name, category, () => Fluent.NumberBox(value))
        {
            Description = description,
            Reset = () => value.Set(initial),
            IsDefault = Computed.Create(() => value.Get() == initial),
        };
    }
}
