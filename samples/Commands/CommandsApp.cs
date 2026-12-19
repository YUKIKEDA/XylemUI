using XylemUI;
using XylemUI.Primitives;
using XylemUI.Theme.Fluent;
using static XylemUI.Elements;

namespace Commands;

/// <summary>
/// The app of the real-machine check of row B8's command bar (design §13.1, "メニューとツールバーの組", "CommandBar"): a Fluent bar as
/// wide as the window, of buttons, toggles, and separators, with secondary items that the "More" menu always shows, and a line of
/// text that says the last command and each toggle's state, so that what a screen reader reads and what each key does can be
/// compared. Narrowing the window moves the items that no longer fit into the "More" menu.
/// </summary>
public static class CommandsApp
{
    /// <summary>
    /// Makes the root: the line of the states, then the bar.
    /// </summary>
    /// <returns>The column.</returns>
    public static Element Root()
    {
        var last = Signal.Create("none");
        var bold = Signal.Create(true);
        var italic = Signal.Create(false);
        var wrap = Signal.Create(false);

        CommandBarButton Command(string label, IconGlyph icon) => new(() => label, () => last.Set(label), () => Primitive.Icon(icon, 20));

        return Column(
                Text(
                    (ref text) =>
                    {
                        text.Write($"last {last.Get()}, bold {(bold.Get() ? "on" : "off")}, italic {(italic.Get() ? "on" : "off")}, ");
                        text.Write($"word wrap {(wrap.Get() ? "on" : "off")}");
                    }
                ),
                Fluent.CommandBar(
                    [
                        Command("Cut", FluentIcons.Cut20Regular),
                        Command("Copy", FluentIcons.Copy20Regular),
                        Command("Paste", FluentIcons.ClipboardPaste20Regular),
                        new CommandBarSeparator(),
                        new CommandBarToggle(bold, () => "Bold", () => Primitive.Icon(FluentIcons.TextBold20Regular, 20)),
                        new CommandBarToggle(italic, () => "Italic", () => Primitive.Icon(FluentIcons.TextItalic20Regular, 20)),
                        new CommandBarSeparator(),
                        Command("Share", FluentIcons.Share20Regular),
                        Command("Delete", FluentIcons.Delete20Regular),
                    ],
                    [new CommandBarToggle(wrap, () => "Word wrap"), new CommandBarButton(() => "Settings", () => last.Set("Settings"))]
                )
            )
            .Padding(24)
            .Gap(12);
    }
}
