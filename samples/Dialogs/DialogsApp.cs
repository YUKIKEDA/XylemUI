using XylemUI;
using XylemUI.Primitives;
using XylemUI.Theme.Fluent;
using static XylemUI.Elements;

namespace DialogsSample;

/// <summary>
/// The app of the real-machine check of row B7 (design §13.1, "ダイアログとフライアウトの組", spike S1): a button for each Fluent
/// dialog, drawer, and flyout of the row, a hover card, and a line of text that says what the last one ended with, so that what a
/// screen reader reads when each opens can be compared.
/// </summary>
public static class DialogsApp
{
    /// <summary>
    /// Makes the root: the line of the last result, then a row of buttons that open the parts, then the hover card's anchor.
    /// </summary>
    /// <returns>The column.</returns>
    public static Element Root()
    {
        DialogHost host = Dialogs.Use();
        var last = Signal.Create("none");
        var dialog = Signal.Create(false);
        var drawer = Signal.Create(false);
        var flyout = Signal.Create(false);
        var popconfirm = Signal.Create(false);
        var about = Signal.Create(false);

        return Column(
                Text(() => "Last: " + last.Get()),
                Row(
                        Fluent.Button(Text("Dialog"), () => dialog.Set(true)),
                        Fluent.Button(Text("Confirm"), () => _ = Confirm(host, last, destructive: false)),
                        Fluent.Button(Text("Delete file"), () => _ = Confirm(host, last, destructive: true)),
                        Fluent.Button(Text("Message"), () => _ = Message(host, last)),
                        Fluent.Button(Text("Prompt"), () => _ = Prompt(host, last))
                    )
                    .Gap(8),
                Row(
                        Fluent.Button(Text("Drawer"), () => drawer.Set(true)),
                        Fluent.Flyout(Fluent.Button(Text("Flyout"), () => flyout.Set(true)), flyout, FlyoutContent),
                        Fluent.Popconfirm(
                            Fluent.Button(Text("Remove"), () => popconfirm.Set(true)),
                            popconfirm,
                            () => Text("Remove the item?"),
                            [new DialogButton<bool>("Remove", true) { IsDefault = true }, new("Cancel", false, DialogButtonKind.Cancel)],
                            removed => last.Set(removed ? "removed" : "kept")
                        ),
                        Fluent.Button(Text("About"), () => about.Set(true))
                    )
                    .Gap(8),
                Fluent.HoverCard(Fluent.Button(Text("Ada Lovelace"), static () => { }), HoverCardContent),
                Fluent.Dialog(dialog, () => DialogContent(dialog, last)),
                Fluent.Drawer(drawer, () => DrawerContent(drawer)),
                Fluent.AboutDialog(about, About)
            )
            .Gap(12)
            .Padding(16);
    }

    /// <summary>
    /// Gets what the about dialog shows.
    /// </summary>
    public static AboutInfo About { get; } =
        new("Dialogs")
        {
            Version = "1.0",
            Legalese = "The sample of row B7.",
            Licenses = [new LicenseEntry("XylemUI", "MIT License")],
        };

    /// <summary>
    /// Makes the dialog's content: its title, its description, and its buttons.
    /// </summary>
    /// <param name="open">Whether the dialog is open.</param>
    /// <param name="last">The last result.</param>
    /// <returns>The content.</returns>
    public static Element DialogContent(Signal<bool> open, Signal<string> last) =>
        Column(
                Primitive.DialogTitle(Text("Rename the file")),
                Primitive.DialogDescription(Text("The file report.txt gets the new name.")),
                Fluent.DialogButtons<string>(
                    [new("Rename", "renamed") { IsDefault = true }, new("Cancel", "cancelled", DialogButtonKind.Cancel)],
                    result =>
                    {
                        last.Set(result);
                        open.Set(false);
                    }
                )
            )
            .Gap(8);

    /// <summary>
    /// Makes the drawer's content: its title, a line, and a button that closes it.
    /// </summary>
    /// <param name="open">Whether the drawer is open.</param>
    /// <returns>The content.</returns>
    public static Element DrawerContent(Signal<bool> open) =>
        Column(Primitive.DialogTitle(Text("Settings")), Text("The settings of the sample."), Fluent.Button(Text("Close"), () => open.Set(false)))
            .Gap(8)
            .Padding(24);

    /// <summary>
    /// Makes the flyout's content: a line and a button.
    /// </summary>
    /// <returns>The content.</returns>
    public static Element FlyoutContent() => Column(Text("Saved to the cloud."), Fluent.Button(Text("Open folder"), static () => { })).Gap(8);

    /// <summary>
    /// Makes the hover card's content: two lines.
    /// </summary>
    /// <returns>The content.</returns>
    public static Element HoverCardContent() => Column(Text("Ada Lovelace"), Text("Mathematician")).Gap(4);

    private static async Task Confirm(DialogHost host, Signal<string> last, bool destructive)
    {
        bool confirmed = await host.ConfirmAsync(
            destructive ? "Delete the file?" : "Save the changes?",
            destructive ? "It cannot be undone." : "The file report.txt is changed.",
            destructive ? new ConfirmOptions { ConfirmLabel = "Delete", IsDestructive = true } : null
        );
        last.Set(confirmed ? "confirmed" : "cancelled");
    }

    private static async Task Message(DialogHost host, Signal<string> last)
    {
        await host.MessageAsync("Saved", "The file report.txt is saved.");
        last.Set("message closed");
    }

    private static async Task Prompt(DialogHost host, Signal<string> last)
    {
        string? name = await host.PromptAsync("Rename", "The new name of report.txt.");
        last.Set(name is null ? "prompt cancelled" : "named " + name);
    }
}
