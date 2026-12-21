using XylemUI.RecordTextSwitches.Primitives;

namespace XylemUI.Primitives;

/// <summary>
/// An item of a command bar (design §13.1, "The menu and toolbar group", "CommandBar"): the data the bar makes the item's button,
/// and the item of its "More" menu, from. The four kinds are <see cref="CommandBarButton"/>, <see cref="CommandBarToggle"/>,
/// <see cref="CommandBarSeparator"/>, and <see cref="CommandBarContent"/>.
/// </summary>
public abstract record CommandBarItem
{
    /// <summary>
    /// Initializes a new instance of the <see cref="CommandBarItem"/> class.
    /// </summary>
    private protected CommandBarItem() { }

    /// <summary>
    /// Gets the order in which the bar moves a primary item to its "More" menu when the items do not fit: a lower priority goes first,
    /// and items of the same priority go one at a time from the bar's end (<see cref="ElementExtensions.OverflowPriority"/>). 0 by
    /// default. It has no effect on a <see cref="CommandBarSeparator"/>, which shows only between two items shown.
    /// </summary>
    public int OverflowPriority { get; init; }

    /// <summary>
    /// Gets whether the bar keeps the primary item while the items do not fit (<see cref="ElementExtensions.OverflowKeep"/>);
    /// <see langword="null"/>, the default, never keeps it. It has no effect on a <see cref="CommandBarSeparator"/>.
    /// </summary>
    public IReadOnlySignal<bool>? OverflowKeep { get; init; }

    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "CommandBarItem";
        }

        var text = RecordText.Begin("CommandBarItem");
        return RecordText.End(text, PrintMembers(text));
    }
}

/// <summary>
/// A button of a command bar (design §13.1, "The menu and toolbar group", "CommandBar"): it names an action, which it dispatches and
/// which says whether it is enabled and which keys show beside it, or runs a callback.
/// </summary>
public sealed record CommandBarButton : CommandBarItem
{
    /// <summary>
    /// Initializes a new instance of the <see cref="CommandBarButton"/> class that names an action: the button is enabled while the
    /// action would be handled (<see cref="ElementExtensions.CanDispatch(Element, IAction, Element?)"/>), and its menu item shows
    /// the keys that ask for it (<see cref="ElementExtensions.KeyBindingFor(Element, IAction, Element?)"/>).
    /// </summary>
    /// <param name="action">The action.</param>
    /// <param name="label">The label, read again when the signals it reads change.</param>
    /// <param name="icon">Makes the icon; <see langword="null"/> for none.</param>
    public CommandBarButton(IAction action, Func<string> label, Func<Element>? icon = null)
    {
        ArgumentNullException.ThrowIfNull(action);
        ArgumentNullException.ThrowIfNull(label);
        (Action, Label, Icon) = (action, label, icon);
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="CommandBarButton"/> class that runs a callback.
    /// </summary>
    /// <param name="label">The label, read again when the signals it reads change.</param>
    /// <param name="onInvoke">What choosing the button runs.</param>
    /// <param name="icon">Makes the icon; <see langword="null"/> for none.</param>
    public CommandBarButton(Func<string> label, Action onInvoke, Func<Element>? icon = null)
    {
        ArgumentNullException.ThrowIfNull(label);
        ArgumentNullException.ThrowIfNull(onInvoke);
        (Label, OnInvoke, Icon) = (label, onInvoke, icon);
    }

    /// <summary>
    /// Gets the action the button dispatches; <see langword="null"/> for a button that runs a callback.
    /// </summary>
    public IAction? Action { get; }

    /// <summary>
    /// Gets the callback the button runs; <see langword="null"/> for a button that names an action.
    /// </summary>
    public Action? OnInvoke { get; }

    /// <summary>
    /// Gets the label.
    /// </summary>
    public Func<string> Label { get; }

    /// <summary>
    /// Gets what makes the icon; <see langword="null"/> for none.
    /// </summary>
    public Func<Element>? Icon { get; }

    /// <summary>
    /// Gets whether a button that runs a callback is enabled; <see langword="null"/>, the default, always is. A button that names an
    /// action is enabled by the action.
    /// </summary>
    public IReadOnlySignal<bool>? Enabled { get; init; }

    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "CommandBarButton";
        }

        var text = RecordText.Begin("CommandBarButton");
        return RecordText.End(text, PrintMembers(text));
    }
}

/// <summary>
/// A toggle of a command bar (design §13.1, "The menu and toolbar group", "CommandBar"): it turns a value over, or names an action
/// and shows the app's signal as its checked state.
/// </summary>
public sealed record CommandBarToggle : CommandBarItem
{
    /// <summary>
    /// Initializes a new instance of the <see cref="CommandBarToggle"/> class that turns a value over.
    /// </summary>
    /// <param name="value">The value the toggle shows and turns over.</param>
    /// <param name="label">The label, read again when the signals it reads change.</param>
    /// <param name="icon">Makes the icon; <see langword="null"/> for none.</param>
    public CommandBarToggle(Signal<bool> value, Func<string> label, Func<Element>? icon = null)
    {
        ArgumentNullException.ThrowIfNull(value);
        ArgumentNullException.ThrowIfNull(label);
        (Value, IsChecked, Label, Icon) = (value, value, label, icon);
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="CommandBarToggle"/> class that names an action: choosing it dispatches the action,
    /// which, not the toggle, changes what <paramref name="isChecked"/> reads.
    /// </summary>
    /// <param name="action">The action.</param>
    /// <param name="isChecked">Whether the toggle shows as checked.</param>
    /// <param name="label">The label, read again when the signals it reads change.</param>
    /// <param name="icon">Makes the icon; <see langword="null"/> for none.</param>
    public CommandBarToggle(IAction action, IReadOnlySignal<bool> isChecked, Func<string> label, Func<Element>? icon = null)
    {
        ArgumentNullException.ThrowIfNull(action);
        ArgumentNullException.ThrowIfNull(isChecked);
        ArgumentNullException.ThrowIfNull(label);
        (Action, IsChecked, Label, Icon) = (action, isChecked, label, icon);
    }

    /// <summary>
    /// Gets the value the toggle turns over; <see langword="null"/> for a toggle that names an action.
    /// </summary>
    public Signal<bool>? Value { get; }

    /// <summary>
    /// Gets the action the toggle dispatches; <see langword="null"/> for a toggle that turns a value over.
    /// </summary>
    public IAction? Action { get; }

    /// <summary>
    /// Gets whether the toggle shows as checked.
    /// </summary>
    public IReadOnlySignal<bool> IsChecked { get; }

    /// <summary>
    /// Gets the label.
    /// </summary>
    public Func<string> Label { get; }

    /// <summary>
    /// Gets what makes the icon; <see langword="null"/> for none.
    /// </summary>
    public Func<Element>? Icon { get; }

    /// <summary>
    /// Gets whether a toggle that turns a value over is enabled; <see langword="null"/>, the default, always is. A toggle that names
    /// an action is enabled by the action.
    /// </summary>
    public IReadOnlySignal<bool>? Enabled { get; init; }

    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "CommandBarToggle";
        }

        var text = RecordText.Begin("CommandBarToggle");
        return RecordText.End(text, PrintMembers(text));
    }
}

/// <summary>
/// A line between the items of a command bar (design §13.1, "The menu and toolbar group", "CommandBar"): it shows only between two
/// items shown, in the bar and in its "More" menu. Whether it shows depends only on the items beside it, so the
/// <see cref="CommandBarItem.OverflowPriority"/> and <see cref="CommandBarItem.OverflowKeep"/> it inherits have no effect on it.
/// </summary>
public sealed record CommandBarSeparator : CommandBarItem
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "CommandBarSeparator";
        }

        var text = RecordText.Begin("CommandBarSeparator");
        return RecordText.End(text, PrintMembers(text));
    }
}

/// <summary>
/// Any content of a command bar's primary items (design §13.1, "The menu and toolbar group", "CommandBar"; WinUI's
/// <c>AppBarElementContainer</c>): it shows in the bar only, never in the "More" menu, and the arrows do not stop at it.
/// </summary>
/// <param name="Content">Makes the content: a node of the current tree with no parent.</param>
public sealed record CommandBarContent(Func<Element> Content) : CommandBarItem
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "CommandBarContent";
        }

        var text = RecordText.Begin("CommandBarContent");
        return RecordText.End(text, PrintMembers(text));
    }
}
