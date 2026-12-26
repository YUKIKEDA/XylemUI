using XylemUI;
using XylemUI.Primitives;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;

namespace Todo;

/// <summary>
/// The todo list of row V3c (design §2.7, "How it is checked"): a heading with the number of items and of the items left, a field
/// and the button that add an item of the name typed (row P02b, design §4.9, "Todo"), the buttons that filter the list and reverse
/// its order, and the items in a scroll view, each a button that marks it done and one that removes it after a dialog asks, shown
/// only while the row is hovered or has the focus within (row G1, design §13.3, "一覧の行の小さなボタン"; TodoMVC's <c>.destroy</c>).
/// The field has a context menu (row P02d, design §4.9, "The context menu").
/// </summary>
public static class TodoApp
{
    // The key of the rows' marks, which the remove buttons' looks follow (design §2.13, "状態の間だけ見せる"), and the look that
    // shows a button.
    private static readonly StateGroup RowGroup = new();
    private static readonly PaintStyle Shown = new() { Visibility = Visibility.Visible };

    /// <summary>
    /// Gets the background of the buttons, which the tests read and the startup measurement watches for.
    /// </summary>
    public static Color ButtonBackground { get; } = Color.FromRgb(0x3366CC);

    /// <summary>
    /// Gets the background of the filter button chosen.
    /// </summary>
    public static Color ChosenBackground { get; } = Color.FromRgb(0x1F3F7F);

    /// <summary>
    /// Gets the color of an item's text when it is not done.
    /// </summary>
    public static Color TextColor { get; } = Color.FromRgb(0xFFFFFF);

    /// <summary>
    /// Gets the color of an item's text when it is done.
    /// </summary>
    public static Color DoneColor { get; } = Color.FromRgb(0xA0A0A0);

    /// <summary>
    /// Gets the background of the field where a name is typed.
    /// </summary>
    public static Color FieldBackground { get; } = Color.FromRgb(0x202838);

    /// <summary>
    /// Gets the placeholder of the field, shown while it is empty.
    /// </summary>
    public static string Placeholder => "What needs doing?";

    /// <summary>
    /// Gets the height of the scroll view that holds the items: with the row of Export and Import, the app fits a window 360 high.
    /// </summary>
    public static float ListHeight => 160;

    /// <summary>
    /// Gets the background of the menu's panel and of the dialog.
    /// </summary>
    public static Color PanelBackground { get; } = Color.FromRgb(0x2B3245);

    /// <summary>
    /// Gets the background of the menu's item the pointer is over or the focus is on.
    /// </summary>
    public static Color ItemHighlight { get; } = Color.FromRgb(0x3F4A66);

    /// <summary>
    /// Gets the color of a menu item's text when it is not enabled.
    /// </summary>
    public static Color DisabledColor { get; } = Color.FromRgb(0x707888);

    /// <summary>
    /// Gets the backdrop of the dialog over the window.
    /// </summary>
    public static Color Backdrop { get; } = new(0, 0, 0, 0x80);

    /// <summary>
    /// Starts the app: opens a window with a list, and takes <see cref="NewWindow"/>, Ctrl+N, in every window, which opens another one
    /// with a list of its own (row MW1, design §6.0.1).
    /// </summary>
    /// <param name="options">The windows.</param>
    public static void Start(WindowOptions options)
    {
        _ = Keymap.Default.Bind("ctrl-n", new NewWindow());
        XylemApp.OnAction((in ActionEvent<NewWindow> _) => XylemApp.OpenWindow(Todo, options));
        _ = XylemApp.OpenWindow(Todo, options);
    }

    /// <summary>
    /// Makes the list with a state of its own.
    /// </summary>
    /// <returns>The list's column.</returns>
    public static Element Todo() => Todo(new TodoModel());

    /// <summary>
    /// Makes the list over a state the caller holds: a column of the heading, the field with its button, the buttons, and the
    /// items in a scroll view. Enter in the field and the button both add; the button keeps the focus in the field. The column is a
    /// selection area (row P02b2, design §4.10): a drag selects the heading's and the items' text across them, and Control+C copies
    /// it. The dialog that asks before an item is removed sits in the column, and takes no room in it.
    /// </summary>
    /// <param name="model">The state.</param>
    /// <returns>The list's column.</returns>
    public static Element Todo(TodoModel model) =>
        SelectionArea(
            Column(
                    Row(
                            Text((ref text) => text.Write($"todos: {model.Items.Get().Count}")),
                            Text((ref text) => text.Write($"left: {model.Left.Get()}"))
                        )
                        .Gap(16),
                    Row(
                            TextField(
                                    model.Draft,
                                    new TextFieldOptions
                                    {
                                        Placeholder = Placeholder,
                                        OnSubmit = _ => model.Add(),
                                        ContextMenu = FieldMenu,
                                    }
                                )
                                .Width(260)
                                .Padding(8, 6)
                                .Background(FieldBackground)
                                .Foreground(TextColor)
                                .CornerRadius(4),
                            Styled(Text("Add"), model.Add).KeepsFocusOnPress()
                        )
                        .Gap(6),
                    Row(
                            FilterButton(model, TodoFilter.All, "All"),
                            FilterButton(model, TodoFilter.Active, "Active"),
                            FilterButton(model, TodoFilter.Done, "Done"),
                            Styled(Text((ref text) => text.Write(model.NewestFirst.Get() ? "Newest first" : "Oldest first")), model.Reverse)
                        )
                        .Gap(6),
                    Row(Styled(Text("Export"), () => _ = ExportAsync(model)), Styled(Text("Import"), () => _ = ImportAsync(model))).Gap(6),
                    Box()
                        .Overflow(Overflow.Visible, Overflow.Scroll)
                        .VirtualFor(model.Shown, item => item.Id, item => ItemRow(model, item))
                        .Gap(4)
                        .Height(ListHeight)
                        .DropTarget(new DropTargetOptions<DroppedText> { Drop = (in DragEvent<DroppedText> e) => model.Add(e.Value.Text) })
                        .DragOver(new PaintStyle { Background = ItemHighlight }),
                    Dialog(model.Confirming, () => ConfirmPanel(model), new DialogOptions { Backdrop = Backdrop, Kind = DialogKind.Alert })
                )
                .Gap(8)
                .Padding(12)
                .DropTarget(new DropTargetOptions<DroppedFiles> { Drop = (in DragEvent<DroppedFiles> e) => AddFiles(model, e.Value) })
        );

    // The field's context menu: the four commands, the ones that cannot run grayed out.
    private static Element FieldMenu() =>
        Column(
                MenuEntry("Cut", new TextActions.Cut()),
                MenuEntry("Copy", new TextActions.Copy()),
                MenuEntry("Paste", new TextActions.Paste()),
                MenuEntry("Select all", new TextActions.SelectAll())
            )
            .Width(160)
            .Padding(4)
            .Background(PanelBackground)
            .Foreground(TextColor)
            .CornerRadius(6)
            .Shadow(new BoxShadow(new Color(0, 0, 0, 0x60), new System.Numerics.Vector2(0, 4), 12));

    // An item that names an action of the field: its label, and the action's keys at the right, in the names of the window's locale.
    private static Element MenuEntry(string label, IAction action)
    {
        IReadOnlySignal<PrimitiveStrings> strings = PrimitiveStrings.Use();
        return MenuItem(action, keys =>
                Row(Text(label).Width(84), Text(() => keys.Get()?.ToDisplayString(strings.Get()) ?? string.Empty).Foreground(DisabledColor))
                    .Gap(16)
                    .Padding(8, 4)
            )
            .CornerRadius(4)
            .Hovered(new PaintStyle { Background = ItemHighlight })
            .Focused(new PaintStyle { Background = ItemHighlight })
            .Disabled(new PaintStyle { Foreground = DisabledColor });
    }

    // The dialog's panel: the question, which names the dialog, what removing means, which describes it, and the row of the button
    // that removes the item and the one that keeps it (design §13.1, "The dialog and flyout group"). Removing destroys the item, so
    // Cancel takes the first focus; Enter there keeps the item, and Esc does anywhere.
    private static Element ConfirmPanel(TodoModel model) =>
        Column(
                DialogTitle(Text((ref text) => text.Write($"Remove \"{model.Pending.Get()?.Name}\"?"))),
                DialogDescription(Text("It cannot be brought back.").Foreground(DisabledColor)),
                DialogButtons<bool>(
                        [new("Remove", true) { IsDefault = true, IsDestructive = true }, new("Cancel", false, DialogButtonKind.Cancel)],
                        remove =>
                        {
                            if (remove)
                            {
                                model.ConfirmRemove();
                            }
                            else
                            {
                                model.CancelRemove();
                            }
                        },
                        new DialogButtonsOptions { Button = static (look, press) => Styled(Text(look.Label), press) }
                    )
                    .Gap(6)
            )
            .Gap(12)
            .Padding(16)
            .Background(PanelBackground)
            .Foreground(TextColor)
            .CornerRadius(8);

    // Files dropped from the OS anywhere on the app: an item for each, named after the file (design §7, "Drag and drop").
    // The text files the two buttons write and read: one item's name on each line.
    private static readonly FileTypeChoice[] TextFiles = [new("Text", ["*.txt"])];

    // Writes the items' names to a file the user chooses in the OS's save dialog, owned by this window (design §6.0.3). The dialogs
    // are read before the first await, while the click's handler runs in its scope.
    private static async Task ExportAsync(TodoModel model)
    {
        IFileDialogs dialogs = FileDialogs.Current.Use();
        string? path = await dialogs.SaveFileAsync(
            new SaveFileOptions
            {
                FileTypeChoices = TextFiles,
                DefaultFileExtension = ".txt",
                SuggestedFileName = "todos",
            }
        );
        if (path is not null)
        {
            await File.WriteAllLinesAsync(path, model.Items.Get().Select(item => item.Name));
        }
    }

    // Adds an item for each line of a text file the user picks in the OS's open dialog.
    private static async Task ImportAsync(TodoModel model)
    {
        IFileDialogs dialogs = FileDialogs.Current.Use();
        string? path = await dialogs.OpenFileAsync(new OpenFileOptions { FileTypeChoices = TextFiles });
        if (path is not null)
        {
            foreach (string line in await File.ReadAllLinesAsync(path))
            {
                _ = model.Add(line);
            }
        }
    }

    private static void AddFiles(TodoModel model, DroppedFiles files)
    {
        foreach (string path in files.Paths)
        {
            _ = model.Add(Path.GetFileName(path));
        }
    }

    // An item's row: dragged by its number onto another row, it moves there; dragged out of the window, it is its name as text for
    // the OS (design §7, "Drag and drop"). The row under the drag is lighter. The row is the mark of its remove button's looks.
    private static Element ItemRow(TodoModel model, IReadOnlySignal<TodoItem> item) =>
        Row(ItemButton(model, item), RemoveButton(model, item))
            .Gap(4)
            .StateGroup(RowGroup)
            .DragSource(
                () => item.Get().Id,
                new DragSourceOptions
                {
                    Preview = () => DragPreview(item.Get().Name),
                    Allowed = DragEffects.Move | DragEffects.Copy,
                    External = () => new ExternalDragData(null, item.Get().Name),
                }
            )
            .DropTarget(
                new DropTargetOptions<int> { CanDrop = id => id != item.Get().Id, Drop = (in DragEvent<int> e) => model.Move(e.Value, item.Get().Id) }
            )
            .DragOver(new PaintStyle { Background = ItemHighlight });

    // What follows the pointer while an item is dragged: its name on the panel's color.
    private static Element DragPreview(string name) =>
        Text(name).Padding(8, 6).Background(PanelBackground).Foreground(TextColor).CornerRadius(4).Opacity(0.9f);

    // The button that marks an item done: its name after a mark, gray when done.
    private static Element ItemButton(TodoModel model, IReadOnlySignal<TodoItem> item) =>
        Styled(
                Text(
                    (ref text) =>
                    {
                        TodoItem current = item.Get();
                        text.Write($"{(current.Done ? "[x]" : "[ ]")} {current.Name}");
                    }
                ),
                () => model.Toggle(item.Get().Id)
            )
            .Foreground(Computed.Create(() => item.Get().Done ? DoneColor : TextColor));

    // The button that removes an item: hidden, it keeps its place, and its row's hover or the focus within the row shows it. Hidden,
    // it is not hit and is not in the accessibility tree, but stays in the order of Tab, so that the focus that comes to it shows it.
    private static Element RemoveButton(TodoModel model, IReadOnlySignal<TodoItem> item) =>
        Styled(Text("×"), () => model.AskToRemove(item.Get().Id))
            .Visibility(Visibility.Hidden)
            .GroupHovered(RowGroup, Shown)
            .GroupFocusWithin(RowGroup, Shown);

    // A filter's button: chosen, it has a darker background.
    private static Element FilterButton(TodoModel model, TodoFilter filter, string label) =>
        Styled(Text(label), () => model.Show(filter))
            .Background(Computed.Create(() => (Paint)(model.Filter.Get() == filter ? ChosenBackground : ButtonBackground)));

    private static Element Styled(Element content, Action onClick) =>
        Button(content, onClick)
            .Padding(8, 6)
            .Background(ButtonBackground)
            .Foreground(TextColor)
            .CornerRadius(4)
            .Hovered(new PaintStyle { Background = Color.FromRgb(0x4477DD) })
            .Pressed(new PaintStyle { Background = Color.FromRgb(0x2255AA) });
}

/// <summary>
/// The action that opens another window of the app.
/// </summary>
public sealed class NewWindow : IAction;
