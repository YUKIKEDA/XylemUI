using XylemUI;
using XylemUI.Primitives;
using XylemUI.Theme.Fluent;
using static XylemUI.Elements;

namespace Commands;

/// <summary>
/// The app of the real-machine check of row B8's command bar (design §13.1, "メニューとツールバーの組", "CommandBar"): a Fluent bar as
/// wide as the window, of buttons, toggles, and separators, with secondary items that the "More" menu always shows, and a line of
/// text that says the last command and each toggle's state, so that what a screen reader reads and what each key does can be
/// compared. Narrowing the window moves the items that no longer fit into the "More" menu. Above them, a Fluent menu bar made from the
/// app's menu written as data (design §13.1, "The app's menu as data"): its titles have access keys, a Japanese one included, and its
/// entries are callbacks, a check, a text that cannot be chosen, and a submenu. Ctrl+Shift+P opens the Fluent command palette over
/// the bar's commands ("コマンドパレット"), which the line of text follows too.
/// </summary>
public static class CommandsApp
{
    /// <summary>
    /// Makes the root: the menu bar, the line of the states, then the command bar.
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
                Fluent.MenuBar([
                    new AppSubmenu(
                        () => "_File",
                        () =>
                            [
                                new AppMenuCommand(() => "_New") { OnSelect = () => last.Set("New") },
                                new AppMenuCommand(() => "_Open") { OnSelect = () => last.Set("Open") },
                                AppMenuSeparator.Instance,
                                new AppMenuCommand(() => "Connected"),
                                new AppSubmenu(
                                    () => "_Recent",
                                    () => [new AppMenuCommand(() => "_Notes & Plans") { OnSelect = () => last.Set("Notes & Plans") }]
                                ),
                            ]
                    ),
                    new AppSubmenu(
                        () => "表示(_V)",
                        () =>
                            [
                                new AppMenuCommand(() => "折り返し(_W)") { OnSelect = () => wrap.Set(!wrap.Get()), Checked = wrap },
                                new AppMenuCommand(() => "太字(_B)") { OnSelect = () => bold.Set(!bold.Get()), Checked = bold },
                            ]
                    ),
                ]),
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
                ),
                Fluent.CommandPalette(Signal.Create(false))
            )
            .Padding(24)
            .Gap(12)
            .OnAction((in ActionEvent<Cut> _) => last.Set("Cut"))
            .OnAction((in ActionEvent<Copy> _) => last.Set("Copy"))
            .OnAction((in ActionEvent<Paste> _) => last.Set("Paste"))
            .OnAction((in ActionEvent<Share> _) => last.Set("Share"))
            .OnAction((in ActionEvent<Delete> _) => last.Set("Delete"))
            .OnAction((in ActionEvent<OpenSettings> _) => last.Set("Settings"))
            .OnAction((in ActionEvent<ToggleBold> _) => bold.Set(!bold.Get()))
            .OnAction((in ActionEvent<ToggleItalic> _) => italic.Set(!italic.Get()))
            .OnAction((in ActionEvent<ToggleWordWrap> _) => wrap.Set(!wrap.Get()));
    }

    /// <summary>
    /// Binds the sample's keys, which the palette's rows show.
    /// </summary>
    /// <param name="keymap">The keymap.</param>
    public static void BindKeys(Keymap keymap)
    {
        _ = keymap.Bind("ctrl-shift-p", new CommandPaletteActions.Toggle(), "Window");
        _ = keymap.Bind("ctrl-b", new ToggleBold());
        _ = keymap.Bind("ctrl-i", new ToggleItalic());
        _ = keymap.Bind("ctrl-shift-s", new Share());
        _ = keymap.Bind("alt-z", new ToggleWordWrap());
    }

    // The commands as actions: the palette lists them by their names made readable ("commands: toggle bold").
    [Action("commands::Cut")]
    internal sealed class Cut : IAction;

    [Action("commands::Copy")]
    internal sealed class Copy : IAction;

    [Action("commands::Paste")]
    internal sealed class Paste : IAction;

    [Action("commands::Share")]
    internal sealed class Share : IAction;

    [Action("commands::Delete")]
    internal sealed class Delete : IAction;

    [Action("commands::OpenSettings")]
    internal sealed class OpenSettings : IAction;

    [Action("commands::ToggleBold")]
    internal sealed class ToggleBold : IAction;

    [Action("commands::ToggleItalic")]
    internal sealed class ToggleItalic : IAction;

    [Action("commands::ToggleWordWrap")]
    internal sealed class ToggleWordWrap : IAction;
}
