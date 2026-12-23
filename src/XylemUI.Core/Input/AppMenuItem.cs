using XylemUI.RecordTextSwitches.Core;

namespace XylemUI;

/// <summary>
/// An entry of an app's menu written as data (design §13.1, "The app's menu as data"): the window's menu bar, the tray icon's menu,
/// and the macOS menu bar are made from the same entries. The four kinds are <see cref="AppMenuAction"/>,
/// <see cref="AppMenuCommand"/>, <see cref="AppSubmenu"/>, and <see cref="AppMenuSeparator"/>. An entry holds no keys: where it
/// shows keys, they are read from the keymap for its action.
/// </summary>
public abstract record AppMenuItem
{
    /// <summary>
    /// Initializes a new instance of the <see cref="AppMenuItem"/> class.
    /// </summary>
    private protected AppMenuItem() { }

    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "AppMenuItem";
        }

        var text = RecordText.Begin("AppMenuItem");
        return RecordText.End(text, PrintMembers(text));
    }
}

/// <summary>
/// An entry that names an action (design §13.1, "The app's menu as data"): choosing it dispatches the action, and it is enabled
/// exactly when the action would be handled at the moment its menu opens
/// (<see cref="ElementExtensions.CanDispatch(Element, IAction, Element?)"/>; in the tray's menu, by the app's handlers). It has no
/// flag of its own for that: a handler says "not now" with its <c>can</c>.
/// </summary>
public sealed record AppMenuAction : AppMenuItem
{
    /// <summary>
    /// Initializes a new instance of the <see cref="AppMenuAction"/> class.
    /// </summary>
    /// <param name="action">The action.</param>
    /// <exception cref="ArgumentNullException"><paramref name="action"/> is <see langword="null"/>.</exception>
    public AppMenuAction(IAction action)
    {
        ArgumentNullException.ThrowIfNull(action);
        Action = action;
    }

    /// <summary>
    /// Gets the action the entry dispatches.
    /// </summary>
    public IAction Action { get; }

    /// <summary>
    /// Gets the title, read again when the signals it reads change, with <c>_</c> before its access key as for an access text
    /// (<c>"_Save"</c>, <c>"保存(_S)"</c>); <see langword="null"/>, the default, reads the action's title
    /// (<see cref="ActionRegistry.TitleOf"/>), the one the command palette shows, as plain text with no key.
    /// </summary>
    public Func<string>? Title { get; init; }

    /// <summary>
    /// Gets whether the entry shows as checked; <see langword="null"/>, the default, for an entry with no check. The action, not
    /// the entry, changes what the signal reads.
    /// </summary>
    public IReadOnlySignal<bool>? Checked { get; init; }

    /// <summary>
    /// Reads the title with its access key mark (<see cref="AccessKeyMark"/>): <see cref="Title"/> as the app wrote it; or else
    /// the title of the action's name, or the action type's name when it has no name, each <c>_</c> in it doubled, so that it is
    /// shown as it is and has no key.
    /// </summary>
    /// <returns>The title with its mark.</returns>
    internal string MarkedTitle() =>
        Title is { } title
            ? title()
            : (ActionRegistry.TryGetName(Action.GetType(), out string? name) ? ActionRegistry.TitleOf(name) : Action.GetType().Name).Replace(
                "_",
                "__",
                StringComparison.Ordinal
            );

    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "AppMenuAction";
        }

        var text = RecordText.Begin("AppMenuAction");
        return RecordText.End(text, PrintMembers(text));
    }
}

/// <summary>
/// An entry with no action (design §13.1, "The app's menu as data"): it runs a callback, or, with none, is only a text such as a
/// state. <see cref="Enabled"/> says whether it can be chosen; an entry with no callback never can.
/// </summary>
public sealed record AppMenuCommand : AppMenuItem
{
    /// <summary>
    /// Initializes a new instance of the <see cref="AppMenuCommand"/> class.
    /// </summary>
    /// <param name="title">The title, read again when the signals it reads change, with <c>_</c> before its access key as for an
    /// access text.</param>
    /// <exception cref="ArgumentNullException"><paramref name="title"/> is <see langword="null"/>.</exception>
    public AppMenuCommand(Func<string> title)
    {
        ArgumentNullException.ThrowIfNull(title);
        Title = title;
    }

    /// <summary>
    /// Gets the title.
    /// </summary>
    public Func<string> Title { get; }

    /// <summary>
    /// Gets what choosing the entry runs, after the menus closed; <see langword="null"/>, the default, for a text that cannot be
    /// chosen.
    /// </summary>
    public Action? OnSelect { get; init; }

    /// <summary>
    /// Gets or initializes a value indicating whether the entry can be chosen; <see langword="true"/> by default. An entry with no <see cref="OnSelect"/> cannot be
    /// chosen whatever this says.
    /// </summary>
    public bool Enabled { get; init; } = true;

    /// <summary>
    /// Gets whether the entry shows as checked; <see langword="null"/>, the default, for an entry with no check. The callback, not
    /// the entry, changes what the signal reads.
    /// </summary>
    public IReadOnlySignal<bool>? Checked { get; init; }

    /// <summary>
    /// Gets a value indicating whether the entry can be chosen: it has a callback and is <see cref="Enabled"/>.
    /// </summary>
    internal bool CanChoose => Enabled && OnSelect is not null;

    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "AppMenuCommand";
        }

        var text = RecordText.Begin("AppMenuCommand");
        return RecordText.End(text, PrintMembers(text));
    }
}

/// <summary>
/// An entry that opens a menu of entries (design §13.1, "The app's menu as data"): a menu of the menu bar, or a submenu.
/// </summary>
public sealed record AppSubmenu : AppMenuItem
{
    /// <summary>
    /// Initializes a new instance of the <see cref="AppSubmenu"/> class.
    /// </summary>
    /// <param name="title">The title, read again when the signals it reads change, with <c>_</c> before its access key as for an
    /// access text.</param>
    /// <param name="items">Makes the entries; called each time the menu opens.</param>
    /// <exception cref="ArgumentNullException"><paramref name="title"/> or <paramref name="items"/> is <see langword="null"/>.</exception>
    public AppSubmenu(Func<string> title, Func<IReadOnlyList<AppMenuItem>> items)
    {
        ArgumentNullException.ThrowIfNull(title);
        ArgumentNullException.ThrowIfNull(items);
        (Title, Items) = (title, items);
    }

    /// <summary>
    /// Gets the title.
    /// </summary>
    public Func<string> Title { get; }

    /// <summary>
    /// Gets what makes the entries; called each time the menu opens.
    /// </summary>
    public Func<IReadOnlyList<AppMenuItem>> Items { get; }

    /// <summary>
    /// Gets or initializes a value indicating whether the menu can be opened; <see langword="true"/> by default.
    /// </summary>
    public bool Enabled { get; init; } = true;

    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "AppSubmenu";
        }

        var text = RecordText.Begin("AppSubmenu");
        return RecordText.End(text, PrintMembers(text));
    }
}

/// <summary>
/// A line between the entries of a menu (design §13.1, "The app's menu as data").
/// </summary>
public sealed record AppMenuSeparator : AppMenuItem
{
    private AppMenuSeparator() { }

    /// <summary>
    /// Gets the separator; it holds no value, so one serves every menu.
    /// </summary>
    public static AppMenuSeparator Instance { get; } = new();

    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "AppMenuSeparator";
        }

        var text = RecordText.Begin("AppMenuSeparator");
        return RecordText.End(text, PrintMembers(text));
    }
}
