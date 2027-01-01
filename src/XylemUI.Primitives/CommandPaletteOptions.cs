using XylemUI.RecordTextSwitches.Primitives;

namespace XylemUI.Primitives;

/// <summary>
/// What a command palette hides, the actions used before, and how it looks (design §13.1, "The command palette").
/// </summary>
public sealed record CommandPaletteOptions
{
    // The namespaces of the actions that only work a part. CommandPaletteTests fails for a namespace of the engine or of the primitives
    // that is neither here nor among those it knows to be listed.
    private static readonly string[] PartNamespaces =
    [
        "breadcrumbbar",
        "calendar",
        "candidates",
        "code",
        "colorarea",
        "columnview",
        "commandbar",
        "commandbarflyout",
        "datagrid",
        "dialog",
        "dock",
        "document",
        "dropdown",
        "editablelabel",
        "flipview",
        "focus",
        "list",
        "menu",
        "menubar",
        "navigationview",
        "numberbox",
        "overflowlist",
        "pager",
        "pagestack",
        "palette",
        "password",
        "popup",
        "radio",
        "schedule",
        "scroll",
        "search",
        "segmented",
        "select",
        "shortcut_input",
        "slider",
        "splitbutton",
        "splitter",
        "swatch",
        "table",
        "taboverview",
        "tabs",
        "tabstrip",
        "tokenfield",
        "tree",
    ];

    private readonly int _maxRecent = 30;

    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "CommandPaletteOptions";
        }

        var text = RecordText.Begin("CommandPaletteOptions");
        return RecordText.End(text, PrintMembers(text));
    }

    /// <summary>
    /// Gets the namespaces, the part of an action's name before its first <c>::</c>, whose actions the palette does not list; by
    /// default those of every action that the engine and the primitives bring to work a part (<c>focus</c>, <c>commandbar</c>,
    /// <c>tree</c>), without <c>text</c>, whose actions edit a text (Copy, Undo). A namespace hides an app's own actions too: an app
    /// that names one <c>search::Everywhere</c> or <c>list::Sort</c> gives it another namespace, or gives a list here. An app that hides
    /// more keeps the default ones by <c>[.. new CommandPaletteOptions().HiddenNamespaces, "internal"]</c>.
    /// </summary>
    public IReadOnlyList<string> HiddenNamespaces { get; init; } = PartNamespaces;

    /// <summary>
    /// Gets the types of the actions the palette does not list; none by default.
    /// </summary>
    public IReadOnlyList<Type> HiddenTypes { get; init; } = [];

    /// <summary>
    /// Gets the names of the actions used before, the newest first, which the palette lists before the others; none by default. The
    /// palette reads them when it is made and keeps the list from then on; an app that keeps it between runs saves what
    /// <see cref="OnUsed"/> tells it.
    /// </summary>
    public IReadOnlyList<string> Recent { get; init; } = [];

    /// <summary>
    /// Gets what runs with the name of an action chosen from the palette, after the action was dispatched; <see langword="null"/> for
    /// nothing.
    /// </summary>
    public Action<string>? OnUsed { get; init; }

    /// <summary>
    /// Gets how many used actions the palette keeps; 30 by default, and 0 lists none before the others.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The number is negative.</exception>
    public int MaxRecent
    {
        get => _maxRecent;
        init => _maxRecent = NotNegative(value);
    }

    /// <summary>
    /// Gets what makes the look of a row; <see langword="null"/>, the default, shows the title alone. It runs once for each row the
    /// list shows, not once for each action: a row shows other actions as the user types and scrolls, through the signals of
    /// <see cref="CommandPaletteRow"/>. Every row has the same height.
    /// </summary>
    public Func<CommandPaletteRow, Element>? Row { get; init; }

    /// <summary>
    /// Gets the look of the field: it takes the field and returns a node that holds it, or the field itself with a look;
    /// <see langword="null"/>, the default, shows the field with no look.
    /// </summary>
    public Func<Element, Element>? Field { get; init; }

    /// <summary>
    /// Gets the look of the surface: it takes the column of the field and the list and returns a node that holds it, or the column
    /// itself with a look (a width, a background, a padding); <see langword="null"/>, the default, shows no look. In a low window the
    /// surface is as high as the room below its top edge, and the list shrinks to it as long as each node between the surface and
    /// the column may be lower than its content: a look on the column itself always may.
    /// </summary>
    public Func<Element, Element>? Panel { get; init; }

    /// <summary>
    /// Gets how the surface comes in and leaves; <see langword="null"/> for at once.
    /// </summary>
    public ShowMotion? Motion { get; init; }

    /// <summary>
    /// Gets what a theme gives the palette; <see langword="null"/> for no theme.
    /// </summary>
    internal CommandPaletteDress? Dress { get; init; }

    private static int NotNegative(int value) =>
        value >= 0 ? value : throw new ArgumentOutOfRangeException(nameof(value), value, "A palette keeps 0 used actions or more.");
}
